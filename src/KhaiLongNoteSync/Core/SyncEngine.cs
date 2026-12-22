using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// One reconciliation run, and the operations around it: delete, restore,
    /// rename, resolve a conflict, prune old revisions.
    ///
    /// The engine's whole character fits in four rules, and every branch below
    /// is one of them applied to a specific shape of trouble.
    ///
    /// 1. Not sure means do not overwrite. Anything the engine cannot classify
    ///    keeps both versions and goes to a review list with a reason code.
    /// 2. An unreachable or empty remote store never means the notes were
    ///    deleted. A dead network, an expired token, the wrong account, hidden
    ///    data just wiped in a settings page: all of those are "not synced yet"
    ///    or "a human must confirm", never "the other machine deleted
    ///    everything". That confusion is the classic way sync software empties
    ///    a folder on one badly ordered startup.
    /// 3. Clocks, event order and file names are not evidence. Note ids,
    ///    revision ids, parents and content hashes are.
    /// 4. Every overwrite of local content snapshots the old content first,
    ///    including the overwrites the engine is certain about.
    ///
    /// A run lists the remote store in full, settles the durable push queue
    /// against that listing, then compares each note three ways: the local file
    /// now, the base this machine last agreed on, and the remote heads. The
    /// table in <see cref="ReconcileNote"/> is that comparison, and it is the
    /// most heavily tested code in the project for a reason.
    /// </summary>
    public sealed class SyncEngine
    {
        private readonly LocalStore _local;
        private readonly IRemoteStore _remote;
        private readonly CoreOptions _options;

        public SyncEngine(LocalStore local, IRemoteStore remote, CoreOptions options)
        {
            _local = local;
            _remote = remote;
            _options = options ?? new CoreOptions();
        }

        private sealed class Run
        {
            public SyncReport Report = new SyncReport();
            public Dictionary<string, NoteState> States;
            public List<string> CorruptNoteIds = new List<string>();
            public List<string> Orphans = new List<string>();
            public List<RemoteRevisionIndex> Entries = new List<RemoteRevisionIndex>();
            public Dictionary<string, RevisionGraph> Graphs = new Dictionary<string, RevisionGraph>();
            /// <summary>Notes with damaged or newer remote data. Untouched this run, on purpose.</summary>
            public HashSet<string> Tainted = new HashSet<string>();
            public bool MigrationMode;
            public bool TransportDown;
            /// <summary>
            /// During the reconcile loop, pushes are collected instead of
            /// uploaded one by one, then uploaded together with bounded
            /// parallelism. The decision for each note is already made
            /// against the listing by then, and each envelope is immutable
            /// with a pre-allocated id, so batching cannot change an
            /// outcome — it only stops a first push of a hundred notes
            /// being a hundred sequential round trips.
            /// </summary>
            public bool DeferPushes;
            public List<DeferredPush> Deferred = new List<DeferredPush>();
        }

        private sealed class DeferredPush
        {
            public NoteState State;
            public string Reason;
        }

        private void ReportProgress(string phase, int done, int total)
        {
            Action<SyncProgress> callback = _options.Progress;
            if (callback == null) return;
            try { callback(new SyncProgress { Phase = phase, Done = done, Total = total }); }
            catch (Exception) { /* a progress line must never break a sync */ }
        }

        private enum LocalChange { Unchanged, Changed, Deleted, Missing }

        // ------------------------------------------------------------------
        // The run
        // ------------------------------------------------------------------

        public SyncReport Reconcile()
        {
            var run = new Run();
            LocalStore.LoadedStates loaded = _local.LoadStates();
            run.States = loaded.States;
            run.CorruptNoteIds = loaded.CorruptNoteIds;
            run.Orphans = _local.OrphanNoteFiles(run.States);
            run.Report.LocalNoteCount = run.States.Count;
            foreach (string corrupt in run.CorruptNoteIds)
            {
                run.Tainted.Add(corrupt);
                run.Report.Review("state-file-unreadable", corrupt, null, null, null);
            }

            RemoteListing listing;
            ReportProgress("listing", 0, 0);
            try
            {
                listing = _remote.ListAll();
            }
            catch (RemoteStoreException ex)
            {
                // No listing, no comparison, no deletions, no conclusions. The
                // one useful thing to do is freeze local changes into the
                // durable queue so a month offline loses nothing and the
                // revision ids are already allocated when the network returns.
                EnqueueLocalChanges(run);
                run.Report.Status = StatusFor(ex.Kind);
                run.Report.ErrorCode = ex.Code;
                run.Report.RetryAfterSeconds = ex.RetryAfterSeconds;
                run.Report.Queued = _local.QueuedNoteIds().Count;
                return run.Report;
            }

            LocalStore.SyncMeta meta = _local.LoadMeta();
            run.Report.KnownRevisionCount = meta.KnownRevisionIds.Count;
            run.Report.RemoteRevisionCount = listing.Revisions.Count;

            if (AccountMismatch(meta))
            {
                run.Report.Status = Codes.RunHaltedAccount;
                run.Report.ErrorCode = "account-mismatch";
                return run.Report;
            }

            foreach (RemoteUnknownFile unknown in listing.UnknownFiles)
                run.Report.Review(unknown.ReasonCode ?? "unknown-remote-file", null, null, unknown.RemoteFileId, unknown.Name);

            foreach (RemoteRevisionIndex entry in listing.Revisions)
            {
                string problem = IndexProblem(entry);
                if (problem != null)
                {
                    run.Report.Review(problem, entry.NoteId, entry.RevisionId, entry.RemoteFileId, null);
                    if (CoreUtil.IsId(entry.NoteId)) run.Tainted.Add(entry.NoteId);
                    continue;
                }
                run.Entries.Add(entry);
            }
            RebuildGraphs(run);
            foreach (RevisionGraph graph in run.Graphs.Values)
            {
                foreach (string duplicate in graph.DuplicateIdConflicts)
                {
                    run.Report.Review("duplicate-revision-id-different-content", graph.NoteId, duplicate, null, null);
                    run.Tainted.Add(graph.NoteId);
                }
                if (graph.HasCycle)
                {
                    run.Report.Review("revision-graph-cycle", graph.NoteId, null, null, null);
                    run.Tainted.Add(graph.NoteId);
                }
            }

            string shrink = ShrinkProblem(run, meta, listing);
            if (shrink != null)
            {
                if (MigrationMarkerValid())
                {
                    run.MigrationMode = true;
                }
                else
                {
                    // Stop in both directions. Not deleting locally is the
                    // obvious half; not pushing everything back up is the half
                    // that matters when the cause is the wrong account, because
                    // work notes pushed into a personal account cannot be
                    // un-pushed. A human picks: sign in again, confirm this
                    // store really is empty, or leave it alone for now.
                    run.Report.Status = Codes.RunHaltedShrink;
                    run.Report.ErrorCode = shrink;
                    return run.Report;
                }
            }

            SettleQueue(run);
            RebuildGraphs(run);

            var noteIds = new HashSet<string>(run.States.Keys);
            foreach (string id in run.Graphs.Keys) noteIds.Add(id);
            var ordered = new List<string>(noteIds);
            ordered.Sort(StringComparer.Ordinal);
            run.DeferPushes = true;
            int checkedNotes = 0;
            foreach (string noteId in ordered)
            {
                ReportProgress("checking", checkedNotes, ordered.Count);
                checkedNotes++;
                if (run.Tainted.Contains(noteId))
                {
                    NoteState taintedState;
                    if (run.States.TryGetValue(noteId, out taintedState) &&
                        taintedState.SyncState != Codes.StateConflict)
                    {
                        taintedState.SyncState = Codes.StateReview;
                        _local.SaveState(taintedState);
                    }
                    run.Report.Add(noteId, "review", "remote-data-needs-review");
                    continue;
                }
                try
                {
                    ReconcileNote(run, noteId);
                }
                catch (RemoteStoreException ex)
                {
                    NoteTransportError(run, noteId, ex);
                }
            }

            run.DeferPushes = false;
            PushDeferred(run);
            RebuildGraphs(run);

            // Orphan files that matched nothing still deserve a line in the
            // review list. A file in notes/ that no state claims is somebody's
            // note whose paperwork went missing.
            foreach (string orphan in run.Orphans)
                if (!OrphanAlreadyReported(run, orphan))
                    run.Report.Review("local-file-without-state", null, null, null, orphan);

            SaveMeta(run, meta);
            if (run.MigrationMode && run.Report.ReviewItems.Count == 0 && !run.TransportDown)
                _local.ClearMigrationMarker();
            run.Report.Queued = _local.QueuedNoteIds().Count;
            run.Report.RemoteRevisionCount = run.Entries.Count;
            return run.Report;
        }

        private static bool OrphanAlreadyReported(Run run, string orphan)
        {
            foreach (ReviewItem item in run.Report.ReviewItems)
                if (item.LocalFile == orphan) return true;
            return false;
        }

        private static string StatusFor(RemoteErrorKind kind)
        {
            switch (kind)
            {
                case RemoteErrorKind.Offline: return Codes.RunOffline;
                case RemoteErrorKind.Authentication: return Codes.RunAuthRequired;
                case RemoteErrorKind.Quota: return Codes.RunQuota;
                default: return Codes.RunTransient;
            }
        }

        private void NoteTransportError(Run run, string noteId, RemoteStoreException ex)
        {
            if (ex.Kind == RemoteErrorKind.Offline || ex.Kind == RemoteErrorKind.Authentication ||
                ex.Kind == RemoteErrorKind.Quota)
            {
                run.TransportDown = true;
                if (run.Report.Status == Codes.RunCompleted)
                {
                    run.Report.Status = StatusFor(ex.Kind);
                    run.Report.ErrorCode = ex.Code;
                    run.Report.RetryAfterSeconds = ex.RetryAfterSeconds;
                }
            }
            run.Report.Add(noteId, "error", ex.Code);
        }

        private bool AccountMismatch(LocalStore.SyncMeta meta)
        {
            string remoteAccount = _remote.AccountId;
            if (string.IsNullOrEmpty(remoteAccount)) return false;
            if (!string.IsNullOrEmpty(meta.AccountId) && meta.AccountId != remoteAccount) return true;
            if (!string.IsNullOrEmpty(_options.AccountId) && _options.AccountId != remoteAccount) return true;
            return false;
        }

        private static string IndexProblem(RemoteRevisionIndex entry)
        {
            if (entry == null || !CoreUtil.IsId(entry.NoteId) || !CoreUtil.IsId(entry.RevisionId))
                return "remote-index-bad-id";
            // Damage only the transport was in a position to notice. It ranks
            // above the checks below because it is the more specific story.
            if (!string.IsNullOrEmpty(entry.IndexProblemCode)) return entry.IndexProblemCode;
            if (entry.Schema > Codes.CurrentSchema) return "remote-schema-too-new";
            if (entry.Schema < 1) return "remote-index-missing-schema";
            if (entry.Kind != Codes.KindNote && entry.Kind != Codes.KindDelete)
                return "remote-index-unknown-kind";
            if (string.IsNullOrEmpty(entry.ContentHash) || string.IsNullOrEmpty(entry.RemoteFileId))
                return "remote-index-incomplete";
            foreach (string parent in entry.ParentRevisionIds)
                if (!CoreUtil.IsId(parent)) return "remote-index-bad-parent";
            return null;
        }

        /// <summary>
        /// Is the remote store implausibly smaller than the last full listing?
        /// Pruning legitimately removes old revisions, so a missing old
        /// revision proves nothing. A note that vanished whole, an empty store
        /// under a machine that has synced before, or half the known revisions
        /// gone at once: those stop the run.
        /// </summary>
        private string ShrinkProblem(Run run, LocalStore.SyncMeta meta, RemoteListing listing)
        {
            bool anySynced = false;
            foreach (NoteState state in run.States.Values)
                if (state.BaseRevisionId != null) { anySynced = true; break; }

            if (listing.Revisions.Count == 0)
                return (anySynced || meta.KnownRevisionIds.Count > 0) ? "remote-empty" : null;
            if (meta.KnownRevisionIds.Count == 0) return null;

            foreach (string knownHead in meta.KnownHeadIds)
            {
                string[] parts = knownHead.Split('/');
                if (parts.Length == 2 && !run.Graphs.ContainsKey(parts[0]) && !run.Tainted.Contains(parts[0]))
                    return "remote-note-vanished";
            }
            if (meta.KnownRevisionIds.Count >= 10)
            {
                var present = new HashSet<string>();
                foreach (RemoteRevisionIndex entry in run.Entries) present.Add(entry.RevisionId);
                int stillThere = 0;
                foreach (string id in meta.KnownRevisionIds)
                    if (present.Contains(id)) stillThere++;
                if (stillThere * 2 < meta.KnownRevisionIds.Count)
                    return "remote-shrank-by-half";
            }
            return null;
        }

        private bool MigrationMarkerValid()
        {
            LocalStore.MigrationMarker marker = _local.LoadMigrationMarker();
            if (marker == null) return false;
            if (string.IsNullOrEmpty(marker.ClientFingerprint) ||
                marker.ClientFingerprint != _options.ClientFingerprint) return false;
            // Right client, wrong account is still a stop. Pushing notes into
            // the wrong account is not undone by having meant to move.
            if (!string.IsNullOrEmpty(marker.AccountId) && !string.IsNullOrEmpty(_remote.AccountId) &&
                marker.AccountId != _remote.AccountId) return false;
            DateTime expires;
            if (!CoreUtil.TryParseUtc(marker.ExpiresAtUtc, out expires)) return false;
            return _options.UtcNow().ToUniversalTime() <= expires;
        }

        /// <summary>
        /// The user looked at a halt and confirmed this store really is the one
        /// to use, empty as it is. Recorded the same way a planned move is,
        /// because the engine should only ever act on intent somebody wrote
        /// down, never on a shape of data.
        /// </summary>
        public void ConfirmRemoteReset()
        {
            _local.WriteMigrationMarker(_options.ClientFingerprint ?? "confirmed-reset",
                _remote.AccountId, 7);
            if (string.IsNullOrEmpty(_options.ClientFingerprint))
                _options.ClientFingerprint = "confirmed-reset";
        }

        /// <summary>
        /// The user confirmed the smaller listing is genuine (heavy pruning on
        /// another machine, say). The guard forgets its memory; notes absent
        /// from the remote still go to review one by one rather than being
        /// deleted or re-pushed in a batch.
        /// </summary>
        public void AcceptRemoteListing()
        {
            LocalStore.SyncMeta meta = _local.LoadMeta();
            meta.KnownRevisionIds = new List<string>();
            meta.KnownHeadIds = new List<string>();
            _local.SaveMeta(meta);
        }

        private void SaveMeta(Run run, LocalStore.SyncMeta meta)
        {
            meta.AccountId = _remote.AccountId ?? meta.AccountId;
            meta.KnownRevisionIds = new List<string>();
            var seen = new HashSet<string>();
            foreach (RemoteRevisionIndex entry in run.Entries)
                if (seen.Add(entry.RevisionId)) meta.KnownRevisionIds.Add(entry.RevisionId);
            meta.KnownHeadIds = new List<string>();
            foreach (RevisionGraph graph in run.Graphs.Values)
                foreach (RemoteRevisionIndex head in graph.Heads())
                    meta.KnownHeadIds.Add(graph.NoteId + "/" + head.RevisionId);
            meta.LastListingAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
            _local.SaveMeta(meta);
        }

        private void RebuildGraphs(Run run)
        {
            run.Graphs = RevisionGraph.BuildAll(run.Entries);
        }

        // ------------------------------------------------------------------
        // Queue
        // ------------------------------------------------------------------

        private void EnqueueLocalChanges(Run run)
        {
            foreach (NoteState state in run.States.Values)
            {
                if (state.ExcludedByUser || run.Tainted.Contains(state.NoteId)) continue;
                if (state.SyncState == Codes.StateConflict || state.SyncState == Codes.StateReview) continue;
                if (_local.HasQueued(state.NoteId)) continue;
                byte[] content;
                LocalChange change = ClassifyLocal(state, out content);
                if (change == LocalChange.Changed)
                {
                    string blocked = PrepareNoteRevision(run, state, content, ParentsOfBase(state), null, false);
                    if (blocked == null) run.Report.Add(state.NoteId, "queued", "offline");
                }
                else if (change == LocalChange.Deleted && state.BaseRevisionId != null)
                {
                    PrepareDeleteRevision(state, ParentsOfBase(state), null);
                    run.Report.Add(state.NoteId, "queued", "offline-delete");
                }
            }
        }

        private static List<string> ParentsOfBase(NoteState state)
        {
            return state.BaseRevisionId == null
                ? new List<string>() : new List<string> { state.BaseRevisionId };
        }

        private void SettleQueue(Run run)
        {
            var uploads = new List<Upload>();
            foreach (string noteId in _local.QueuedNoteIds())
            {
                NoteState state;
                if (!run.States.TryGetValue(noteId, out state))
                {
                    run.Report.Review("queued-revision-without-state", noteId, null, null, null);
                    continue;
                }
                if (run.Tainted.Contains(noteId) || state.ExcludedByUser) continue;
                byte[] bytes = _local.LoadQueued(noteId);
                Envelope.Decoded queued;
                try { queued = Envelope.Decode(bytes); }
                catch (Envelope.EnvelopeException)
                {
                    // The note file itself is still here, so a damaged queue
                    // entry can simply be derived again. Keeping it would block
                    // the note forever.
                    _local.RemoveQueued(noteId);
                    run.Report.Review("queued-envelope-unreadable", noteId, null, null, null);
                    continue;
                }

                RemoteRevisionIndex alreadyThere = FindEntry(run, queued.Header.RevisionId);
                if (alreadyThere != null)
                {
                    if (alreadyThere.ContentHash == queued.Header.ContentHash && alreadyThere.NoteId == noteId)
                    {
                        // The upload landed and its answer did not. Our own
                        // pre-allocated id in the listing is the proof, and
                        // adopting it is what keeps this from becoming a ghost
                        // conflict with ourselves.
                        _local.RemoveQueued(noteId);
                        AdoptBase(state, queued.Header);
                        _local.SaveState(state);
                        run.Report.Add(noteId, "push-confirmed", "ambiguous-upload-landed");
                    }
                    else
                    {
                        run.Tainted.Add(noteId);
                        run.Report.Review("queued-id-exists-with-different-content", noteId,
                            queued.Header.RevisionId, alreadyThere.RemoteFileId, null);
                    }
                    continue;
                }
                if (run.TransportDown) continue;
                uploads.Add(new Upload { State = state, Bytes = bytes, Decoded = queued });
            }
            UploadAll(run, uploads);
            foreach (Upload upload in uploads) ApplyUpload(run, upload, null);
        }

        /// <summary>
        /// The pushes the reconcile loop decided on, uploaded together.
        /// Each decision was made against the listing before any of these
        /// uploads started, exactly as when they went one by one; the only
        /// difference is that four round trips overlap instead of queueing
        /// behind each other.
        /// </summary>
        private void PushDeferred(Run run)
        {
            if (run.Deferred.Count == 0) return;
            var uploads = new List<Upload>();
            foreach (DeferredPush deferred in run.Deferred)
            {
                byte[] bytes = _local.LoadQueued(deferred.State.NoteId);
                if (bytes == null)
                {
                    run.Report.Add(deferred.State.NoteId, "queued", deferred.Reason);
                    continue;
                }
                uploads.Add(new Upload
                {
                    State = deferred.State,
                    Reason = deferred.Reason,
                    Bytes = bytes,
                    Decoded = Envelope.Decode(bytes),
                });
            }
            run.Deferred.Clear();
            if (run.TransportDown)
            {
                foreach (Upload upload in uploads)
                    run.Report.Add(upload.State.NoteId, "queued", upload.Reason);
                return;
            }
            UploadAll(run, uploads);
            foreach (Upload upload in uploads) ApplyUpload(run, upload, upload.Reason);
        }

        private sealed class Upload
        {
            public NoteState State;
            public string Reason;
            public byte[] Bytes;
            public Envelope.Decoded Decoded;
            public RemoteCreateResult Result;
            public RemoteStoreException Error;
            public bool Attempted;
        }

        /// <summary>
        /// Upload immutable envelopes with bounded parallelism. Workers only
        /// talk to the remote store; every local state change happens later,
        /// one by one, in ApplyUpload. A quota, auth or offline answer stops
        /// new uploads from starting — the rest stay queued, which is where
        /// they would have stayed had they been reached one by one after
        /// that answer. An upload whose answer is lost stays queued too,
        /// and the next listing recognises its pre-allocated id.
        /// </summary>
        private void UploadAll(Run run, List<Upload> uploads)
        {
            if (uploads.Count == 0) return;
            int workers = Math.Max(1, Math.Min(_options.MaxParallelUploads, uploads.Count));
            int next = -1;
            int finished = 0;
            int stopStarting = 0;
            ReportProgress("pushing", 0, uploads.Count);
            var threads = new List<Thread>();
            for (int w = 0; w < workers; w++)
            {
                var thread = new Thread(new ThreadStart(delegate
                {
                    while (true)
                    {
                        if (Volatile.Read(ref stopStarting) != 0) return;
                        int index = Interlocked.Increment(ref next);
                        if (index >= uploads.Count) return;
                        Upload upload = uploads[index];
                        upload.Attempted = true;
                        try
                        {
                            upload.Result = _remote.CreateRevision(
                                upload.Decoded.Header.ToIndex(null, upload.Bytes.Length),
                                upload.Bytes);
                        }
                        catch (RemoteStoreException ex)
                        {
                            upload.Error = ex;
                            if (ex.Kind == RemoteErrorKind.Quota ||
                                ex.Kind == RemoteErrorKind.Authentication ||
                                ex.Kind == RemoteErrorKind.Offline)
                                Interlocked.Exchange(ref stopStarting, 1);
                        }
                        int done = Interlocked.Increment(ref finished);
                        ReportProgress("pushing", done, uploads.Count);
                    }
                }));
                thread.IsBackground = true;
                threads.Add(thread);
                thread.Start();
            }
            foreach (Thread thread in threads) thread.Join();
        }

        /// <summary>
        /// Apply one upload's result to local state, in the original order.
        /// True only when the store confirmed the exact bytes. A reason is
        /// given for pushes decided in the reconcile loop, whose outcome
        /// line belongs here; queue settling keeps its old silence.
        /// </summary>
        private bool ApplyUpload(Run run, Upload upload, string reason)
        {
            NoteState state = upload.State;
            if (!upload.Attempted)
            {
                if (reason != null) run.Report.Add(state.NoteId, "queued", reason);
                return false;
            }
            if (upload.Error != null)
            {
                NoteTransportError(run, state.NoteId, upload.Error);
                if (reason != null) run.Report.Add(state.NoteId, "queued", reason);
                return false;
            }
            RemoteCreateResult result = upload.Result;
            if (!string.IsNullOrEmpty(result.Md5Checksum) &&
                !string.Equals(result.Md5Checksum, CoreUtil.Md5Hex(upload.Bytes),
                    StringComparison.OrdinalIgnoreCase))
            {
                // What the store holds is not what we sent. The queue entry
                // stays, because this push has not happened as far as anyone
                // should be concerned.
                run.Report.Add(state.NoteId, "error", "upload-checksum-mismatch");
                state.SyncState = Codes.StatePendingPush;
                _local.SaveState(state);
                return false;
            }
            _local.RemoveQueued(state.NoteId);
            run.Entries.Add(upload.Decoded.Header.ToIndex(result.RemoteFileId, upload.Bytes.Length));
            AdoptBase(state, upload.Decoded.Header);
            if (upload.Decoded.Header.Kind == Codes.KindDelete)
                state.SyncState = Codes.StateDeleted;
            state.LastSyncedAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
            _local.SaveState(state);
            run.Report.Pushed++;
            if (reason != null)
            {
                NoteOutcome outcome = run.Report.Add(state.NoteId, "pushed", reason);
                outcome.WarningCodes = new List<string>(state.WarningCodes);
            }
            return true;
        }

        private static RemoteRevisionIndex FindEntry(Run run, string revisionId)
        {
            foreach (RemoteRevisionIndex entry in run.Entries)
                if (entry.RevisionId == revisionId) return entry;
            return null;
        }

        /// <summary>Push the frozen envelope for a note. True only when the store confirms the exact bytes.</summary>
        private bool PushQueued(Run run, NoteState state)
        {
            byte[] bytes = _local.LoadQueued(state.NoteId);
            if (bytes == null) return false;
            var upload = new Upload
            {
                State = state,
                Bytes = bytes,
                Decoded = Envelope.Decode(bytes),
                Attempted = true,
            };
            upload.Result = _remote.CreateRevision(
                upload.Decoded.Header.ToIndex(null, bytes.Length), bytes);
            return ApplyUpload(run, upload, null);
        }

        private static void AdoptBase(NoteState state, RevisionHeader header)
        {
            state.SetBase(header.RevisionId, header.ContentHash, header.Kind, header.Title,
                header.ParentRevisionIds);
            if (state.SyncState == Codes.StatePendingPush || state.SyncState == Codes.StateBlocked)
                state.SyncState = Codes.StateSynced;
            state.BlockedReason = null;
            NoteLastEditor(state, header);
        }

        /// <summary>
        /// Remember whose version this machine is now holding, for the panel
        /// and for nothing else. Every path that moves a note to a known
        /// revision goes through here with that revision's header - a header
        /// this machine just wrote names this machine and this moment, so
        /// local pushes need no separate bookkeeping, and a queued revision
        /// pushed days later still reports when it was written rather than
        /// when the network came back. A header that names nobody clears the
        /// fields: the previous editor is not the answer to "who wrote this
        /// version", and a stale name in the panel is worse than an honest
        /// "not known".
        /// </summary>
        private static void NoteLastEditor(NoteState state, RevisionHeader header)
        {
            state.LastMachineName = !string.IsNullOrEmpty(header.ModifiedByName)
                ? header.ModifiedByName
                : string.IsNullOrEmpty(header.ModifiedByMachine) ? null : header.ModifiedByMachine;
            state.LastModifiedAtUtc = string.IsNullOrEmpty(header.ModifiedAtUtc)
                ? null : header.ModifiedAtUtc;
        }

        // ------------------------------------------------------------------
        // Building revisions
        // ------------------------------------------------------------------

        private RevisionHeader NewHeader(NoteState state, string kind, List<string> parents, string revisionId)
        {
            return new RevisionHeader
            {
                Kind = kind,
                NoteId = state.NoteId,
                Title = state.Title,
                RevisionId = revisionId ?? _options.NewId(),
                ParentRevisionIds = parents == null ? new List<string>() : new List<string>(parents),
                Encoding = state.Encoding,
                LineEnding = state.LineEnding,
                Language = state.Language,
                CreatedByMachine = _options.MachineId,
                CreatedAtUtc = state.CreatedAtUtc ?? CoreUtil.ToUtcString(_options.UtcNow()),
                ModifiedByMachine = _options.MachineId,
                ModifiedByName = _options.MachineName,
                ModifiedAtUtc = CoreUtil.ToUtcString(_options.UtcNow()),
            };
        }

        /// <summary>
        /// Freeze a note revision into the queue, unless the secret guard stops
        /// it. Returns a block reason code, or null when the envelope is queued.
        /// The guard runs here, on the exact bytes about to leave, and nowhere
        /// else needs to remember to ask.
        /// </summary>
        private string PrepareNoteRevision(Run run, NoteState state, byte[] content,
            List<string> parents, string revisionId, bool skipGuard)
        {
            if (!skipGuard && !state.SecretOverride)
            {
                List<SecretFinding> findings = SecretGuard.Scan(content, _options.Secrets);
                state.WarningCodes = SecretGuard.CodesOf(findings, SecretGuard.Warn);
                if (SecretGuard.IsBlocked(findings, _options.Secrets))
                {
                    List<string> codes = SecretGuard.CodesOf(findings, SecretGuard.Block);
                    if (codes.Count == 0) codes = state.WarningCodes;
                    state.SyncState = Codes.StateBlocked;
                    state.BlockedReason = string.Join(",", codes.ToArray());
                    // No header exists for a blocked revision, but the edit
                    // still happened on this machine.
                    state.LastMachineName = string.IsNullOrEmpty(_options.MachineName)
                        ? _options.MachineId : _options.MachineName;
                    state.LastModifiedAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
                    _local.SaveState(state);
                    if (run != null)
                    {
                        run.Report.Blocked++;
                        NoteOutcome outcome = run.Report.Add(state.NoteId, "blocked", state.BlockedReason);
                        outcome.WarningCodes = state.WarningCodes;
                    }
                    return state.BlockedReason;
                }
            }
            state.BlockedReason = null;
            RevisionHeader header = NewHeader(state, Codes.KindNote, parents, revisionId);
            header.LineEnding = LocalStore.DetectLineEnding(content);
            _local.Enqueue(state.NoteId, Envelope.Encode(header, content));
            state.SyncState = Codes.StatePendingPush;
            // Queued counts. The edit happened here whether or not the store
            // has heard about it yet, and a panel that says otherwise while
            // the machine is offline is simply wrong.
            NoteLastEditor(state, header);
            _local.SaveState(state);
            return null;
        }

        private void PrepareDeleteRevision(NoteState state, List<string> parents, string revisionId)
        {
            RevisionHeader header = NewHeader(state, Codes.KindDelete, parents, revisionId);
            _local.Enqueue(state.NoteId, Envelope.Encode(header, new byte[0]));
            state.SyncState = Codes.StatePendingPush;
            NoteLastEditor(state, header);
            _local.SaveState(state);
        }

        /// <summary>Prepare and immediately try to push. A failure leaves the envelope queued, which is the point of the queue.</summary>
        private bool PushNote(Run run, NoteState state, byte[] content, List<string> parents, string reason)
        {
            if (PrepareNoteRevision(run, state, content, parents, null, false) != null) return false;
            return FinishPush(run, state, reason);
        }

        private bool FinishPush(Run run, NoteState state, string reason)
        {
            if (run.DeferPushes)
            {
                // Decided now, uploaded with the rest after the loop. The
                // outcome line and the deleted state are applied there,
                // once the store has confirmed the bytes.
                run.Deferred.Add(new DeferredPush { State = state, Reason = reason });
                return false;
            }
            if (run.TransportDown)
            {
                run.Report.Add(state.NoteId, "queued", reason);
                return false;
            }
            bool pushed = PushQueued(run, state);
            if (pushed)
            {
                RebuildGraphs(run);
                NoteOutcome outcome = run.Report.Add(state.NoteId, "pushed", reason);
                outcome.WarningCodes = new List<string>(state.WarningCodes);
                if (state.SyncState == Codes.StatePendingPush) state.SyncState = Codes.StateSynced;
                _local.SaveState(state);
            }
            else run.Report.Add(state.NoteId, "queued", reason);
            return pushed;
        }

        // ------------------------------------------------------------------
        // Downloading
        // ------------------------------------------------------------------

        private sealed class Downloaded
        {
            public RevisionHeader Header;
            public byte[] Content;
            public byte[] EnvelopeBytes;
        }

        private Downloaded DownloadVerified(RemoteRevisionIndex entry)
        {
            byte[] bytes = _remote.Download(entry.RemoteFileId);
            Envelope.Decoded decoded = Envelope.Decode(bytes); // throws EnvelopeException
            RevisionHeader h = decoded.Header;
            // The envelope is the truth and the index only an index, so a
            // disagreement means one of them is not describing this file.
            // Either way the content does not get applied.
            if (h.NoteId != entry.NoteId || h.RevisionId != entry.RevisionId ||
                h.ContentHash != entry.ContentHash || h.Kind != entry.Kind ||
                !CoreUtil.SameIds(h.ParentRevisionIds, entry.ParentRevisionIds))
                throw new Envelope.EnvelopeException("index-envelope-mismatch");
            return new Downloaded { Header = h, Content = decoded.Content, EnvelopeBytes = bytes };
        }

        private Downloaded TryDownload(Run run, RemoteRevisionIndex entry)
        {
            try { return DownloadVerified(entry); }
            catch (Envelope.EnvelopeException ex)
            {
                run.Report.Review(ex.Code, entry.NoteId, entry.RevisionId, entry.RemoteFileId, null);
                return null;
            }
        }

        // ------------------------------------------------------------------
        // Local classification
        // ------------------------------------------------------------------

        private LocalChange ClassifyLocal(NoteState state, out byte[] content)
        {
            string path = _local.NotePath(state);
            bool present = File.Exists(path);
            content = present ? File.ReadAllBytes(path) : null;
            if (state.BaseRevisionId == null)
                return present ? LocalChange.Changed : LocalChange.Deleted;
            if (state.BaseKind == Codes.KindDelete)
                return present ? LocalChange.Changed : LocalChange.Unchanged;
            if (!present)
            {
                // Deleted because the user said so, recorded at the time. A
                // file that merely is not there might be a sync folder hiccup,
                // an antivirus quarantine or a restored backup, and none of
                // those should tombstone a note on every machine.
                return state.DeletedLocally ? LocalChange.Deleted : LocalChange.Missing;
            }
            bool titleChanged = state.BaseTitle != null && state.Title != state.BaseTitle;
            return CoreUtil.ContentHash(content) != state.BaseHash || titleChanged
                ? LocalChange.Changed : LocalChange.Unchanged;
        }

        // ------------------------------------------------------------------
        // The three-way table
        // ------------------------------------------------------------------

        private void ReconcileNote(Run run, string noteId)
        {
            NoteState state;
            RevisionGraph graph;
            run.Graphs.TryGetValue(noteId, out graph);
            if (!run.States.TryGetValue(noteId, out state))
            {
                if (graph != null) ReceiveNewNote(run, graph);
                return;
            }
            if (state.ExcludedByUser)
            {
                run.Report.Add(noteId, "local-only", "excluded-by-user");
                return;
            }
            if (_local.HasQueued(noteId))
            {
                // A frozen revision could not be pushed this run. Pulling over
                // the top of it would tangle two stories together, so the note
                // simply waits for the next run.
                run.Report.Add(noteId, "queued", "push-still-pending");
                return;
            }
            if (run.TransportDown)
            {
                // The network, the token or the quota gave out partway through.
                // Hammering the store once per remaining note helps nobody, so
                // the rest of the run behaves like an offline run: local changes
                // freeze into the queue and remote ones wait.
                if (state.SyncState != Codes.StateConflict && state.SyncState != Codes.StateReview)
                {
                    byte[] waiting;
                    LocalChange waitingChange = ClassifyLocal(state, out waiting);
                    if (waitingChange == LocalChange.Changed)
                        PrepareNoteRevision(run, state, waiting, ParentsOfBase(state), null, false);
                    else if (waitingChange == LocalChange.Deleted && state.BaseRevisionId != null)
                        PrepareDeleteRevision(state, ParentsOfBase(state), null);
                }
                run.Report.Add(noteId, "queued", "transport-down-mid-run");
                return;
            }

            byte[] content;
            LocalChange local = ClassifyLocal(state, out content);
            List<RemoteRevisionIndex> heads = graph == null
                ? new List<RemoteRevisionIndex>() : graph.Heads();

            if (local == LocalChange.Missing)
            {
                state.SyncState = Codes.StateReview;
                state.ReviewReason = "local-file-missing";
                _local.SaveState(state);
                run.Report.Review("local-file-missing", noteId, state.BaseRevisionId, null, state.LocalFile);
                run.Report.Add(noteId, "review", "local-file-missing");
                return;
            }

            if (heads.Count == 0)
            {
                ReconcileNoRemote(run, state, local, content);
                return;
            }
            if (state.BaseRevisionId == null)
            {
                // Local file, remote revisions, no agreed base. Identical
                // content under the same note id is evidence enough; anything
                // else and the engine does not know how these relate, so it asks
                // instead of treating the remote as correct by default.
                if (heads.Count == 1 && heads[0].Kind == Codes.KindNote && content != null &&
                    CoreUtil.ContentHash(content) == heads[0].ContentHash)
                {
                    state.SetBase(heads[0].RevisionId, heads[0].ContentHash, heads[0].Kind,
                        state.Title, heads[0].ParentRevisionIds);
                    state.SyncState = Codes.StateSynced;
                    _local.SaveState(state);
                    run.Report.Add(noteId, "synced", "identical-without-base");
                }
                else
                {
                    state.SyncState = Codes.StateReview;
                    state.ReviewReason = "no-base-with-local-file";
                    _local.SaveState(state);
                    run.Report.Review("no-base-with-local-file", noteId, null, null, state.LocalFile);
                    run.Report.Add(noteId, "review", "no-base-with-local-file");
                }
                return;
            }

            if (heads.Count > 1)
            {
                ReconcileManyHeads(run, state, local, content, heads);
                return;
            }

            RemoteRevisionIndex head = heads[0];
            bool remoteChanged = head.RevisionId != state.BaseRevisionId;

            if (!remoteChanged)
            {
                if (local == LocalChange.Unchanged)
                {
                    state.SyncState = state.BaseKind == Codes.KindDelete ? Codes.StateDeleted : Codes.StateSynced;
                    state.ConflictRevisionIds = new List<string>();
                    _local.SaveState(state);
                    run.Report.Add(noteId, "synced", "nothing-changed");
                }
                else if (local == LocalChange.Changed)
                {
                    PushNote(run, state, content, ParentsOfBase(state),
                        state.BaseKind == Codes.KindDelete ? "restored" : "only-this-machine-edited");
                }
                else // Deleted here, remote untouched: an ordinary deletion.
                {
                    PrepareDeleteRevision(state, ParentsOfBase(state), null);
                    if (FinishPush(run, state, "deleted-here"))
                    {
                        state.SyncState = Codes.StateDeleted;
                        _local.SaveState(state);
                    }
                }
                return;
            }

            if (head.Kind == Codes.KindNote)
            {
                if (local == LocalChange.Unchanged)
                {
                    Pull(run, state, head, "only-other-machine-edited");
                }
                else if (local == LocalChange.Changed &&
                         CoreUtil.ContentHash(content) == head.ContentHash &&
                         (state.BaseTitle == null || state.Title == state.BaseTitle))
                {
                    // Both machines edited independently and arrived at the
                    // same bytes. Only the base moves; writing a file here
                    // would manufacture a difference out of agreement.
                    state.SetBase(head.RevisionId, head.ContentHash, head.Kind, state.Title,
                        head.ParentRevisionIds);
                    state.SyncState = Codes.StateSynced;
                    state.ConflictRevisionIds = new List<string>();
                    _local.SaveState(state);
                    run.Report.Add(noteId, "synced", "same-result-both-sides");
                }
                else if (local == LocalChange.Changed)
                {
                    MarkConflict(run, state, heads, "conflict-both-edited");
                }
                else
                {
                    // Deleted here, edited there. The other machine's fresh
                    // content is not ours to delete.
                    MarkConflict(run, state, heads, "conflict-delete-vs-edit");
                }
            }
            else // The head is a tombstone.
            {
                if (local == LocalChange.Unchanged)
                {
                    ApplyRemoteDelete(run, state, head);
                }
                else if (local == LocalChange.Deleted)
                {
                    state.SetBase(head.RevisionId, head.ContentHash, head.Kind, state.Title,
                        head.ParentRevisionIds);
                    state.SyncState = Codes.StateDeleted;
                    _local.SaveState(state);
                    run.Report.Add(noteId, "synced", "deleted-both-sides");
                }
                else
                {
                    MarkConflict(run, state, heads, "conflict-edit-vs-delete");
                }
            }
        }

        private void ReconcileNoRemote(Run run, NoteState state, LocalChange local, byte[] content)
        {
            if (state.BaseRevisionId == null)
            {
                if (local == LocalChange.Changed)
                    PushNote(run, state, content, new List<string>(), "new-note");
                else
                {
                    state.SyncState = Codes.StateDeleted;
                    _local.SaveState(state);
                    run.Report.Add(state.NoteId, "local-only", "deleted-before-first-sync");
                }
                return;
            }
            if (run.MigrationMode)
            {
                MigrateNote(run, state, local, content);
                return;
            }
            // Synced before, absent now, and the run as a whole did not look
            // like a shrink. Still not a deletion and still not something to
            // re-push quietly: one note, one question.
            state.SyncState = Codes.StateReview;
            state.ReviewReason = "remote-note-missing";
            _local.SaveState(state);
            run.Report.Review("remote-note-missing", state.NoteId, state.BaseRevisionId, null, state.LocalFile);
            run.Report.Add(state.NoteId, "review", "remote-note-missing");
        }

        /// <summary>
        /// Carry a note into a store the user deliberately moved to. Ids stay
        /// the ids they were, tombstones travel too (otherwise the last machine
        /// to move resurrects every deleted note), and repeating the move is
        /// harmless because a revision already present with the same hash is
        /// simply settled by the queue step. What does not travel is deep
        /// history this machine never downloaded; the heads and the local
        /// content are whole, and the interface must not promise more.
        /// </summary>
        private void MigrateNote(Run run, NoteState state, LocalChange local, byte[] content)
        {
            if (local == LocalChange.Changed || local == LocalChange.Unchanged && content != null)
            {
                bool unchanged = local == LocalChange.Unchanged;
                string revisionId = unchanged ? state.BaseRevisionId : null;
                List<string> parents = unchanged
                    ? new List<string>(state.BaseParentRevisionIds) : ParentsOfBase(state);
                if (PrepareNoteRevision(run, state, content, parents, revisionId, false) == null)
                    FinishPush(run, state, "migration");
                return;
            }
            if (state.BaseKind == Codes.KindDelete)
            {
                PrepareDeleteRevision(state, new List<string>(state.BaseParentRevisionIds), state.BaseRevisionId);
                if (FinishPush(run, state, "migration-tombstone"))
                {
                    state.SyncState = Codes.StateDeleted;
                    _local.SaveState(state);
                }
            }
            else if (local == LocalChange.Deleted)
            {
                PrepareDeleteRevision(state, ParentsOfBase(state), null);
                FinishPush(run, state, "migration-delete");
            }
        }

        private void ReconcileManyHeads(Run run, NoteState state, LocalChange local, byte[] content,
            List<RemoteRevisionIndex> heads)
        {
            bool allSame = true;
            foreach (RemoteRevisionIndex head in heads)
                if (head.Kind != heads[0].Kind || head.ContentHash != heads[0].ContentHash)
                    allSame = false;

            if (allSame && heads[0].Kind == Codes.KindNote &&
                (local == LocalChange.Unchanged ||
                 (local == LocalChange.Changed && CoreUtil.ContentHash(content) == heads[0].ContentHash)))
            {
                // Several heads, one set of bytes: machines converged without
                // knowing it. A merge revision claiming every head as a parent
                // ends the fork cleanly on every machine, and nobody has to
                // choose between identical twins.
                if (content == null || CoreUtil.ContentHash(content) != heads[0].ContentHash)
                {
                    Downloaded downloaded = TryDownload(run, heads[0]);
                    if (downloaded == null) { run.Report.Add(state.NoteId, "review", "download-unreadable"); return; }
                    ApplyContent(state, downloaded, "converged-heads");
                    content = downloaded.Content;
                }
                PushNote(run, state, content, IdsOf(heads), "converged-heads-merged");
                return;
            }
            if (allSame && heads[0].Kind == Codes.KindDelete && local != LocalChange.Changed)
            {
                // A deferred deletion stops here. Merging the tombstones now
                // would push a revision claiming every head and mark the note
                // deleted on this machine while the file is still open in a
                // tab, and the envelope waiting in pending/ would no longer
                // be the head it was downloaded as. The merge simply happens
                // on a later run, once the deletion has really been applied;
                // converged tombstones are patient.
                if (!ApplyRemoteDelete(run, state, heads[0])) return;
                PrepareDeleteRevision(state, IdsOf(heads), null);
                if (FinishPush(run, state, "converged-tombstones-merged"))
                {
                    state.SyncState = Codes.StateDeleted;
                    _local.SaveState(state);
                }
                return;
            }
            MarkConflict(run, state, heads, "conflict-multiple-heads");
        }

        private static List<string> IdsOf(List<RemoteRevisionIndex> entries)
        {
            var ids = new List<string>();
            foreach (RemoteRevisionIndex entry in entries) ids.Add(entry.RevisionId);
            return ids;
        }

        private void ReceiveNewNote(Run run, RevisionGraph graph)
        {
            string noteId = graph.NoteId;
            // A file in notes/ carrying this note's id suffix, with no state to
            // claim it, means the state was lost rather than the note being new
            // here. Pulling over it would be the lazy overwrite this design
            // exists to avoid.
            foreach (string orphan in run.Orphans)
            {
                if (LocalStore.IdSuffixOf(orphan) == noteId.Substring(0, 6))
                {
                    run.Report.Review("state-lost-local-file-present", noteId, null, null, orphan);
                    run.Report.Add(noteId, "review", "state-lost-local-file-present");
                    return;
                }
            }

            List<RemoteRevisionIndex> heads = graph.Heads();
            if (heads.Count == 0) return;
            if (heads.Count > 1)
            {
                ReceiveConflictedNote(run, graph, heads);
                return;
            }
            RemoteRevisionIndex head = heads[0];
            Downloaded downloaded = TryDownload(run, head);
            if (downloaded == null) { run.Report.Add(noteId, "review", "download-unreadable"); return; }

            var state = StateFromHeader(downloaded.Header);
            if (head.Kind == Codes.KindDelete)
            {
                // A tombstone this machine never saw the note for. Recording it
                // is what stops an old local copy, or a restore, from being
                // mistaken for a brand new note later.
                state.DeletedLocally = true;
                state.InTrash = true;
                state.SyncState = Codes.StateDeleted;
                _local.SaveState(state);
                run.States[noteId] = state;
                run.Report.Add(noteId, "deleted", "tombstone-for-unknown-note");
                return;
            }
            LocalStore.WriteAtomic(_local.NotePath(state), downloaded.Content);
            state.SyncState = Codes.StateSynced;
            state.LastSyncedAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
            _local.SaveState(state);
            run.States[noteId] = state;
            run.Report.Pulled++;
            run.Report.Add(noteId, "pulled", "new-note-from-other-machine");
        }

        private void ReceiveConflictedNote(Run run, RevisionGraph graph, List<RemoteRevisionIndex> heads)
        {
            // A fresh machine meets a conflict that predates it. Every head is
            // downloaded and kept; the local file holds a note head chosen
            // deterministically so two fresh machines at least start from the
            // same place, and the note sits in conflict until a human decides.
            Downloaded chosen = null;
            var downloadedHeads = new List<Downloaded>();
            foreach (RemoteRevisionIndex head in heads)
            {
                Downloaded downloaded = TryDownload(run, head);
                if (downloaded == null) continue;
                downloadedHeads.Add(downloaded);
                if (chosen == null && downloaded.Header.Kind == Codes.KindNote) chosen = downloaded;
            }
            if (downloadedHeads.Count == 0)
            {
                run.Report.Add(graph.NoteId, "review", "download-unreadable");
                return;
            }
            if (chosen == null) chosen = downloadedHeads[0];
            var state = StateFromHeader(chosen.Header);
            foreach (Downloaded downloaded in downloadedHeads)
                _local.SaveConflictCopy(graph.NoteId, downloaded.Header, downloaded.Content);
            if (chosen.Header.Kind == Codes.KindNote)
                LocalStore.WriteAtomic(_local.NotePath(state), chosen.Content);
            else { state.DeletedLocally = true; state.InTrash = true; }
            state.SyncState = Codes.StateConflict;
            state.ConflictRevisionIds = IdsOf(heads);
            _local.SaveState(state);
            run.States[graph.NoteId] = state;
            run.Report.Conflicts++;
            run.Report.Add(graph.NoteId, "conflict", "conflict-multiple-heads");
        }

        private NoteState StateFromHeader(RevisionHeader header)
        {
            var state = new NoteState
            {
                NoteId = header.NoteId,
                Title = header.Title ?? "note",
                LocalFile = LocalStore.FileNameFor(header.Title ?? "note", header.NoteId),
                AccountId = _remote.AccountId,
                Encoding = header.Encoding ?? "utf-8",
                LineEnding = header.LineEnding ?? "crlf",
                Language = header.Language ?? "txt",
                CreatedByMachine = header.CreatedByMachine,
                CreatedAtUtc = header.CreatedAtUtc,
            };
            state.SetBase(header.RevisionId, header.ContentHash, header.Kind, header.Title,
                header.ParentRevisionIds);
            // Covers a note arriving for the first time and the head a fresh
            // machine picks out of a conflict it was not present for. In a
            // conflict the name belongs to the version in the file, which is
            // the only version the panel can honestly describe.
            NoteLastEditor(state, header);
            return state;
        }

        private void Pull(Run run, NoteState state, RemoteRevisionIndex head, string reason)
        {
            Downloaded downloaded = TryDownload(run, head);
            if (downloaded == null)
            {
                state.SyncState = Codes.StateReview;
                _local.SaveState(state);
                run.Report.Add(state.NoteId, "review", "download-unreadable");
                return;
            }
            if (_options.ShouldDeferApply != null && _options.ShouldDeferApply(state.NoteId) &&
                File.Exists(_local.NotePath(state)))
            {
                // The note is open in a background tab. Changing the file behind
                // the editor's back earns a "file changed on disk" prompt at the
                // worst moment, so the envelope waits until the tab is activated.
                LocalStore.WriteAtomic(_local.PendingPath(state.NoteId), downloaded.EnvelopeBytes);
                state.SyncState = Codes.StatePendingApply;
                _local.SaveState(state);
                run.Report.Add(state.NoteId, "pending-apply", reason);
                return;
            }
            ApplyContent(state, downloaded, reason);
            state.SyncState = Codes.StateSynced;
            state.LastSyncedAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
            _local.SaveState(state);
            run.Report.Pulled++;
            run.Report.Add(state.NoteId, "pulled", reason);
        }

        /// <summary>Snapshot, write, follow a rename, move the base. The one path remote content takes into a local file.</summary>
        private void ApplyContent(NoteState state, Downloaded downloaded, string reason)
        {
            string path = _local.NotePath(state);
            if (File.Exists(path))
                _local.SnapshotHistory(state.NoteId, File.ReadAllBytes(path), reason);
            state.DeletedLocally = false;
            state.InTrash = false;
            LocalStore.WriteAtomic(path, downloaded.Content);
            if (!string.IsNullOrEmpty(downloaded.Header.Title) && downloaded.Header.Title != state.Title)
            {
                state.Title = downloaded.Header.Title;
                RenameLocalFile(state);
            }
            state.Encoding = downloaded.Header.Encoding ?? state.Encoding;
            state.LineEnding = downloaded.Header.LineEnding ?? state.LineEnding;
            state.SetBase(downloaded.Header.RevisionId, downloaded.Header.ContentHash,
                downloaded.Header.Kind, downloaded.Header.Title, downloaded.Header.ParentRevisionIds);
            state.ConflictRevisionIds = new List<string>();
            NoteLastEditor(state, downloaded.Header);
        }

        private void RenameLocalFile(NoteState state)
        {
            string wanted = LocalStore.FileNameFor(state.Title, state.NoteId);
            if (wanted == state.LocalFile) return;
            string folder = state.InTrash ? _local.TrashDir : _local.NotesDir;
            string from = Path.Combine(folder, state.LocalFile);
            string to = Path.Combine(folder, wanted);
            if (File.Exists(from) && !File.Exists(to)) File.Move(from, to);
            else if (File.Exists(to) && !File.Exists(from)) { /* already there */ }
            else if (File.Exists(from)) return; // something else holds the name; keep ours
            state.LocalFile = wanted;
        }

        /// <summary>
        /// Apply a tombstone, or leave it waiting. True only when the deletion
        /// really happened here, because the caller that merges converged
        /// tombstones must not go on to push a merge revision and mark the
        /// note deleted while its file is still open in a tab.
        ///
        /// A deletion defers for the same reason content does, and the reason
        /// is sharper here: moving the file to the trash behind an open tab
        /// leaves the editor holding a buffer whose file has vanished, and
        /// its next autosave or close can recreate the note the other machine
        /// just deleted, or ask the user a question nobody can answer well.
        /// So the tombstone envelope waits in pending/ exactly as remote
        /// content waits, and ApplyPending does the moving when the editor
        /// says the tab is in front of the user.
        /// </summary>
        private bool ApplyRemoteDelete(Run run, NoteState state, RemoteRevisionIndex head)
        {
            string path = _local.NotePath(state);
            if (_options.ShouldDeferApply != null && _options.ShouldDeferApply(state.NoteId) &&
                File.Exists(path))
            {
                // The envelope, not just the index row: applying it later
                // needs the header, and a tombstone that turns out to be
                // damaged should become a review item now, while the run can
                // still report it, rather than a surprise at tab activation.
                Downloaded downloaded = TryDownload(run, head);
                if (downloaded == null)
                {
                    state.SyncState = Codes.StateReview;
                    _local.SaveState(state);
                    run.Report.Add(state.NoteId, "review", "download-unreadable");
                    return false;
                }
                LocalStore.WriteAtomic(_local.PendingPath(state.NoteId), downloaded.EnvelopeBytes);
                state.SyncState = Codes.StatePendingApply;
                _local.SaveState(state);
                run.Report.Add(state.NoteId, "pending-apply", "deleted-on-other-machine");
                return false;
            }

            if (File.Exists(path))
            {
                _local.SnapshotHistory(state.NoteId, File.ReadAllBytes(path), "deleted-on-other-machine");
                string trash = _local.TrashPath(state);
                if (File.Exists(trash)) File.Delete(trash);
                File.Move(path, trash);
            }
            // Anything still waiting in pending/ is this tombstone or a
            // revision behind it - the tab closed before it was activated,
            // say. The deletion has now happened, so the waiting copy has
            // nothing left to do and must not resurface later.
            string pending = _local.PendingPath(state.NoteId);
            if (File.Exists(pending)) File.Delete(pending);
            state.DeletedLocally = true;
            state.InTrash = true;
            state.SetBase(head.RevisionId, head.ContentHash, head.Kind, state.Title, head.ParentRevisionIds);
            // This path never downloaded the envelope, and the index carries
            // when the tombstone was written but not where. Downloading one
            // file per deletion to fill in a panel label is not worth a new
            // failure mode in the deletion path, so the machine stays unknown
            // rather than keeping the name of whoever edited the note before
            // somebody else deleted it.
            state.LastMachineName = null;
            state.LastModifiedAtUtc = string.IsNullOrEmpty(head.ModifiedAtUtc) ? null : head.ModifiedAtUtc;
            state.SyncState = Codes.StateDeleted;
            state.LastSyncedAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
            _local.SaveState(state);
            run.Report.DeletedApplied++;
            run.Report.Add(state.NoteId, "deleted", "deleted-on-other-machine");
            return true;
        }

        private void MarkConflict(Run run, NoteState state, List<RemoteRevisionIndex> heads, string reason)
        {
            // The local file stays exactly as the user left it. The other
            // versions are fetched whole into conflicts/ so the choice later is
            // between real documents, not between descriptions of them.
            foreach (RemoteRevisionIndex head in heads)
            {
                Downloaded downloaded = TryDownload(run, head);
                if (downloaded != null)
                    _local.SaveConflictCopy(state.NoteId, downloaded.Header, downloaded.Content);
            }
            state.SyncState = Codes.StateConflict;
            state.ConflictRevisionIds = IdsOf(heads);
            state.ReviewReason = reason;
            _local.SaveState(state);
            run.Report.Conflicts++;
            run.Report.Add(state.NoteId, "conflict", reason);
        }

        // ------------------------------------------------------------------
        // Operations the interface calls directly
        // ------------------------------------------------------------------

        private NoteState Require(string noteId)
        {
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state))
                throw new InvalidOperationException("unknown-note");
            return state;
        }

        /// <summary>Delete on every machine, as a recorded intent. The tombstone itself is pushed by the next run, after the three-way check.</summary>
        public void DeleteNote(string noteId)
        {
            NoteState state = Require(noteId);
            string path = _local.NotePath(state);
            if (File.Exists(path))
            {
                string trash = _local.TrashPath(state);
                if (File.Exists(trash)) File.Delete(trash);
                File.Move(path, trash);
            }
            state.DeletedLocally = true;
            state.InTrash = true;
            state.SyncState = state.BaseRevisionId == null ? Codes.StateDeleted : Codes.StatePendingPush;
            _local.SaveState(state);
        }

        /// <summary>
        /// Bring a deleted note back. Local trash first; failing that, the
        /// nearest note revision behind the tombstone, which covers a machine
        /// that only ever saw the deletion. Returns a stable code.
        /// </summary>
        public string RestoreNote(string noteId)
        {
            NoteState state = Require(noteId);
            string trash = _local.TrashPath(state);
            if (File.Exists(trash))
            {
                string path = _local.NotePath(state);
                if (File.Exists(path)) File.Delete(path);
                File.Move(trash, path);
            }
            else if (!File.Exists(_local.NotePath(state)))
            {
                RemoteListing listing = _remote.ListAll();
                var graphs = RevisionGraph.BuildAll(listing.Revisions);
                RevisionGraph graph;
                if (!graphs.TryGetValue(noteId, out graph)) return "nothing-to-restore";
                RemoteRevisionIndex source = null;
                foreach (RemoteRevisionIndex head in graph.Heads())
                {
                    source = graph.NearestNoteRevision(head.RevisionId);
                    if (source != null) break;
                }
                if (source == null) return "content-pruned";
                Downloaded downloaded = DownloadVerified(source);
                LocalStore.WriteAtomic(_local.NotePath(state), downloaded.Content);
                if (!string.IsNullOrEmpty(downloaded.Header.Title)) state.Title = downloaded.Header.Title;
            }
            state.DeletedLocally = false;
            state.InTrash = false;
            state.SyncState = Codes.StatePendingPush;
            _local.SaveState(state);
            return "ok";
        }

        public void RenameNote(string noteId, string newTitle)
        {
            NoteState state = Require(noteId);
            state.Title = string.IsNullOrEmpty(newTitle) ? state.Title : newTitle;
            RenameLocalFile(state);
            if (state.SyncState == Codes.StateSynced) state.SyncState = Codes.StatePendingPush;
            _local.SaveState(state);
        }

        /// <summary>
        /// Apply what waited for a tab to be activated, content or tombstone.
        /// The editor calls this with the tab in front of the user, which is
        /// the one moment a note can change or leave without it looking like
        /// the program lost something.
        /// </summary>
        public string ApplyPending(string noteId)
        {
            NoteState state = Require(noteId);
            string pending = _local.PendingPath(noteId);
            if (!File.Exists(pending)) return "nothing-pending";
            Envelope.Decoded decoded = Envelope.Decode(File.ReadAllBytes(pending));
            // The tab may have been edited while the content waited. That is a
            // conflict to surface, not an overwrite to finish.
            byte[] content;
            LocalChange local = ClassifyLocal(state, out content);

            if (decoded.Header.Kind == Codes.KindDelete)
            {
                // Any local change at all stops a waiting deletion, emptying
                // the file included - its hash matches a tombstone's empty
                // content, and that coincidence must not be read as consent.
                // A file that vanished without a recorded deletion stops it
                // too: there is nothing to snapshot or move to the trash, and
                // the next run already knows how to ask about a missing file.
                // Either way the envelope stays in pending/ and the next run
                // turns the pair into the edit-against-delete conflict it is.
                if (local == LocalChange.Changed || local == LocalChange.Missing)
                    return "local-changed-meanwhile";

                string path = _local.NotePath(state);
                if (File.Exists(path))
                {
                    _local.SnapshotHistory(noteId, File.ReadAllBytes(path), "deleted-on-other-machine");
                    string trash = _local.TrashPath(state);
                    if (File.Exists(trash)) File.Delete(trash);
                    File.Move(path, trash);
                }
                // The file may already be in the trash because the user
                // deleted the note here as well. Both machines agree, so the
                // base simply moves to the tombstone that arrived.
                state.DeletedLocally = true;
                state.InTrash = true;
                state.SetBase(decoded.Header.RevisionId, decoded.Header.ContentHash,
                    decoded.Header.Kind, state.Title, decoded.Header.ParentRevisionIds);
                state.ConflictRevisionIds = new List<string>();
                NoteLastEditor(state, decoded.Header);
                File.Delete(pending);
                state.SyncState = Codes.StateDeleted;
                state.LastSyncedAtUtc = CoreUtil.ToUtcString(_options.UtcNow());
                _local.SaveState(state);
                return "ok";
            }

            if (local == LocalChange.Changed && CoreUtil.ContentHash(content) != decoded.Header.ContentHash)
                return "local-changed-meanwhile";
            ApplyContent(state, new Downloaded
            {
                Header = decoded.Header,
                Content = decoded.Content,
                EnvelopeBytes = File.ReadAllBytes(pending),
            }, "pending-apply");
            File.Delete(pending);
            state.SyncState = Codes.StateSynced;
            _local.SaveState(state);
            return "ok";
        }

        // ------------------------------------------------------------------
        // Resolving conflicts. Every path snapshots first, and every resolution
        // claims all the heads as parents, which is what ends the conflict on
        // machines that were not in the room when it was settled.
        // ------------------------------------------------------------------

        public string ResolveKeepMine(string noteId)
        {
            NoteState state = Require(noteId);
            if (state.ConflictRevisionIds.Count == 0) return "no-conflict";
            var parents = new List<string>(state.ConflictRevisionIds);
            string path = _local.NotePath(state);
            if (File.Exists(path))
            {
                byte[] content = File.ReadAllBytes(path);
                _local.SnapshotHistory(noteId, content, "conflict-resolution");
                if (PrepareNoteRevision(null, state, content, parents, null, false) != null)
                    return "blocked-secret";
            }
            else
            {
                // Mine was the deletion, and the user has now seen the other
                // version and still wants it gone. That is a decision, so the
                // tombstone claims the edited head as its parent.
                PrepareDeleteRevision(state, parents, null);
                state.DeletedLocally = true;
                state.InTrash = true;
            }
            state.ConflictRevisionIds = new List<string>();
            state.ReviewReason = null;
            _local.SaveState(state);
            return "ok";
        }

        public string ResolveKeepTheirs(string noteId, string revisionId)
        {
            NoteState state = Require(noteId);
            if (state.ConflictRevisionIds.Count == 0) return "no-conflict";
            RevisionHeader header = _local.LoadConflictHeader(noteId, revisionId);
            if (header == null) return "unknown-conflict-revision";
            var parents = new List<string>(state.ConflictRevisionIds);
            bool singleHead = parents.Count == 1;

            if (header.Kind == Codes.KindDelete)
            {
                string path = _local.NotePath(state);
                if (File.Exists(path))
                {
                    _local.SnapshotHistory(noteId, File.ReadAllBytes(path), "conflict-resolution");
                    string trash = _local.TrashPath(state);
                    if (File.Exists(trash)) File.Delete(trash);
                    File.Move(path, trash);
                }
                state.DeletedLocally = true;
                state.InTrash = true;
                // The tombstone's own machine, unless several heads mean this
                // machine writes the settling revision, which stamps itself.
                NoteLastEditor(state, header);
                if (singleHead)
                {
                    state.SetBase(header.RevisionId, header.ContentHash, header.Kind, state.Title,
                        header.ParentRevisionIds);
                    state.SyncState = Codes.StateDeleted;
                }
                else PrepareDeleteRevision(state, parents, null);
            }
            else
            {
                byte[] content = _local.LoadConflictContent(noteId, revisionId);
                if (content == null) return "unknown-conflict-revision";
                ApplyContent(state, new Downloaded { Header = header, Content = content },
                    "conflict-resolution");
                if (singleHead)
                {
                    state.SyncState = Codes.StateSynced;
                }
                else
                {
                    // Choosing one of several heads still has to account for the
                    // others, or they stay heads and the conflict returns.
                    if (PrepareNoteRevision(null, state, content, parents, null, false) != null)
                        return "blocked-secret";
                }
            }
            state.ConflictRevisionIds = new List<string>();
            state.ReviewReason = null;
            _local.SaveState(state);
            return "ok";
        }

        /// <summary>Keep both: theirs becomes a note of its own, mine settles the original. Returns the new note id.</summary>
        public string ResolveKeepBoth(string noteId, string revisionId)
        {
            NoteState state = Require(noteId);
            RevisionHeader header = _local.LoadConflictHeader(noteId, revisionId);
            byte[] content = _local.LoadConflictContent(noteId, revisionId);
            if (header == null || content == null || header.Kind != Codes.KindNote) return null;
            NoteState copy = _local.CreateNote(content,
                (header.Title ?? state.Title ?? "note") + " (conflict copy)");
            string result = ResolveKeepMine(noteId);
            return result == "ok" ? copy.NoteId : null;
        }

        // ------------------------------------------------------------------
        // Pruning
        // ------------------------------------------------------------------

        public sealed class PruneResult
        {
            public int Deleted;
            public int NotesSkipped;
            public List<string> DeletedRevisionIds = new List<string>();
        }

        /// <summary>
        /// Remove old revisions, conservatively. A living note must have exactly
        /// one head, and only non-heads older than the window and beyond the
        /// recent count go. A deleted note loses its content revisions after the
        /// window but keeps its tombstone for good, so a machine switched on
        /// after a year still reads "deleted" instead of pushing the note back
        /// to life. Deleting in a hidden store is usually final, with no trash
        /// underneath, which is why every condition here errs towards keeping.
        /// </summary>
        public PruneResult PruneOldRevisions(int keepRecent, int minAgeDays)
        {
            if (keepRecent <= 0) keepRecent = 30;
            if (minAgeDays <= 0) minAgeDays = 90;
            var result = new PruneResult();
            RemoteListing listing = _remote.ListAll();
            var valid = new List<RemoteRevisionIndex>();
            foreach (RemoteRevisionIndex entry in listing.Revisions)
                if (IndexProblem(entry) == null) valid.Add(entry);
            DateTime cutoff = _options.UtcNow().ToUniversalTime().AddDays(-minAgeDays);

            foreach (RevisionGraph graph in RevisionGraph.BuildAll(valid).Values)
            {
                List<RemoteRevisionIndex> heads = graph.Heads();
                if (heads.Count != 1 || graph.HasCycle || graph.DuplicateIdConflicts.Count > 0)
                {
                    result.NotesSkipped++;
                    continue;
                }
                var revisions = new List<RemoteRevisionIndex>(graph.Revisions.Values);
                revisions.Sort(delegate(RemoteRevisionIndex a, RemoteRevisionIndex b)
                {
                    DateTime ta, tb;
                    CoreUtil.TryParseUtc(a.ModifiedAtUtc, out ta);
                    CoreUtil.TryParseUtc(b.ModifiedAtUtc, out tb);
                    return tb.CompareTo(ta); // newest first, for age only
                });
                bool deletedNote = heads[0].Kind == Codes.KindDelete;
                for (int i = 0; i < revisions.Count; i++)
                {
                    RemoteRevisionIndex revision = revisions[i];
                    if (revision.RevisionId == heads[0].RevisionId) continue;
                    if (!deletedNote && i < keepRecent) continue;
                    DateTime modified;
                    if (!CoreUtil.TryParseUtc(revision.ModifiedAtUtc, out modified)) continue;
                    if (modified > cutoff) continue;
                    _remote.DeleteRevision(revision.RemoteFileId);
                    result.Deleted++;
                    result.DeletedRevisionIds.Add(revision.RevisionId);
                }
                foreach (string duplicateFile in graph.IdenticalDuplicateFileIds)
                {
                    _remote.DeleteRevision(duplicateFile);
                    result.Deleted++;
                }
            }

            if (result.Deleted > 0)
            {
                LocalStore.SyncMeta meta = _local.LoadMeta();
                meta.KnownRevisionIds.RemoveAll(
                    delegate(string id) { return result.DeletedRevisionIds.Contains(id); });
                _local.SaveMeta(meta);
            }
            return result;
        }
    }
}
