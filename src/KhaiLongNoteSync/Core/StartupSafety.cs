using System;
using System.Collections.Generic;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The rules that keep a plugin from taking its host down at startup.
    ///
    /// A Notepad++ plugin runs inside the editor, on the editor's thread,
    /// before the user has seen a window. Anything it throws there escapes
    /// into native code; anything it waits on there is a window that hangs
    /// and then vanishes, with the user's unsaved tabs inside it. So every
    /// entry point Notepad++ can call goes through Guard, and the folder the
    /// plugin writes to is chosen by proving it writable, never by assuming
    /// the path Notepad++ handed out is writable for this Windows user.
    ///
    /// That second rule exists because of a real report: the plugin folder
    /// was copied into Program Files by an administrator account, and under
    /// an ordinary account Notepad++ opened, hung, and closed. Program Files
    /// is read-only for ordinary users, and a configuration folder created
    /// by an administrator can be just as unwritable. The data root therefore
    /// falls back to the current user's own AppData, then to the temp
    /// folder, and if even that fails the plugin stays inert rather than
    /// fighting the editor for its life.
    /// </summary>
    public static class StartupSafety
    {
        /// <summary>
        /// Runs one entry point and swallows whatever it throws, reporting
        /// the failure to the log callback instead. Returns true when the
        /// action completed. The callback itself is guarded too: a log that
        /// throws while reporting a throw is how a small bug becomes a crash.
        /// </summary>
        public static bool Guard(string where, Action action, Action<string, Exception> onError)
        {
            if (action == null) return true;
            try
            {
                action();
                return true;
            }
            catch (Exception ex)
            {
                if (onError != null)
                {
                    try { onError(where, ex); }
                    catch { /* reporting must never be the crash */ }
                }
                return false;
            }
        }

        /// <summary>
        /// Picks the first candidate root the probe proves writable. A
        /// candidate under Program Files is skipped without probing when a
        /// later candidate exists, because probing there can succeed for an
        /// administrator and fail for the same person tomorrow under their
        /// ordinary account, splitting their notes across two roots. When
        /// Program Files is the only candidate it is still probed, so a
        /// genuinely portable install keeps working.
        /// </summary>
        public static string ChooseWritableRoot(IList<string> candidates, Func<string, bool> probeWritable)
        {
            if (candidates == null || probeWritable == null) return null;
            var usable = new List<string>();
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                bool duplicate = false;
                foreach (string seen in usable)
                    if (string.Equals(seen, candidate, StringComparison.OrdinalIgnoreCase))
                        duplicate = true;
                if (!duplicate) usable.Add(candidate);
            }
            for (int i = 0; i < usable.Count; i++)
            {
                string candidate = usable[i];
                if (IsUnderProgramFiles(candidate) && i < usable.Count - 1)
                    continue;
                bool writable;
                try { writable = probeWritable(candidate); }
                catch { writable = false; }
                if (writable) return candidate;
            }
            return null;
        }

        // ---- notification fields and buffer ids -------------------------
        //
        // The header does not put the buffer id in the same field for every
        // notification. NPPN_READONLYCHANGED carries it in hwndFrom and a
        // docStatus bitmask (1 readonly, 2 dirty) in idFrom;
        // NPPN_GLOBALMODIFIED carries it in hwndFrom with idFrom zero;
        // NPPN_FILEBEFORELOAD carries no buffer at all. Reading idFrom as a
        // buffer id for READONLYCHANGED therefore handed the value 2 to
        // NPPM_GETFULLPATHFROMBUFFERID during session restore, and on a real
        // machine that native call hung and then took the editor down, with
        // every restored tab inside it. Five startup logs stopped on exactly
        // that line. These rules exist so the field choice is made once,
        // from the header, and tested without a Windows machine.

        /// <summary>Which header field carries the buffer id, if any.</summary>
        public enum BufferField { None, HwndFrom, IdFrom }

        // NPPN_* codes, from Notepad_plus_msgs.h (NPPN_FIRST = 1000).
        private const uint NppnFileBeforeClose = 1003;
        private const uint NppnFileOpened = 1004;
        private const uint NppnFileClosed = 1005;
        private const uint NppnFileBeforeSave = 1007;
        private const uint NppnFileSaved = 1008;
        private const uint NppnBufferActivated = 1010;
        private const uint NppnLangChanged = 1011;
        private const uint NppnFileLoadFailed = 1015;
        private const uint NppnReadonlyChanged = 1016;
        private const uint NppnDocOrderChanged = 1017;
        private const uint NppnSnapshotDirtyFileLoaded = 1018;
        private const uint NppnFileBeforeRename = 1021;
        private const uint NppnFileRenameCancel = 1022;
        private const uint NppnFileRenamed = 1023;
        private const uint NppnFileBeforeDelete = 1024;
        private const uint NppnFileDeleteFailed = 1025;
        private const uint NppnFileDeleted = 1026;
        private const uint NppnExternalLexerBuffer = 1029;
        private const uint NppnGlobalModified = 1030;

        public static BufferField BufferFieldFor(uint code)
        {
            switch (code)
            {
                // Buffer id in hwndFrom; idFrom is a status bitmask or zero.
                case NppnReadonlyChanged:
                case NppnGlobalModified:
                    return BufferField.HwndFrom;
                case NppnFileBeforeClose:
                case NppnFileOpened:
                case NppnFileClosed:
                case NppnFileBeforeSave:
                case NppnFileSaved:
                case NppnBufferActivated:
                case NppnLangChanged:
                case NppnFileLoadFailed:
                case NppnDocOrderChanged:
                case NppnSnapshotDirtyFileLoaded:
                case NppnFileBeforeRename:
                case NppnFileRenameCancel:
                case NppnFileRenamed:
                case NppnFileBeforeDelete:
                case NppnFileDeleteFailed:
                case NppnFileDeleted:
                case NppnExternalLexerBuffer:
                    return BufferField.IdFrom;
                // READY, TBMODIFICATION, FILEBEFOREOPEN, FILEBEFORELOAD,
                // SHUTDOWN, WORDSTYLESUPDATED, SHORTCUTREMAPPED (a command
                // id), BEFORESHUTDOWN, CANCELSHUTDOWN, DARKMODECHANGED,
                // CMDLINEPLUGINMSG (a string pointer) and NATIVELANGCHANGED
                // carry no buffer id a plugin may hand back to the API.
                default:
                    return BufferField.None;
            }
        }

        /// <summary>
        /// The buffer id a notification actually carries, or 0 when it
        /// carries none or the value cannot be a buffer id. Callers must
        /// treat 0 as "do not call the API", never as a buffer.
        /// </summary>
        public static long BufferIdFromNotification(uint code, long hwndFrom, long idFrom)
        {
            long candidate;
            switch (BufferFieldFor(code))
            {
                case BufferField.HwndFrom: candidate = hwndFrom; break;
                case BufferField.IdFrom: candidate = idFrom; break;
                default: return 0;
            }
            return IsPlausibleBufferId(candidate) ? candidate : 0;
        }

        /// <summary>
        /// A buffer id is a native pointer. Small integers are status flags,
        /// indexes or command ids that were read from the wrong field, and
        /// handing one to Notepad++ is a native crash no managed guard can
        /// catch. Anything at or below the first 64 KiB is refused.
        /// </summary>
        public static bool IsPlausibleBufferId(long bufferId)
        {
            return bufferId > 65535;
        }

        /// <summary>
        /// Before NPPN_READY the plugin observes and nothing more: no buffer
        /// probing, no listing, no snapshot. Session restore is the host at
        /// its most fragile, with the user's unsaved tabs half loaded.
        /// </summary>
        /// <summary>
        /// The detailed diagnostic log is off unless the user turns it on.
        /// It probes buffers and lists the backup folder, which is real
        /// startup cost and real risk during session restore, spent on a
        /// log nobody asked for. The compact startup log stays.
        /// </summary>
        public const bool DetailedLogDefaultEnabled = false;

        public static bool MayProbeEditor(bool readySeen)
        {
            return readySeen;
        }

        /// <summary>
        /// True for paths under either Program Files folder, by segment, so
        /// "C:\Program Files (x86)\..." and a folder merely named like it
        /// deeper in a user profile are told apart as well as a string can.
        /// </summary>
        public static bool IsUnderProgramFiles(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string normalized = path.Replace('/', '\\');
            string[] segments = normalized.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            // The install folders sit directly under a drive root. Checking
            // only the second segment keeps D:\Users\...\Program Files\notes
            // from being mistaken for the real thing.
            if (segments.Length < 2) return false;
            string first = segments[0];
            bool driveRoot = first.Length == 2 && first[1] == ':';
            string folder = driveRoot ? segments[1] : segments[0];
            return string.Equals(folder, "Program Files", StringComparison.OrdinalIgnoreCase)
                || string.Equals(folder, "Program Files (x86)", StringComparison.OrdinalIgnoreCase);
        }
    }
}
