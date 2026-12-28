using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// "Update now" without a network or a real Notepad++: asset choice,
    /// hash agreement, zip safety, and the DLL swap with its rollback.
    /// The cases that matter are the refusals — a foreign URL, a hash that
    /// disagrees with itself, an entry reaching outside the staging
    /// folder — because each one is a way the button could install
    /// something that is not our release.
    /// </summary>
    public static class UpdateInstallTests
    {
        private static ReleaseInfo Release(string digest, string body)
        {
            return new ReleaseInfo
            {
                Version = "0.1.9.0",
                Tag = "v0.1.9",
                Body = body,
                Assets = new System.Collections.Generic.List<ReleaseAsset>
                {
                    new ReleaseAsset
                    {
                        Name = "KhaiLongNoteSync-v0.1.9-x86.zip",
                        DownloadUrl = UpdateInstall.DownloadPrefix +
                            "v0.1.9/KhaiLongNoteSync-v0.1.9-x86.zip",
                        DigestSha256 = digest,
                        Size = 100,
                    },
                    new ReleaseAsset
                    {
                        Name = "KhaiLongNoteSync-v0.1.9-x64.zip",
                        DownloadUrl = UpdateInstall.DownloadPrefix +
                            "v0.1.9/KhaiLongNoteSync-v0.1.9-x64.zip",
                        DigestSha256 = digest,
                        Size = 100,
                    },
                },
            };
        }

        private static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(),
                "kls-update-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string MakeZip(string dir, params string[] entries)
        {
            string zip = Path.Combine(dir,
                "release-" + Guid.NewGuid().ToString("N") + ".zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (string name in entries)
                {
                    ZipArchiveEntry entry = archive.CreateEntry(name);
                    using (Stream stream = entry.Open())
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes("content of " + name);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
            }
            return zip;
        }

        public static void Register()
        {
            T.Test("update install: the asset matches the machine architecture", delegate
            {
                ReleaseInfo release = Release(null, null);
                T.Equal("KhaiLongNoteSync-v0.1.9-x64.zip",
                    UpdateInstall.SelectAsset(release, "x64").Name, "x64 asset");
                T.Equal("KhaiLongNoteSync-v0.1.9-x86.zip",
                    UpdateInstall.SelectAsset(release, "x86").Name, "x86 asset");
                T.Equal("x64", UpdateInstall.ArchitectureOf(true), "64-bit process");
                T.Equal("x86", UpdateInstall.ArchitectureOf(false), "32-bit process");
            });

            T.Test("update install: a foreign download URL is refused", delegate
            {
                ReleaseInfo release = Release(null, null);
                release.Assets[1].DownloadUrl =
                    "https://example.com/KhaiLongNoteSync-v0.1.9-x64.zip";
                T.True(UpdateInstall.SelectAsset(release, "x64") == null,
                    "only this repository's release area may be downloaded from");
                release.Assets[1].DownloadUrl = UpdateInstall.DownloadPrefix +
                    "v9.9.9/KhaiLongNoteSync-v0.1.9-x64.zip";
                T.True(UpdateInstall.SelectAsset(release, "x64") == null,
                    "the tag in the URL must be the announced tag");
            });

            T.Test("update install: digest and release notes must agree", delegate
            {
                string hash = new string('a', 64);
                string other = new string('b', 64);
                string body = "| `KhaiLongNoteSync-v0.1.9-x64.zip` | `" + hash + "` |";
                ReleaseAsset asset = UpdateInstall.SelectAsset(Release(hash, body), "x64");
                T.Equal(hash, UpdateInstall.ExpectedSha256(asset, body),
                    "both publications agree");
                T.True(UpdateInstall.ExpectedSha256(asset,
                    body.Replace(hash, other)) == null,
                    "disagreement stops the install");
                T.Equal(hash, UpdateInstall.ExpectedSha256(asset, null),
                    "digest alone verifies");
                ReleaseAsset noDigest = UpdateInstall.SelectAsset(Release(null, body), "x64");
                T.Equal(hash, UpdateInstall.ExpectedSha256(noDigest, body),
                    "release notes alone verify");
                T.True(UpdateInstall.ExpectedSha256(noDigest, null) == null,
                    "nothing published to verify against is a stop");
                T.Equal(hash, UpdateInstall.NormaliseHash("sha256:" + hash.ToUpperInvariant()),
                    "digest prefix and case normalised");
                T.True(UpdateInstall.NormaliseHash("sha256:not-a-hash") == null,
                    "a malformed digest is no digest");
            });

            T.Test("update install: hash of the downloaded file, match and mismatch", delegate
            {
                string dir = TempDir();
                try
                {
                    string file = Path.Combine(dir, "update.zip");
                    File.WriteAllBytes(file, Encoding.UTF8.GetBytes("the real zip"));
                    string hash = UpdateInstall.Sha256HexOfFile(file);
                    T.True(UpdateInstall.HashMatches(file, hash), "matching hash");
                    T.False(UpdateInstall.HashMatches(file, new string('0', 64)),
                        "mismatching hash");
                    T.False(UpdateInstall.HashMatches(file, null), "no expected hash");
                }
                finally { Directory.Delete(dir, true); }
            });

            T.Test("update install: zip entries cannot escape the staging folder", delegate
            {
                string dir = TempDir();
                try
                {
                    T.True(UpdateInstall.SafeEntryPath(dir, "../evil.dll") == null,
                        "parent step refused");
                    T.True(UpdateInstall.SafeEntryPath(dir, "KhaiLongNoteSync/../../evil.dll") == null,
                        "buried parent step refused");
                    T.True(UpdateInstall.SafeEntryPath(dir, "..\\evil.dll") == null,
                        "backslash parent step refused");
                    T.True(UpdateInstall.SafeEntryPath(dir, "/etc/passwd") == null,
                        "absolute path refused");
                    T.True(UpdateInstall.SafeEntryPath(dir, "C:/Windows/evil.dll") == null,
                        "drive path refused");
                    T.True(UpdateInstall.SafeEntryPath(dir,
                        "KhaiLongNoteSync/KhaiLongNoteSync.dll") != null,
                        "the real entry lands inside");

                    string zip = MakeZip(dir,
                        "KhaiLongNoteSync/KhaiLongNoteSync.dll", "../evil.dll");
                    string staging = Path.Combine(dir, "staging");
                    bool refused = false;
                    try { UpdateInstall.ExtractReleaseZip(zip, staging); }
                    catch (InvalidDataException) { refused = true; }
                    T.True(refused, "an escaping zip is refused whole");
                    T.False(File.Exists(Path.Combine(dir, "evil.dll")),
                        "nothing was written outside");
                    T.False(File.Exists(Path.Combine(staging,
                        "KhaiLongNoteSync", "KhaiLongNoteSync.dll")),
                        "and nothing was written inside either");
                }
                finally { Directory.Delete(dir, true); }
            });

            T.Test("update install: a well-shaped zip stages its DLL", delegate
            {
                string dir = TempDir();
                try
                {
                    string zip = MakeZip(dir,
                        "KhaiLongNoteSync/KhaiLongNoteSync.dll",
                        "KhaiLongNoteSync/LICENSE");
                    string staged = UpdateInstall.ExtractReleaseZip(
                        zip, Path.Combine(dir, "staging"));
                    T.True(File.Exists(staged), "staged DLL exists");
                    T.True(staged.EndsWith("KhaiLongNoteSync.dll", StringComparison.Ordinal),
                        "staged path is the DLL");

                    string noDll = MakeZip(dir, "KhaiLongNoteSync/LICENSE");
                    bool refused = false;
                    try
                    {
                        UpdateInstall.ExtractReleaseZip(noDll, Path.Combine(dir, "other"));
                    }
                    catch (InvalidDataException) { refused = true; }
                    T.True(refused, "a zip without the DLL is not our release");
                }
                finally { Directory.Delete(dir, true); }
            });

            T.Test("update install: apply backs up first, then swaps", delegate
            {
                string dir = TempDir();
                try
                {
                    string target = Path.Combine(dir, "plugins", "KhaiLongNoteSync.dll");
                    string staged = Path.Combine(dir, "staging", "KhaiLongNoteSync.dll");
                    string backup = Path.Combine(dir, "backup", "KhaiLongNoteSync.dll");
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    Directory.CreateDirectory(Path.GetDirectoryName(staged));
                    File.WriteAllText(target, "old dll");
                    File.WriteAllText(staged, "new dll");
                    var pending = new PendingUpdate
                    {
                        Version = "0.1.9.0", StagedDll = staged,
                        TargetDll = target, BackupDll = backup, Status = "staged",
                    };
                    T.Equal("applied", UpdateInstall.ApplyPendingUpdate(pending), "swap");
                    T.Equal("new dll", File.ReadAllText(target), "new DLL in place");
                    T.Equal("old dll", File.ReadAllText(backup), "old DLL backed up");
                    T.Equal("applied", pending.Status, "status recorded");
                }
                finally { Directory.Delete(dir, true); }
            });

            T.Test("update install: a failed swap rolls back to the old DLL", delegate
            {
                string dir = TempDir();
                try
                {
                    string target = Path.Combine(dir, "plugins", "KhaiLongNoteSync.dll");
                    string backup = Path.Combine(dir, "backup", "KhaiLongNoteSync.dll");
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.WriteAllText(target, "old dll");
                    var pending = new PendingUpdate
                    {
                        Version = "0.1.9.0",
                        StagedDll = Path.Combine(dir, "missing.dll"),
                        TargetDll = target, BackupDll = backup, Status = "staged",
                    };
                    T.Equal("failed-rolled-back",
                        UpdateInstall.ApplyPendingUpdate(pending), "missing staged DLL");
                    T.Equal("old dll", File.ReadAllText(target),
                        "the old DLL is untouched");
                }
                finally { Directory.Delete(dir, true); }
            });

            T.Test("update install: pending state round-trips and expires", delegate
            {
                string dir = TempDir();
                try
                {
                    string staged = Path.Combine(dir, "KhaiLongNoteSync.dll");
                    File.WriteAllText(staged, "new dll");
                    var pending = new PendingUpdate
                    {
                        Version = "0.1.9.0", Tag = "v0.1.9", Architecture = "x64",
                        StagedDll = staged, TargetDll = Path.Combine(dir, "target.dll"),
                        BackupDll = Path.Combine(dir, "backup.dll"),
                        NotepadExe = "notepad++.exe", RestartAfter = true,
                        CreatedUtc = "2026-12-28T04:00:00Z", Status = "staged",
                    };
                    PendingUpdate back = PendingUpdate.FromJson(pending.ToJson());
                    T.Equal("0.1.9.0", back.Version, "version survives");
                    T.True(back.RestartAfter, "restart choice survives");
                    T.True(back.IsStillPending("0.1.8.0"), "newer than running");
                    T.False(back.IsStillPending("0.1.9.0"),
                        "once running it, no longer pending");
                    back.Status = "applied";
                    T.False(back.IsStillPending("0.1.8.0"), "applied is not pending");
                }
                finally { Directory.Delete(dir, true); }
            });

            T.Test("update install: assets and digest parse from the API answer", delegate
            {
                string hash = new string('c', 64);
                string body = "{\"tag_name\":\"v0.1.9\"," +
                    "\"html_url\":\"https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/v0.1.9\"," +
                    "\"published_at\":\"2026-12-28T03:00:00Z\",\"body\":\"notes\"," +
                    "\"assets\":[{\"name\":\"KhaiLongNoteSync-v0.1.9-x64.zip\"," +
                    "\"browser_download_url\":\"" + UpdateInstall.DownloadPrefix +
                    "v0.1.9/KhaiLongNoteSync-v0.1.9-x64.zip\"," +
                    "\"digest\":\"sha256:" + hash + "\",\"size\":12345}]}";
                UpdateCheckResult r = UpdateCheck.Evaluate(200, body, "0.1.8.0", null);
                T.Equal("update-available", r.Code, "newer release");
                ReleaseAsset asset = UpdateInstall.SelectAsset(r.Release, "x64");
                T.True(asset != null, "asset selected");
                T.Equal(hash, asset.DigestSha256, "digest parsed");
                T.Equal(12345L, asset.Size, "size parsed");
            });
        }
    }
}
