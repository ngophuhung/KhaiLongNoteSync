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
