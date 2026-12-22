using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Spike;
using KhaiLongNoteSync.Ui;

namespace KhaiLongNoteSync.Editor
{
    /// <summary>
    /// Bringing old untitled tabs in, once, with the user looking at the list.
    ///
    /// This is the operation that touches exactly the thing somebody is
    /// afraid of losing, so it behaves like a data migration rather than a
    /// convenience: back up session.xml and the whole backup folder first and
    /// count what landed, show every candidate in three honest groups, move
    /// only what was ticked, then report adopted, skipped and failed by
    /// number. The original backup files are never deleted and session.xml is
    /// never edited, which is what makes the way back real.
    ///
    /// Three sources are compared because none of them deserves trust alone.
    /// The live buffers are what the user sees. session.xml is the only thing
    /// that says which backup file belongs to which tab, and it may be from
    /// the last clean exit. The backup folder holds the bytes, including
    /// orphans from tabs that are gone. Where they disagree, the dialog shows
    /// the disagreement instead of merging it away.
    /// </summary>
    internal static partial class TabSyncController
    {
        public static void AdoptInteractive()
        {
            AdoptInteractive(false);
        }

        /// <summary>
        /// After a sign-in (or the first sync of a session), offer the old
        /// tabs nobody has decided about yet, without making the user find
        /// the menu item. Deferred candidates stay quiet; a candidate that
        /// appears later reopens the question for the undecided part only.
        /// </summary>
        private static void MaybeAutoAdopt()
        {
            if (_readOnly || !SignedIn()) return;
            AdoptInteractive(true);
        }

        private static void AdoptInteractive(bool automatic)
        {
            if (!Writable()) return;
            if (!SignedIn()) { if (!automatic) Info(SyncStrings.SignInFirstForAdopt); return; }
            try
            {
                List<AdoptionCandidate> candidates = ScanCandidates();
                candidates.RemoveAll(delegate(AdoptionCandidate c)
                {
                    // An empty live tab is not a draft. An empty orphan backup
                    // is still shown, because hiding files is how a review
                    // list stops being one.
                    return c.HasLiveTab && c.Bytes == 0;
                });
                HashSet<string> decided, deferred;
                LoadAdoptionDecisions(out decided, out deferred);
                _adoptionWaiting = EditorLogic.AdoptionUndecidedCount(candidates, decided);
                SyncPanel.RefreshPanel();
                List<AdoptionCandidate> shown = automatic
                    ? EditorLogic.AdoptionToPrompt(candidates, decided, deferred)
                    : candidates;
                if (shown.Count == 0)
                {
                    if (!automatic) Info(SyncStrings.AdoptNone);
                    return;
                }

                string backupFolder;
                if (!BackupSession(out backupFolder)) return;

                List<AdoptionCandidate> chosen = SyncDialogs.AskAdoption(shown, backupFolder);
                if (chosen == null)
                {
                    // "Later" is remembered, so the dialog does not nag at
                    // every start. The panel keeps the count and the button.
                    foreach (AdoptionCandidate candidate in shown)
                        deferred.Add(EditorLogic.AdoptionDecisionKey(candidate));
                    SaveAdoptionDecisions(decided, deferred);
                    SyncPanel.RefreshPanel();
                    return;
                }

                // Unticked means the user deliberately skipped that tab, so
                // it is decided now. A ticked tab is decided only after its
                // note has really landed; marking it before the save would
                // drop a failed tab from every future dialog. Each outcome
                // is saved as it happens, so a crash mid-list keeps the
                // successes and leaves the rest undecided.
                var chosenKeys = new HashSet<string>();
                foreach (AdoptionCandidate candidate in chosen)
                    chosenKeys.Add(EditorLogic.AdoptionDecisionKey(candidate));
                foreach (AdoptionCandidate candidate in shown)
                    if (!chosenKeys.Contains(EditorLogic.AdoptionDecisionKey(candidate)))
                        EditorLogic.RecordAdoptionOutcome(candidate, false, false,
                            decided, deferred);
                SaveAdoptionDecisions(decided, deferred);

                int adopted = 0;
                var problems = new List<string>();
                long wasCurrent = NppEditor.CurrentBufferId();
                _scanning = true;
                try
                {
                    foreach (AdoptionCandidate candidate in chosen)
                    {
                        string problem;
                        try
                        {
                            problem = candidate.HasLiveTab
                                ? AdoptLive(candidate)
                                : AdoptOrphan(candidate);
                        }
                        catch (Exception ex)
                        {
                            SpikeLog.WriteException("sync_adoption_item", ex);
                            problem = ex.Message;
                        }
                        EditorLogic.RecordAdoptionOutcome(candidate, true,
                            problem == null, decided, deferred);
                        SaveAdoptionDecisions(decided, deferred);
                        if (problem == null) adopted++;
                        else problems.Add(candidate.TabName + ": " + problem);
                    }
                }
                finally
                {
                    _scanning = false;
                    if (wasCurrent != 0) NppEditor.Activate(wasCurrent);
                }
                RefreshOpenNotes();
                // Failed and deferred candidates are both still undecided,
                // so the count is read straight from the decision set. The
                // old "- adopted" double-subtracted successes and could
                // report 0 while two tabs were still waiting.
                _adoptionWaiting = EditorLogic.AdoptionUndecidedCount(candidates, decided);
                SpikeLog.Write("sync_adoption", "candidates", shown.Count,
                    "chosen", chosen.Count, "adopted", adopted,
                    "skipped", shown.Count - chosen.Count, "problems", problems.Count,
                    "automatic", automatic);
                SyncDialogs.ShowAdoptionResult(adopted, shown.Count - chosen.Count,
                    problems, backupFolder);
                SyncPanel.RefreshPanel();
                // Sync last, and through the ordinary run, so the secret guard
                // sees these notes exactly like any others. Old drafts are the
                // most likely place in the world for a pasted token.
                if (adopted > 0) StartSync(false, "adoption");
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("sync_adoption", ex);
                if (!automatic) Info(Strings.ErrorPrefix + ex.Message);
            }
        }

