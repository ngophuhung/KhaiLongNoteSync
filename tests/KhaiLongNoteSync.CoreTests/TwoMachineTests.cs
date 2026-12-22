using System;
using System.Collections.Generic;
using System.IO;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// Two machines, one store, every row of the three-way table.
    ///
    /// This is the test file the core exists for. Each test drives real folders
    /// through real reconciliation runs in the order a person's day produces
    /// them, because the interesting failures are not in a function but in a
    /// sequence: edit here, close the laptop, edit there, come back.
    /// </summary>
    public static class TwoMachineTests
    {
        private sealed class Pair
        {
            public FakeRemoteStore Remote = new FakeRemoteStore();
            public Machine A;
            public Machine B;

            public Pair(string label)
            {
                A = new Machine(label + "-a", Remote);
                B = new Machine(label + "-b", Remote);
            }

            /// <summary>A note both machines already agree on.</summary>
            public string Shared(string text)
            {
                NoteState note = A.Create(text);
                A.Sync();
                B.Sync();
                T.Equal(text, B.NoteText(note.NoteId), "setup: B received the note");
                return note.NoteId;
            }
        }

        public static void Register()
        {
            T.Test("two machines: create here, it is waiting over there", delegate
            {
                var pair = new Pair("basic");
                NoteState note = pair.A.Create("Họp giao ban tháng 8\r\nNhớ mang số liệu.\r\n");
                SyncReport pushed = pair.A.Sync();
                T.Equal(Codes.RunCompleted, pushed.Status, "run completed");
                T.Equal(1, pushed.Pushed, "one revision pushed");
                SyncReport pulled = pair.B.Sync();
                T.Equal(1, pulled.Pulled, "one note pulled");
                T.BytesEqual(pair.A.Content(note.NoteId), pair.B.Content(note.NoteId), "same bytes");
                T.Equal("Họp giao ban tháng 8", pair.B.State(note.NoteId).Title, "title travelled");
                T.True(pair.B.State(note.NoteId).LocalFile.Contains("Họp giao ban"), "and named the file");
            });

            T.Test("two machines: a bulk first push uploads in parallel and reports progress", delegate
            {
                var pair = new Pair("bulk");
                pair.Remote.CreateDelayMs = 30;
                var ids = new List<string>();
                for (int i = 0; i < 40; i++)
                    ids.Add(pair.A.Create("ghi chú số " + i + "\r\nnội dung " + i).NoteId);
                var phases = new List<string>();
                int lastPushDone = 0, pushTotal = 0;
                pair.A.Options.Progress = delegate(SyncProgress progress)
                {
                    lock (phases)
                    {
                        phases.Add(progress.Phase);
                        if (progress.Phase == "pushing")
                        {
                            lastPushDone = progress.Done;
                            pushTotal = progress.Total;
                        }
                    }
                };
                SyncReport report = pair.A.Sync();
                T.Equal(Codes.RunCompleted, report.Status, "bulk run completed");
                T.Equal(40, report.Pushed, "every waiting note pushed in one run");
                T.Equal(40, pair.Remote.RevisionCount, "forty immutable revisions on the store");
                T.True(pair.Remote.MaxConcurrentCreates > 1, "uploads overlapped");
                T.True(pair.Remote.MaxConcurrentCreates <= 4, "but never more than four at once");
                T.True(phases.Contains("listing"), "progress named the listing step");
                T.True(phases.Contains("checking"), "progress named the checking step");
                T.Equal(40, pushTotal, "push progress knew the total");
                T.Equal(40, lastPushDone, "push progress reached the total");
                foreach (string id in ids)
                    T.Equal(Codes.StateSynced, pair.A.State(id).SyncState, "each note synced");
                SyncReport pulled = pair.B.Sync();
                T.Equal(40, pulled.Pulled, "the other machine received all forty");
                foreach (string id in ids)
                    T.BytesEqual(pair.A.Content(id), pair.B.Content(id), "same bytes on both");
            });

            T.Test("two machines: nothing changed means nothing moves", delegate
            {
                var pair = new Pair("idle");
                pair.Shared("ghi chú yên");
                int revisions = pair.Remote.RevisionCount;
                SyncReport report = pair.A.Sync();
                T.Equal(0, report.Pushed, "no push for an unchanged hash");
                T.Equal(0, report.Pulled, "no pull");
                T.Equal(revisions, pair.Remote.RevisionCount, "the store did not grow");
                pair.B.Sync();
                T.Equal(revisions, pair.Remote.RevisionCount, "nor on the other side");
            });

            T.Test("two machines: edits go both ways, and the old version is snapshotted first", delegate
            {
                var pair = new Pair("edits");
                string id = pair.Shared("bản một");
                pair.A.Edit(id, "bản hai, sửa ở máy A");
                pair.A.Sync();
                pair.B.Sync();
                T.Equal("bản hai, sửa ở máy A", pair.B.NoteText(id), "B caught up");
                List<string> history = pair.B.Local.HistoryFiles(id);
                T.Equal(1, history.Count, "B snapshotted before overwriting");
                T.Equal("bản một", File.ReadAllText(history[0]), "and the snapshot is the old content");

                pair.B.Edit(id, "bản ba, sửa ở máy B");
                pair.B.Sync();
                pair.A.Sync();
                T.Equal("bản ba, sửa ở máy B", pair.A.NoteText(id), "the other direction works too");
            });

            T.Test("two machines: both edit to the same bytes, nobody gets a conflict", delegate
            {
                var pair = new Pair("same-result");
                string id = pair.Shared("danh sách\n- một");
                pair.A.Edit(id, "danh sách\n- một\n- hai");
                pair.B.Edit(id, "danh sách\n- một\n- hai");
                pair.A.Sync();
                int revisions = pair.Remote.RevisionCount;
                SyncReport report = pair.B.Sync();
                T.Equal(0, report.Conflicts, "agreement is not a conflict");
                T.Equal(0, report.Pushed, "and B writes nothing");
                T.Equal(revisions, pair.Remote.RevisionCount, "the store did not grow");
                T.Equal(Codes.StateSynced, pair.B.State(id).SyncState, "B is simply synced");
                pair.B.Edit(id, "danh sách\n- một\n- hai\n- ba");
                pair.B.Sync();
                pair.A.Sync();
                T.Equal("danh sách\n- một\n- hai\n- ba", pair.A.NoteText(id), "life continues from the shared base");
            });

            T.Test("two machines: both edit differently, both versions survive", delegate
            {
                var pair = new Pair("conflict");
                string id = pair.Shared("kế hoạch\nchưa chốt");
                pair.A.Edit(id, "kế hoạch\nA chốt phương án một");
                pair.B.Edit(id, "kế hoạch\nB chốt phương án hai");
                pair.A.Sync();
                SyncReport report = pair.B.Sync();

                T.Equal(1, report.Conflicts, "a real conflict, named as one");
                T.Equal("kế hoạch\nB chốt phương án hai", pair.B.NoteText(id),
                    "the file in front of the user is untouched");
                NoteState state = pair.B.State(id);
                T.Equal(Codes.StateConflict, state.SyncState, "state says conflict");
                T.Equal(1, state.ConflictRevisionIds.Count, "against one remote head");
                byte[] theirs = pair.B.Local.LoadConflictContent(id, state.ConflictRevisionIds[0]);
                T.Equal("kế hoạch\nA chốt phương án một", T.Text(theirs), "the other version is kept whole");

                // A conflicted note does not push, but it does not block the rest.
                NoteState other = pair.B.Create("ghi chú khác vẫn đi");
                pair.B.Edit(id, "kế hoạch\nB sửa tiếp trong lúc chờ");
                pair.B.Sync();
                pair.A.Sync();
                T.True(pair.A.Has(other.NoteId), "other notes keep syncing");
                T.Equal("kế hoạch\nA chốt phương án một", pair.A.NoteText(id), "A was not overwritten");
            });

            T.Test("two machines: keeping mine ends the conflict on the other machine too", delegate
            {
                var pair = new Pair("keep-mine");
                string id = pair.Shared("gốc");
                pair.A.Edit(id, "bản A");
                pair.B.Edit(id, "bản B");
                pair.A.Sync();
                pair.B.Sync();
                T.Equal("ok", pair.B.Engine.ResolveKeepMine(id), "resolved");
                pair.B.Sync();
                SyncReport report = pair.A.Sync();
                T.Equal(0, report.Conflicts, "A does not get a fresh conflict out of the resolution");
                T.Equal("bản B", pair.A.NoteText(id), "A now holds the chosen version");
                T.True(pair.A.Local.HistoryFiles(id).Count >= 1, "and A's own version is in its history");
            });

            T.Test("two machines: keeping theirs, and keeping both as two notes", delegate
            {
                var pair = new Pair("keep-theirs");
                string id = pair.Shared("gốc");
                pair.A.Edit(id, "bản A");
                pair.B.Edit(id, "bản B");
                pair.A.Sync();
                pair.B.Sync();
                string head = pair.B.State(id).ConflictRevisionIds[0];
                T.Equal("ok", pair.B.Engine.ResolveKeepTheirs(id, head), "resolved");
                T.Equal("bản A", pair.B.NoteText(id), "B took A's version");
                T.True(pair.B.Local.HistoryFiles(id).Count >= 1, "B's own version was snapshotted first");
                T.Equal(0, pair.B.Sync().Conflicts, "and it stays settled");

                var both = new Pair("keep-both");
                string other = both.Shared("ý tưởng");
                both.A.Edit(other, "ý tưởng\nnhánh A");
                both.B.Edit(other, "ý tưởng\nnhánh B");
                both.A.Sync();
                both.B.Sync();
                string copyId = both.B.Engine.ResolveKeepBoth(other, both.B.State(other).ConflictRevisionIds[0]);
                T.True(copyId != null, "a second note exists");
                both.B.Sync();
                both.A.Sync();
                T.Equal("ý tưởng\nnhánh B", both.A.NoteText(other), "the original settled on B");
                T.Equal("ý tưởng\nnhánh A", both.A.NoteText(copyId), "and A's branch arrived as its own note");
            });

            T.Test("two machines: a conflict already on the store, three heads, one resolution", delegate
            {
                var pair = new Pair("three-heads");
                string id = pair.Shared("gốc chung");
                var c = new Machine("three-heads-c", pair.Remote);
                c.Sync();
                // Everyone edits offline, so each machine freezes a revision
                // claiming the same parent, then they all come back.
                pair.Remote.Offline = true;
                pair.A.Edit(id, "bản A"); pair.A.Sync();
                pair.B.Edit(id, "bản B"); pair.B.Sync();
                c.Edit(id, "bản C"); c.Sync();
                pair.Remote.Offline = false;
                pair.A.Sync(); pair.B.Sync(); c.Sync();

                SyncReport report = pair.A.Sync();
                T.Equal(1, report.Conflicts, "three heads is one conflict to settle");
                T.Equal(3, pair.A.State(id).ConflictRevisionIds.Count, "against all three heads");
                foreach (string revision in pair.A.State(id).ConflictRevisionIds)
                    T.True(pair.A.Local.LoadConflictContent(id, revision) != null, "every version kept");

                T.Equal("ok", pair.A.Engine.ResolveKeepMine(id), "A settles it");
                pair.A.Sync();
                T.Equal(0, pair.B.Sync().Conflicts, "B is settled by the same resolution");
                T.Equal(0, c.Sync().Conflicts, "and so is C");
                T.Equal("bản A", c.NoteText(id), "everyone holds the chosen version");
            });

            T.Test("two machines: a fresh machine meets a conflict that predates it", delegate
            {
                var pair = new Pair("fresh-conflict");
                string id = pair.Shared("gốc");
                pair.Remote.Offline = true;
                pair.A.Edit(id, "bản A"); pair.A.Sync();
                pair.B.Edit(id, "bản B"); pair.B.Sync();
                pair.Remote.Offline = false;
                pair.A.Sync(); pair.B.Sync();

                var fresh = new Machine("fresh-conflict-c", pair.Remote);
                SyncReport report = fresh.Sync();
                T.Equal(1, report.Conflicts, "the conflict is shown, not silently picked from");
                T.True(fresh.Content(id) != null, "there is a document to look at");
                T.Equal(2, fresh.State(id).ConflictRevisionIds.Count, "both heads accounted for");
            });

            T.Test("two machines: converged heads merge themselves", delegate
            {
                var pair = new Pair("converged");
                string id = pair.Shared("danh sách");
                pair.Remote.Offline = true;
                pair.A.Edit(id, "danh sách\n- xong"); pair.A.Sync();
                pair.B.Edit(id, "danh sách\n- xong"); pair.B.Sync();
                pair.Remote.Offline = false;
                pair.A.Sync();
                SyncReport report = pair.B.Sync();
                // Two heads, identical bytes. Asking a human to choose between
                // twins would be theatre.
                T.Equal(0, report.Conflicts, "identical heads are not a conflict");
                pair.A.Sync();
                T.Equal("danh sách\n- xong", pair.A.NoteText(id), "content intact");
                T.Equal(1, RevisionGraph.BuildAll(pair.Remote.ListAll().Revisions)[id].Heads().Count,
                    "the fork closed");
            });

            T.Test("two machines: delete here, trash there, restore brings it back everywhere", delegate
            {
                var pair = new Pair("delete");
                string id = pair.Shared("ghi chú sẽ bị xóa\nnội dung đáng giữ");
                pair.A.Engine.DeleteNote(id);
                pair.A.Sync();
                T.Equal(Codes.StateDeleted, pair.A.State(id).SyncState, "tombstone pushed");

                SyncReport report = pair.B.Sync();
                T.Equal(1, report.DeletedApplied, "B applied the deletion");
                T.True(pair.B.Content(id) == null, "the note left notes/");
                T.True(File.Exists(pair.B.Local.TrashPath(pair.B.State(id))), "but it is in B's trash, not gone");
                T.True(pair.B.Local.HistoryFiles(id).Count >= 1, "with a snapshot besides");

                T.Equal("ok", pair.B.Engine.RestoreNote(id), "B restores it");
                pair.B.Sync();
                pair.A.Sync();
                T.Equal("ghi chú sẽ bị xóa\nnội dung đáng giữ", pair.A.NoteText(id),
                    "A has it back, whole");
                T.Equal(Codes.StateSynced, pair.A.State(id).SyncState, "and it is an ordinary note again");
            });

            T.Test("two machines: delete against edit keeps the edited content", delegate
            {
                var pair = new Pair("delete-vs-edit");
                string id = pair.Shared("gốc");
                pair.A.Edit(id, "A vừa sửa quan trọng");
                pair.A.Sync();
                pair.B.Engine.DeleteNote(id);
                SyncReport report = pair.B.Sync();
                T.Equal(1, report.Conflicts, "deleting fresh content is a question, not an action");
                pair.A.Sync();
                T.Equal("A vừa sửa quan trọng", pair.A.NoteText(id), "A still has it");

                // The user looks at the other version and still wants it gone.
                T.Equal("ok", pair.B.Engine.ResolveKeepMine(id), "deletion confirmed with eyes open");
                pair.B.Sync();
                pair.A.Sync();
                T.True(pair.A.Content(id) == null, "now it really is deleted");
                T.True(File.Exists(pair.A.Local.TrashPath(pair.A.State(id))), "and still recoverable");
            });

            T.Test("two machines: edit against delete keeps the local content", delegate
            {
                var pair = new Pair("edit-vs-delete");
                string id = pair.Shared("gốc");
                pair.A.Engine.DeleteNote(id);
                pair.A.Sync();
                pair.B.Edit(id, "B đang viết dở, đừng xóa");
                SyncReport report = pair.B.Sync();
                T.Equal(1, report.Conflicts, "a tombstone does not swallow unsynced writing");
                T.Equal("B đang viết dở, đừng xóa", pair.B.NoteText(id), "the writing is still in front of the user");

                T.Equal("ok", pair.B.Engine.ResolveKeepMine(id), "keep the writing");
                pair.B.Sync();
                pair.A.Sync();
                T.Equal("B đang viết dở, đừng xóa", pair.A.NoteText(id), "and it reaches A");
            });

            T.Test("two machines: deleted on both sides is agreement", delegate
            {
                var pair = new Pair("both-delete");
                string id = pair.Shared("gốc");
                pair.A.Engine.DeleteNote(id);
                pair.B.Engine.DeleteNote(id);
                pair.A.Sync();
                SyncReport report = pair.B.Sync();
                T.Equal(0, report.Conflicts, "no conflict");
                T.Equal(Codes.StateDeleted, pair.B.State(id).SyncState, "deleted");
            });

            T.Test("two machines: a tombstone for a note this machine never saw", delegate
            {
                var pair = new Pair("unknown-tombstone");
                NoteState note = pair.A.Create("sống ngắn ngủi");
                pair.A.Sync();
                pair.A.Engine.DeleteNote(note.NoteId);
                pair.A.Sync();

                var fresh = new Machine("unknown-tombstone-c", pair.Remote);
                fresh.Sync();
                T.Equal(Codes.StateDeleted, fresh.State(note.NoteId).SyncState, "recorded as deleted");
                T.True(fresh.Content(note.NoteId) == null, "with no phantom file");
                // And it can still be restored here, from the revision behind the tombstone.
                T.Equal("ok", fresh.Engine.RestoreNote(note.NoteId), "restore reaches back past the tombstone");
                T.Equal("sống ngắn ngủi", fresh.NoteText(note.NoteId), "content recovered");
            });

            T.Test("two machines: a note deleted before its first sync never travels", delegate
            {
                var pair = new Pair("stillborn");
                NoteState note = pair.A.Create("gõ nhầm");
                pair.A.Engine.DeleteNote(note.NoteId);
                pair.A.Sync();
                T.Equal(0, pair.Remote.RevisionCount, "nothing was pushed, tombstone included");
                pair.B.Sync();
                T.False(pair.B.Has(note.NoteId), "B never hears about it");
            });

            T.Test("two machines: offline for a month, then everything catches up", delegate
            {
                var pair = new Pair("offline");
                string shared = pair.Shared("ghi chú chung");
                pair.Remote.Offline = true;
                pair.B.Edit(shared, "B sửa lúc mất mạng, lần một");
                SyncReport offline = pair.B.Sync();
                T.Equal(Codes.RunOffline, offline.Status, "the run says offline, not synced");
                T.True(offline.Queued >= 1, "the revision is in the durable queue");
                pair.B.Edit(shared, "B sửa tiếp, lần hai");
                NoteState fresh = pair.B.Create("ghi chú sinh ra lúc mất mạng");
                pair.B.Sync();
                T.Equal(2, pair.B.Local.QueuedNoteIds().Count, "both notes waiting on disk");

                pair.Remote.Offline = false;
                SyncReport report = pair.B.Sync();
                T.Equal(Codes.RunCompleted, report.Status, "back online");
                T.Equal(0, pair.B.Local.QueuedNoteIds().Count, "queue drained");
                pair.A.Sync();
                T.Equal("B sửa tiếp, lần hai", pair.A.NoteText(shared), "A got the latest, not the intermediate");
                T.True(pair.A.Has(fresh.NoteId), "and the new note");
            });

            T.Test("two machines: an upload that landed while its answer did not", delegate
            {
                var pair = new Pair("ambiguous");
                string id = pair.Shared("gốc");
                pair.A.Edit(id, "bản mới, mạng chập chờn");
                pair.Remote.AmbiguousNextCreate = true;
                pair.A.Sync();
                T.True(pair.A.Local.HasQueued(id), "the client thinks it failed, so the queue keeps it");

                SyncReport report = pair.A.Sync();
                T.Equal(0, report.Conflicts, "no ghost conflict with ourselves");
                T.False(pair.A.Local.HasQueued(id), "the queue settled");
                T.Equal(2, pair.Remote.RevisionsOf(id).Count, "and no twin revision was created");
                pair.B.Sync();
                T.Equal("bản mới, mạng chập chờn", pair.B.NoteText(id), "B has it");
            });

            T.Test("two machines: a checksum that disagrees means the push did not happen", delegate
            {
                var pair = new Pair("checksum");
                NoteState note = pair.A.Create("nội dung");
                pair.Remote.WrongChecksumNextCreate = true;
                pair.A.Sync();
                T.True(pair.A.Local.HasQueued(note.NoteId), "still queued");
                pair.A.Sync(); // the listing now shows our own id, so it settles
                T.False(pair.A.Local.HasQueued(note.NoteId), "settled by the next listing");
            });

            T.Test("two machines: clocks wrong by an hour, a day, and backwards", delegate
            {
                var pair = new Pair("clocks");
                pair.B.Clock = pair.A.Clock.AddDays(-3);
                string id = pair.Shared("gốc");
                pair.B.Edit(id, "B sửa, đồng hồ chậm ba ngày");
                pair.B.Sync();
                pair.A.Sync();
                T.Equal("B sửa, đồng hồ chậm ba ngày", pair.A.NoteText(id),
                    "a slow clock does not make an edit old");
                pair.A.Clock = pair.A.Clock.AddDays(30);
                pair.A.Edit(id, "A sửa, đồng hồ nhanh một tháng");
                pair.B.Edit(id, "B cũng sửa");
                pair.A.Sync();
                SyncReport report = pair.B.Sync();
                T.Equal(1, report.Conflicts, "and a fast clock does not win a conflict");
            });

            T.Test("two machines: renames travel, and a rename alone is a change", delegate
            {
                var pair = new Pair("rename");
                string id = pair.Shared("tiêu đề cũ\nnội dung giữ nguyên");
                pair.A.Engine.RenameNote(id, "Tiêu đề mới rõ ràng hơn");
                SyncReport report = pair.A.Sync();
                T.Equal(1, report.Pushed, "the hash did not move, but the note did change");
                pair.B.Sync();
                T.Equal("Tiêu đề mới rõ ràng hơn", pair.B.State(id).Title, "B took the new title");
                T.True(pair.B.State(id).LocalFile.Contains("Tiêu đề mới"), "and renamed its file");
                T.Equal("tiêu đề cũ\nnội dung giữ nguyên", pair.B.NoteText(id), "content untouched");
            });

            T.Test("two machines: content that waits for a background tab", delegate
            {
                var pair = new Pair("pending");
                string id = pair.Shared("bản một");
                pair.A.Edit(id, "bản hai");
                pair.A.Sync();
                pair.B.Options.ShouldDeferApply = delegate(string noteId) { return noteId == id; };
                SyncReport report = pair.B.Sync();
                T.Equal(Codes.StatePendingApply, pair.B.State(id).SyncState, "waiting, and visible as waiting");
                T.Equal("bản một", pair.B.NoteText(id), "the file behind the open tab did not move");
                T.Equal("ok", pair.B.Engine.ApplyPending(id), "applied when the tab was activated");
                T.Equal("bản hai", pair.B.NoteText(id), "now it is current");
                T.Equal(0, report.Conflicts, "deferring is not a conflict");

                // Editing while content waits turns the apply into a question.
                pair.A.Edit(id, "bản ba");
                pair.A.Sync();
                pair.B.Sync();
                pair.B.Edit(id, "B gõ thêm trong lúc chờ");
                T.Equal("local-changed-meanwhile", pair.B.Engine.ApplyPending(id), "no overwrite of fresh typing");
            });

            T.Test("two machines: excluded notes stay home", delegate
            {
                var pair = new Pair("excluded");
                NoteState note = pair.A.Create("chỉ ở máy này");
                NoteState state = pair.A.State(note.NoteId);
                state.ExcludedByUser = true;
                pair.A.Local.SaveState(state);
                pair.A.Sync();
                T.Equal(0, pair.Remote.RevisionCount, "nothing pushed");
                pair.B.Sync();
                T.False(pair.B.Has(note.NoteId), "B does not know it exists");
            });

            T.Test("two machines: a large note syncs whole", delegate
            {
                var pair = new Pair("large");
                var content = new byte[5 * 1024 * 1024 + 12345];
                new Random(42).NextBytes(content);
                NoteState note = pair.A.CreateBytes(content, "nhật ký dán nguyên khối");
                pair.A.Sync();
                pair.B.Sync();
                T.BytesEqual(content, pair.B.Content(note.NoteId), "5 MB, byte for byte, nothing truncated");
            });

            T.Test("two machines: many notes, mixed states, one run", delegate
            {
                var pair = new Pair("many");
                var ids = new List<string>();
                for (int i = 0; i < 40; i++) ids.Add(pair.A.Create("ghi chú số " + i + "\nnội dung " + i).NoteId);
                pair.A.Sync();
                T.Equal(40, pair.B.Sync().Pulled, "forty notes arrive together");
                for (int i = 0; i < 10; i++) pair.B.Edit(ids[i], "B sửa " + i);
                for (int i = 10; i < 15; i++) pair.B.Engine.DeleteNote(ids[i]);
                pair.B.Sync();
                SyncReport report = pair.A.Sync();
                T.Equal(10, report.Pulled, "ten edits");
                T.Equal(5, report.DeletedApplied, "five deletions");
                T.Equal(0, report.Conflicts, "no conflicts");
                T.Equal("ghi chú số 39\nnội dung 39", pair.A.NoteText(ids[39]), "the untouched stay untouched");
            });
        }
    }
}
