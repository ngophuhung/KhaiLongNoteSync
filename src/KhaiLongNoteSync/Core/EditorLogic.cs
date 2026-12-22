using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The decisions the editor layer needs, with the editor left out.
    ///
    /// Everything in this file is a pure function over plain data: Windows
    /// paths as strings, note content as bytes, a session file as text, and
    /// the three lists an adoption scan produces. The plugin side talks to
    /// Notepad++ and Scintilla and fills those lists in; the interface draws
    /// whatever comes back. Keeping the judgement here means the awkward
    /// cases - a tab name that exists twice, a backup file nobody claims, an
    /// edit that must not cut a Vietnamese character in half - are tested on
    /// Linux in milliseconds instead of by hand in a real editor, where
    /// nobody would ever think to arrange them.
    ///
    /// One rule runs through the file, the same one the sync engine follows:
    /// a name is not an identity. "new 1" is what Notepad++ calls a tab it
    /// has no file for yet, and it hands that name out again the moment the
    /// old one closes, in either view. So a live tab is paired with a session
    /// row only when the pairing is the only one possible, and a backup file
    /// is claimed only through the explicit path the session recorded for it.
    /// Anything less certain stays visible as its own candidate and the user
    /// decides, because a duplicate the user can see is a small annoyance and
    /// a note quietly filled with somebody else's backup is data loss.
    /// </summary>

    /// <summary>
    /// One contiguous replacement that turns an old buffer into a new one:
    /// delete <see cref="OldLength"/> bytes at <see cref="Start"/>, then
    /// insert <see cref="NewBytes"/> there. Positions are byte offsets,
    /// because that is what Scintilla counts in, and both ends always sit on
    /// UTF-8 character boundaries.
    /// </summary>
    public sealed class MinimalEdit
    {
        public int Start;
        public int OldLength;
        public byte[] NewBytes;

        public bool IsEmpty
        {
            get { return OldLength == 0 && (NewBytes == null || NewBytes.Length == 0); }
        }
    }

    /// <summary>One File row of session.xml. Every attribute is optional there, so every string here may be null.</summary>
    public sealed class SessionTab
    {
        public string FileName;
        public string BackupFilePath;
        /// <summary>0 for the main view, 1 for the second. The order the views appear in the file.</summary>
        public int View;
        /// <summary>Position of the File row inside its own view, counting rows that lack attributes too.</summary>
        public int Index;
        public string Lang;
    }

    /// <summary>One tab the editor can see right now, as the editor layer reports it.</summary>
    public sealed class LiveTabInfo
    {
        public long BufferId;
        /// <summary>A full path for a tab with a file; just the tab name ("new 1") for one without.</summary>
        public string Path;
        public int View;
        public int Index;
        /// <summary>
        /// False for a buffer sitting in a view that is not on screen. Real
        /// journals show such buffers outliving the tab the user closed, so
        /// they are never offered for adoption on their own.
        /// </summary>
        public bool Visible;
        /// <summary>Buffer length in bytes, or -1 when the editor layer did not ask.</summary>
        public long Length = -1;
        public string Preview;
    }

    /// <summary>One file in the Notepad++ backup folder.</summary>
    public sealed class BackupFileInfo
    {
        public string Path;
        public long Bytes;
        public DateTime ModifiedUtc;
        public string Preview;
        public string ContentHash;
    }

    /// <summary>
    /// One row of the adoption list: a live tab, a backup file, or a pair the
    /// core could join with confidence. The interface shows these and the
    /// user ticks what becomes a note.
    /// </summary>
    public sealed class AdoptionCandidate
    {
        /// <summary>Stable within one scan: "live:&lt;bufferId&gt;" or "backup:&lt;normalized path&gt;".</summary>
        public string Key;
        /// <summary>One of the Group constants on <see cref="EditorLogic"/>.</summary>
        public string Group;
        /// <summary>The tab name for a live tab; the backup file's own name for an orphan backup.</summary>
        public string TabName;
        /// <summary>0 when there is no live tab.</summary>
        public long BufferId;
        public bool HasLiveTab;
        /// <summary>The backup file as it exists on disk, or null. Never a name guessed from the tab.</summary>
        public string BackupPath;
        /// <summary>Live length when known, else the backup's size, else -1 for "not known".</summary>
        public long Bytes;
        public string Preview;
        public DateTime? BackupModifiedUtc;
        /// <summary>The live tab's view, or -1 for an orphan backup, which belongs to no view.</summary>
        public int View;
        /// <summary>
        /// True only for a live tab joined to its backup file, the one shape
        /// that is certainly a note the user is looking at. Everything else
        /// starts unticked, so adopting it is a decision rather than a
        /// default nobody noticed.
        /// </summary>
        public bool DefaultSelected;
    }

    public static class EditorLogic
    {
        public const string GroupLiveWithBackup = "live-with-backup";
        public const string GroupOrphanBackup = "orphan-backup";
        public const string GroupLiveWithoutBackup = "live-without-backup";

        /// <summary>
        /// Every newline spelled the one way a WinForms TextBox honours.
        ///
        /// The interface strings are written with "\n", which is what a
        /// Label and a MessageBox both understand. A multiline TextBox does
        /// not: it only breaks lines on "\r\n" and quietly swallows a lone
        /// "\n", so "...\adoption-backups\20261222-110640" and the sentence
        /// after it arrived glued together with no space at all. That is
        /// exactly what a real adoption dialog showed on 2026-12-22. Every
        /// read-only text box therefore runs its body through here, and
        /// note text shown in one keeps its line breaks too, whatever
        /// mixture of endings the note itself carries.
        /// </summary>
        public static string NormalizeNewlinesForTextBox(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var builder = new StringBuilder(text.Length + 16);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r')
                {
                    builder.Append("\r\n");
                    if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                }
                else if (c == '\n') builder.Append("\r\n");
                else builder.Append(c);
            }
            return builder.ToString();
        }

        // ------------------------------------------------------------------
        // Windows paths, as strings
        //
        // System.IO.Path cannot help here. The tests run on Linux, where
        // Path.IsPathRooted(@"C:\notes") is false and the directory
        // separator is '/', and even on Windows Path.GetFullPath resolves a
        // relative path against the current directory, which is exactly the
        // guessing this code must not do. So the rules are spelled out.
        // ------------------------------------------------------------------

        /// <summary>
        /// One spelling for one Windows path, so two spellings can be compared.
        /// Slashes become backslashes, repeated separators collapse (a UNC
        /// path keeps its leading pair), "." and ".." resolve lexically and
        /// clamp at the root, the drive letter goes uppercase, a trailing
        /// separator drops except at a drive root, and each segment loses the
        /// trailing dots and spaces Windows itself ignores - "C:\notes.\x"
        /// really is inside "C:\notes", and a check that misses that is a
        /// check with a hole in it. The "\\?\" long-path prefix is removed.
        /// Case is otherwise preserved; comparisons ignore it separately.
        /// Null or blank becomes the empty string.
        /// </summary>
        public static string NormalizeWindowsPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string text = path.Trim().Replace('/', '\\');
            if (text.Length == 0) return string.Empty;

            // The extended-length prefix names the same file, so it should
            // not make two paths look different.
            if (text.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                text = @"\\" + text.Substring(8);
            else if (text.StartsWith(@"\\?\", StringComparison.Ordinal))
                text = text.Substring(4);

            string root = string.Empty;
            string rest = text;
            bool rooted = false;
            if (text.Length >= 2 && IsDriveLetter(text[0]) && text[1] == ':')
            {
                root = char.ToUpperInvariant(text[0]) + ":";
                rest = text.Substring(2);
                if (rest.StartsWith("\\", StringComparison.Ordinal))
                {
                    rooted = true;
                    root += "\\";
                    rest = rest.TrimStart('\\');
                }
                // Without the separator this is "C:foo", relative to whatever
                // directory drive C: is sitting on. It stays visibly relative.
            }
            else if (text.StartsWith(@"\\", StringComparison.Ordinal))
            {
                rooted = true;
                root = @"\\";
                rest = text.TrimStart('\\');
            }
            else if (text.StartsWith("\\", StringComparison.Ordinal))
            {
                rooted = true;
                root = "\\";
                rest = text.TrimStart('\\');
            }

            var segments = new List<string>();
            foreach (string raw in rest.Split('\\'))
            {
                if (raw.Length == 0 || raw == ".") continue;
                if (raw == "..")
                {
                    if (segments.Count > 0 && segments[segments.Count - 1] != "..")
                        segments.RemoveAt(segments.Count - 1);
                    else if (!rooted)
                        segments.Add("..");
                    // At a root, ".." goes nowhere. C:\..\evil is C:\evil.
                    continue;
                }
                string segment = raw.TrimEnd('.', ' ');
                if (segment.Length == 0) continue;
                segments.Add(segment);
            }

            string joined = string.Join("\\", segments.ToArray());
            if (joined.Length == 0) return root;
            // A drive root already ends in a separator and a UNC root is one;
            // "C:" alone must not grow one, or "C:foo" would read as absolute.
            return root.Length == 0 || root.EndsWith("\\", StringComparison.Ordinal) || root.EndsWith(":", StringComparison.Ordinal)
                ? root + joined
                : root + "\\" + joined;
        }

        private static bool IsDriveLetter(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        /// <summary>
        /// True when the editor is showing a tab with no file behind it.
        /// Notepad++ reports such a tab by its bare name - "new 1", or
        /// whatever the user renamed it to - so the test is not a list of
        /// names, which would break in another interface language, but the
        /// absence of an absolute Windows path. "C:\x", "C:/x" and
        /// "\\server\share\x" are files. Blank, "new 1", "notes\x", "\x"
        /// (rooted, but on which drive?) and "C:x" (relative to drive C:'s
        /// current directory) are not.
        /// </summary>
        public static bool IsUntitledPath(string path)
        {
            string normalized = NormalizeWindowsPath(path);
            if (normalized.Length == 0) return true;
            if (normalized.Length >= 3 && IsDriveLetter(normalized[0]) &&
                normalized[1] == ':' && normalized[2] == '\\')
                return false;
            // A UNC path needs at least a server. "\\" on its own names nothing.
            if (normalized.StartsWith(@"\\", StringComparison.Ordinal) && normalized.Length > 2)
                return false;
            return true;
        }

        /// <summary>
        /// True when <paramref name="path"/> is the directory itself or sits
        /// under it. The comparison runs on normalized paths, ignores case
        /// the way Windows does, and demands a separator at the boundary, so
        /// "C:\notes-evil\x" is not inside "C:\notes" however much a plain
        /// StartsWith would like it to be, and "C:\notes\..\evil" is not
        /// either, because normalization resolved the ".." first.
        /// </summary>
        public static bool IsPathInside(string path, string directory)
        {
            string candidate = NormalizeWindowsPath(path);
            string folder = NormalizeWindowsPath(directory);
            if (candidate.Length == 0 || folder.Length == 0) return false;
            if (string.Equals(candidate, folder, StringComparison.OrdinalIgnoreCase)) return true;
            string prefix = folder.EndsWith("\\", StringComparison.Ordinal) ? folder : folder + "\\";
            return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static string FileNameOf(string path)
        {
            string normalized = NormalizeWindowsPath(path);
            int cut = normalized.LastIndexOf('\\');
            return cut < 0 ? normalized : normalized.Substring(cut + 1);
        }

        // ------------------------------------------------------------------
        // The smallest edit between two buffers
        // ------------------------------------------------------------------

        /// <summary>
        /// The one replacement that turns <paramref name="oldBytes"/> into
        /// <paramref name="newBytes"/>, found by trimming the common prefix
        /// and suffix. This is how remote content lands in an open tab without
        /// replacing the whole buffer, which would throw away the caret, the
        /// scroll position, the folds and the undo history for the sake of a
        /// sentence changed three screens away.
        ///
        /// Both ends then step back to a UTF-8 character boundary. Two
        /// Vietnamese words often share the first byte or two of a character
        /// and differ in the last - "ế" against "ề" - and a byte-exact prefix
        /// would leave the editor holding half a character on each side of
        /// the cut. Stepping back costs a byte or two of edit size and keeps
        /// every intermediate state valid text. Null counts as empty, and
        /// damaged UTF-8 still produces an edit that applies exactly, because
        /// backing off over a run of continuation bytes can only widen it.
        /// </summary>
        public static MinimalEdit ComputeMinimalEdit(byte[] oldBytes, byte[] newBytes)
        {
            oldBytes = oldBytes ?? new byte[0];
            newBytes = newBytes ?? new byte[0];
            int shortest = Math.Min(oldBytes.Length, newBytes.Length);

            int prefix = 0;
            while (prefix < shortest && oldBytes[prefix] == newBytes[prefix]) prefix++;

            int suffix = 0;
            while (suffix < shortest - prefix &&
                   oldBytes[oldBytes.Length - 1 - suffix] == newBytes[newBytes.Length - 1 - suffix])
                suffix++;

            // A cut with a continuation byte (10xxxxxx) right after it is a
            // cut through the middle of a character.
            while (prefix > 0 &&
                   ((prefix < oldBytes.Length && IsContinuation(oldBytes[prefix])) ||
                    (prefix < newBytes.Length && IsContinuation(newBytes[prefix]))))
                prefix--;
            while (suffix > 0 &&
                   (IsContinuation(oldBytes[oldBytes.Length - suffix]) ||
                    IsContinuation(newBytes[newBytes.Length - suffix])))
                suffix--;

            int inserted = newBytes.Length - prefix - suffix;
            var bytes = new byte[inserted];
            if (inserted > 0) Array.Copy(newBytes, prefix, bytes, 0, inserted);
            return new MinimalEdit
            {
                Start = prefix,
                OldLength = oldBytes.Length - prefix - suffix,
                NewBytes = bytes,
            };
        }

        private static bool IsContinuation(byte b)
        {
            return (b & 0xC0) == 0x80;
        }

        /// <summary>
        /// Apply an edit to bytes, the way the editor layer applies it to a
        /// buffer. Positions are clamped to the buffer rather than trusted,
        /// because a tab the user typed in a moment ago may be shorter than
        /// the copy the edit was computed from, and a plugin that throws
        /// inside an editor notification helps nobody.
        /// </summary>
        public static byte[] ApplyMinimalEdit(byte[] oldBytes, MinimalEdit edit)
        {
            oldBytes = oldBytes ?? new byte[0];
            if (edit == null) return (byte[])oldBytes.Clone();
            byte[] inserted = edit.NewBytes ?? new byte[0];
            int start = Math.Max(0, Math.Min(edit.Start, oldBytes.Length));
            int removed = Math.Max(0, Math.Min(edit.OldLength, oldBytes.Length - start));

            var result = new byte[oldBytes.Length - removed + inserted.Length];
            Array.Copy(oldBytes, 0, result, 0, start);
            Array.Copy(inserted, 0, result, start, inserted.Length);
            Array.Copy(oldBytes, start + removed, result, start + inserted.Length,
                oldBytes.Length - start - removed);
            return result;
        }

        // ------------------------------------------------------------------
        // Reading note bytes well enough to show them
        // ------------------------------------------------------------------

        /// <summary>
        /// Decode note bytes for display. UTF-8 is the note encoding, and
        /// damaged sequences become replacement characters instead of an
        /// exception, because a preview of a damaged file is still worth
        /// showing. A byte-order mark is honoured and removed, including the
        /// UTF-16 ones: backup files come from whatever encoding the tab had,
        /// and a row of NULs in the adoption list would tell the user nothing
        /// about a note they are being asked to recognise.
        /// </summary>
        private static string DecodeForDisplay(byte[] content)
        {
            if (content == null || content.Length == 0) return string.Empty;
            if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF)
                return new UTF8Encoding(false, false).GetString(content, 3, content.Length - 3);
            if (content.Length >= 2 && content[0] == 0xFF && content[1] == 0xFE)
                return Encoding.Unicode.GetString(content, 2, content.Length - 2);
            if (content.Length >= 2 && content[0] == 0xFE && content[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(content, 2, content.Length - 2);
            return new UTF8Encoding(false, false).GetString(content);
        }

        /// <summary>
        /// The first line that has anything on it, tidied for a list row:
        /// control characters out, runs of whitespace collapsed to one space,
        /// and anything past <paramref name="maxChars"/> cut there with an
        /// ellipsis, never through a surrogate pair. A line of nothing but
        /// replacement characters is damaged bytes rather than a preview, so
        /// the search moves on to the next line, the same judgement
        /// TitleFromContent makes. Empty content, blank content and a
        /// non-positive limit all give the empty string, never null.
        /// </summary>
        public static string FirstLinePreview(byte[] content, int maxChars)
        {
            if (maxChars <= 0) return string.Empty;
            string text = DecodeForDisplay(content);
            foreach (string raw in text.Split('\n'))
            {
                var sb = new StringBuilder(raw.Length);
                bool spacePending = false;
                foreach (char c in raw)
                {
                    if (char.IsWhiteSpace(c) || c == '\uFEFF')
                    {
                        spacePending = sb.Length > 0;
                        continue;
                    }
                    if (char.IsControl(c)) continue;
                    if (spacePending) { sb.Append(' '); spacePending = false; }
                    sb.Append(c);
                }
                string line = sb.ToString();
                if (line.Length == 0 || line.Trim('\uFFFD', ' ').Length == 0) continue;
                if (line.Length <= maxChars) return line;
                int cut = maxChars;
                if (char.IsHighSurrogate(line[cut - 1])) cut--;
                return line.Substring(0, cut).TrimEnd() + "\u2026";
            }
            return string.Empty;
        }

        /// <summary>
        /// True when there is something in here worth turning into a note. A
        /// fresh tab the user leaned on the space bar in should not become a
        /// note on every machine, so whitespace, a lone byte-order mark and
        /// control characters do not count. Replacement characters do: they
        /// mean bytes somebody wrote, even if this code cannot read them.
        /// This judges new tabs only. Adoption never asks it, because there
        /// the user is looking at the list and choosing.
        /// </summary>
        public static bool HasMeaningfulContent(byte[] content)
        {
            foreach (char c in DecodeForDisplay(content))
                if (!char.IsWhiteSpace(c) && !char.IsControl(c) && c != '\uFEFF')
                    return true;
            return false;
        }

        /// <summary>
        /// Fold text for search, so "ghi chu" finds "Ghi chú" and "duong"
        /// finds "Đường". Decomposition plus dropping the combining marks
        /// handles the tones and the circumflexes and horns; đ needs its own
        /// line because Unicode does not decompose it, which is the detail
        /// every quick version of this function gets wrong. Case folds too.
        /// Spaces and punctuation stay as they are, so the caller decides what
        /// a word is. Null becomes the empty string.
        /// </summary>
        public static string FoldForSearch(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string decomposed = text.Replace('\u0111', 'd').Replace('\u0110', 'D')
                .Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            return sb.ToString().ToLowerInvariant();
        }

        // ------------------------------------------------------------------
        // session.xml
        //
        // Hand-parsed on purpose. The plugin references no XML assembly, and
        // pulling one in to read three attributes out of a file another
        // program writes would be a poor trade. The parser below is small but
        // it is not casual: it checks that tags nest and close, that every
        // '<' begins a real tag, and that attributes are quoted, and it
        // returns nothing at all when the file fails those checks. Half a
        // session file, caught while Notepad++ was rewriting it, would pair
        // some tabs with backups and orphan the rest for no reason the user
        // could see; an empty result simply leaves every backup an orphan in
        // plain sight, which is honest and recoverable.
        // ------------------------------------------------------------------

        private static readonly Regex TagPattern = new Regex(
            @"<\?[^>]*\?>" +                                        // <?xml ... ?>
            @"|<!DOCTYPE(?:[^>""']|""[^""]*""|'[^']*')*>" +
            @"|<(/?)([A-Za-z_][A-Za-z0-9_.:-]*)((?:[^>""']|""[^""]*""|'[^']*')*?)(/?)>",
            RegexOptions.Compiled);

        private static readonly Regex AttributePattern = new Regex(
            @"([A-Za-z_][A-Za-z0-9_.:-]*)\s*=\s*(?:""([^""]*)""|'([^']*)')",
            RegexOptions.Compiled);

        private static readonly Regex CommentPattern = new Regex(
            @"<!--.*?-->|<!\[CDATA\[.*?\]\]>", RegexOptions.Compiled | RegexOptions.Singleline);

        private static readonly Regex EntityPattern = new Regex(
            @"&(#x[0-9A-Fa-f]+|#[0-9]+|amp|lt|gt|quot|apos);", RegexOptions.Compiled);

        /// <summary>
        /// Read the tabs out of a Notepad++ session file.
        ///
        /// Two spellings of the same structure are accepted, because both are
        /// in the wild and the file is another program's to change:
        /// <c>&lt;View visible="0"&gt;...&lt;/View&gt;&lt;View visible="1"&gt;</c>,
        /// where the order in the file is the view number, and the older
        /// <c>&lt;mainView&gt;</c> / <c>&lt;subView&gt;</c> pair, which name
        /// their views outright. An empty self-closing view still takes its
        /// number, or every tab after it would shift into the wrong view and
        /// pair with the wrong backup.
        ///
        /// Every File attribute is optional; a row without a filename keeps
        /// its place in the numbering and carries nulls. Entities decode,
        /// numeric ones included, in one pass so "&amp;amp;lt;" stays the
        /// literal text it was written as. Files outside any view are
        /// ignored, since a view is half of what identifies a tab here. Null,
        /// empty and damaged input all give an empty list; this never throws,
        /// because the caller is opening a dialog, not validating a document.
        /// </summary>
        public static List<SessionTab> ParseSessionXml(string xml)
        {
            var tabs = new List<SessionTab>();
            if (string.IsNullOrEmpty(xml)) return tabs;
            try
            {
                string text = CommentPattern.Replace(xml, string.Empty);
                var open = new List<string>();
                var countInView = new Dictionary<int, int>();
                int viewCounter = 0;
                int currentView = -1;
                int cursor = 0;

                foreach (Match tag in TagPattern.Matches(text))
                {
                    // A '<' the tag pattern did not consume is not markup this
                    // parser understands, and guessing past it is how a reader
                    // ends up believing a file it never really read.
                    if (text.IndexOf('<', cursor, tag.Index - cursor) >= 0)
                        return new List<SessionTab>();
                    cursor = tag.Index + tag.Length;
                    if (!tag.Groups[2].Success) continue; // declaration or doctype

                    bool closing = tag.Groups[1].Value == "/";
                    string name = tag.Groups[2].Value;
                    string attributes = tag.Groups[3].Value;
                    bool selfClosing = tag.Groups[4].Value == "/";

                    if (closing)
                    {
                        if (open.Count == 0 || open[open.Count - 1] != name ||
                            attributes.Trim().Length > 0)
                            return new List<SessionTab>();
                        open.RemoveAt(open.Count - 1);
                        if (IsViewElement(name)) currentView = -1;
                        continue;
                    }

                    Dictionary<string, string> values;
                    if (!TryParseAttributes(attributes, out values))
                        return new List<SessionTab>();

                    if (IsViewElement(name))
                    {
                        if (currentView >= 0) return new List<SessionTab>(); // views do not nest
                        int view = name == "mainView" ? 0
                                 : name == "subView" ? 1
                                 : viewCounter;
                        if (name == "View") viewCounter++;
                        if (!selfClosing) currentView = view;
                    }
                    else if (name == "File" && currentView >= 0)
                    {
                        int index;
                        countInView.TryGetValue(currentView, out index);
                        countInView[currentView] = index + 1;
                        tabs.Add(new SessionTab
                        {
                            FileName = Attribute(values, "filename"),
                            BackupFilePath = Attribute(values, "backupFilePath"),
                            View = currentView,
                            Index = index,
                            // Older sessions call the language langName.
                            Lang = Attribute(values, "lang") ?? Attribute(values, "langName"),
                        });
                    }

                    if (!selfClosing) open.Add(name);
                }

                if (text.IndexOf('<', cursor) >= 0 || open.Count > 0)
                    return new List<SessionTab>();
                return tabs;
            }
            catch (Exception)
            {
                // The contract is "an empty list", and a session file strange
                // enough to break the parser has earned exactly that.
                return new List<SessionTab>();
            }
        }

        private static bool IsViewElement(string name)
        {
            return name == "View" || name == "mainView" || name == "subView";
        }

        private static string Attribute(Dictionary<string, string> values, string name)
        {
            string value;
            return values.TryGetValue(name, out value) ? value : null;
        }

        /// <summary>Quoted attributes only, and nothing left over. An unquoted value means a file this parser should not trust.</summary>
        private static bool TryParseAttributes(string text, out Dictionary<string, string> values)
        {
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int cursor = 0;
            foreach (Match attribute in AttributePattern.Matches(text))
            {
                if (text.Substring(cursor, attribute.Index - cursor).Trim().Length > 0) return false;
                cursor = attribute.Index + attribute.Length;
                string raw = attribute.Groups[2].Success ? attribute.Groups[2].Value : attribute.Groups[3].Value;
                values[attribute.Groups[1].Value] = DecodeEntities(raw);
            }
            return text.Substring(cursor).Trim().Length == 0;
        }

        private static string DecodeEntities(string text)
        {
            if (text.IndexOf('&') < 0) return text;
            return EntityPattern.Replace(text, delegate(Match match)
            {
                string body = match.Groups[1].Value;
                switch (body)
                {
                    case "amp": return "&";
                    case "lt": return "<";
                    case "gt": return ">";
                    case "quot": return "\"";
                    case "apos": return "'";
                }
                int code;
                bool parsed = body.Length > 1 && body[1] == 'x'
                    ? int.TryParse(body.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)
                    : int.TryParse(body.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out code);
                if (!parsed || code <= 0 || code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF))
                    return match.Value; // not a character; leave the text as written
                return char.ConvertFromUtf32(code);
            });
        }

        // ------------------------------------------------------------------
        // Adoption: which backup belongs to which tab, when that is knowable
        // ------------------------------------------------------------------

        /// <summary>
        /// Join what the editor sees, what the session recorded and what the
        /// backup folder holds into one list the user can tick.
        ///
        /// The pairing rules, and why each one is as strict as it is:
        ///
        ///  - Only a visible tab with no file is a live candidate. A tab with
        ///    a real path already has a home, and a buffer in a view that is
        ///    not on screen is often the remains of a tab the user closed.
        ///  - A tab name is not an identity. A live tab pairs with a session
        ///    row only when (view, name) occurs exactly once among the live
        ///    untitled tabs and exactly once in the session. "new 1" in both
        ///    views pairs cleanly, because the view separates them; "new 1"
        ///    twice in one view pairs with nothing, and both tabs and both
        ///    backups stay on the list for the user to look at. A hidden
        ///    buffer sharing the name and view counts against uniqueness even
        ///    though it is never offered itself, because the session row might
        ///    be its row.
        ///  - A backup file is claimed only through the session's explicit
        ///    backupFilePath, and only when that file is really in the folder.
        ///    Notepad++ names backups after tabs, with a timestamp, and
        ///    reconstructing that name here would be a guess wearing a
        ///    pattern's clothes. Two paired rows pointing at one backup file
        ///    claim neither; the file stays an orphan.
        ///  - One buffer cloned into both views is one candidate, taken from
        ///    its lowest visible view. No backup file and no live tab ever
        ///    appears twice, duplicates in the input included.
        ///
        /// What a wrong pairing would cost is the reason for all of it: the
        /// user ticks a tab they recognise and gets a note filled with a
        /// different tab's backup, and nothing afterwards looks wrong enough
        /// to investigate. An unpaired backup, by contrast, is a row with a
        /// preview and a date, and the user can simply tick it too.
        ///
        /// Groups come back together - live with backup, live without, then
        /// orphan backups - live tabs in view and tab order, orphans by name.
        /// Null lists count as empty.
        /// </summary>
        /// <summary>
        /// A candidate's identity across restarts. Buffer ids die with the
        /// process and tab names repeat, so a candidate with a backup file
        /// is that file, and a live tab without one is its name, size and
        /// first line together. Editing such a tab changes its key and it
        /// may be offered again; that is the safe direction to be wrong in.
        /// </summary>
        public static string AdoptionDecisionKey(AdoptionCandidate candidate)
        {
            if (candidate == null) return "";
            if (!string.IsNullOrEmpty(candidate.BackupPath))
                return "backup:" + NormalizeWindowsPath(candidate.BackupPath).ToLowerInvariant();
            string preview = candidate.Preview ?? "";
            return "live:" + (candidate.TabName ?? "") + "|" + candidate.Bytes + "|" +
                   CoreUtil.ContentHash(System.Text.Encoding.UTF8.GetBytes(preview));
        }

        /// <summary>
        /// When the adoption dialog may open by itself. Decided candidates
        /// (adopted or deliberately left unticked) never prompt again.
        /// Deferred ones stay quiet until a candidate the user has not seen
        /// appears; then only the undecided part is offered.
        /// </summary>
        public static List<AdoptionCandidate> AdoptionToPrompt(
            List<AdoptionCandidate> candidates, ICollection<string> decided,
            ICollection<string> deferred)
        {
            var result = new List<AdoptionCandidate>();
            bool fresh = false;
            foreach (AdoptionCandidate candidate in candidates ?? new List<AdoptionCandidate>())
            {
                string key = AdoptionDecisionKey(candidate);
                if (decided != null && decided.Contains(key)) continue;
                result.Add(candidate);
                if (deferred == null || !deferred.Contains(key)) fresh = true;
            }
            return fresh ? result : new List<AdoptionCandidate>();
        }

        /// <summary>
        /// Record one adoption outcome. A candidate is decided only when the
        /// note really landed, or when the user deliberately left it
        /// unticked. A chosen candidate whose save failed stays undecided
        /// and undeferred, so the panel keeps counting it and the dialog
        /// offers it again after a restart instead of silently dropping it.
        /// </summary>
        public static void RecordAdoptionOutcome(AdoptionCandidate candidate,
            bool chosen, bool succeeded, ICollection<string> decided,
            ICollection<string> deferred)
        {
            string key = AdoptionDecisionKey(candidate);
            if (!chosen || succeeded)
            {
                if (decided != null && !decided.Contains(key)) decided.Add(key);
            }
            else if (decided != null) decided.Remove(key);
            if (deferred != null) deferred.Remove(key);
        }

        public static int AdoptionUndecidedCount(
            List<AdoptionCandidate> candidates, ICollection<string> decided)
        {
            int count = 0;
            foreach (AdoptionCandidate candidate in candidates ?? new List<AdoptionCandidate>())
                if (decided == null || !decided.Contains(AdoptionDecisionKey(candidate))) count++;
            return count;
        }

        public static List<AdoptionCandidate> BuildAdoptionCandidates(
            List<LiveTabInfo> live, List<SessionTab> session, List<BackupFileInfo> backups)
        {
            live = live ?? new List<LiveTabInfo>();
            session = session ?? new List<SessionTab>();
            backups = backups ?? new List<BackupFileInfo>();

            // The backup folder, one entry per file however it was spelled.
            var backupByPath = new Dictionary<string, BackupFileInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (BackupFileInfo backup in backups)
            {
                if (backup == null) continue;
                string normalized = NormalizeWindowsPath(backup.Path);
                if (normalized.Length == 0 || backupByPath.ContainsKey(normalized)) continue;
                backupByPath[normalized] = backup;
            }

            // Live untitled tabs. Uniqueness counts buffers, visible or not;
            // candidacy needs a visible one.
            var untitled = new List<LiveTabInfo>();
            foreach (LiveTabInfo tab in live)
                if (tab != null && IsUntitledPath(tab.Path)) untitled.Add(tab);

            var liveKeys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            for (int i = 0; i < untitled.Count; i++)
            {
                LiveTabInfo tab = untitled[i];
                if (string.IsNullOrEmpty(tab.Path)) continue;
                string key = PairingKey(tab.View, tab.Path);
                HashSet<string> buffers;
                if (!liveKeys.TryGetValue(key, out buffers))
                    liveKeys[key] = buffers = new HashSet<string>(StringComparer.Ordinal);
                // Buffer 0 is no identity at all, so each such tab stands for
                // itself rather than merging with the next one.
                buffers.Add(tab.BufferId != 0
                    ? "buffer:" + tab.BufferId.ToString(CultureInfo.InvariantCulture)
                    : "tab:" + i.ToString(CultureInfo.InvariantCulture));
            }

            var representatives = new List<LiveTabInfo>();
            var seenBuffers = new HashSet<long>();
            var visible = new List<LiveTabInfo>();
            foreach (LiveTabInfo tab in untitled)
                if (tab.Visible) visible.Add(tab);
            visible.Sort(delegate(LiveTabInfo a, LiveTabInfo b)
            {
                int view = a.View.CompareTo(b.View);
                return view != 0 ? view : a.Index.CompareTo(b.Index);
            });
            foreach (LiveTabInfo tab in visible)
            {
                if (tab.BufferId != 0 && !seenBuffers.Add(tab.BufferId)) continue;
                representatives.Add(tab);
            }

            // Session rows by the same key. A row for a real file carries an
            // absolute path as its name, which no untitled tab can collide
            // with, so it needs no special case.
            var sessionKeys = new Dictionary<string, List<SessionTab>>(StringComparer.Ordinal);
            foreach (SessionTab row in session)
            {
                if (row == null || string.IsNullOrEmpty(row.FileName)) continue;
                string key = PairingKey(row.View, row.FileName);
                List<SessionTab> rows;
                if (!sessionKeys.TryGetValue(key, out rows))
                    sessionKeys[key] = rows = new List<SessionTab>();
                rows.Add(row);
            }

            // Pair first, claim backups second, so a backup two rows want can
            // go to neither instead of to whichever tab came first.
            var paired = new Dictionary<LiveTabInfo, SessionTab>();
            var wanted = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (LiveTabInfo tab in representatives)
            {
                if (string.IsNullOrEmpty(tab.Path)) continue;
                string key = PairingKey(tab.View, tab.Path);
                HashSet<string> buffers;
                List<SessionTab> rows;
                if (!liveKeys.TryGetValue(key, out buffers) || buffers.Count != 1) continue;
                if (!sessionKeys.TryGetValue(key, out rows) || rows.Count != 1) continue;
                paired[tab] = rows[0];
                string backupPath = NormalizeWindowsPath(rows[0].BackupFilePath);
                if (backupPath.Length > 0 && backupByPath.ContainsKey(backupPath))
                {
                    int count;
                    wanted.TryGetValue(backupPath, out count);
                    wanted[backupPath] = count + 1;
                }
            }

            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var withBackup = new List<AdoptionCandidate>();
            var withoutBackup = new List<AdoptionCandidate>();
            foreach (LiveTabInfo tab in representatives)
            {
                SessionTab row;
                BackupFileInfo backup = null;
                if (paired.TryGetValue(tab, out row))
                {
                    string backupPath = NormalizeWindowsPath(row.BackupFilePath);
                    int count;
                    if (backupPath.Length > 0 && wanted.TryGetValue(backupPath, out count) && count == 1 &&
                        backupByPath.TryGetValue(backupPath, out backup))
                        claimed.Add(backupPath);
                    else
                        backup = null;
                }

                var candidate = new AdoptionCandidate
                {
                    Key = tab.BufferId != 0
                        ? "live:" + tab.BufferId.ToString(CultureInfo.InvariantCulture)
                        : "live:0:" + tab.View + ":" + tab.Index,
                    Group = backup != null ? GroupLiveWithBackup : GroupLiveWithoutBackup,
                    TabName = tab.Path ?? string.Empty,
                    BufferId = tab.BufferId,
                    HasLiveTab = true,
                    BackupPath = backup == null ? null : backup.Path,
                    Bytes = tab.Length >= 0 ? tab.Length : backup != null ? backup.Bytes : -1,
                    Preview = !string.IsNullOrEmpty(tab.Preview) ? tab.Preview
                            : backup != null ? backup.Preview ?? string.Empty
                            : string.Empty,
                    BackupModifiedUtc = backup == null ? (DateTime?)null : backup.ModifiedUtc,
                    View = tab.View,
                    DefaultSelected = backup != null,
                };
                (backup != null ? withBackup : withoutBackup).Add(candidate);
            }

            var orphans = new List<AdoptionCandidate>();
            foreach (KeyValuePair<string, BackupFileInfo> entry in backupByPath)
            {
                if (claimed.Contains(entry.Key)) continue;
                BackupFileInfo backup = entry.Value;
                orphans.Add(new AdoptionCandidate
                {
                    Key = "backup:" + entry.Key,
                    Group = GroupOrphanBackup,
                    TabName = FileNameOf(backup.Path),
                    BufferId = 0,
                    HasLiveTab = false,
                    BackupPath = backup.Path,
                    Bytes = backup.Bytes,
                    Preview = backup.Preview ?? string.Empty,
                    BackupModifiedUtc = backup.ModifiedUtc,
                    View = -1,
                    DefaultSelected = false,
                });
            }
            orphans.Sort(delegate(AdoptionCandidate a, AdoptionCandidate b)
            {
                int name = string.Compare(a.TabName, b.TabName, StringComparison.OrdinalIgnoreCase);
                return name != 0 ? name : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });

            var result = new List<AdoptionCandidate>();
            result.AddRange(withBackup);
            result.AddRange(withoutBackup);
            result.AddRange(orphans);
            return result;
        }

        /// <summary>
        /// View and name, name compared exactly. The editor and the session
        /// file spell a tab name the same way, and folding case here would
        /// only invent pairings between tabs the user can tell apart.
        /// </summary>
        private static string PairingKey(int view, string name)
        {
            return view.ToString(CultureInfo.InvariantCulture) + "\n" + name;
        }
    }
}
