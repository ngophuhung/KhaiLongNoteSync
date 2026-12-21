using System;
using System.Collections.Generic;
using System.IO;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The days that are not ordinary.
    ///
    /// Every test here is a way sync software has historically lost somebody's
    /// notes: an empty store read as a mass deletion, a truncated listing, the
    /// wrong account, damaged bytes applied because the index looked fine, a
    /// lost state file treated as permission to overwrite. The assertion that
    /// matters is usually the negative one, so these tests check what did not
    /// happen as carefully as what did.
    /// </summary>
    public static class TroubleTests
    {
        private static bool HasReview(SyncReport report, string code)
        {
            foreach (ReviewItem item in report.ReviewItems)
                if (item.Code == code) return true;
            return false;
        }

        public static void Register()
        {
            T.Test("trouble: an empty store under a machine that knows notes stops everything", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("empty-a", remote);
                NoteState one = a.Create("ghi chú một");
                NoteState two = a.Create("ghi chú hai");
                a.Sync();
                a.Edit(one.NoteId, "sửa thêm trước thảm họa");

                remote.EmptyListing = true;
                SyncReport report = a.Sync();
                T.Equal(Codes.RunHaltedShrink, report.Status, "the run halts");
                T.Equal("remote-empty", report.ErrorCode, "and says what it saw");
                T.Equal(2, report.LocalNoteCount, "with the numbers a human needs");
                T.Equal("sửa thêm trước thảm họa", a.NoteText(one.NoteId), "nothing deleted locally");
                T.True(a.Content(two.NoteId) != null, "either note");
                T.Equal(0, report.Pushed, "and nothing pushed back up either, in case this is the wrong account");
                T.Equal(2, remote.RevisionCount, "the store was not touched");

                remote.EmptyListing = false;
                T.Equal(Codes.RunCompleted, a.Sync().Status, "a false alarm costs one run");
            });

            T.Test("trouble: a truncated listing is not a deletion", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("truncated-a", remote);
                var ids = new List<string>();
                for (int i = 0; i < 6; i++) ids.Add(a.Create("ghi chú " + i).NoteId);
                a.Sync();

                remote.HideNotesFromListing.Add(ids[2]);
                SyncReport report = a.Sync();
                T.Equal(Codes.RunHaltedShrink, report.Status, "a vanished note halts the run");
                T.Equal("remote-note-vanished", report.ErrorCode, "named precisely");
                foreach (string id in ids) T.True(a.Content(id) != null, "every note still here");

                remote.HideNotesFromListing.Clear();
                for (int i = 0; i < 10; i++) { a.Edit(ids[0], "sửa lần " + i); a.Sync(); }
                remote.HideHalfOfListing = true;
                SyncReport half = a.Sync();
                T.Equal(Codes.RunHaltedShrink, half.Status, "half the store missing also halts");
                T.True(a.Content(ids[0]) != null, "and still nothing is deleted");
            });

            T.Test("trouble: the wrong account is a stop, not a fresh start", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("account-a", remote);
                NoteState note = a.Create("ghi chú công việc");
                a.Sync();
                remote.AccountId = "account-2-personal";
                SyncReport report = a.Sync();
                T.Equal(Codes.RunHaltedAccount, report.Status, "halted");
                T.Equal(0, report.Pushed, "work notes do not drift into a personal account");
                T.True(a.Content(note.NoteId) != null, "local copy intact");
            });

            T.Test("trouble: a dead token and a shared quota say so, and queue the work", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("auth-a", remote);
                NoteState note = a.Create("gốc");
                a.Sync();
                a.Edit(note.NoteId, "sửa trong lúc token đã chết");

                remote.ListFailure = new RemoteStoreException(
                    RemoteErrorKind.Authentication, "token-rejected", "simulated");
                SyncReport auth = a.Sync();
                T.Equal(Codes.RunAuthRequired, auth.Status, "the user is told to sign in, not that sync failed");
                T.True(a.Local.HasQueued(note.NoteId), "the edit is safely queued");
                T.Equal("sửa trong lúc token đã chết", a.NoteText(note.NoteId), "and still in front of them");

                remote.ListFailure = new RemoteStoreException(RemoteErrorKind.Quota, "quota-shared", "simulated")
                {
                    RetryAfterSeconds = 60,
                };
                SyncReport quota = a.Sync();
                T.Equal(Codes.RunQuota, quota.Status, "quota is its own answer");
                T.Equal(60, quota.RetryAfterSeconds, "with the wait the store asked for");

                remote.ListFailure = null;
                T.Equal(Codes.RunCompleted, a.Sync().Status, "and it all goes up afterwards");
                T.False(a.Local.HasQueued(note.NoteId), "queue drained");
            });

            T.Test("trouble: damaged bytes and a lying index are reviewed, never applied", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("corrupt-a", remote);
                var b = new Machine("corrupt-b", remote);
                NoteState damaged = a.Create("nội dung sẽ bị hỏng trong kho");
                NoteState fine = a.Create("ghi chú lành");
                a.Sync();
                remote.CorruptContentOf(damaged.NoteId);

                SyncReport report = b.Sync();
                T.True(HasReview(report, "envelope-hash-mismatch"), "the damage is reported by name");
                T.False(b.Has(damaged.NoteId), "and not applied");
                T.True(b.Has(fine.NoteId), "the healthy note still arrived");
                T.Equal(0, remote.DeleteCalls, "nothing was deleted to tidy up");

                var second = new FakeRemoteStore();
                var c = new Machine("lying-c", second);
                var d = new Machine("lying-d", second);
                NoteState note = c.Create("chỉ mục sẽ nói dối");
                c.Sync();
                second.LieAboutHashOf(note.NoteId);
                SyncReport lying = d.Sync();
                T.True(HasReview(lying, "index-envelope-mismatch"), "the envelope outranks the index");
                T.False(d.Has(note.NoteId), "so the note waits for a human");
            });

            T.Test("trouble: a newer schema and unknown files wait in review", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("schema-a", remote);
                var b = new Machine("schema-b", remote);
                NoteState note = a.Create("ghi chú có phiên bản từ tương lai");
                NoteState fine = a.Create("ghi chú thường");
                a.Sync();

                RemoteRevisionIndex future = EnvelopeAndLocalTests.Entry(note.NoteId, CoreUtil.NewId());
                future.Schema = Codes.CurrentSchema + 1;
                remote.AddRawRevision(future, T.Utf8("bytes this build must not interpret"));
                remote.AddUnknownFile("rev-mystery.kln", "unknown-remote-file");

                SyncReport report = b.Sync();
                T.True(HasReview(report, "remote-schema-too-new"), "newer data is named");
                T.True(HasReview(report, "unknown-remote-file"), "the stranger is listed");
                T.False(b.Has(note.NoteId), "the affected note is left alone entirely");
                T.True(b.Has(fine.NoteId), "everything else syncs");
                T.Equal(0, remote.DeleteCalls, "a future build's data looks exactly like damage, so none of it is deleted");
            });

            T.Test("trouble: lost state is a question, not permission to overwrite", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("lost-state-a", remote);
                var b = new Machine("lost-state-b", remote);
                NoteState note = a.Create("bản gốc");
                a.Sync();
                b.Sync();
                b.Edit(note.NoteId, "B viết thêm, chưa đồng bộ");
                a.Edit(note.NoteId, "A cũng viết");
                a.Sync();

                string localFile = b.State(note.NoteId).LocalFile;
                File.Delete(Path.Combine(b.Local.StateDir, note.NoteId + ".json"));
                SyncReport report = b.Sync();
                T.True(HasReview(report, "state-lost-local-file-present"), "the engine admits what it does not know");
                T.Equal("B viết thêm, chưa đồng bộ",
                    File.ReadAllText(Path.Combine(b.Local.NotesDir, localFile)),
                    "the local writing was not overwritten by the remote");
            });

            T.Test("trouble: an unreadable state file and a vanished local file", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("damaged-a", remote);
                NoteState note = a.Create("gốc");
                NoteState other = a.Create("ghi chú khác");
                a.Sync();
                File.WriteAllText(Path.Combine(a.Local.StateDir, note.NoteId + ".json"), "{ hỏng");
                SyncReport report = a.Sync();
                T.True(HasReview(report, "state-file-unreadable"), "reported");
                T.Equal(Codes.RunCompleted, report.Status, "the rest of the store carries on");
                T.True(a.Content(other.NoteId) != null, "other notes untouched");

                var second = new FakeRemoteStore();
                var c = new Machine("vanished-c", second);
                var d = new Machine("vanished-d", second);
                NoteState vanished = c.Create("file sẽ biến mất ngoài ý muốn");
                c.Sync();
                d.Sync();
                File.Delete(c.Local.NotePath(c.State(vanished.NoteId)));
                int revisions = second.RevisionCount;
                SyncReport missing = c.Sync();
                T.True(HasReview(missing, "local-file-missing"), "a missing file is not a deletion");
                T.Equal(revisions, second.RevisionCount, "no tombstone was invented");
                d.Sync();
                T.True(d.Content(vanished.NoteId) != null, "the other machine keeps its copy");
            });

            T.Test("trouble: a forged cycle and a reused revision id", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("forged-a", remote);
                NoteState fine = a.Create("ghi chú lành");
                a.Sync();

                string cyclicNote = CoreUtil.NewId();
                string x = CoreUtil.NewId(), y = CoreUtil.NewId();
                remote.AddRawRevision(EnvelopeAndLocalTests.Entry(cyclicNote, x, y), T.Utf8("x"));
                remote.AddRawRevision(EnvelopeAndLocalTests.Entry(cyclicNote, y, x), T.Utf8("y"));

                string reusedNote = CoreUtil.NewId();
                string same = CoreUtil.NewId();
                remote.AddRawRevision(EnvelopeAndLocalTests.Entry(reusedNote, same), T.Utf8("one"));
                RemoteRevisionIndex other = EnvelopeAndLocalTests.Entry(reusedNote, same);
                other.ContentHash = CoreUtil.ContentHash(T.Utf8("two"));
                remote.AddRawRevision(other, T.Utf8("two"));

                var b = new Machine("forged-b", remote);
                SyncReport report = b.Sync();
                T.True(HasReview(report, "revision-graph-cycle"), "cycle named");
                T.True(HasReview(report, "duplicate-revision-id-different-content"), "reused id named");
                T.True(b.Has(fine.NoteId), "healthy notes are not punished for their neighbours");
            });

            T.Test("pruning: old revisions go, heads and tombstones stay", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("prune-a", remote);
                a.Clock = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                NoteState note = a.Create("bản 0");
                a.Sync();
                for (int i = 1; i <= 40; i++)
                {
                    a.Clock = a.Clock.AddHours(1);
                    a.Edit(note.NoteId, "bản " + i);
                    a.Sync();
                }
                NoteState deleted = a.Create("sẽ xóa rồi dọn");
                a.Sync();
                a.Engine.DeleteNote(deleted.NoteId);
                a.Sync();
                T.Equal(43, remote.RevisionCount, "setup: 41 living, 2 for the deleted note");

                // Too soon: nothing is old enough yet.
                T.Equal(0, a.Engine.PruneOldRevisions(30, 90).Deleted, "young revisions are kept");

                a.Clock = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
                SyncEngine.PruneResult pruned = a.Engine.PruneOldRevisions(30, 90);
                T.True(pruned.Deleted >= 11, "old revisions beyond the recent count went (" + pruned.Deleted + ")");
                T.Equal(30, remote.RevisionsOf(note.NoteId).Count, "thirty recent revisions remain");
                T.Equal(1, remote.RevisionsOf(deleted.NoteId).Count, "the tombstone outlives the content");
                T.Equal(Codes.KindDelete, remote.RevisionsOf(deleted.NoteId)[0].Index.Kind, "and it is the tombstone");

                var fresh = new Machine("prune-fresh", remote);
                fresh.Sync();
                T.Equal("bản 40", fresh.NoteText(note.NoteId), "a fresh machine still gets the note");
                T.Equal(Codes.StateDeleted, fresh.State(deleted.NoteId).SyncState,
                    "and still learns the other one was deleted, a year on");
                T.Equal("content-pruned", fresh.Engine.RestoreNote(deleted.NoteId),
                    "restoring pruned content fails honestly");
            });

            T.Test("pruning: a conflicted note is never pruned", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("prune-conflict-a", remote);
                var b = new Machine("prune-conflict-b", remote);
                a.Clock = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                b.Clock = a.Clock;
                NoteState note = a.Create("gốc");
                a.Sync(); b.Sync();
                remote.Offline = true;
                a.Edit(note.NoteId, "bản A"); a.Sync();
                b.Edit(note.NoteId, "bản B"); b.Sync();
                remote.Offline = false;
                a.Sync(); b.Sync();
                a.Clock = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
                SyncEngine.PruneResult result = a.Engine.PruneOldRevisions(1, 90);
                T.Equal(0, result.Deleted, "two heads means hands off");
                T.Equal(1, result.NotesSkipped, "and the skip is counted");
            });

            T.Test("trouble: a machine offline past a pruning gets a conflict, not corruption", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("stale-a", remote);
                var b = new Machine("stale-b", remote);
                a.Clock = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                NoteState note = a.Create("bản chung");
                a.Sync(); b.Sync();
                for (int i = 1; i <= 35; i++)
                {
                    a.Clock = a.Clock.AddHours(1);
                    a.Edit(note.NoteId, "A bản " + i);
                    a.Sync();
                }
                a.Clock = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
                a.Engine.PruneOldRevisions(30, 90);

                b.Edit(note.NoteId, "B bật lại sau một năm và sửa tiếp");
                SyncReport report = b.Sync();
                T.Equal(1, report.Conflicts, "a pruned base makes a visible conflict");
                T.Equal("B bật lại sau một năm và sửa tiếp", b.NoteText(note.NoteId), "with B's writing intact");
            });

            T.Test("moving house: recorded intent is the only thing that opens an empty store", delegate
            {
                var oldRemote = new FakeRemoteStore();
                var a = new Machine("move-a", oldRemote);
                var b = new Machine("move-b", oldRemote);
                NoteState kept = a.Create("ghi chú đi theo");
                NoteState gone = a.Create("ghi chú đã xóa, đừng hồi sinh");
                a.Sync(); b.Sync();
                a.Engine.DeleteNote(gone.NoteId);
                a.Sync(); b.Sync();
                a.Edit(kept.NoteId, "sửa lần cuối trước khi chuyển");
                a.Sync();

                var newRemote = new FakeRemoteStore();
                a.Options.ClientFingerprint = "client-fingerprint-personal";
                a.Engine = new SyncEngine(a.Local, newRemote, a.Options);
                T.Equal(Codes.RunHaltedShrink, a.Sync().Status,
                    "without a marker, a planned move looks exactly like a disaster and stops");

                a.Local.WriteMigrationMarker("client-fingerprint-personal", newRemote.AccountId, 7);
                SyncReport moved = a.Sync();
                T.Equal(Codes.RunCompleted, moved.Status, "with intent on disk, the move proceeds");
                T.True(a.Local.LoadMigrationMarker() == null, "the marker is spent, not left lying around");
                T.Equal(2, newRemote.RevisionCount, "one head and one tombstone travelled");

                b.Options.ClientFingerprint = "client-fingerprint-personal";
                b.Engine = new SyncEngine(b.Local, newRemote, b.Options);
                b.Local.WriteMigrationMarker("client-fingerprint-personal", newRemote.AccountId, 7);
                SyncReport second = b.Sync();
                T.Equal(0, second.Conflicts, "the second machine joins without a fight");
                T.Equal("sửa lần cuối trước khi chuyển", b.NoteText(kept.NoteId), "content whole");
                T.True(b.Content(gone.NoteId) == null, "the deleted note stayed deleted");

                // Repeating the move changes nothing.
                a.Local.WriteMigrationMarker("client-fingerprint-personal", newRemote.AccountId, 7);
                a.Sync();
                T.Equal(2, newRemote.RevisionCount, "idempotent");
            });

            T.Test("moving house: a marker for another client, another account, or last month", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("marker-a", remote);
                a.Create("ghi chú");
                a.Sync();
                var empty = new FakeRemoteStore();
                a.Options.ClientFingerprint = "client-two";
                a.Engine = new SyncEngine(a.Local, empty, a.Options);

                a.Local.WriteMigrationMarker("client-three", empty.AccountId, 7);
                T.Equal(Codes.RunHaltedShrink, a.Sync().Status, "a marker for a different client proves nothing");

                a.Local.WriteMigrationMarker("client-two", "somebody-else", 7);
                T.Equal(Codes.RunHaltedShrink, a.Sync().Status, "right client, wrong account: still a stop");

                a.Local.WriteMigrationMarker("client-two", empty.AccountId, 7);
                a.Clock = a.Clock.AddDays(30);
                T.Equal(Codes.RunHaltedShrink, a.Sync().Status,
                    "an abandoned move does not authorise today's empty store");
                T.Equal(0, empty.RevisionCount, "nothing was pushed in any of the three");
            });

            T.Test("trouble: the user confirms an empty store, or accepts a smaller one", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("confirm-a", remote);
                NoteState note = a.Create("ghi chú còn ở máy này");
                a.Sync();
                remote.Files.Clear(); // hidden data wiped in a settings page
                T.Equal(Codes.RunHaltedShrink, a.Sync().Status, "halted first, always");
                a.Engine.ConfirmRemoteReset();
                T.Equal(Codes.RunCompleted, a.Sync().Status, "then the user's word carries it");
                T.Equal(1, remote.RevisionCount, "the note is back in the store");
                var b = new Machine("confirm-b", remote);
                b.Sync();
                T.Equal("ghi chú còn ở máy này", b.NoteText(note.NoteId), "and reaches other machines again");

                var second = new FakeRemoteStore();
                var c = new Machine("accept-c", second);
                NoteState kept = c.Create("còn");
                NoteState vanished = c.Create("mất khỏi kho");
                c.Sync();
                second.HideNotesFromListing.Add(vanished.NoteId);
                T.Equal(Codes.RunHaltedShrink, c.Sync().Status, "halted");
                c.Engine.AcceptRemoteListing();
                SyncReport report = c.Sync();
                T.Equal(Codes.RunCompleted, report.Status, "the run proceeds");
                T.True(HasReview(report, "remote-note-missing"),
                    "but the absent note is one question, not a silent deletion or re-push");
                T.True(c.Content(vanished.NoteId) != null, "its local copy stays");
                T.True(c.Content(kept.NoteId) != null, "and so does the other");
            });

            T.Test("trouble: identical twins in the store do not become a conflict", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("twins-a", remote);
                NoteState note = a.Create("đẩy lên hai lần vì mạng");
                a.Sync();
                // The same envelope stored again under a new file id, which is
                // what a retry below the core would produce.
                FakeRemoteStore.Stored stored = remote.RevisionsOf(note.NoteId)[0];
                remote.AddRawRevision(new RemoteRevisionIndex
                {
                    NoteId = stored.Index.NoteId,
                    RevisionId = stored.Index.RevisionId,
                    ParentRevisionIds = new List<string>(stored.Index.ParentRevisionIds),
                    Kind = stored.Index.Kind,
                    ContentHash = stored.Index.ContentHash,
                    Schema = stored.Index.Schema,
                    ModifiedAtUtc = stored.Index.ModifiedAtUtc,
                }, stored.Envelope);
                var b = new Machine("twins-b", remote);
                SyncReport report = b.Sync();
                T.Equal(0, report.Conflicts, "one revision, however many files carry it");
                T.Equal("đẩy lên hai lần vì mạng", b.NoteText(note.NoteId), "content fine");
            });

            T.Test("trouble: a transient failure mid-run leaves the rest of the run standing", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("transient-a", remote);
                var b = new Machine("transient-b", remote);
                NoteState first = a.Create("một");
                a.Sync(); b.Sync();
                a.Edit(first.NoteId, "một, đã sửa");
                NoteState second = a.Create("hai");
                remote.NextCreateFailure = new RemoteStoreException(
                    RemoteErrorKind.Transient, "server-error", "simulated");
                SyncReport report = a.Sync();
                T.True(report.Queued >= 1, "the failed push is queued, not lost");
                a.Sync();
                b.Sync();
                T.Equal("một, đã sửa", b.NoteText(first.NoteId), "both notes arrive in the end");
                T.True(b.Has(second.NoteId), "including the one that never failed");
            });
        }
    }
}
