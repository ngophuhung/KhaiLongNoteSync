using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// Append-only UTF-8 log, one event per line:
    ///   2026-12-21 14:30:00.123 seq=42 event=nppn code=1010 name="NPPN_BUFFERACTIVATED" ...
    ///
    /// Thread-safe: notifications arrive on the Notepad++ UI thread while the
    /// FileSystemWatcher and the poll timer run on their own threads, so every
    /// write goes through one lock and the sequence number is assigned inside
    /// it. That makes seq a trustworthy order for the startup question.
    ///
    /// Each line is appended and the file closed again, so the log is never
    /// held locked and a crash or a kill loses at most the line in flight.
    /// Logging never throws to its caller: a spike must not take Notepad++
    /// down, and a full disk should not turn into an exception storm either,
    /// so failures are counted and reported once when writing works again.
    /// </summary>
    internal static class SpikeLog
    {
        private static readonly object Gate = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private static string _logPath;
        private static long _seq;
        // Off by default in the sync build. The detailed spike log probes
        // the editor and lists the backup folder; that was the point of the
        // spike, and it is exactly what a plugin people rely on must not do
        // unasked at every startup. The compact startup.log still records
        // the boot milestones. Turning this on is a menu choice.
        public const bool DefaultEnabled = Core.StartupSafety.DetailedLogDefaultEnabled;
        private static int _enabled = DefaultEnabled ? 1 : 0;
        private static long _dropped;
        private static bool _failureReported;

        public static string LogPath { get { return _logPath; } }
        public static bool Enabled { get { return Volatile.Read(ref _enabled) != 0; } }

        public static void SetEnabled(bool value)
        {
            Volatile.Write(ref _enabled, value ? 1 : 0);
        }

        /// <summary>Creates the log directory and picks this process's file name.</summary>
        public static string Init(string logDirectory)
        {
            Directory.CreateDirectory(logDirectory);
            string name = string.Format(CultureInfo.InvariantCulture,
                "spike-{0:yyyyMMdd-HHmmss}-pid{1}.log",
                DateTime.Now, System.Diagnostics.Process.GetCurrentProcess().Id);
            lock (Gate)
            {
                _logPath = Path.Combine(logDirectory, name);
                _seq = 0;
            }
            return _logPath;
        }

        /// <summary>
        /// Writes one event. Fields are alternating key/value; strings are
        /// quoted and escaped, everything else is written bare with invariant
        /// culture. Pass SpikeLog.Unknown for a value the API cannot give us,
        /// never a guess.
        /// </summary>
        public const string Unknown = "unknown";

        public static void Write(string eventName, params object[] fields)
        {
            if (!Enabled || _logPath == null)
                return;
            WriteAlways(eventName, fields);
        }

        /// <summary>Writes even while logging is off; only for the toggle itself.</summary>
        public static void WriteAlways(string eventName, params object[] fields)
        {
            if (_logPath == null)
                return;
            lock (Gate)
            {
                _seq++;
                string line = Format(_seq, eventName, fields);
                try
                {
                    File.AppendAllText(_logPath, line + "\r\n", Utf8NoBom);
                    if (_dropped > 0 && !_failureReported)
                    {
                        _failureReported = true;
                        _seq++;
                        File.AppendAllText(_logPath,
                            Format(_seq, "log_write_recovered", new object[] { "dropped_lines", _dropped }) + "\r\n",
                            Utf8NoBom);
                        _dropped = 0;
                    }
                }
                catch
                {
                    _dropped++;
                    _failureReported = false;
                }
            }
        }

        public static void WriteException(string where, Exception ex)
        {
            // Type and message only. A stack trace would add local paths and
            // noise; the "where" label is what we actually debug from.
            Write("exception",
                "where", where,
                "type", ex.GetType().FullName,
                "message", ex.Message);
        }

        private static string Format(long seq, string eventName, object[] fields)
        {
            var sb = new StringBuilder(256);
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            sb.Append(" seq=").Append(seq.ToString(CultureInfo.InvariantCulture));
            sb.Append(" event=").Append(eventName);
            if (fields != null)
            {
                for (int i = 0; i + 1 < fields.Length; i += 2)
                {
                    sb.Append(' ').Append(Convert.ToString(fields[i], CultureInfo.InvariantCulture)).Append('=');
                    AppendValue(sb, fields[i + 1]);
                }
            }
            return sb.ToString();
        }

        private static void AppendValue(StringBuilder sb, object value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }
            string s = value as string;
            if (s != null)
            {
                if (s == Unknown)
                {
                    sb.Append(Unknown);
                    return;
                }
                sb.Append('"').Append(Escape(s)).Append('"');
                return;
            }
            if (value is bool)
            {
                sb.Append((bool)value ? "true" : "false");
                return;
            }
            if (value is DateTime)
            {
                sb.Append('"').Append(((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append('"');
                return;
            }
            sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Escapes a value so one event really is one line and the redactor can
        /// find quoted values reliably. Backslash first, obviously.
        /// </summary>
        public static string Escape(string s)
        {
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Inverse of Escape, used by the redactor before hashing.</summary>
        public static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0)
                return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 >= s.Length)
                {
                    sb.Append(s[i]);
                    continue;
                }
                char n = s[++i];
                switch (n)
                {
                    case '\\': sb.Append('\\'); break;
                    case '"': sb.Append('"'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        int code;
                        if (i + 4 < s.Length &&
                            int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        else
                        {
                            sb.Append('u');
                        }
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Builds a field list when the count is not known up front.</summary>
        internal sealed class Fields
        {
            private readonly List<object> _items = new List<object>();
            public Fields Add(string key, object value) { _items.Add(key); _items.Add(value); return this; }
            public object[] ToArray() { return _items.ToArray(); }
        }
    }
}
