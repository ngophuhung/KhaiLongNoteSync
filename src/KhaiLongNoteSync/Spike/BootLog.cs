using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// The startup diary: one short line per milestone, written and flushed
    /// before the next step runs, so a hang or a crash leaves the last step
    /// reached on disk instead of a mystery.
    ///
    /// It lives in the current user's own AppData whenever that is writable,
    /// never only in a folder an administrator created, because the report
    /// that prompted it was exactly that shape: copied into Program Files
    /// as administrator, then Notepad++ opened, hung and closed under an
    /// ordinary account, and there was no log anywhere that account could
    /// have written. Every write here is best-effort. A diary that can hang
    /// or throw is worse than no diary.
    /// </summary>
    internal static class BootLog
    {
        private static readonly object Gate = new object();
        private static string _path;

        public static string Path { get { return _path; } }

        /// <summary>
        /// Chooses the data root and opens the diary. Candidates, in order:
        /// the plugins config folder Notepad++ reports, this user's AppData,
        /// then temp. The chosen root is where every later write goes, so
        /// the whole plugin shares one answer to "where may I write".
        /// Returns null when nothing is writable; the caller then keeps the
        /// plugin inert instead of guessing.
        /// </summary>
        public static string ChooseDataRoot(string pluginsConfigDir)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(pluginsConfigDir))
                candidates.Add(System.IO.Path.Combine(pluginsConfigDir, "KhaiLongNoteSync"));
            string appData = SafeFolder(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(appData))
                candidates.Add(System.IO.Path.Combine(appData, "Notepad++", "plugins", "config", "KhaiLongNoteSync"));
            try
            {
                candidates.Add(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KhaiLongNoteSync"));
            }
            catch { /* no temp either; the list is what it is */ }

            string root = StartupSafety.ChooseWritableRoot(candidates, ProbeWritable);
            if (root != null)
            {
                try
                {
                    string logDir = System.IO.Path.Combine(root, "logs");
                    Directory.CreateDirectory(logDir);
                    lock (Gate)
                        _path = System.IO.Path.Combine(logDir, "startup.log");
                }
                catch { lock (Gate) _path = null; }
            }
            Write("boot_root_chosen",
                "root", root ?? "none-writable",
                "plugins_config_dir", pluginsConfigDir ?? "unknown",
                "version", PluginVersion(),
                "process_bits", IntPtr.Size * 8,
                "os_bits", Environment.Is64BitOperatingSystem ? 64 : 32);
            return root;
        }

        private static string SafeFolder(Environment.SpecialFolder folder)
        {
            try { return Environment.GetFolderPath(folder); }
            catch { return null; }
        }

        /// <summary>
        /// Proves a folder writable for this account by creating it and
        /// writing then deleting one small file. Existence proves nothing:
        /// an administrator can leave a folder an ordinary user can see and
        /// not write, which is the failure this exists to step around.
        /// </summary>
        private static bool ProbeWritable(string dir)
        {
            string probe = null;
            try
            {
                Directory.CreateDirectory(dir);
                probe = System.IO.Path.Combine(dir, ".write-probe-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                try { if (probe != null && File.Exists(probe)) File.Delete(probe); }
                catch { }
                return false;
            }
        }

        public static string PluginVersion()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                Version version = assembly.GetName().Version;
                return version == null ? "unknown" : version.ToString();
            }
            catch { return "unknown"; }
        }

        public static void Write(string milestone, params object[] fields)
        {
            try
            {
                var sb = new StringBuilder(192);
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
                sb.Append(" pid=").Append(System.Diagnostics.Process.GetCurrentProcess().Id);
                sb.Append(" milestone=").Append(milestone);
                if (fields != null)
                    for (int i = 0; i + 1 < fields.Length; i += 2)
                    {
                        sb.Append(' ').Append(Convert.ToString(fields[i], CultureInfo.InvariantCulture));
                        sb.Append('=');
                        object value = fields[i + 1];
                        if (value is string)
                            sb.Append('"').Append(SpikeLog.Escape((string)value)).Append('"');
                        else
                            sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                    }
                string line = sb.ToString();
                lock (Gate)
                {
                    if (_path == null) return;
                    File.AppendAllText(_path, line + "\r\n", new UTF8Encoding(false));
                }
            }
            catch { /* the diary never takes the editor down */ }
        }

        public static void WriteException(string where, Exception ex)
        {
            if (ex == null) return;
            Write("exception", "where", where,
                "type", ex.GetType().FullName, "message", ex.Message);
        }

        /// <summary>Guard for entry points, reporting into both logs.</summary>
        public static bool Guard(string where, Action action)
        {
            return StartupSafety.Guard(where, action, delegate(string w, Exception ex)
            {
                WriteException(w, ex);
                SpikeLog.WriteException(w, ex);
            });
        }
    }
}
