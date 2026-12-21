using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    public static class EnvelopeAndLocalTests
    {
        private static RevisionHeader Header(string title)
        {
            return new RevisionHeader
            {
                Kind = Codes.KindNote,
                NoteId = CoreUtil.NewId(),
                RevisionId = CoreUtil.NewId(),
                ParentRevisionIds = new List<string> { CoreUtil.NewId(), CoreUtil.NewId() },
                Title = title,
                Encoding = "utf-8",
                LineEnding = "crlf",
                Language = "txt",
                CreatedByMachine = CoreUtil.NewId(),
                CreatedAtUtc = "2026-12-21T03:12:00Z",
                ModifiedByMachine = CoreUtil.NewId(),
                ModifiedByName = "Máy cơ quan",
                ModifiedAtUtc = "2026-12-21T04:05:11Z",
            };
        }

        private static void RoundTrip(byte[] content, string what)
        {
            RevisionHeader header = Header("Họp giao ban tháng 8 — ghi chú");
            Envelope.Decoded decoded = Envelope.Decode(Envelope.Encode(header, content));
            T.BytesEqual(content, decoded.Content, what);
            T.Equal(header.Title, decoded.Header.Title, what + " (title)");
            T.Equal(header.NoteId, decoded.Header.NoteId, what + " (note id)");
            T.Equal(2, decoded.Header.ParentRevisionIds.Count, what + " (parents)");
            T.Equal(null, decoded.Header.Encryption, what + " (encryption slot stays null)");
        }

        public static void Register()
        {
            T.Test("envelope: Vietnamese title and body survive byte for byte", delegate
            {
                RoundTrip(T.Utf8("Họp giao ban tháng 8\r\nNội dung: đối chiếu số liệu, chưa chốt.\r\n"), "crlf Vietnamese");
            });

            T.Test("envelope: CRLF, LF, CR and mixed endings are never normalised", delegate
            {
                RoundTrip(T.Utf8("a\r\nb\nc\rd\r\n\r\n"), "mixed endings");
                RoundTrip(T.Utf8("only\nunix\nendings\n"), "lf only");
            });

            T.Test("envelope: byte order marks and UTF-16 content pass through untouched", delegate
            {
                var utf8Bom = new List<byte> { 0xEF, 0xBB, 0xBF };
                utf8Bom.AddRange(T.Utf8("Ghi chú có BOM"));
                RoundTrip(utf8Bom.ToArray(), "utf-8 bom");
                var utf16 = new List<byte> { 0xFF, 0xFE };
                utf16.AddRange(Encoding.Unicode.GetBytes("Ghi chú UTF-16\r\n"));
                RoundTrip(utf16.ToArray(), "utf-16");
            });

            T.Test("envelope: bytes that are not valid UTF-8 are not repaired or dropped", delegate
            {
                // An ANSI-era note: the core copies bytes, it does not interpret them.
                RoundTrip(new byte[] { 0x47, 0x68, 0x69, 0x20, 0x63, 0x68, 0xF3, 0x20, 0x80, 0x81, 0xFE, 0x00, 0x1F, 0x0D, 0x0A },
                    "ansi and control bytes");
            });

            T.Test("envelope: empty, whitespace-only and NUL-carrying notes", delegate
            {
                RoundTrip(new byte[0], "empty");
                RoundTrip(T.Utf8("   \r\n\t\r\n"), "whitespace only");
                RoundTrip(new byte[] { 97, 0, 98, 0, 0, 99 }, "nul bytes");
            });

            T.Test("envelope: combining and precomposed Vietnamese both round-trip", delegate
            {
                string precomposed = "tiếng Việt";
                string combining = precomposed.Normalize(NormalizationForm.FormD);
                T.True(precomposed != combining, "the two forms really differ as bytes");
                RoundTrip(T.Utf8(precomposed), "precomposed");
                RoundTrip(T.Utf8(combining), "combining");
            });

            T.Test("envelope: a long line and a five-megabyte note", delegate
            {
                RoundTrip(T.Utf8(new string('x', 500000)), "one very long line");
                var big = new byte[5 * 1024 * 1024];
                for (int i = 0; i < big.Length; i++) big[i] = (byte)('a' + i % 26);
                RoundTrip(big, "5 MB");
            });

            T.Test("envelope: quotes, backslashes and Windows paths in a title", delegate
            {
                RevisionHeader header = Header("Đường dẫn C:\\notes\\a \"quoted\" \ttab\nnewline");
                Envelope.Decoded decoded = Envelope.Decode(Envelope.Encode(header, T.Utf8("x")));
                T.Equal(header.Title, decoded.Header.Title, "title escapes");
            });

            T.Test("envelope: truncated, damaged and forged envelopes are refused", delegate
            {
                byte[] good = Envelope.Encode(Header("n"), T.Utf8("nội dung thật"));
                T.Equal("envelope-too-short",
                    T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(new byte[4]); }, "short").Code, "short code");

                var truncated = new byte[good.Length - 5];
                Buffer.BlockCopy(good, 0, truncated, 0, truncated.Length);
                T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(truncated); }, "truncated content");

                var flipped = (byte[])good.Clone();
                flipped[flipped.Length - 1] ^= 0xFF;
                T.Equal("envelope-hash-mismatch",
                    T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(flipped); }, "flipped").Code, "hash code");

                var badMagic = (byte[])good.Clone();
                badMagic[0] = (byte)'X';
                T.Equal("envelope-bad-magic",
                    T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(badMagic); }, "magic").Code, "magic code");

                var hugeHeader = (byte[])good.Clone();
                hugeHeader[Envelope.Magic.Length + 3] = 0x7F;
                T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(hugeHeader); }, "header length lies");
            });

            T.Test("envelope: a newer schema stops the old build instead of being guessed at", delegate
            {
                RevisionHeader header = Header("from the future");
                header.Schema = Codes.CurrentSchema + 1;
                byte[] bytes = Envelope.Encode(header, T.Utf8("x"));
                T.Equal("envelope-schema-too-new",
                    T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(bytes); }, "schema").Code, "schema code");

                RevisionHeader encrypted = Header("encrypted");
                encrypted.Encryption = "aes-256-gcm";
                byte[] encryptedBytes = Envelope.Encode(encrypted, T.Utf8("x"));
                T.Equal("envelope-encrypted-unsupported",
                    T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(encryptedBytes); }, "encryption").Code,
                    "encryption code");
            });

            T.Test("envelope: a tombstone carries no content, and one that does is refused", delegate
            {
                RevisionHeader header = Header("gone");
                header.Kind = Codes.KindDelete;
                T.Equal(0, Envelope.Decode(Envelope.Encode(header, new byte[0])).Content.Length, "tombstone is empty");
                byte[] sneaky = Envelope.Encode(header, T.Utf8("still here"));
                T.Throws<Envelope.EnvelopeException>(delegate { Envelope.Decode(sneaky); }, "delete with content");
            });

            T.Test("json: Vietnamese, escapes, numbers, null and nesting", delegate
            {
                var value = new Dictionary<string, object>
                {
                    { "title", "Ghi chú \"quan trọng\" \\ đường dẫn" },
                    { "count", 1234567890123L },
                    { "ratio", 1.5 },
                    { "flag", true },
                    { "nothing", null },
                    { "list", new List<object> { "a", 2L, null, new List<object>() } },
                    { "empty", new Dictionary<string, object>() },
                    { "emoji", "note \U0001F4DD" },
                };
                Dictionary<string, object> back = Json.ParseObject(Json.Stringify(value));
                T.Equal(value["title"], back["title"], "title");
                T.Equal(1234567890123L, back["count"], "long");
                T.Equal(1.5, back["ratio"], "double");
                T.Equal(true, back["flag"], "bool");
                T.Equal(null, back["nothing"], "null");
                T.Equal(value["emoji"], back["emoji"], "surrogate pair");
                T.True(Json.Stringify(value).Contains("Ghi chú"), "Vietnamese stays readable, not \\u escaped");
                // And the escaped form another writer might produce still reads.
                T.Equal("Ghi chú", Json.ParseObject("{\"t\":\"Ghi ch\\u00fa\"}")["t"], "unicode escape");
                T.Equal("\U0001F4DD", Json.ParseObject("{\"t\":\"\\ud83d\\udcdd\"}")["t"], "escaped surrogate pair");
                T.Throws<Json.JsonException>(delegate { Json.Parse("{\"a\":}"); }, "damaged json");
                T.Throws<Json.JsonException>(delegate { Json.Parse("{} trailing"); }, "trailing content");
            });

            T.Test("names: forbidden characters, reserved devices, dots and length", delegate
            {
                string id = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
                string name = LocalStore.FileNameFor("a<b>c:d\"e/f\\g|h?i*j", id);
                foreach (char c in "<>:\"/\\|?*") T.True(name.IndexOf(c) < 0, "no " + c + " in " + name);
                T.True(name.EndsWith("--a1b2c3.txt", StringComparison.Ordinal), "id suffix: " + name);
                T.Equal("CON-note--a1b2c3.txt", LocalStore.FileNameFor("CON", id), "reserved name");
                T.Equal("note--a1b2c3.txt", LocalStore.FileNameFor("...", id), "all dots");
                T.Equal("note--a1b2c3.txt", LocalStore.FileNameFor("   ", id), "all spaces");
                T.True(LocalStore.FileNameFor(new string('á', 400), id).Length <= 92, "long title is cut");
                T.True(LocalStore.FileNameFor("Họp giao ban", id).StartsWith("Họp giao ban", StringComparison.Ordinal),
                    "diacritics kept");
                T.True(LocalStore.FileNameFor("trailing dots...   ", id).StartsWith("trailing dots--", StringComparison.Ordinal),
                    "trailing dots and spaces go");
                T.Equal("a1b2c3", LocalStore.IdSuffixOf(name), "suffix reads back");
                T.Equal(null, LocalStore.IdSuffixOf("random file.txt"), "a stray file has no suffix");
            });

            T.Test("names: two notes with the same title never share a file", delegate
            {
                var remote = new FakeRemoteStore();
                var machine = new Machine("names", remote);
                NoteState first = machine.Create("Họp giao ban\nbản một");
                NoteState second = machine.Create("Họp giao ban\nbản hai");
                T.True(first.LocalFile != second.LocalFile, "different files");
                T.Equal("Họp giao ban", first.Title, "title from the first line");
                T.Equal("note", machine.Create("   \n\t\n").Title, "whitespace gets a plain title");
            });

            T.Test("local store: atomic writes leave no temporary files behind", delegate
            {
                var machine = new Machine("atomic", new FakeRemoteStore());
                NoteState note = machine.Create("first version");
                for (int i = 0; i < 20; i++) machine.Edit(note.NoteId, "version " + i);
                foreach (string file in Directory.GetFiles(machine.Local.NotesDir))
                    T.False(Path.GetFileName(file).Contains(".tmp-"), "no temp file: " + file);
                T.Equal("version 19", machine.NoteText(note.NoteId), "last write won whole");
            });

            T.Test("local store: one unreadable state file costs one note, not the store", delegate
            {
                var machine = new Machine("corrupt-state", new FakeRemoteStore());
                NoteState good = machine.Create("good note");
                NoteState bad = machine.Create("bad note");
                File.WriteAllText(Path.Combine(machine.Local.StateDir, bad.NoteId + ".json"), "{ this is not json");
                LocalStore.LoadedStates loaded = machine.Local.LoadStates();
                T.True(loaded.States.ContainsKey(good.NoteId), "the good note still loads");
                T.Equal(1, loaded.CorruptNoteIds.Count, "one corrupt note reported");
                T.Equal(bad.NoteId, loaded.CorruptNoteIds[0], "and it is the right one");
            });

            T.Test("local store: history keeps the recent snapshots and trims the rest", delegate
            {
                var machine = new Machine("history", new FakeRemoteStore());
                machine.Options.HistoryLimit = 5;
                NoteState note = machine.Create("v0");
                for (int i = 0; i < 12; i++)
                {
                    machine.Clock = machine.Clock.AddSeconds(1);
                    machine.Local.SnapshotHistory(note.NoteId, T.Utf8("v" + i), "test");
                }
                List<string> files = machine.Local.HistoryFiles(note.NoteId);
                T.Equal(5, files.Count, "trimmed to the limit");
                T.Equal("v11", File.ReadAllText(files[files.Count - 1]), "newest kept");
                T.Equal("v7", File.ReadAllText(files[0]), "oldest surviving");
            });

            T.Test("local store: machine identity is minted once and then remembered", delegate
            {
                var machine = new Machine("identity", new FakeRemoteStore());
                MachineIdentity first = machine.Local.LoadOrCreateMachine("Máy nhà");
                MachineIdentity again = machine.Local.LoadOrCreateMachine("something else");
                T.Equal(first.MachineId, again.MachineId, "same id");
                T.Equal("Máy nhà", again.MachineName, "chosen name kept");
            });

            T.Test("graph: heads, missing parents, identical twins, cycles", delegate
            {
                string note = CoreUtil.NewId();
                string a = CoreUtil.NewId(), b = CoreUtil.NewId(), c = CoreUtil.NewId(), d = CoreUtil.NewId();
                var graph = new RevisionGraph { NoteId = note };
                graph.Add(Entry(note, a));
                graph.Add(Entry(note, b, a));
                graph.Add(Entry(note, c, a));
                T.Equal(2, graph.Heads().Count, "a fork has two heads");
                graph.Add(Entry(note, d, b, c));
                T.Equal(1, graph.Heads().Count, "a resolution claiming both ends the fork");
                T.Equal(d, graph.Heads()[0].RevisionId, "and it is the head");
                T.True(graph.IsAncestor(a, d), "ancestor through a merge");

                var pruned = new RevisionGraph { NoteId = note };
                pruned.Add(Entry(note, b, a)); // a was pruned long ago
                T.Equal(1, pruned.Heads().Count, "a missing parent is not damage");
                T.Equal(1, pruned.MissingParents().Count, "but it is reported");

                var twins = new RevisionGraph { NoteId = note };
                RemoteRevisionIndex one = Entry(note, a);
                RemoteRevisionIndex two = Entry(note, a);
                two.RemoteFileId = "remote-other";
                twins.Add(one);
                twins.Add(two);
                T.Equal(1, twins.Revisions.Count, "same id, same bytes: one revision");
                T.Equal(1, twins.IdenticalDuplicateFileIds.Count, "the extra file is noted");
                RemoteRevisionIndex forged = Entry(note, a);
                forged.RemoteFileId = "remote-forged";
                forged.ContentHash = CoreUtil.ContentHash(T.Utf8("different"));
                twins.Add(forged);
                T.Equal(1, twins.DuplicateIdConflicts.Count, "same id, different bytes: a human decides");

                var cyclic = RevisionGraph.BuildAll(new[]
                {
                    Entry(note, a, b), Entry(note, b, a),
                })[note];
                T.True(cyclic.HasCycle, "a forged cycle is detected");
                var deep = new List<RemoteRevisionIndex>();
                string parent = null;
                for (int i = 0; i < 3000; i++)
                {
                    string id = CoreUtil.NewId();
                    deep.Add(parent == null ? Entry(note, id) : Entry(note, id, parent));
                    parent = id;
                }
                T.False(RevisionGraph.BuildAll(deep)[note].HasCycle, "3000 revisions do not blow the stack");
            });

            T.Test("export: plain files plus metadata a person can read", delegate
            {
                var remote = new FakeRemoteStore();
                var machine = new Machine("export", remote);
                NoteState kept = machine.Create("Ghi chú quan trọng\nnội dung");
                NoteState gone = machine.Create("sẽ xóa");
                machine.Sync();
                machine.Engine.DeleteNote(gone.NoteId);
                machine.Local.SnapshotHistory(kept.NoteId, T.Utf8("bản cũ"), "test");

                string destination = Path.Combine(T.TempDir("export-out"), "export");
                int count = machine.Local.ExportAll(destination, new LocalStore.ExportOptions());
                T.Equal(1, count, "one living note exported");
                T.True(File.Exists(Path.Combine(destination, "notes", kept.LocalFile)), "note file");
                T.True(File.Exists(Path.Combine(destination, "trash", gone.LocalFile)), "trash travels too");
                T.True(Directory.GetFiles(Path.Combine(destination, "history", kept.NoteId), "*.txt").Length == 1,
                    "history included");
                string readable = File.ReadAllText(Path.Combine(destination, "README.txt"));
                T.True(readable.Contains("Ghi chú quan trọng"), "readable metadata names the note");
                Dictionary<string, object> metadata =
                    Json.ParseObject(File.ReadAllText(Path.Combine(destination, "metadata.json")));
                T.Equal(2, ((List<object>)metadata["notes"]).Count, "machine-readable metadata too");
                T.Equal("Ghi chú quan trọng\nnội dung",
                    File.ReadAllText(Path.Combine(destination, "notes", kept.LocalFile)), "content untouched");
            });
        }

        public static RemoteRevisionIndex Entry(string noteId, string revisionId, params string[] parents)
        {
            return new RemoteRevisionIndex
            {
                RemoteFileId = "remote-" + revisionId.Substring(0, 8),
                NoteId = noteId,
                RevisionId = revisionId,
                ParentRevisionIds = new List<string>(parents),
                Kind = Codes.KindNote,
                ContentHash = CoreUtil.ContentHash(T.Utf8(revisionId)),
                Schema = Codes.CurrentSchema,
                ModifiedAtUtc = "2026-12-21T03:00:00Z",
            };
        }
    }
}
