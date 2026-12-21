using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// Everything this machine keeps on disk, under one root the editor layer
    /// chooses (the plugin configuration folder Notepad++ hands out, never a
    /// guessed %AppData%, because portable installs make that guess wrong).
    ///
    ///   notes/      one plain text file per note, the file the tab opens
    ///   state/      one JSON file per note, so one corrupt file costs one note
    ///   history/    snapshot before every overwrite, without exception
    ///   conflicts/  the version that did not stay in the tab, kept whole
    ///   trash/      deleted notes, waiting out their restore window
    ///   queue/      revision envelopes waiting to be pushed, durable
    ///   pending/    remote content waiting for a tab to be activated
    ///
    /// Notes stay ordinary text files throughout. If the cloud copy vanished
    /// tomorrow, every machine would still hold notes any editor can open, and
    /// that property is worth more than any tidier storage format.
    /// </summary>
    public sealed class LocalStore
    {
        public string Root { get; private set; }
        private readonly CoreOptions _options;

        public LocalStore(string root, CoreOptions options)
        {
            Root = root;
            _options = options ?? new CoreOptions();
            foreach (string dir in new[] { "notes", "state", "history", "conflicts", "trash", "queue", "pending", "logs" })
                Directory.CreateDirectory(Path.Combine(Root, dir));
        }

        public string NotesDir { get { return Path.Combine(Root, "notes"); } }
        public string TrashDir { get { return Path.Combine(Root, "trash"); } }
        public string StateDir { get { return Path.Combine(Root, "state"); } }
        public string QueueDir { get { return Path.Combine(Root, "queue"); } }
        public string PendingDir { get { return Path.Combine(Root, "pending"); } }

        // ------------------------------------------------------------------
        // Atomic writes
        // ------------------------------------------------------------------

        /// <summary>
        /// Write a whole file or none of it. The bytes go to a temporary file in
        /// the same folder, get flushed to the disk itself, and then replace
        /// the target in one filesystem step, so a power cut mid-save leaves
        /// either the old note or the new one and never half of each.
        /// </summary>
        public static void WriteAtomic(string path, byte[] bytes)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            try
            {
                if (File.Exists(path))
                {
                    try { File.Replace(temp, path, null); }
                    catch (PlatformNotSupportedException) { File.Delete(path); File.Move(temp, path); }
                    catch (IOException)
                    {
                        // File.Replace can refuse when the target is held open
                        // oddly on Windows. A delete-and-move is a wider window,
                        // but it beats failing the save outright.
                        if (!File.Exists(temp)) throw;
                        File.Delete(path);
                        File.Move(temp, path);
                    }
                }
                else File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            }
        }

        public static void WriteAtomicText(string path, string text)
        {
            WriteAtomic(path, new UTF8Encoding(false).GetBytes(text));
        }

        // ------------------------------------------------------------------
        // File names
        // ------------------------------------------------------------------

        private static readonly string[] ReservedNames =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>
        /// A Windows-safe file name from a title, plus six characters of the
        /// note id. Vietnamese keeps its diacritics, because NTFS handles them
        /// and the tab is far easier to recognise; the id suffix means two
        /// notes with the same title never fight over one file, and it gives a
        /// way back from a stray file to the note it belonged to.
        /// </summary>
        public static string FileNameFor(string title, string noteId)
        {
            var sb = new StringBuilder();
            foreach (char c in title ?? "")
            {
                if (c < 0x20 || c == 0x7F) continue;
                if ("<>:\"/\\|?*".IndexOf(c) >= 0) { sb.Append(' '); continue; }
                sb.Append(c);
            }
            string name = CollapseWhitespace(sb.ToString()).Trim().TrimEnd('.', ' ');
            if (name.Length > 80) name = name.Substring(0, 80).TrimEnd('.', ' ');
            if (name.Length == 0) name = "note";
            string upper = name.ToUpperInvariant();
            foreach (string reserved in ReservedNames)
                if (upper == reserved) { name = name + "-note"; break; }
            string suffix = (noteId ?? "000000").Length >= 6 ? noteId.Substring(0, 6) : noteId;
            return name + "--" + suffix + ".txt";
        }

        private static string CollapseWhitespace(string text)
        {
            var sb = new StringBuilder();
            bool lastWasSpace = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace) sb.Append(' ');
                    lastWasSpace = true;
                }
                else { sb.Append(c); lastWasSpace = false; }
            }
            return sb.ToString();
        }

        /// <summary>The six id characters a file name carries, or null when it carries none.</summary>
        public static string IdSuffixOf(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            string stem = fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                ? fileName.Substring(0, fileName.Length - 4) : fileName;
            int at = stem.LastIndexOf("--", StringComparison.Ordinal);
            if (at < 0 || stem.Length - at - 2 != 6) return null;
            string suffix = stem.Substring(at + 2);
            foreach (char c in suffix)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
            return suffix;
        }

        /// <summary>
        /// Title from the first line that has anything on it. Used once, when a
        /// note is created or first arrives; the name is not chased afterwards,
        /// because a tab renaming itself under the user's eyes is worse than a
        /// title that has gone slightly stale.
        /// </summary>
        public static string TitleFromContent(byte[] content)
        {
            if (content == null || content.Length == 0) return "note";
            string text;
            if (content.Length >= 2 && content[0] == 0xFF && content[1] == 0xFE)
                text = Encoding.Unicode.GetString(content, 2, content.Length - 2);
            else if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF)
                text = new UTF8Encoding(false, false).GetString(content, 3, content.Length - 3);
            else
                text = new UTF8Encoding(false, false).GetString(content);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim().TrimStart('#', '>', '-', '*', ' ').Trim();
                // A line of replacement characters is damaged bytes, not a title.
                if (line.Length == 0 || line.Trim('�', ' ').Length == 0) continue;
                return line.Length > 200 ? line.Substring(0, 200) : line;
            }
            return "note";
        }

        // ------------------------------------------------------------------
        // Machine identity, sync metadata, migration marker
        // ------------------------------------------------------------------

        /// <summary>
        /// A random machine id, created once. Not the Windows machine name:
        /// two machines can share one, and the user can rename a machine
        /// whenever they like. The name is only the label they chose.
        /// </summary>
        public MachineIdentity LoadOrCreateMachine(string suggestedName)
        {
            string path = Path.Combine(Root, "machine.json");
            if (File.Exists(path))
            {
                try
                {
                    var obj = Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
                    string id = Json.GetString(obj, "machineId");
                    if (CoreUtil.IsId(id))
                        return new MachineIdentity { MachineId = id, MachineName = Json.GetString(obj, "machineName") ?? suggestedName };
                }
                catch (Exception) { /* fall through and mint a fresh identity */ }
            }
            var identity = new MachineIdentity
            {
                MachineId = _options.NewId(),
                MachineName = string.IsNullOrEmpty(suggestedName) ? "This machine" : suggestedName,
            };
            WriteAtomicText(path, Json.StringifyPretty(new Dictionary<string, object>
            {
                { "machineId", identity.MachineId },
                { "machineName", identity.MachineName },
            }));
            return identity;
        }

        public sealed class SyncMeta
        {
            public string AccountId;
            public List<string> KnownRevisionIds = new List<string>();
            public List<string> KnownHeadIds = new List<string>();
            public string LastListingAtUtc;
        }

        public SyncMeta LoadMeta()
        {
            string path = Path.Combine(Root, "sync-meta.json");
            if (!File.Exists(path)) return new SyncMeta();
            try
            {
                var obj = Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
                return new SyncMeta
                {
                    AccountId = Json.GetString(obj, "accountId"),
                    KnownRevisionIds = Json.GetStringList(obj, "knownRevisionIds"),
                    KnownHeadIds = Json.GetStringList(obj, "knownHeadIds"),
                    LastListingAtUtc = Json.GetString(obj, "lastListingAtUtc"),
                };
            }
            catch (Exception)
            {
                // Metadata is rebuildable from one full listing, so losing it
                // costs time rather than data. The shrink guard simply has no
                // memory until the next successful run, which is why the
                // engine also refuses an empty remote when local notes exist.
                return new SyncMeta();
            }
        }

        public void SaveMeta(SyncMeta meta)
        {
            WriteAtomicText(Path.Combine(Root, "sync-meta.json"), Json.StringifyPretty(new Dictionary<string, object>
            {
                { "accountId", meta.AccountId },
                { "knownRevisionIds", Json.ToObjectList(meta.KnownRevisionIds) },
                { "knownHeadIds", Json.ToObjectList(meta.KnownHeadIds) },
                { "lastListingAtUtc", meta.LastListingAtUtc },
            }));
        }

        public sealed class MigrationMarker
        {
            public string ClientFingerprint;
            public string AccountId;
            public string CreatedAtUtc;
            public string ExpiresAtUtc;
        }

        /// <summary>
        /// Record, before anything changes, that the user deliberately moved to
        /// a different application client. This is the only evidence that can
        /// tell a planned move apart from a wiped or wrong remote store, since
        /// the two look exactly alike afterwards: a machine that knows two
        /// hundred notes, staring at an empty store. Without this marker an
        /// empty store is always an anomaly, with no exceptions.
        /// </summary>
        public void WriteMigrationMarker(string clientFingerprint, string accountId, int validDays)
        {
            DateTime now = _options.UtcNow();
            WriteAtomicText(Path.Combine(Root, "migration.json"), Json.StringifyPretty(new Dictionary<string, object>
            {
                { "clientFingerprint", clientFingerprint },
                { "accountId", accountId },
                { "createdAtUtc", CoreUtil.ToUtcString(now) },
                { "expiresAtUtc", CoreUtil.ToUtcString(now.AddDays(validDays <= 0 ? 7 : validDays)) },
            }));
        }

        public MigrationMarker LoadMigrationMarker()
        {
            string path = Path.Combine(Root, "migration.json");
            if (!File.Exists(path)) return null;
            try
            {
                var obj = Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
                return new MigrationMarker
                {
                    ClientFingerprint = Json.GetString(obj, "clientFingerprint"),
                    AccountId = Json.GetString(obj, "accountId"),
                    CreatedAtUtc = Json.GetString(obj, "createdAtUtc"),
                    ExpiresAtUtc = Json.GetString(obj, "expiresAtUtc"),
                };
            }
            catch (Exception) { return null; }
        }

        public void ClearMigrationMarker()
        {
            string path = Path.Combine(Root, "migration.json");
            if (File.Exists(path)) File.Delete(path);
        }

        // ------------------------------------------------------------------
        // State
        // ------------------------------------------------------------------

        public sealed class LoadedStates
        {
            public Dictionary<string, NoteState> States = new Dictionary<string, NoteState>();
            /// <summary>Note ids whose state file exists but cannot be read. Those notes wait for a human.</summary>
            public List<string> CorruptNoteIds = new List<string>();
        }

        public LoadedStates LoadStates()
        {
            var loaded = new LoadedStates();
            foreach (string path in Directory.GetFiles(StateDir, "*.json"))
            {
                string noteId = Path.GetFileNameWithoutExtension(path);
                try
                {
                    NoteState state = NoteState.FromJson(Json.ParseObject(File.ReadAllText(path, Encoding.UTF8)));
                    if (!CoreUtil.IsId(state.NoteId) || state.NoteId != noteId || string.IsNullOrEmpty(state.LocalFile))
                    {
                        loaded.CorruptNoteIds.Add(noteId);
                        continue;
                    }
                    loaded.States[state.NoteId] = state;
                }
                catch (Exception)
                {
                    loaded.CorruptNoteIds.Add(noteId);
                }
            }
            return loaded;
        }

        public void SaveState(NoteState state)
        {
            WriteAtomicText(Path.Combine(StateDir, state.NoteId + ".json"),
                Json.StringifyPretty(state.ToJson()));
        }

        // ------------------------------------------------------------------
        // Note files
        // ------------------------------------------------------------------

        public string NotePath(NoteState state) { return Path.Combine(NotesDir, state.LocalFile); }
        public string TrashPath(NoteState state) { return Path.Combine(TrashDir, state.LocalFile); }

        public NoteState CreateNote(byte[] content, string title)
        {
            content = content ?? new byte[0];
            string noteId = _options.NewId();
            string finalTitle = string.IsNullOrEmpty(title) ? TitleFromContent(content) : title;
            string now = CoreUtil.ToUtcString(_options.UtcNow());
            var state = new NoteState
            {
                NoteId = noteId,
                Title = finalTitle,
                LocalFile = FileNameFor(finalTitle, noteId),
                SyncState = Codes.StatePendingPush,
                AccountId = _options.AccountId,
                CreatedByMachine = _options.MachineId,
                CreatedAtUtc = now,
                // Born here, so this machine is also the last one to touch it.
                // The name the owner chose when there is one; the id beats a
                // blank, and both beat inventing something friendly.
                LastMachineName = string.IsNullOrEmpty(_options.MachineName)
                    ? _options.MachineId : _options.MachineName,
                LastModifiedAtUtc = now,
                LineEnding = DetectLineEnding(content),
            };
            WriteAtomic(NotePath(state), content);
            SaveState(state);
            return state;
        }

        public static string DetectLineEnding(byte[] content)
        {
            if (content == null) return "crlf";
            for (int i = 0; i < content.Length; i++)
            {
                if (content[i] == (byte)'\n') return i > 0 && content[i - 1] == (byte)'\r' ? "crlf" : "lf";
                if (content[i] == (byte)'\r' && (i + 1 >= content.Length || content[i + 1] != (byte)'\n')) return "cr";
            }
            return "crlf";
        }

        /// <summary>Files in notes/ that no state claims. Evidence of lost state, not something to adopt by guessing.</summary>
        public List<string> OrphanNoteFiles(Dictionary<string, NoteState> states)
        {
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NoteState state in states.Values)
                if (!state.InTrash) claimed.Add(state.LocalFile);
            var orphans = new List<string>();
            foreach (string path in Directory.GetFiles(NotesDir))
            {
                string name = Path.GetFileName(path);
                if (name.Contains(".tmp-")) continue;
                if (!claimed.Contains(name)) orphans.Add(name);
            }
            orphans.Sort(StringComparer.Ordinal);
            return orphans;
        }

        /// <summary>
        /// Snapshot content that is about to be overwritten. Every overwrite,
        /// including the ones the engine is sure about, because the snapshot is
        /// what turns a wrong decision into an inconvenience instead of a loss.
        /// </summary>
        public string SnapshotHistory(string noteId, byte[] content, string reason)
        {
            if (content == null) return null;
            string dir = Path.Combine(Root, "history", noteId);
            Directory.CreateDirectory(dir);
            string stamp = _options.UtcNow().ToUniversalTime()
                .ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            string name = stamp + "-" + CoreUtil.ContentHash(content).Substring(7, 8) + "-" +
                          Guid.NewGuid().ToString("N").Substring(0, 4) + ".txt";
            string path = Path.Combine(dir, name);
            WriteAtomic(path, content);
            if (!string.IsNullOrEmpty(reason))
                WriteAtomicText(path + ".reason", reason + "\n");
            TrimHistory(noteId);
            return path;
        }

        public void TrimHistory(string noteId)
        {
            string dir = Path.Combine(Root, "history", noteId);
            if (!Directory.Exists(dir)) return;
            var files = new List<string>(Directory.GetFiles(dir, "*.txt"));
            files.Sort(StringComparer.Ordinal);
            int limit = _options.HistoryLimit <= 0 ? 30 : _options.HistoryLimit;
            while (files.Count > limit)
            {
                try { File.Delete(files[0]); } catch (IOException) { }
                try { if (File.Exists(files[0] + ".reason")) File.Delete(files[0] + ".reason"); }
                catch (IOException) { }
                files.RemoveAt(0);
            }
        }

        public List<string> HistoryFiles(string noteId)
        {
            string dir = Path.Combine(Root, "history", noteId);
            if (!Directory.Exists(dir)) return new List<string>();
            var files = new List<string>(Directory.GetFiles(dir, "*.txt"));
            files.Sort(StringComparer.Ordinal);
            return files;
        }

        public void SaveConflictCopy(string noteId, RevisionHeader header, byte[] content)
        {
            string dir = Path.Combine(Root, "conflicts", noteId);
            Directory.CreateDirectory(dir);
            WriteAtomicText(Path.Combine(dir, header.RevisionId + ".json"),
                Json.StringifyPretty(header.ToJson()));
            if (header.Kind == Codes.KindNote)
                WriteAtomic(Path.Combine(dir, header.RevisionId + ".txt"), content ?? new byte[0]);
        }

        public RevisionHeader LoadConflictHeader(string noteId, string revisionId)
        {
            string path = Path.Combine(Root, "conflicts", noteId, revisionId + ".json");
            if (!File.Exists(path)) return null;
            try { return RevisionHeader.FromJson(Json.ParseObject(File.ReadAllText(path, Encoding.UTF8))); }
            catch (Exception) { return null; }
        }

        public byte[] LoadConflictContent(string noteId, string revisionId)
        {
            string path = Path.Combine(Root, "conflicts", noteId, revisionId + ".txt");
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public void ClearConflicts(string noteId)
        {
            string dir = Path.Combine(Root, "conflicts", noteId);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        // ------------------------------------------------------------------
        // Durable push queue. One frozen envelope per note, written before the
        // upload is attempted, carrying a revision id allocated here. That id
        // is what makes an ambiguous upload safe: if the bytes landed but the
        // answer did not, the next listing shows our own id and the engine
        // adopts it instead of pushing a twin that looks like a conflict.
        // ------------------------------------------------------------------

        public string QueuePath(string noteId) { return Path.Combine(QueueDir, noteId + ".kln"); }
        public bool HasQueued(string noteId) { return File.Exists(QueuePath(noteId)); }

        public void Enqueue(string noteId, byte[] envelope)
        {
            WriteAtomic(QueuePath(noteId), envelope);
        }

        public byte[] LoadQueued(string noteId)
        {
            string path = QueuePath(noteId);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public void RemoveQueued(string noteId)
        {
            string path = QueuePath(noteId);
            if (File.Exists(path)) File.Delete(path);
        }

        public List<string> QueuedNoteIds()
        {
            var ids = new List<string>();
            foreach (string path in Directory.GetFiles(QueueDir, "*.kln"))
                ids.Add(Path.GetFileNameWithoutExtension(path));
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        public string PendingPath(string noteId) { return Path.Combine(PendingDir, noteId + ".kln"); }

        // ------------------------------------------------------------------
        // Export
        // ------------------------------------------------------------------

        public sealed class ExportOptions
        {
            public bool IncludeHistory = true;
            public bool IncludeTrash = true;
            public bool IncludeConflicts = true;
        }

        /// <summary>
        /// Every note as an ordinary text file, plus metadata a person can read
        /// without this plugin. The remote copy lives somewhere only this
        /// plugin can reach, so an exit that does not depend on the plugin is
        /// part of the design, not a courtesy.
        /// </summary>
        public int ExportAll(string destination, ExportOptions options)
        {
            options = options ?? new ExportOptions();
            Directory.CreateDirectory(destination);
            LoadedStates loaded = LoadStates();
            var entries = new List<object>();
            var readable = new StringBuilder();
            readable.Append("Khai Long Note Sync export\n");
            readable.Append("Exported (UTC): ").Append(CoreUtil.ToUtcString(_options.UtcNow())).Append('\n');
            readable.Append("Notes are plain text files in notes/. Nothing here needs the plugin to read.\n\n");

            int count = 0;
            var ids = new List<string>(loaded.States.Keys);
            ids.Sort(StringComparer.Ordinal);
            foreach (string noteId in ids)
            {
                NoteState state = loaded.States[noteId];
                string source = state.InTrash ? TrashPath(state) : NotePath(state);
                string exportedTo = null;
                if (File.Exists(source) && (!state.InTrash || options.IncludeTrash))
                {
                    string folder = state.InTrash ? "trash" : "notes";
                    Directory.CreateDirectory(Path.Combine(destination, folder));
                    File.Copy(source, Path.Combine(destination, folder, state.LocalFile), true);
                    exportedTo = folder + "/" + state.LocalFile;
                    if (!state.InTrash) count++;
                }
                if (options.IncludeHistory)
                    CopyTree(Path.Combine(Root, "history", noteId),
                             Path.Combine(destination, "history", noteId));
                if (options.IncludeConflicts)
                    CopyTree(Path.Combine(Root, "conflicts", noteId),
                             Path.Combine(destination, "conflicts", noteId));

                entries.Add(new Dictionary<string, object>
                {
                    { "noteId", state.NoteId },
                    { "title", state.Title },
                    { "file", exportedTo },
                    { "deleted", state.InTrash },
                    { "syncState", state.SyncState },
                    { "baseRevisionId", state.BaseRevisionId },
                    { "createdAtUtc", state.CreatedAtUtc },
                    { "lastSyncedAtUtc", state.LastSyncedAtUtc },
                    { "encoding", state.Encoding },
                    { "lineEnding", state.LineEnding },
                });
                readable.Append("- ").Append(state.Title ?? state.NoteId).Append('\n');
                readable.Append("    file: ").Append(exportedTo ?? "(no local content)").Append('\n');
                readable.Append("    note id: ").Append(state.NoteId).Append('\n');
                readable.Append("    state: ").Append(state.SyncState);
                if (state.InTrash) readable.Append(", in trash");
                readable.Append('\n');
            }
            foreach (string corrupt in loaded.CorruptNoteIds)
                readable.Append("- (state file unreadable, needs review) ").Append(corrupt).Append('\n');

            WriteAtomicText(Path.Combine(destination, "metadata.json"),
                Json.StringifyPretty(new Dictionary<string, object>
                {
                    { "exportedAtUtc", CoreUtil.ToUtcString(_options.UtcNow()) },
                    { "schema", (long)Codes.CurrentSchema },
                    { "notes", entries },
                }));
            WriteAtomicText(Path.Combine(destination, "README.txt"), readable.ToString());
            return count;
        }

        private static void CopyTree(string source, string destination)
        {
            if (!Directory.Exists(source)) return;
            string[] files = Directory.GetFiles(source);
            if (files.Length == 0) return;
            Directory.CreateDirectory(destination);
            foreach (string file in files)
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }
    }
}
