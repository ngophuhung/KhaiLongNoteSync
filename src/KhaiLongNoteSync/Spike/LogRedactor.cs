using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// Makes a shareable copy of the log: every quoted value whose key ends in
    /// "path" becomes a short hash plus the file extension, so the same tab or
    /// backup file keeps the same code throughout the log and the timing and
    /// identity questions still answer themselves. Untitled tab names such as
    /// "new 1" stay as they are — they carry no personal information and they
    /// are exactly what the spike is asking about.
    ///
    /// The hash is salted with random bytes generated for this export only and
    /// never written down, so nobody can confirm a guessed path by hashing it.
    /// That also means two exports of the same log use different codes, which
    /// is fine: an export is read on its own.
    /// </summary>
    internal static class LogRedactor
    {
        // key="..." where the key ends in path, honouring \" inside the value.
        private static readonly Regex PathField = new Regex(
            "(?<key>[A-Za-z0-9_]*path)=\"(?<value>(?:\\\\.|[^\"\\\\])*)\"",
            RegexOptions.Compiled);

        private static readonly Regex UntitledTab = new Regex(
            "^new( [0-9]+)?(\\.[A-Za-z0-9]{1,10})?$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string Export(string logPath, out int redacted, out int keptUntitled)
        {
            byte[] salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(salt);
            }

            int redactedCount = 0;
            int keptCount = 0;
            string[] lines = File.ReadAllLines(logPath, new UTF8Encoding(false));
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = PathField.Replace(lines[i], delegate(Match m)
                {
                    string raw = SpikeLog.Unescape(m.Groups["value"].Value);
                    if (UntitledTab.IsMatch(raw.Trim()))
                    {
                        keptCount++;
                        return m.Value;
                    }
                    redactedCount++;
                    return m.Groups["key"].Value + "=\"" + Code(salt, raw) + "\"";
                });
            }
            redacted = redactedCount;
            keptUntitled = keptCount;

            string dir = Path.GetDirectoryName(logPath);
            string name = Path.GetFileNameWithoutExtension(logPath) + "-redacted.log";
            string target = Path.Combine(dir, name);
            int suffix = 2;
            while (File.Exists(target))
            {
                target = Path.Combine(dir,
                    Path.GetFileNameWithoutExtension(logPath) + "-redacted-" + suffix + ".log");
                suffix++;
            }
            File.WriteAllLines(target, lines, new UTF8Encoding(false));
            return target;
        }

        private static string Code(byte[] salt, string path)
        {
            // Case-insensitive, because Windows paths are: the same file seen
            // through Notepad++ and through the watcher can differ in case and
            // must still land on one code.
            string normalised = path.Trim().ToLowerInvariant().Replace('/', '\\');
            byte[] data = Encoding.UTF8.GetBytes(normalised);
            byte[] buffer = new byte[salt.Length + data.Length];
            Buffer.BlockCopy(salt, 0, buffer, 0, salt.Length);
            Buffer.BlockCopy(data, 0, buffer, salt.Length, data.Length);
            byte[] hash;
            using (var sha = SHA256.Create())
            {
                hash = sha.ComputeHash(buffer);
            }
            var sb = new StringBuilder("path-");
            for (int i = 0; i < 5; i++)
                sb.Append(hash[i].ToString("x2"));
            string ext = Extension(path);
            if (ext != null)
                sb.Append(ext);
            return sb.ToString();
        }

        /// <summary>
        /// The extension is worth keeping (session.xml against a .txt backup
        /// matters) but only when it really looks like one. A long tail after
        /// the last dot could be part of a title, so it stays hidden.
        /// </summary>
        private static string Extension(string path)
        {
            string name = path;
            int slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
            if (slash >= 0)
                name = name.Substring(slash + 1);
            int dot = name.LastIndexOf('.');
            if (dot <= 0 || dot == name.Length - 1)
                return null;
            string ext = name.Substring(dot);
            if (ext.Length > 11)
                return null;
            for (int i = 1; i < ext.Length; i++)
            {
                if (!char.IsLetterOrDigit(ext[i]))
                    return null;
            }
            return ext.ToLowerInvariant();
        }
    }
}
