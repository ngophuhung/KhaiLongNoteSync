using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The editor's judgement, tested without an editor.
    ///
    /// Most of this file is about adoption, because adoption is where a
    /// plausible shortcut does real damage. Notepad++ calls every fileless
    /// tab "new 1", "new 2" and so on, hands the names out again, and keeps
    /// buffers alive in views nobody is looking at, so the interesting tests
    /// are the ones where two tabs share a name and the right answer is to
    /// pair nothing at all. The rest covers the small functions around that -
    /// Windows paths on a Linux test runner, an edit that must not cut a
    /// Vietnamese character in half, a session file caught mid-rewrite - and
    /// then the two sync behaviours the editor layer depends on: a deletion
    /// that waits for its tab, and a note that remembers whose version it is.
    /// </summary>
    public static class EditorLogicTests
    {
        private const string BackupDir = @"C:\Users\an\AppData\Roaming\Notepad++\backup";

        private static LiveTabInfo Live(long buffer, string path, int view, int index)
        {
            return new LiveTabInfo
            {
                BufferId = buffer, Path = path, View = view, Index = index,
                Visible = true, Length = 120, Preview = "dòng đầu của tab " + buffer,
            };
        }

        private static SessionTab Row(string name, int view, int index, string backupPath)
        {
            return new SessionTab
            {
                FileName = name, View = view, Index = index,
                BackupFilePath = backupPath, Lang = "Normal Text",
            };
        }

        private static BackupFileInfo Backup(string name)
        {
            return new BackupFileInfo
            {
                Path = BackupDir + "\\" + name,
                Bytes = 118,
                ModifiedUtc = new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc),
                Preview = "dòng đầu trong " + name,
                ContentHash = CoreUtil.ContentHash(T.Utf8(name)),
            };
        }

        private static AdoptionCandidate Find(List<AdoptionCandidate> list, string key)
        {
            foreach (AdoptionCandidate candidate in list)
                if (candidate.Key == key) return candidate;
            throw new T.TestFailure("no candidate with key <" + key + ">; keys were " + Keys(list));
        }

        private static string Keys(List<AdoptionCandidate> list)
        {
            var keys = new List<string>();
            foreach (AdoptionCandidate candidate in list) keys.Add(candidate.Key);
            return string.Join(", ", keys.ToArray());
        }

        /// <summary>No tab and no backup file may ever be offered twice, whatever the scan handed in.</summary>
        private static void NothingTwice(List<AdoptionCandidate> list, string what)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffers = new HashSet<long>();
            var backupPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AdoptionCandidate candidate in list)
            {
                T.True(keys.Add(candidate.Key), what + ": key " + candidate.Key + " appears once");
                if (candidate.HasLiveTab && candidate.BufferId != 0)
                    T.True(buffers.Add(candidate.BufferId), what + ": buffer " + candidate.BufferId + " appears once");
                if (candidate.BackupPath != null)
                    T.True(backupPaths.Add(EditorLogic.NormalizeWindowsPath(candidate.BackupPath)),
                        what + ": backup " + candidate.BackupPath + " appears once");
            }
        }

        public static void Register()
        {
            T.Test("editor: dialog newlines survive a WinForms text box", delegate
            {
                // A multiline TextBox only breaks lines on "\r\n" and
                // swallows a lone "\n", which glued a backup path to the
                // sentence after it in a real adoption dialog.
                string body = "Bản sao an toàn vẫn nằm ở:\n" +
                              @"C:\Users\an\adoption-backups\20261222-110640" +
                              "\n\nBản gốc cũng không bị xóa.";
                string shown = EditorLogic.NormalizeNewlinesForTextBox(body);
                T.Equal("Bản sao an toàn vẫn nằm ở:\r\n" +
                        @"C:\Users\an\adoption-backups\20261222-110640" +
                        "\r\n\r\nBản gốc cũng không bị xóa.", shown,
                        "path on its own line, blank line, then the next sentence");
                T.Equal("a\r\nb\r\nc\r\nd",
                        EditorLogic.NormalizeNewlinesForTextBox("a\nb\r\nc\rd"),
                        "every ending spelling becomes the one a text box honours");
                T.Equal("", EditorLogic.NormalizeNewlinesForTextBox(null), "null is empty");
                T.Equal("không xuống dòng",
                        EditorLogic.NormalizeNewlinesForTextBox("không xuống dòng"),
                        "plain text is untouched");
            });

            // --------------------------------------------------------------
            // Windows paths
            // --------------------------------------------------------------

            T.Test("editor: a tab has a file only when its path is absolute", delegate
            {
                // These run on Linux, where System.IO.Path would call every
                // one of them relative. That is the point of spelling the
                // rules out.
                T.False(EditorLogic.IsUntitledPath(@"C:\notes\a.txt"), "drive path");
                T.False(EditorLogic.IsUntitledPath("C:/notes/a.txt"), "forward slashes");
                T.False(EditorLogic.IsUntitledPath(@"\\may-chu\chia-se\a.txt"), "UNC");
                T.False(EditorLogic.IsUntitledPath(@"\\?\C:\notes\a.txt"), "long-path prefix");
                T.False(EditorLogic.IsUntitledPath(@"d:\"), "a drive root is still absolute");

                T.True(EditorLogic.IsUntitledPath("new 1"), "the name Notepad++ hands out");
                T.True(EditorLogic.IsUntitledPath("ghi chú chưa lưu"), "or whatever the user renamed it to");
                T.True(EditorLogic.IsUntitledPath(null), "null");
                T.True(EditorLogic.IsUntitledPath(""), "empty");
                T.True(EditorLogic.IsUntitledPath("   "), "blank");
                T.True(EditorLogic.IsUntitledPath(@"notes\a.txt"), "relative");
                T.True(EditorLogic.IsUntitledPath(@"\notes\a.txt"), "rooted, but on which drive");
                T.True(EditorLogic.IsUntitledPath("C:a.txt"), "relative to drive C:'s current directory");
                T.True(EditorLogic.IsUntitledPath(@"\\"), "a UNC prefix with no server names nothing");
            });

            T.Test("editor: one spelling for one Windows path", delegate
            {
                T.Equal(@"C:\notes\a.txt", EditorLogic.NormalizeWindowsPath("c:/notes//a.txt"),
                    "slashes, repeats and the drive letter");
                T.Equal(@"C:\notes\a.txt", EditorLogic.NormalizeWindowsPath(@"C:\notes\.\sub\..\a.txt"),
                    "dots resolve lexically");
                T.Equal(@"C:\evil", EditorLogic.NormalizeWindowsPath(@"C:\..\..\evil"),
                    "climbing past the root stays at the root");
                T.Equal(@"C:\notes", EditorLogic.NormalizeWindowsPath(@"C:\notes\"), "trailing separator drops");
                T.Equal(@"C:\", EditorLogic.NormalizeWindowsPath(@"C:\"), "except at a drive root");
                T.Equal(@"\\may-chu\chia-se\a.txt",
                    EditorLogic.NormalizeWindowsPath(@"\\?\UNC\may-chu\chia-se\a.txt"),
                    "the long-path UNC prefix names the same file");
                T.Equal("C:a.txt", EditorLogic.NormalizeWindowsPath("C:a.txt"),
                    "a drive-relative path must not grow a separator and look absolute");
                T.Equal(@"..\a.txt", EditorLogic.NormalizeWindowsPath(@"..\a.txt"),
                    "a relative path keeps the climbs it cannot resolve");
                T.Equal(@"C:\notes\a.txt", EditorLogic.NormalizeWindowsPath(@"C:\notes.\a.txt"),
                    "Windows ignores a trailing dot in a segment, so this does too");
                T.Equal("", EditorLogic.NormalizeWindowsPath(null), "null is empty, never an exception");
            });

            T.Test("editor: inside a folder means under it, not merely spelled like it", delegate
            {
                T.True(EditorLogic.IsPathInside(@"C:\notes\a.txt", @"C:\notes"), "a file in the folder");
                T.True(EditorLogic.IsPathInside(@"c:\NOTES\sub\a.txt", @"C:\notes\"), "case and depth");
                T.True(EditorLogic.IsPathInside(@"C:\notes", @"C:\notes"), "the folder itself counts");
                T.True(EditorLogic.IsPathInside(@"C:\anything", @"C:\"), "everything is inside a drive root");
                T.True(EditorLogic.IsPathInside(@"\\s\share\notes\a.txt", @"\\s\share\notes"), "UNC");

                T.False(EditorLogic.IsPathInside(@"C:\notes-evil\a.txt", @"C:\notes"),
                    "a sibling whose name starts the same way");
                T.False(EditorLogic.IsPathInside(@"C:\notes\..\evil\a.txt", @"C:\notes"),
                    "climbing out with ..");
                T.False(EditorLogic.IsPathInside(@"D:\notes\a.txt", @"C:\notes"), "another drive");
                T.False(EditorLogic.IsPathInside("new 1", @"C:\notes"), "a tab name is inside nothing");
                T.False(EditorLogic.IsPathInside(@"C:\notes\a.txt", null), "no folder, no answer");
                T.False(EditorLogic.IsPathInside(null, @"C:\notes"), "no path either");
            });

            // --------------------------------------------------------------
            // The smallest edit
            // --------------------------------------------------------------

            T.Test("editor: the smallest edit, including nothing at all", delegate
            {
                byte[] same = T.Utf8("ghi chú không đổi\r\n");
                MinimalEdit none = EditorLogic.ComputeMinimalEdit(same, same);
                T.True(none.IsEmpty, "identical buffers need no edit");
                T.BytesEqual(same, EditorLogic.ApplyMinimalEdit(same, none), "and applying it changes nothing");

                T.True(EditorLogic.ComputeMinimalEdit(null, null).IsEmpty, "null counts as empty");
                MinimalEdit filled = EditorLogic.ComputeMinimalEdit(new byte[0], T.Utf8("chữ mới"));
                T.Equal(0, filled.Start, "an empty tab fills from the start");
                T.BytesEqual(T.Utf8("chữ mới"), EditorLogic.ApplyMinimalEdit(null, filled), "empty to text");

                MinimalEdit emptied = EditorLogic.ComputeMinimalEdit(T.Utf8("chữ cũ"), null);
                T.Equal(0, emptied.NewBytes.Length, "text to empty inserts nothing");
                T.BytesEqual(new byte[0], EditorLogic.ApplyMinimalEdit(T.Utf8("chữ cũ"), emptied), "and empties it");

                byte[] before = T.Utf8("một\r\nhai\r\nba\r\n");
                byte[] after = T.Utf8("một\r\nhai\r\nthêm một dòng ở giữa\r\nba\r\n");
                MinimalEdit inserted = EditorLogic.ComputeMinimalEdit(before, after);
                T.Equal(0, inserted.OldLength, "a pure insertion deletes nothing");
                T.Equal(T.Utf8("một\r\nhai\r\n").Length, inserted.Start, "and lands where the line went in");
                T.BytesEqual(after, EditorLogic.ApplyMinimalEdit(before, inserted), "applying it gives the new buffer");

                MinimalEdit removed = EditorLogic.ComputeMinimalEdit(after, before);
                T.Equal(0, removed.NewBytes.Length, "the reverse is a pure deletion");
                T.BytesEqual(before, EditorLogic.ApplyMinimalEdit(after, removed), "and it round-trips");

                // A buffer shorter than the edit expected must not throw inside
                // an editor notification.
                byte[] clamped = EditorLogic.ApplyMinimalEdit(T.Utf8("ngắn"),
                    new MinimalEdit { Start = 900, OldLength = 900, NewBytes = T.Utf8("!") });
                T.Equal("ngắn!", T.Text(clamped), "positions clamp to the buffer");
            });

            T.Test("editor: an edit never cuts a Vietnamese character in half", delegate
            {
                // U+1EBF and U+1EC1 share their first UTF-8 byte, so a
                // byte-exact common prefix ends inside the character.
                byte[] before = T.Utf8("a\u1EBFb");
                byte[] after = T.Utf8("a\u1EC1b");
                MinimalEdit edit = EditorLogic.ComputeMinimalEdit(before, after);
                T.Equal(1, edit.Start, "the cut stepped back to the character boundary");
                T.Equal("\u1EC1", T.Text(edit.NewBytes), "the inserted bytes are a whole character");
                T.BytesEqual(after, EditorLogic.ApplyMinimalEdit(before, edit), "and the result is exact");

                // U+1EBF and U+1EFF share their last byte as well, so the
                // suffix wants to cut inside the character from the other end.
                byte[] tailBefore = T.Utf8("a\u1EBF");
                byte[] tailAfter = T.Utf8("a\u1EFF");
                MinimalEdit tail = EditorLogic.ComputeMinimalEdit(tailBefore, tailAfter);
                T.Equal(1, tail.Start, "prefix backed off");
                T.Equal(3, tail.OldLength, "and the suffix gave its shared byte back");
                T.BytesEqual(tailAfter, EditorLogic.ApplyMinimalEdit(tailBefore, tail), "exact again");

                // Ordinary text, in both directions, with the boundary checked
                // rather than assumed.
                string[] versions =
                {
                    "Đường Trần Hưng Đạo, phường Tân Thành\r\n",
                    "Đường Trần Hưng Đạo, phường Tân Thành, Cà Mau\r\n",
                    "Đường Nguyễn Tất Thành, phường Tân Thành, Cà Mau\r\n",
                    "ghi chú\r\nĐường Nguyễn Tất Thành\r\nưỡn ẹo, ữ, Ợ, Ế\r\n",
                    "",
                };
                foreach (string from in versions)
                    foreach (string to in versions)
                    {
                        byte[] oldBytes = T.Utf8(from);
                        byte[] newBytes = T.Utf8(to);
                        MinimalEdit step = EditorLogic.ComputeMinimalEdit(oldBytes, newBytes);
                        T.BytesEqual(newBytes, EditorLogic.ApplyMinimalEdit(oldBytes, step),
                            "applying the edit always gives the new buffer");
                        if (step.Start < oldBytes.Length)
                            T.False((oldBytes[step.Start] & 0xC0) == 0x80,
                                "the start is not inside a character");
                        int end = step.Start + step.OldLength;
                        if (end < oldBytes.Length)
                            T.False((oldBytes[end] & 0xC0) == 0x80,
                                "neither is the end");
                        T.Equal(T.Text(step.NewBytes), T.Text(T.Utf8(T.Text(step.NewBytes))),
                            "the inserted bytes decode cleanly");
                    }

                // Damaged UTF-8 still produces an exact edit. Backing off over
                // continuation bytes can only widen it.
                byte[] damaged = { 0x61, 0xE1, 0xBA, 0x62 };
                byte[] other = { 0x61, 0xE1, 0xBB, 0x62, 0x63 };
                T.BytesEqual(other,
                    EditorLogic.ApplyMinimalEdit(damaged, EditorLogic.ComputeMinimalEdit(damaged, other)),
                    "half a character in the file is not a crash");
            });

            T.Test("editor: a preview is the first line worth reading", delegate
            {
                T.Equal("Họp giao ban", EditorLogic.FirstLinePreview(T.Utf8("\r\n  \r\n  Họp giao ban  \r\ndòng hai"), 80),
                    "blank lines first, then the real one");
                T.Equal("cột một cột hai", EditorLogic.FirstLinePreview(T.Utf8("cột một\t\tcột hai\n"), 80),
                    "tabs collapse for a list row");

                var withBom = new List<byte> { 0xEF, 0xBB, 0xBF };
                withBom.AddRange(T.Utf8("có BOM"));
                T.Equal("có BOM", EditorLogic.FirstLinePreview(withBom.ToArray(), 80), "the mark is not content");

                var utf16 = new List<byte> { 0xFF, 0xFE };
                utf16.AddRange(Encoding.Unicode.GetBytes("tab cũ mã UTF-16\r\n"));
                T.Equal("tab cũ mã UTF-16", EditorLogic.FirstLinePreview(utf16.ToArray(), 80),
                    "a backup keeps whatever encoding its tab had");

                string cut = EditorLogic.FirstLinePreview(T.Utf8("một dòng rất dài không vừa một hàng"), 10);
                T.Equal("một dòng r\u2026", cut, "cut where asked, with an ellipsis saying so");
                T.Equal("ngắn", EditorLogic.FirstLinePreview(T.Utf8("ngắn"), 10), "a short line gains no ellipsis");

                T.Equal("", EditorLogic.FirstLinePreview(null, 80), "null");
                T.Equal("", EditorLogic.FirstLinePreview(new byte[0], 80), "empty");
                T.Equal("", EditorLogic.FirstLinePreview(T.Utf8(" \r\n\t\r\n"), 80), "nothing but whitespace");
                T.Equal("", EditorLogic.FirstLinePreview(T.Utf8("chữ"), 0), "no room asked for");
                // Damaged bytes become replacement characters rather than an
                // exception, and a line of nothing else is skipped.
                T.Equal("", EditorLogic.FirstLinePreview(new byte[] { 0x80, 0x81, 0x0A }, 80),
                    "a line of damage is not a preview");
                T.Equal("dòng đọc được",
                    EditorLogic.FirstLinePreview(Join(new byte[] { 0x80, 0x81, 0x0A }, T.Utf8("dòng đọc được")), 80),
                    "so the search moves to the next line");
            });

            T.Test("editor: what counts as a note, and searching without tones", delegate
            {
                T.False(EditorLogic.HasMeaningfulContent(null), "null");
                T.False(EditorLogic.HasMeaningfulContent(new byte[0]), "empty");
                T.False(EditorLogic.HasMeaningfulContent(T.Utf8("  \r\n\t \r\n")), "a leaned-on space bar");
                T.False(EditorLogic.HasMeaningfulContent(new byte[] { 0xEF, 0xBB, 0xBF }), "a lone byte-order mark");
                T.True(EditorLogic.HasMeaningfulContent(T.Utf8(" \r\n x")), "one real character is enough");
                T.True(EditorLogic.HasMeaningfulContent(new byte[] { 0x80, 0x81 }),
                    "bytes this code cannot read are still somebody's bytes");

                T.Equal("ghi chu", EditorLogic.FoldForSearch("Ghi chú"), "tones and case");
                T.Equal("duong tran hung dao", EditorLogic.FoldForSearch("Đường Trần Hưng Đạo"),
                    "đ needs its own line, because Unicode does not decompose it");
                T.Equal("duong", EditorLogic.FoldForSearch("đường"), "and the lowercase one too");
                T.Equal("uoc mo, eo, a, e, o", EditorLogic.FoldForSearch("ước mơ, ẹo, ấ, ề, Ộ"),
                    "horns, circumflexes and stacked tones");
                T.Equal("ca mau 2026!", EditorLogic.FoldForSearch("Cà Mau 2026!"),
                    "spaces and punctuation stay, so the caller decides what a word is");
                T.Equal("", EditorLogic.FoldForSearch(null), "null is empty");
                T.True(EditorLogic.FoldForSearch("Sổ tay đường bộ")
                        .Contains(EditorLogic.FoldForSearch("DUONG BO")),
                    "which is the whole point: a toneless query finds the note");
            });

            // --------------------------------------------------------------
            // session.xml
            // --------------------------------------------------------------

            T.Test("editor: a session file with two views, entities and missing attributes", delegate
            {
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" ?>\n" +
                    "<NotepadPlus>\n" +
                    "    <Session activeView=\"0\">\n" +
                    "        <View visible=\"0\">\n" +
                    "            <File firstVisibleLine=\"0\" xOffset=\"0\" filename=\"new 1\" lang=\"Normal Text\" " +
                    "backupFilePath=\"" + BackupDir + "\\new 1@2026-12-20_093000\" tabColourId=\"-1\" />\n" +
                    "            <File filename=\"C:\\notes\\kế hoạch &amp; số liệu.txt\" lang=\"Normal Text\" />\n" +
                    "            <File firstVisibleLine=\"12\" />\n" +
                    "            <File filename=\"giá &lt; 5 &gt; 3 &quot;chốt&quot; &apos;ok&apos; &#272;&#x1B0;&#7901;ng\" " +
                    "backupFilePath=\"" + BackupDir + "\\la@2026\" />\n" +
                    "        </View>\n" +
                    "        <View visible=\"1\">\n" +
                    "            <File filename=\"new 1\" backupFilePath=\"" + BackupDir + "\\new 1@2026-12-20_101500\" />\n" +
                    "        </View>\n" +
                    "    </Session>\n" +
                    "</NotepadPlus>\n";

                List<SessionTab> tabs = EditorLogic.ParseSessionXml(xml);
                T.Equal(5, tabs.Count, "every File row, in file order");
                T.Equal("new 1", tabs[0].FileName, "first tab");
                T.Equal(0, tabs[0].View, "the first View in the file is view 0");
                T.Equal(0, tabs[0].Index, "and it is first in that view");
                T.Equal("Normal Text", tabs[0].Lang, "language");
                T.Equal(BackupDir + "\\new 1@2026-12-20_093000", tabs[0].BackupFilePath, "the explicit backup path");
                T.Equal("C:\\notes\\kế hoạch & số liệu.txt", tabs[1].FileName, "&amp; decodes");
                T.True(tabs[1].BackupFilePath == null, "a missing attribute is null, not a guess");
                T.True(tabs[2].FileName == null && tabs[2].Lang == null, "a row with almost nothing still parses");
                T.Equal(2, tabs[2].Index, "and it keeps its place in the numbering");
                T.Equal("giá < 5 > 3 \"chốt\" 'ok' Đường", tabs[3].FileName,
                    "named, decimal and hex entities all decode");
                T.Equal(1, tabs[4].View, "the second View is view 1");
                T.Equal(0, tabs[4].Index, "numbering restarts inside a view");
                T.Equal("new 1", tabs[4].FileName, "the same name in the other view is a different tab");

                // One pass, so text that was written as an entity stays text.
                List<SessionTab> literal = EditorLogic.ParseSessionXml(
                    "<Session><View><File filename=\"gõ &amp;lt; vào\" /></View></Session>");
                T.Equal("gõ &lt; vào", literal[0].FileName, "&amp;lt; is not a less-than sign");
            });

            T.Test("editor: the older session spelling, and an empty view keeping its number", delegate
            {
                // Notepad++ has written both shapes. The file belongs to
                // another program, so the reader accepts either rather than
                // betting the adoption list on one version.
                List<SessionTab> older = EditorLogic.ParseSessionXml(
                    "<NotepadPlus><Session activeView=\"1\">" +
                    "<mainView activeIndex=\"0\"><File filename=\"new 1\" langName=\"Normal Text\" /></mainView>" +
                    "<subView activeIndex=\"0\"><File filename=\"new 2\" /></subView>" +
                    "</Session></NotepadPlus>");
                T.Equal(2, older.Count, "both views read");
                T.Equal(0, older[0].View, "mainView names its own view");
                T.Equal(1, older[1].View, "and so does subView");
                T.Equal("Normal Text", older[0].Lang, "langName fills in for lang");

                List<SessionTab> emptyFirst = EditorLogic.ParseSessionXml(
                    "<Session><View visible=\"0\" /><View visible=\"1\">" +
                    "<File filename=\"new 1\" /></View></Session>");
                T.Equal(1, emptyFirst.Count, "one tab");
                T.Equal(1, emptyFirst[0].View,
                    "an empty first view still takes number 0, or this tab pairs with the wrong backup");

                List<SessionTab> single = EditorLogic.ParseSessionXml(
                    "<!-- <File filename=\"bẫy\" /> --><Session><View>" +
                    "<File filename='nháy đơn'></File></View><File filename=\"ngoài view\" /></Session>");
                T.Equal(1, single.Count, "a comment is not a tab, and neither is a File outside any view");
                T.Equal("nháy đơn", single[0].FileName, "single quotes and a separate closing tag");
            });

            T.Test("editor: a damaged session file reads as no session at all", delegate
            {
                // Half a file, caught while Notepad++ was rewriting it, would
                // pair some tabs and orphan the rest for no visible reason.
                // Nothing at all leaves every backup in plain sight.
                string[] damaged =
                {
                    null, "", "   ", "không phải XML",
                    "<Session><View><File filename=\"new 1\" />",
                    "<Session><View><File filename=\"new 1\" /></Session></View>",
                    "<Session><View><File filename=new /></View></Session>",
                    "<Session><View><File filename=\"new 1\"",
                    "</Session>",
                    "<Session><View>3 < 5</View></Session>",
                };
                foreach (string xml in damaged)
                    T.Equal(0, EditorLogic.ParseSessionXml(xml).Count,
                        "damaged input gives an empty list and never throws: " + (xml ?? "null"));
            });

            // --------------------------------------------------------------
            // Adoption
            // --------------------------------------------------------------

            T.Test("adoption prompt: first sign-in asks, later stays quiet, new tabs ask again", delegate
            {
                var first = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0) },
                    new List<SessionTab> { Row("new 1", 0, 0, BackupDir + "\\new 1@2026") },
                    new List<BackupFileInfo> { Backup("new 1@2026") });
                var decided = new HashSet<string>();
                var deferred = new HashSet<string>();

                // First sign-in with old tabs: the dialog opens by itself.
                T.Equal(1, EditorLogic.AdoptionToPrompt(first, decided, deferred).Count,
                    "undecided old tabs prompt after sign-in");
                T.Equal(1, EditorLogic.AdoptionUndecidedCount(first, decided), "panel count");

                // "Later" is remembered: no nagging at the next start.
                deferred.Add(EditorLogic.AdoptionDecisionKey(first[0]));
                T.Equal(0, EditorLogic.AdoptionToPrompt(first, decided, deferred).Count,
                    "deferred stays quiet");
                T.Equal(1, EditorLogic.AdoptionUndecidedCount(first, decided),
                    "but the panel still counts it as waiting");

                // A new old tab appears: only the undecided part is offered,
                // which includes the deferred one the user can now settle too.
                var later = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0), Live(12, "new 2", 0, 1) },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@2026"),
                        Row("new 2", 0, 1, BackupDir + "\\new 2@2026"),
                    },
                    new List<BackupFileInfo> { Backup("new 1@2026"), Backup("new 2@2026") });
                T.Equal(2, EditorLogic.AdoptionToPrompt(later, decided, deferred).Count,
                    "a fresh candidate reopens the question");

                // Decided, adopted or deliberately skipped: never again.
                foreach (AdoptionCandidate candidate in later)
                    decided.Add(EditorLogic.AdoptionDecisionKey(candidate));
                T.Equal(0, EditorLogic.AdoptionToPrompt(later, decided, deferred).Count,
                    "decided never prompts again");
                T.Equal(0, EditorLogic.AdoptionUndecidedCount(later, decided), "nothing waiting");

                // The decision key survives a restart: a new buffer id for
                // the same backup file is the same candidate.
                var restarted = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(99, "new 1", 0, 0) },
                    new List<SessionTab> { Row("new 1", 0, 0, BackupDir + "\\new 1@2026") },
                    new List<BackupFileInfo> { Backup("new 1@2026") });
                T.Equal(EditorLogic.AdoptionDecisionKey(first[0]),
                    EditorLogic.AdoptionDecisionKey(restarted[0]),
                    "same backup file, same decision");
            });

            T.Test("adoption outcome: a failed save stays waiting, a skip does not", delegate
            {
                // The mixed case from review: one chosen tab fails to save,
                // one lands, and a third was deferred earlier. Two tabs are
                // still waiting afterwards, not zero.
                var candidates = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo>
                    {
                        Live(11, "new 1", 0, 0), Live(12, "new 2", 0, 1),
                        Live(13, "new 3", 0, 2),
                    },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@2026"),
                        Row("new 2", 0, 1, BackupDir + "\\new 2@2026"),
                        Row("new 3", 0, 2, BackupDir + "\\new 3@2026"),
                    },
                    new List<BackupFileInfo>
                    {
                        Backup("new 1@2026"), Backup("new 2@2026"), Backup("new 3@2026"),
                    });
                T.Equal(3, candidates.Count, "three candidates");
                var decided = new HashSet<string>();
                var deferred = new HashSet<string>
                {
                    EditorLogic.AdoptionDecisionKey(candidates[2]),
                };

                EditorLogic.RecordAdoptionOutcome(candidates[0], true, false,
                    decided, deferred);   // chosen, save failed
                EditorLogic.RecordAdoptionOutcome(candidates[1], true, true,
                    decided, deferred);   // chosen, note landed

                T.Equal(2, EditorLogic.AdoptionUndecidedCount(candidates, decided),
                    "failed plus deferred are still waiting");
                T.True(!decided.Contains(EditorLogic.AdoptionDecisionKey(candidates[0])),
                    "the failed tab was not marked decided");
                T.True(!deferred.Contains(EditorLogic.AdoptionDecisionKey(candidates[0])),
                    "nor deferred, so it is offered again");

                // After a restart the same backup files are the same
                // candidates, and the failed one reopens the dialog.
                var restarted = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo>
                    {
                        Live(91, "new 1", 0, 0), Live(92, "new 2", 0, 1),
                        Live(93, "new 3", 0, 2),
                    },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@2026"),
                        Row("new 2", 0, 1, BackupDir + "\\new 2@2026"),
                        Row("new 3", 0, 2, BackupDir + "\\new 3@2026"),
                    },
                    new List<BackupFileInfo>
                    {
                        Backup("new 1@2026"), Backup("new 2@2026"), Backup("new 3@2026"),
                    });
                var offered = EditorLogic.AdoptionToPrompt(restarted,
                    new HashSet<string>(decided), new HashSet<string>(deferred));
                T.Equal(2, offered.Count, "restart offers the failed and deferred tabs");
                T.Equal(2, EditorLogic.AdoptionUndecidedCount(restarted, decided),
                    "and the panel count agrees");

                // Deliberately leaving a tab unticked is a decision: it is
                // not offered again.
                EditorLogic.RecordAdoptionOutcome(restarted[0], false, false,
                    decided, deferred);
                EditorLogic.RecordAdoptionOutcome(restarted[2], false, false,
                    decided, deferred);
                T.Equal(0, EditorLogic.AdoptionUndecidedCount(restarted, decided),
                    "skipped tabs stop waiting");
                T.Equal(0, EditorLogic.AdoptionToPrompt(restarted, decided, deferred).Count,
                    "and never prompt again");
            });

            T.Test("adoption: a tab the session can name joins its backup and starts ticked", delegate
            {
                var list = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0) },
                    new List<SessionTab> { Row("new 1", 0, 0, BackupDir + "\\new 1@2026-12-20_093000") },
                    new List<BackupFileInfo> { Backup("new 1@2026-12-20_093000") });

                T.Equal(1, list.Count, "one candidate, not a tab and a file separately");
                AdoptionCandidate candidate = list[0];
                T.Equal("live:11", candidate.Key, "stable key");
                T.Equal(EditorLogic.GroupLiveWithBackup, candidate.Group, "group");
                T.True(candidate.DefaultSelected, "the one shape that starts ticked");
                T.True(candidate.HasLiveTab, "live");
                T.Equal(BackupDir + "\\new 1@2026-12-20_093000", candidate.BackupPath, "the file on disk");
                T.Equal(120L, candidate.Bytes, "the live length wins over the backup's size");
                T.Equal("dòng đầu của tab 11", candidate.Preview, "and so does the live preview");
                T.True(candidate.BackupModifiedUtc.HasValue, "with the backup's date beside it");
                T.Equal(0, candidate.View, "view");

                // The session may spell the same path differently. Windows
                // does not care, so neither does this.
                var respelled = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0) },
                    new List<SessionTab> { Row("new 1", 0, 0, BackupDir.ToLowerInvariant().Replace('\\', '/') + "/NEW 1@2026") },
                    new List<BackupFileInfo> { Backup("new 1@2026") });
                T.Equal(EditorLogic.GroupLiveWithBackup, respelled[0].Group, "case and slashes are not a different file");
                T.Equal(BackupDir + "\\new 1@2026", respelled[0].BackupPath,
                    "and the candidate carries the path as it exists");
            });

            T.Test("adoption: new 1 in both views pairs by view", delegate
            {
                var list = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0), Live(22, "new 1", 1, 0) },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@chinh"),
                        Row("new 1", 1, 0, BackupDir + "\\new 1@phu"),
                    },
                    new List<BackupFileInfo> { Backup("new 1@chinh"), Backup("new 1@phu") });

                T.Equal(2, list.Count, "two tabs, two backups, two candidates");
                T.Equal(BackupDir + "\\new 1@chinh", Find(list, "live:11").BackupPath, "main view keeps its own");
                T.Equal(BackupDir + "\\new 1@phu", Find(list, "live:22").BackupPath, "and the second view its own");
                NothingTwice(list, "both views");
            });

            T.Test("adoption: the same name twice in one view pairs with nothing", delegate
            {
                // The case the whole file is strict for. A name is not an
                // identity, and picking the first match would fill one of
                // these tabs with the other one's backup while looking
                // completely successful.
                var list = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0), Live(22, "new 1", 0, 1) },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@a"),
                        Row("new 1", 0, 1, BackupDir + "\\new 1@b"),
                    },
                    new List<BackupFileInfo> { Backup("new 1@a"), Backup("new 1@b") });

                T.Equal(4, list.Count, "both tabs and both backups, all visible");
                foreach (AdoptionCandidate candidate in list)
                {
                    T.False(candidate.DefaultSelected, "nothing ambiguous starts ticked: " + candidate.Key);
                    if (candidate.HasLiveTab)
                        T.Equal(EditorLogic.GroupLiveWithoutBackup, candidate.Group, "the tab stands alone");
                    else
                        T.Equal(EditorLogic.GroupOrphanBackup, candidate.Group, "and the backup is an orphan to look at");
                }
                NothingTwice(list, "duplicate names");

                // Ambiguity on either side is enough. One live tab against two
                // session rows is no more knowable than the reverse.
                var oneTab = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0) },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@a"),
                        Row("new 1", 0, 1, BackupDir + "\\new 1@b"),
                    },
                    new List<BackupFileInfo> { Backup("new 1@a"), Backup("new 1@b") });
                T.Equal(3, oneTab.Count, "one tab, two orphan backups");
                T.Equal(EditorLogic.GroupLiveWithoutBackup, Find(oneTab, "live:11").Group, "unpaired");
            });

            T.Test("adoption: a buffer nobody is looking at is not offered", delegate
            {
                // Real journals show buffers outliving the tab the user closed,
                // sitting in a view that is not on screen.
                LiveTabInfo hidden = Live(33, "new 3", 1, 0);
                hidden.Visible = false;
                var list = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0), hidden },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@a"),
                        Row("new 3", 1, 0, BackupDir + "\\new 3@a"),
                    },
                    new List<BackupFileInfo> { Backup("new 1@a"), Backup("new 3@a") });

                T.Equal(2, list.Count, "the hidden buffer is not a candidate");
                T.Equal(EditorLogic.GroupLiveWithBackup, Find(list, "live:11").Group, "the visible tab still pairs");
                AdoptionCandidate orphan = list[1];
                T.Equal(EditorLogic.GroupOrphanBackup, orphan.Group,
                    "its backup stays on the list, because the writing in it may still matter");
                T.Equal("new 3@a", orphan.TabName, "named after the file, which is all that is known");
                T.Equal(-1, orphan.View, "an orphan belongs to no view");
                T.Equal(0L, orphan.BufferId, "and to no buffer");
                T.False(orphan.HasLiveTab, "no live tab");

                // A hidden buffer sharing a name and view still counts against
                // uniqueness, because the session row might be its row.
                LiveTabInfo shadow = Live(44, "new 1", 0, 5);
                shadow.Visible = false;
                var shadowed = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0), shadow },
                    new List<SessionTab> { Row("new 1", 0, 0, BackupDir + "\\new 1@a") },
                    new List<BackupFileInfo> { Backup("new 1@a") });
                T.Equal(EditorLogic.GroupLiveWithoutBackup, Find(shadowed, "live:11").Group,
                    "a row that might belong to the hidden buffer is not claimed");
            });

            T.Test("adoption: a backup is claimed through its recorded path, never its name", delegate
            {
                // Notepad++ names backups after tabs, with a timestamp. Working
                // that name back out here would be a guess wearing a pattern's
                // clothes, and it would be wrong exactly when two tabs shared
                // a name - which is when it matters.
                var noPath = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0) },
                    new List<SessionTab> { Row("new 1", 0, 0, null) },
                    new List<BackupFileInfo> { Backup("new 1@2026-12-20_093000") });
                T.Equal(2, noPath.Count, "an obviously matching name is still not a pairing");
                T.Equal(EditorLogic.GroupLiveWithoutBackup, Find(noPath, "live:11").Group, "the tab alone");
                T.Equal(EditorLogic.GroupOrphanBackup, noPath[1].Group, "the file alone");
                T.False(noPath[0].DefaultSelected || noPath[1].DefaultSelected, "neither ticked for the user");

                var gone = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0) },
                    new List<SessionTab> { Row("new 1", 0, 0, BackupDir + "\\da-bi-xoa") },
                    new List<BackupFileInfo> { Backup("con-lai@2026") });
                T.Equal(EditorLogic.GroupLiveWithoutBackup, Find(gone, "live:11").Group,
                    "a recorded path to a file that is not there claims nothing");
                T.True(Find(gone, "live:11").BackupPath == null, "and does not point at the missing file");
                T.Equal(2, gone.Count, "the unrelated backup is an orphan");

                // Two paired rows wanting one file: neither gets it. Whichever
                // tab happened to come first is not evidence.
                var contested = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo> { Live(11, "new 1", 0, 0), Live(22, "new 1", 1, 0) },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\chung@2026"),
                        Row("new 1", 1, 0, BackupDir + "\\chung@2026"),
                    },
                    new List<BackupFileInfo> { Backup("chung@2026") });
                T.Equal(3, contested.Count, "two tabs and the contested file");
                T.Equal(EditorLogic.GroupLiveWithoutBackup, Find(contested, "live:11").Group, "not the first");
                T.Equal(EditorLogic.GroupLiveWithoutBackup, Find(contested, "live:22").Group, "and not the second");
                NothingTwice(contested, "contested backup");
            });

            T.Test("adoption: files with a home, cloned buffers, and what is not known", delegate
            {
                LiveTabInfo unknownLength = Live(55, "new 5", 0, 2);
                unknownLength.Length = -1;
                unknownLength.Preview = null;
                LiveTabInfo alone = Live(66, "new 6", 0, 3);
                alone.Length = -1;
                alone.Preview = "";

                var list = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo>
                    {
                        Live(11, @"C:\notes\da-co-file.txt", 0, 0),
                        Live(22, "new 2", 0, 1),
                        Live(22, "new 2", 1, 0),          // one buffer, cloned into both views
                        unknownLength, alone,
                    },
                    new List<SessionTab>
                    {
                        Row(@"C:\notes\da-co-file.txt", 0, 0, BackupDir + "\\da-co-file@2026"),
                        Row("new 2", 0, 1, BackupDir + "\\new 2@a"),
                        Row("new 5", 0, 2, BackupDir + "\\new 5@a"),
                    },
                    new List<BackupFileInfo>
                    {
                        Backup("da-co-file@2026"), Backup("new 2@a"), Backup("new 5@a"),
                        Backup("new 5@a"),                 // the scan listed it twice
                    });

                foreach (AdoptionCandidate candidate in list)
                    T.False(candidate.BufferId == 11, "a tab with a real file already has a home");
                T.Equal(EditorLogic.GroupOrphanBackup,
                    Find(list, "backup:" + BackupDir + "\\da-co-file@2026").Group,
                    "though its backup is still offered, since nobody claimed it");
                T.Equal(0, Find(list, "live:22").View, "a cloned buffer is one candidate, from its lowest view");
                T.Equal(EditorLogic.GroupLiveWithBackup, Find(list, "live:22").Group, "and it still pairs there");

                AdoptionCandidate measured = Find(list, "live:55");
                T.Equal(118L, measured.Bytes, "an unknown live length falls back to the backup's size");
                T.Equal("dòng đầu trong new 5@a", measured.Preview, "and an absent preview to the backup's");
                T.Equal(-1L, Find(list, "live:66").Bytes,
                    "with neither, the size is not known rather than zero");
                T.Equal("", Find(list, "live:66").Preview, "and the preview is empty, never null");
                NothingTwice(list, "mixed scan");

                T.Equal(0, EditorLogic.BuildAdoptionCandidates(null, null, null).Count,
                    "an empty scan is an empty list");
                var onlyBackups = EditorLogic.BuildAdoptionCandidates(null, null,
                    new List<BackupFileInfo> { Backup("b@2026"), Backup("a@2026") });
                T.Equal("a@2026", onlyBackups[0].TabName, "orphans come back by name, so the list is steady");
            });

            T.Test("adoption: groups arrive together, in tab order", delegate
            {
                var list = EditorLogic.BuildAdoptionCandidates(
                    new List<LiveTabInfo>
                    {
                        Live(33, "new 3", 0, 2), Live(11, "new 1", 0, 0), Live(22, "new 2", 1, 0),
                    },
                    new List<SessionTab>
                    {
                        Row("new 1", 0, 0, BackupDir + "\\new 1@a"),
                        Row("new 2", 1, 0, BackupDir + "\\new 2@a"),
                    },
                    new List<BackupFileInfo> { Backup("mo-coi@2026"), Backup("new 1@a"), Backup("new 2@a") });

                T.Equal("live:11, live:22, live:33, backup:" + BackupDir + "\\mo-coi@2026", Keys(list),
                    "live with backup, live without, then orphans");
            });

            // --------------------------------------------------------------
            // A deletion that waits for its tab
            // --------------------------------------------------------------

            T.Test("deferred delete: an open tab keeps its file until the user is looking at it", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("defer-a", remote);
                var b = new Machine("defer-b", remote);
                a.Options.MachineName = "máy cơ quan";
                b.Options.MachineName = "máy ở nhà";
                string id = a.Create("ghi chú sẽ bị xóa\nnội dung đáng giữ").NoteId;
                a.Sync(); b.Sync();

                a.Engine.DeleteNote(id);
                a.Sync();
                b.Options.ShouldDeferApply = delegate(string noteId) { return noteId == id; };
                SyncReport report = b.Sync();

                T.Equal("ghi chú sẽ bị xóa\nnội dung đáng giữ", b.NoteText(id),
                    "the file behind the open tab did not move");
                T.Equal(Codes.StatePendingApply, b.State(id).SyncState, "waiting, and visible as waiting");
                T.True(File.Exists(b.Local.PendingPath(id)), "the tombstone envelope is in pending/");
                T.Equal(0, report.DeletedApplied, "no deletion has been applied yet");
                T.Equal("pending-apply", report.Outcomes[0].Action, "the run says so");
                T.Equal("deleted-on-other-machine", report.Outcomes[0].Reason, "with the reason");
                T.False(File.Exists(b.Local.TrashPath(b.State(id))), "and nothing is in the trash");

                T.Equal("ok", b.Engine.ApplyPending(id), "the tab came to the front");
                T.True(b.Content(id) == null, "now the note has left notes/");
                T.True(File.Exists(b.Local.TrashPath(b.State(id))), "into the trash, not into nothing");
                T.Equal("ghi chú sẽ bị xóa\nnội dung đáng giữ",
                    File.ReadAllText(b.Local.TrashPath(b.State(id))), "whole");
                T.True(b.Local.HistoryFiles(id).Count >= 1, "with a snapshot besides");
                NoteState state = b.State(id);
                T.Equal(Codes.StateDeleted, state.SyncState, "deleted");
                T.True(state.DeletedLocally && state.InTrash, "recorded as a deletion, not a missing file");
                T.Equal(Codes.KindDelete, state.BaseKind, "the base is the tombstone");
                T.False(File.Exists(b.Local.PendingPath(id)), "and pending/ is clear");
                T.Equal("máy cơ quan", state.LastMachineName,
                    "the envelope came with it, so the panel can name the machine that deleted it");

                b.Sync();
                T.Equal(Codes.StateDeleted, b.State(id).SyncState, "a later run agrees and does nothing more");
            });

            T.Test("deferred delete: typing while it waits turns it into a conflict", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("defer-edit-a", remote);
                var b = new Machine("defer-edit-b", remote);
                string id = a.Create("gốc").NoteId;
                a.Sync(); b.Sync();
                a.Engine.DeleteNote(id);
                a.Sync();
                b.Options.ShouldDeferApply = delegate(string noteId) { return noteId == id; };
                b.Sync();

                b.Edit(id, "B đang viết dở, đừng xóa");
                T.Equal("local-changed-meanwhile", b.Engine.ApplyPending(id),
                    "a waiting deletion does not swallow fresh typing");
                T.Equal("B đang viết dở, đừng xóa", b.NoteText(id), "the writing is still in front of the user");
                T.True(File.Exists(b.Local.PendingPath(id)), "and the tombstone is still waiting, not discarded");

                SyncReport report = b.Sync();
                T.Equal(1, report.Conflicts, "the next run names it a conflict");
                T.Equal(Codes.StateConflict, b.State(id).SyncState, "edit against delete");
                T.Equal("B đang viết dở, đừng xóa", b.NoteText(id), "with the local content untouched");

                T.Equal("ok", b.Engine.ResolveKeepMine(id), "the user keeps the writing");
                b.Sync(); a.Sync();
                T.Equal("B đang viết dở, đừng xóa", a.NoteText(id), "and it reaches A");
            });

            T.Test("deferred delete: emptying the file is a change, not consent", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("defer-empty-a", remote);
                var b = new Machine("defer-empty-b", remote);
                string id = a.Create("có chữ").NoteId;
                a.Sync(); b.Sync();
                a.Engine.DeleteNote(id);
                a.Sync();
                b.Options.ShouldDeferApply = delegate(string noteId) { return noteId == id; };
                b.Sync();

                // An empty file hashes exactly like a tombstone's empty
                // content. The content path may read that as agreement; the
                // deletion path must not.
                b.Edit(id, "");
                T.Equal("local-changed-meanwhile", b.Engine.ApplyPending(id), "still a local change");
                T.True(b.Content(id) != null, "the file is where the user left it");
                T.Equal(1, b.Sync().Conflicts, "and the next run asks");
            });

            T.Test("deferred delete: two tombstones do not merge behind an open tab", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("defer-merge-a", remote);
                var b = new Machine("defer-merge-b", remote);
                string id = a.Create("hai máy cùng xóa").NoteId;
                a.Sync(); b.Sync();
                string baseRevision = b.State(id).BaseRevisionId;

                a.Engine.DeleteNote(id);
                a.Sync();
                // A second tombstone for the same base, as a third machine that
                // had not seen A's would write. Planted directly, because a
                // real second machine would merge the pair in the same run
                // that pushed it, before B ever got a look.
                var header = new RevisionHeader
                {
                    Kind = Codes.KindDelete, NoteId = id, Title = "hai máy cùng xóa",
                    RevisionId = CoreUtil.NewId(),
                    ParentRevisionIds = new List<string> { baseRevision },
                    CreatedByMachine = CoreUtil.NewId(), ModifiedByMachine = CoreUtil.NewId(),
                    ModifiedByName = "máy thứ ba", ModifiedAtUtc = "2026-12-21T03:05:00Z",
                };
                byte[] envelope = Envelope.Encode(header, new byte[0]);
                remote.AddRawRevision(header.ToIndex(null, envelope.Length), envelope);
                int revisions = remote.RevisionCount;

                b.Options.ShouldDeferApply = delegate(string noteId) { return noteId == id; };
                SyncReport report = b.Sync();
                T.Equal("hai máy cùng xóa", b.NoteText(id), "the open tab keeps its file");
                T.Equal(Codes.StatePendingApply, b.State(id).SyncState, "waiting");
                T.Equal(revisions, remote.RevisionCount,
                    "and no merge revision was pushed for a deletion that has not happened here");
                T.Equal(0, report.Pushed, "nothing pushed at all");

                T.Equal("ok", b.Engine.ApplyPending(id), "the user reaches the tab");
                T.True(b.Content(id) == null, "the note goes");
                b.Options.ShouldDeferApply = null;
                b.Sync();
                T.Equal(revisions + 1, remote.RevisionCount, "now the converged tombstones merge");
                T.Equal(Codes.StateDeleted, b.State(id).SyncState, "and the note is simply deleted");
            });

            T.Test("deferred delete: a damaged tombstone goes to review, and a closed tab is unchanged", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("defer-damage-a", remote);
                var b = new Machine("defer-damage-b", remote);
                string id = a.Create("gốc").NoteId;
                a.Sync(); b.Sync();
                a.Engine.DeleteNote(id);
                a.Sync();
                remote.CorruptContentOf(id);
                b.Options.ShouldDeferApply = delegate(string noteId) { return noteId == id; };
                SyncReport report = b.Sync();
                T.Equal("gốc", b.NoteText(id), "a tombstone that cannot be read deletes nothing");
                T.Equal(Codes.StateReview, b.State(id).SyncState, "it goes to review while the run can say so");
                T.False(File.Exists(b.Local.PendingPath(id)), "and no damaged envelope waits in pending/");
                T.True(report.ReviewItems.Count > 0, "with a review item to show");

                // Without an open tab the deletion path is what it always was:
                // applied from the index, no envelope downloaded.
                var plainRemote = new FakeRemoteStore();
                var c = new Machine("plain-delete-c", plainRemote);
                var d = new Machine("plain-delete-d", plainRemote);
                c.Options.MachineName = "máy C";
                string plain = c.Create("xóa thẳng").NoteId;
                c.Sync(); d.Sync();
                c.Clock = new DateTime(2026, 12, 21, 8, 0, 0, DateTimeKind.Utc);
                c.Engine.DeleteNote(plain);
                c.Sync();
                SyncReport applied = d.Sync();
                T.Equal(1, applied.DeletedApplied, "applied at once");
                T.True(File.Exists(d.Local.TrashPath(d.State(plain))), "in the trash");
                T.True(d.State(plain).LastMachineName == null,
                    "the index does not carry a machine, so the panel is not handed the previous editor");
                T.Equal("2026-12-21T08:00:00Z", d.State(plain).LastModifiedAtUtc,
                    "though it does carry when the tombstone was written");
            });

            // --------------------------------------------------------------
            // Whose version this machine is holding
            // --------------------------------------------------------------

            T.Test("last editor: the panel can name the machine behind the version", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("editor-name-a", remote);
                var b = new Machine("editor-name-b", remote);
                a.Options.MachineName = "máy cơ quan";
                b.Options.MachineName = "máy ở nhà";
                a.Clock = new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);
                b.Clock = new DateTime(2026, 12, 21, 13, 30, 0, DateTimeKind.Utc);

                NoteState note = a.Create("viết ở cơ quan");
                T.Equal("máy cơ quan", note.LastMachineName, "born here, so this machine touched it last");
                T.Equal("2026-12-21T03:00:00Z", note.LastModifiedAtUtc, "at the moment it was created");
                a.Sync();
                b.Sync();
                T.Equal("máy cơ quan", b.State(note.NoteId).LastMachineName,
                    "B received A's note and says so, rather than claiming it");
                T.Equal("2026-12-21T03:00:00Z", b.State(note.NoteId).LastModifiedAtUtc, "with A's time");

                b.Edit(note.NoteId, "sửa ở nhà buổi tối");
                b.Sync();
                T.Equal("máy ở nhà", b.State(note.NoteId).LastMachineName, "B edited and pushed, so it is B's");
                T.Equal("2026-12-21T13:30:00Z", b.State(note.NoteId).LastModifiedAtUtc, "when B wrote it");

                a.Sync();
                T.Equal("máy ở nhà", a.State(note.NoteId).LastMachineName,
                    "and A, having pulled it, names B too");

                // Offline counts. The edit happened here whether or not the
                // store has heard, and the queued header carries the time it
                // was written rather than the time the network returned.
                remote.Offline = true;
                a.Clock = new DateTime(2026, 12, 22, 2, 0, 0, DateTimeKind.Utc);
                a.Edit(note.NoteId, "sửa lúc mất mạng");
                a.Sync();
                T.Equal("máy cơ quan", a.State(note.NoteId).LastMachineName, "queued is still written here");
                remote.Offline = false;
                a.Clock = new DateTime(2026, 12, 25, 2, 0, 0, DateTimeKind.Utc);
                a.Sync();
                T.Equal("2026-12-22T02:00:00Z", a.State(note.NoteId).LastModifiedAtUtc,
                    "pushing days later does not rewrite when the note was edited");
            });

            T.Test("last editor: an older state file simply does not know", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("editor-old-a", remote);
                NoteState note = a.Create("ghi chú cũ");

                Dictionary<string, object> json = note.ToJson();
                json.Remove("lastMachineName");
                json.Remove("lastModifiedAtUtc");
                NoteState reread = NoteState.FromJson(json);
                T.True(reread.LastMachineName == null, "no machine is invented for a note that predates the field");
                T.True(reread.LastModifiedAtUtc == null, "and no time either");
                T.Equal(note.NoteId, reread.NoteId, "the rest of the state reads as it always did");

                NoteState roundTrip = NoteState.FromJson(note.ToJson());
                T.Equal(note.LastMachineName, roundTrip.LastMachineName, "and the new fields survive a round trip");
                T.Equal(note.LastModifiedAtUtc, roundTrip.LastModifiedAtUtc, "both of them");
            });
        }

        private static byte[] Join(byte[] first, byte[] second)
        {
            var result = new byte[first.Length + second.Length];
            Array.Copy(first, result, first.Length);
            Array.Copy(second, 0, result, first.Length, second.Length);
            return result;
        }
    }
}
