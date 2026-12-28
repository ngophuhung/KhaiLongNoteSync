using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace KhaiLongNoteSync.Core
{
    /// <summary>One downloadable file attached to a GitHub Release.</summary>
    public sealed class ReleaseAsset
    {
        public string Name;
        public string DownloadUrl;
        public string DigestSha256;   // from the API asset digest, lower-case hex or null
        public long Size;
    }

    /// <summary>
    /// A downloaded update that passed its hash check and is staged on this
    /// machine, waiting for Notepad++ to close so the loaded DLL can be
    /// replaced. Written as JSON beside the staged DLL; the helper process
    /// reads exactly this file, so what will happen after the editor closes
    /// is inspectable before it happens.
    /// </summary>
    public sealed class PendingUpdate
    {
        public string Version;        // normalised "0.1.9.0"
        public string Tag;
        public string Architecture;   // x64 | x86
        public string StagedDll;      // verified new DLL in the staging folder
        public string TargetDll;      // the DLL Notepad++ loaded
        public string BackupDll;      // where the current DLL is copied first
        public string NotepadExe;
        public bool RestartAfter;
        public string CreatedUtc;
        public string Status;         // staged | applied | failed-rolled-back

        public string ToJson()
        {
            return Json.StringifyPretty(new Dictionary<string, object>
            {
                { "version", Version },
                { "tag", Tag },
                { "architecture", Architecture },
                { "stagedDll", StagedDll },
                { "targetDll", TargetDll },
                { "backupDll", BackupDll },
                { "notepadExe", NotepadExe },
                { "restartAfter", RestartAfter },
                { "createdUtc", CreatedUtc },
                { "status", Status },
            });
        }

        public static PendingUpdate FromJson(string text)
        {
            Dictionary<string, object> obj = Json.ParseObject(text);
            return new PendingUpdate
            {
                Version = Json.GetString(obj, "version"),
                Tag = Json.GetString(obj, "tag"),
                Architecture = Json.GetString(obj, "architecture"),
                StagedDll = Json.GetString(obj, "stagedDll"),
                TargetDll = Json.GetString(obj, "targetDll"),
                BackupDll = Json.GetString(obj, "backupDll"),
                NotepadExe = Json.GetString(obj, "notepadExe"),
                RestartAfter = Json.GetBool(obj, "restartAfter", false),
                CreatedUtc = Json.GetString(obj, "createdUtc"),
                Status = Json.GetString(obj, "status"),
            };
        }

        /// <summary>
        /// A pending update only counts while it is newer than what is
        /// running. Once the new DLL is in place the running version catches
        /// up and the leftover state file is just litter to clear.
        /// </summary>
        public bool IsStillPending(string currentVersion)
        {
            return Status == "staged" && Version != null &&
                   UpdateCheck.CompareVersions(Version, currentVersion) > 0 &&
                   !string.IsNullOrEmpty(StagedDll) && File.Exists(StagedDll) &&
                   !string.IsNullOrEmpty(TargetDll);
        }
    }

    /// <summary>
    /// The decisions and file work behind "Update now", kept out of the
    /// editor so the tests can reach them: which asset belongs to this
    /// machine, what hash it must have, whether a zip is safe to unpack,
    /// and how the DLL swap backs up and rolls back.
    ///
    /// The trust rules are narrow on purpose. The download URL must be this
    /// repository's own release download path for the announced tag — the
    /// API answer is data, not instructions, and a moved or compromised
    /// answer must not turn the update button into a downloader for
    /// somebody else's file. The zip's SHA-256 must match the digest GitHub
    /// publishes for the asset and, when the release notes carry a hash for
    /// the same file, that too; disagreement between the two published
    /// hashes stops the install rather than picking a winner. Nothing is
    /// installed on a mismatch, and the old DLL is copied aside before it
    /// is ever replaced.
    /// </summary>
    public static class UpdateInstall
    {
        public const string DownloadPrefix =
            "https://github.com/ngophuhung/KhaiLongNoteSync/releases/download/";

        /// <summary>The architecture of the running plugin, as the release names it.</summary>
        public static string ArchitectureOf(bool is64BitProcess)
        {
            return is64BitProcess ? "x64" : "x86";
        }

        public static string ExpectedAssetName(string tag, string architecture)
        {
            return "KhaiLongNoteSync-" + tag + "-" + architecture + ".zip";
        }

        /// <summary>
        /// The one asset this machine may install, or null. Exact name for
        /// the tag and architecture, and a download URL inside this
        /// repository's release area for that same tag and file. Anything
        /// else the API might list — another architecture, a checksum file,
        /// a URL pointing elsewhere — is not an update.
        /// </summary>
        public static ReleaseAsset SelectAsset(ReleaseInfo release, string architecture)
        {
            if (release == null || release.Assets == null ||
                string.IsNullOrEmpty(release.Tag) || string.IsNullOrEmpty(architecture))
                return null;
            string expectedName = ExpectedAssetName(release.Tag, architecture);
            string expectedUrl = DownloadPrefix + release.Tag + "/" + expectedName;
            foreach (ReleaseAsset asset in release.Assets)
            {
                if (asset == null) continue;
                if (!string.Equals(asset.Name, expectedName, StringComparison.Ordinal))
                    continue;
                if (!string.Equals(asset.DownloadUrl, expectedUrl, StringComparison.Ordinal))
                    return null;
                return asset;
            }
            return null;
        }

        /// <summary>
        /// The hash the downloaded zip must have. The API asset digest and
        /// the hash printed in the release notes are two publications of the
        /// same fact; when both exist they must agree, and when neither
        /// exists there is nothing to verify against, which is a stop, not
        /// a shrug.
        /// </summary>
        /// <returns>Lower-case hex, or null when unverifiable or contradictory.</returns>
        public static string ExpectedSha256(ReleaseAsset asset, string releaseBody)
        {
            if (asset == null) return null;
            string fromDigest = NormaliseHash(asset.DigestSha256);
            string fromNotes = HashFromReleaseNotes(asset.Name, releaseBody);
            if (fromDigest != null && fromNotes != null &&
                !string.Equals(fromDigest, fromNotes, StringComparison.Ordinal))
                return null;
            return fromDigest ?? fromNotes;
        }

        public static string HashFromReleaseNotes(string assetName, string releaseBody)
        {
            if (string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(releaseBody))
                return null;
            foreach (string line in releaseBody.Split('\n'))
            {
                if (line.IndexOf(assetName, StringComparison.Ordinal) < 0) continue;
                Match match = Regex.Match(line, "[0-9a-fA-F]{64}");
                if (match.Success) return match.Value.ToLowerInvariant();
            }
            return null;
        }

        public static string NormaliseHash(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string hash = value.Trim();
            if (hash.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                hash = hash.Substring("sha256:".Length);
            if (!Regex.IsMatch(hash, "^[0-9a-fA-F]{64}$")) return null;
            return hash.ToLowerInvariant();
        }

        public static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return ToHex(sha.ComputeHash(bytes ?? new byte[0]));
        }

        public static string Sha256HexOfFile(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
                return ToHex(sha.ComputeHash(stream));
        }

        private static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static bool HashMatches(string path, string expectedSha256)
        {
            string expected = NormaliseHash(expectedSha256);
            if (expected == null || string.IsNullOrEmpty(path) || !File.Exists(path))
                return false;
            return string.Equals(Sha256HexOfFile(path), expected, StringComparison.Ordinal);
        }

        /// <summary>
        /// Where one zip entry may land, or null when it may not land at
        /// all. Absolute paths, drive letters, parent-directory steps and
        /// backslash tricks are all refused: a release zip contains a
        /// folder and a DLL, and anything reaching outside the staging
        /// folder is not our release, whatever its hash said.
        /// </summary>
        public static string SafeEntryPath(string destinationRoot, string entryName)
        {
            if (string.IsNullOrEmpty(destinationRoot) || string.IsNullOrEmpty(entryName))
                return null;
            string name = entryName.Replace('\\', '/');
            if (name.StartsWith("/", StringComparison.Ordinal)) return null;
            if (name.Length >= 2 && name[1] == ':') return null;
            foreach (string part in name.Split('/'))
            {
                if (part == ".." || part == ".") return null;
                if (part.IndexOf(':') >= 0) return null;
            }
            string root = Path.GetFullPath(destinationRoot);
            string full = Path.GetFullPath(Path.Combine(root,
                name.Replace('/', Path.DirectorySeparatorChar)));
            string rootWithSep = root.EndsWith(Path.DirectorySeparatorChar.ToString(),
                    StringComparison.Ordinal)
                ? root : root + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                return null;
            return full;
        }

        /// <summary>
        /// Unpack a verified release zip into the staging folder. Every
        /// entry is checked before any byte is written, the expected DLL
        /// must be present, and symbolic links are refused. Returns the
        /// staged DLL path; throws with a plain code when the zip is not
        /// shaped like our release.
        /// </summary>
        public static string ExtractReleaseZip(string zipPath, string destinationRoot)
        {
            Directory.CreateDirectory(destinationRoot);
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                var planned = new List<KeyValuePair<ZipArchiveEntry, string>>();
                string stagedDll = null;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                        entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                        continue;
                    string target = SafeEntryPath(destinationRoot, entry.FullName);
                    if (target == null)
                        throw new InvalidDataException("update-zip-entry-escapes");
                    // Unix symlink entries carry the file type in the high
                    // bits of the external attributes. A link inside the
                    // staging folder could point the DLL copy anywhere.
                    int unixMode = (entry.ExternalAttributes >> 16) & 0xFFFF;
                    if ((unixMode & 0xF000) == 0xA000)
                        throw new InvalidDataException("update-zip-entry-is-link");
                    planned.Add(new KeyValuePair<ZipArchiveEntry, string>(entry, target));
                    string normalised = entry.FullName.Replace('\\', '/');
                    if (string.Equals(normalised, "KhaiLongNoteSync/KhaiLongNoteSync.dll",
                            StringComparison.Ordinal))
                        stagedDll = target;
                }
                if (stagedDll == null)
                    throw new InvalidDataException("update-zip-has-no-dll");
                foreach (KeyValuePair<ZipArchiveEntry, string> item in planned)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(item.Value));
                    using (Stream input = item.Key.Open())
                    using (var output = new FileStream(item.Value, FileMode.Create,
                               FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                }
                return stagedDll;
            }
        }

        /// <summary>
        /// Swap the staged DLL into place, with the current one copied
        /// aside first and restored if anything goes wrong part-way. Runs
        /// in the helper after Notepad++ has closed; the same code is what
        /// the tests exercise against temporary folders.
        /// </summary>
        /// <returns>"applied" or "failed-rolled-back".</returns>
        public static string ApplyPendingUpdate(PendingUpdate pending)
        {
            if (pending == null || string.IsNullOrEmpty(pending.StagedDll) ||
                string.IsNullOrEmpty(pending.TargetDll) ||
                string.IsNullOrEmpty(pending.BackupDll))
                return "failed-rolled-back";
            string tempTarget = pending.TargetDll + ".update-tmp";
            try
            {
                if (!File.Exists(pending.StagedDll))
                    return "failed-rolled-back";
                Directory.CreateDirectory(Path.GetDirectoryName(pending.BackupDll));
                if (File.Exists(pending.TargetDll))
                    File.Copy(pending.TargetDll, pending.BackupDll, true);

                // Copy beside the target first, then move over it, so a
                // failure mid-copy never leaves a half-written DLL where
                // Notepad++ will load it.
                File.Copy(pending.StagedDll, tempTarget, true);
                if (!string.Equals(Sha256HexOfFile(tempTarget),
                        Sha256HexOfFile(pending.StagedDll), StringComparison.Ordinal))
                    throw new IOException("update-staged-copy-mismatch");
                if (File.Exists(pending.TargetDll)) File.Delete(pending.TargetDll);
                File.Move(tempTarget, pending.TargetDll);
                pending.Status = "applied";
                return "applied";
            }
            catch (Exception)
            {
                try { if (File.Exists(tempTarget)) File.Delete(tempTarget); }
                catch (Exception) { }
                try
                {
                    if (File.Exists(pending.BackupDll))
                        File.Copy(pending.BackupDll, pending.TargetDll, true);
                }
                catch (Exception) { /* the backup file itself remains for hand recovery */ }
                pending.Status = "failed-rolled-back";
                return "failed-rolled-back";
            }
        }

        /// <summary>
        /// Whether this account can write into a folder, proved by writing.
        /// ACL arithmetic lies in both directions; a probe file does not.
        /// </summary>
        public static bool DirectoryWritable(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return false;
                string probe = Path.Combine(folder,
                    ".khailongnotesync-write-probe-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "probe");
                File.Delete(probe);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