        private static string AdoptionDecisionsPath
        {
            get { return Path.Combine(_pluginDir, "adoption-decisions.json"); }
        }

        private static void LoadAdoptionDecisions(out HashSet<string> decided,
            out HashSet<string> deferred)
        {
            decided = new HashSet<string>();
            deferred = new HashSet<string>();
            try
            {
                if (!File.Exists(AdoptionDecisionsPath)) return;
                Dictionary<string, object> obj = Json.ParseObject(
                    File.ReadAllText(AdoptionDecisionsPath, Encoding.UTF8));
                foreach (string key in Json.GetStringList(obj, "decided")) decided.Add(key);
                foreach (string key in Json.GetStringList(obj, "deferred")) deferred.Add(key);
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_adoption_decisions_load", ex); }
        }

        private static void SaveAdoptionDecisions(HashSet<string> decided, HashSet<string> deferred)
        {
            try
            {
                LocalStore.WriteAtomicText(AdoptionDecisionsPath, Json.StringifyPretty(
                    new Dictionary<string, object>
                    {
                        { "decided", new List<object>(new List<string>(decided).ConvertAll(
                            delegate(string s) { return (object)s; })) },
                        { "deferred", new List<object>(new List<string>(deferred).ConvertAll(
                            delegate(string s) { return (object)s; })) },
                    }));
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_adoption_decisions_save", ex); }
        }

        /// <summary>
        /// Copy session.xml, its corruption backup and the backup folder, then
        /// count files and bytes on both sides. A backup that cannot be
        /// vouched for stops the whole operation.
        /// </summary>
        private static bool BackupSession(out string destination)
        {
            destination = Path.Combine(_pluginDir, "adoption-backups",
                DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            try
            {
                Directory.CreateDirectory(destination);
                long expectedFiles = 0, expectedBytes = 0;
                if (!string.IsNullOrEmpty(_configRoot))
                {
                    foreach (string name in new[] { "session.xml", "session.xml.inCaseOfCorruption.bak" })
                    {
                        string source = Path.Combine(_configRoot, name);
                        if (!File.Exists(source)) continue;
                        File.Copy(source, Path.Combine(destination, name), true);
                        expectedFiles++;
                        expectedBytes += new FileInfo(source).Length;
                    }
                    string backupDir = Path.Combine(_configRoot, "backup");
                    if (Directory.Exists(backupDir))
                    {
                        string target = Path.Combine(destination, "backup");
                        Directory.CreateDirectory(target);
                        foreach (string file in Directory.GetFiles(backupDir))
                        {
                            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
                            expectedFiles++;
                            expectedBytes += new FileInfo(file).Length;
                        }
                    }
                }
                long files = 0, bytes = 0;
                foreach (string file in Directory.GetFiles(destination, "*", SearchOption.AllDirectories))
                {
                    files++;
                    bytes += new FileInfo(file).Length;
                }
                SpikeLog.Write("sync_adoption_backup", "files", files, "bytes", bytes,
                    "expected_files", expectedFiles, "expected_bytes", expectedBytes);
                if (files != expectedFiles || bytes != expectedBytes)
                {
                    Info(SyncStrings.AdoptBackupFailed);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("sync_adoption_backup", ex);
                Info(SyncStrings.AdoptBackupFailed);
                return false;
            }
        }

        private static List<AdoptionCandidate> ScanCandidates()
        {
            var live = new List<LiveTabInfo>();
            long wasCurrent = NppEditor.CurrentBufferId();
            var seen = new HashSet<long>();
            _scanning = true;
            try
            {
                // A cloned buffer appears once per view. The visible copy has
                // to win, or a tab sitting on screen could be dropped because
                // its invisible twin happened to be listed first.
                List<TabInfo> listed = NppEditor.ListTabs();
                listed.Sort(delegate(TabInfo a, TabInfo b)
                {
                    int visible = (b.ViewVisible ? 1 : 0) - (a.ViewVisible ? 1 : 0);
                    return visible != 0 ? visible : a.View != b.View ? a.View - b.View : a.Index - b.Index;
                });
                foreach (TabInfo tab in listed)
                {
                    if (!seen.Add(tab.BufferId)) continue;
                    if (!EditorLogic.IsUntitledPath(tab.Path)) continue;
                    var info = new LiveTabInfo
                    {
                        BufferId = tab.BufferId,
                        Path = tab.Path,
                        View = tab.View,
                        Index = tab.Index,
                        Visible = tab.ViewVisible,
                        Length = -1,
                    };
                    // The preview has to come from the tab itself. A preview
                    // taken from a backup file that was paired by name could
                    // show the user one draft while they tick another, and
                    // background text is only readable once the tab is in
                    // front, so the scan visits each untitled tab briefly and
                    // then puts the caret back.
                    if (tab.ViewVisible && NppEditor.Activate(tab.BufferId))
                    {
                        IntPtr scintilla = NppEditor.Scintilla(NppEditor.CurrentView());
                        info.Length = NppEditor.Length(scintilla);
                        if (info.Length > 0 && info.Length <= 4L * 1024 * 1024)
                            info.Preview = EditorLogic.FirstLinePreview(
                                NppEditor.GetText(scintilla), 120);
                    }
                    live.Add(info);
                }
            }
            finally
            {
                _scanning = false;
                if (wasCurrent != 0) NppEditor.Activate(wasCurrent);
            }

            List<SessionTab> session = new List<SessionTab>();
            var backups = new List<BackupFileInfo>();
            if (!string.IsNullOrEmpty(_configRoot))
            {
                string sessionPath = Path.Combine(_configRoot, "session.xml");
                string fallback = sessionPath + ".inCaseOfCorruption.bak";
                string used = File.Exists(sessionPath) ? sessionPath
                    : File.Exists(fallback) ? fallback : null;
                if (used != null)
                {
                    try
                    {
                        session = EditorLogic.ParseSessionXml(
                            File.ReadAllText(used, Encoding.UTF8));
                        if (session.Count == 0 && used == sessionPath && File.Exists(fallback))
                            session = EditorLogic.ParseSessionXml(
                                File.ReadAllText(fallback, Encoding.UTF8));
                    }
                    catch (Exception ex) { SpikeLog.WriteException("sync_session_read", ex); }
                }
                string backupDir = Path.Combine(_configRoot, "backup");
                if (Directory.Exists(backupDir))
                    foreach (string file in Directory.GetFiles(backupDir))
                    {
                        try
                        {
                            var info = new FileInfo(file);
                            byte[] head = ReadHead(file, 65536);
                            backups.Add(new BackupFileInfo
                            {
                                Path = file,
                                Bytes = info.Length,
                                ModifiedUtc = info.LastWriteTimeUtc,
                                Preview = EditorLogic.FirstLinePreview(head, 120),
                                ContentHash = info.Length <= 32L * 1024 * 1024
                                    ? CoreUtil.ContentHash(File.ReadAllBytes(file)) : null,
                            });
                        }
                        catch (Exception ex) { SpikeLog.WriteException("sync_backup_scan", ex); }
                    }
            }
            SpikeLog.Write("sync_adoption_scan", "live_untitled", live.Count,
                "session_tabs", session.Count, "backup_files", backups.Count);
            return EditorLogic.BuildAdoptionCandidates(live, session, backups);
        }

        private static byte[] ReadHead(string path, int max)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int size = (int)Math.Min(max, stream.Length);
                var bytes = new byte[size];
                int read = 0;
                while (read < size)
                {
                    int n = stream.Read(bytes, read, size - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read == size) return bytes;
                var trimmed = new byte[read];
                Buffer.BlockCopy(bytes, 0, trimmed, 0, read);
                return trimmed;
            }
        }

        /// <summary>Move one live tab into the notes folder. Returns null, or the reason it did not move.</summary>
        private static string AdoptLive(AdoptionCandidate candidate)
        {
            if (!NppEditor.Activate(candidate.BufferId)) return "tab-no-longer-open";
            string path = NppEditor.PathOf(candidate.BufferId);
            if (!EditorLogic.IsUntitledPath(path)) return "tab-already-has-a-file";
            Track track = TrackFor(candidate.BufferId);
            if (track.NoteId != null) return null; // already landed as a note
            track.Excluded = false;
            string problem;
            string noteId = ConvertBufferToNote(track, out problem);
            if (noteId == null) return problem;

            // Count the bytes that arrived against the tab that was ticked.
            // A backup file can lag the live buffer, so the live length is
            // the comparison and a difference is reported, not hidden.
            NoteState state;
            if (_local.LoadStates().States.TryGetValue(noteId, out state))
            {
                long bytes = new FileInfo(_local.NotePath(state)).Length;
                if (candidate.Bytes > 0 && Math.Abs(bytes - candidate.Bytes) > 3)
                    SpikeLog.Write("sync_adoption_size", "note_id", noteId,
                        "tab_bytes", candidate.Bytes, "file_bytes", bytes);
            }
            return null;
        }

        private static string AdoptOrphan(AdoptionCandidate candidate)
        {
            if (string.IsNullOrEmpty(candidate.BackupPath) || !File.Exists(candidate.BackupPath))
                return "backup-file-gone";
            byte[] content = File.ReadAllBytes(candidate.BackupPath);
            if (content.Length == 0) return "empty";
            NoteState state = _local.CreateNote(content, null);
            state.AccountId = Google().Session == null ? null : Google().Session.AccountId;
            _local.SaveState(state);
            if (CoreUtil.ContentHash(File.ReadAllBytes(_local.NotePath(state))) !=
                CoreUtil.ContentHash(content))
                return "copy-hash-mismatch";
            return null;
        }
    }
}
