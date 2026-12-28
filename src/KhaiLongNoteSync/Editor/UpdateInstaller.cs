using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Spike;
using KhaiLongNoteSync.Ui;

namespace KhaiLongNoteSync.Editor
{
    /// <summary>
    /// The Windows half of "Update now": fetch the verified zip, stage it,
    /// and hand the DLL swap to a small helper process that waits for
    /// Notepad++ to close.
    ///
    /// Why a helper at all: the running plugin DLL is loaded into
    /// Notepad++ and locked, so it cannot be replaced in place. The helper
    /// is a plain PowerShell script written beside the staged DLL — visible,
    /// inspectable, no new binary — that waits for this Notepad++ process
    /// to exit, copies the current DLL to the backup path, copies the
    /// staged DLL beside the target and moves it over, verifies the copy
    /// by hash, rolls back from the backup on any failure, records the
    /// outcome in the pending-update file, and reopens Notepad++ when the
    /// user asked for that. When the plugin folder is under Program Files
    /// and this account cannot write there, the helper is started elevated
    /// and Windows asks; declining leaves everything untouched and is
    /// reported, never silent.
    ///
    /// The download trusts narrowly. The first URL must be this
    /// repository's own release download path (enforced in Core), redirects
    /// may only go to GitHub's own hosts, and the zip is discarded unless
    /// its SHA-256 matches the published digest and release notes.
    /// </summary>
    internal static class UpdateInstaller
    {
        public static string StagingRoot(string pluginDir)
        {
            return Path.Combine(pluginDir, "update-staging");
        }

        public static string PendingPath(string pluginDir)
        {
            return Path.Combine(StagingRoot(pluginDir), "pending-update.json");
        }

        public static PendingUpdate LoadPending(string pluginDir)
        {
            try
            {
                string path = PendingPath(pluginDir);
                if (!File.Exists(path)) return null;
                return PendingUpdate.FromJson(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("update_pending_load", ex);
                return null;
            }
        }

        public static void SavePending(string pluginDir, PendingUpdate pending)
        {
            Directory.CreateDirectory(StagingRoot(pluginDir));
            LocalStore.WriteAtomicText(PendingPath(pluginDir), pending.ToJson());
        }

        public static void ClearPending(string pluginDir)
        {
            try
            {
                string path = PendingPath(pluginDir);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) { SpikeLog.WriteException("update_pending_clear", ex); }
        }

        /// <summary>
        /// Download, verify and stage one release. Returns the pending
        /// update ready to apply, or null with <paramref name="errorCode"/>
        /// naming the refusal: no-asset, no-hash, hash-mismatch, cancelled,
        /// download-failed, stage-failed. Nothing is staged on a refusal.
        /// </summary>
        public static PendingUpdate DownloadAndStage(
            string pluginDir, ReleaseInfo release, string architecture,
            SyncDialogs.UpdateProgressDialog progress, out string errorCode)
        {
            errorCode = null;
            ReleaseAsset asset = UpdateInstall.SelectAsset(release, architecture);
            if (asset == null) { errorCode = "no-asset"; return null; }
            string expected = UpdateInstall.ExpectedSha256(asset, release.Body);
            if (expected == null) { errorCode = "no-hash"; return null; }

            string staging = Path.Combine(StagingRoot(pluginDir), release.Tag);
            string zipPath = Path.Combine(staging, asset.Name);
            try
            {
                Directory.CreateDirectory(staging);
                if (!Download(asset.DownloadUrl, zipPath, asset.Size, progress))
                {
                    errorCode = progress != null && progress.Cancelled
                        ? "cancelled" : "download-failed";
                    TryDelete(zipPath);
                    return null;
                }
                if (!UpdateInstall.HashMatches(zipPath, expected))
                {
                    SpikeLog.Write("update_install", "result", "hash-mismatch",
                        "version", release.Version);
                    TryDelete(zipPath);
                    errorCode = "hash-mismatch";
                    return null;
                }
                string unpacked = Path.Combine(staging, "unpacked");
                if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
                string stagedDll = UpdateInstall.ExtractReleaseZip(zipPath, unpacked);
                TryDelete(zipPath);

                string targetDll = Assembly.GetExecutingAssembly().Location;
                var pending = new PendingUpdate
                {
                    Version = release.Version,
                    Tag = release.Tag,
                    Architecture = architecture,
                    StagedDll = stagedDll,
                    TargetDll = targetDll,
                    BackupDll = Path.Combine(StagingRoot(pluginDir), "backup",
                        "KhaiLongNoteSync-" + TabSyncController.CurrentVersion + ".dll"),
                    NotepadExe = CurrentNotepadExe(),
                    RestartAfter = false,
                    CreatedUtc = CoreUtil.ToUtcString(DateTime.UtcNow),
                    Status = "staged",
                };
                SavePending(pluginDir, pending);
                SpikeLog.Write("update_install", "result", "staged",
                    "version", release.Version, "architecture", architecture);
                return pending;
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("update_stage", ex);
                TryDelete(zipPath);
                errorCode = "stage-failed";
                return null;
            }
        }

        private static string CurrentNotepadExe()
        {
            try { return Process.GetCurrentProcess().MainModule.FileName; }
            catch (Exception) { return null; }
        }

        private static void TryDelete(string path)
        {
            try { if (path != null && File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
        }

        /// <summary>
        /// Stream the zip to disk with progress. Redirects are followed by
        /// hand so each hop can be checked: GitHub serves release assets
        /// from its own storage hosts, and those are the only hosts this
        /// will ever talk to.
        /// </summary>
        private static bool Download(string url, string destination, long expectedSize,
            SyncDialogs.UpdateProgressDialog progress)
        {
            try
            {
                if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) == 0)
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch (Exception) { }

            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = true,
                UseDefaultCredentials = false,
            };
            using (var client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromMinutes(10);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "KhaiLongNoteSync/" + TabSyncController.CurrentVersion);
                string current = url;
                for (int hop = 0; hop < 6; hop++)
                {
                    if (progress != null && progress.Cancelled) return false;
                    using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                    using (HttpResponseMessage response = client.SendAsync(request,
                               HttpCompletionOption.ResponseHeadersRead)
                               .GetAwaiter().GetResult())
                    {
                        int status = (int)response.StatusCode;
                        if (status >= 300 && status < 400 &&
                            response.Headers.Location != null)
                        {
                            Uri next = response.Headers.Location.IsAbsoluteUri
                                ? response.Headers.Location
                                : new Uri(new Uri(current), response.Headers.Location);
                            if (!IsGitHubHost(next)) return false;
                            current = next.ToString();
                            continue;
                        }
                        if (!response.IsSuccessStatusCode) return false;
                        long total = response.Content.Headers.ContentLength
                                     ?? expectedSize;
                        using (Stream input = response.Content.ReadAsStreamAsync()
                                   .GetAwaiter().GetResult())
                        using (var output = new FileStream(destination, FileMode.Create,
                                   FileAccess.Write, FileShare.None))
                        {
                            var buffer = new byte[64 * 1024];
                            long done = 0;
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                if (progress != null && progress.Cancelled) return false;
                                output.Write(buffer, 0, read);
                                done += read;
                                if (progress != null) progress.Report(done, total);
                            }
                        }
                        return true;
                    }
                }
                return false;
            }
        }

        private static bool IsGitHubHost(Uri uri)
        {
            if (uri == null || uri.Scheme != Uri.UriSchemeHttps) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "github.com" ||
                   host == "objects.githubusercontent.com" ||
                   host == "release-assets.githubusercontent.com" ||
                   host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
        }

        /// <summary>
        /// Start the helper that waits for this Notepad++ to close and then
        /// swaps the DLL. Returns false with a code when the helper could
        /// not start — most often the user declining the administrator
        /// prompt for a Program Files install.
        /// </summary>
        public static bool StartHelper(string pluginDir, PendingUpdate pending,
            out string errorCode)
        {
            errorCode = null;
            try
            {
                string scriptPath = Path.Combine(StagingRoot(pluginDir),
                    "apply-update.ps1");
                Directory.CreateDirectory(StagingRoot(pluginDir));
                File.WriteAllText(scriptPath, HelperScript, new UTF8Encoding(false));
                SavePending(pluginDir, pending);

                string targetFolder = Path.GetDirectoryName(pending.TargetDll);
                bool writable = UpdateInstall.DirectoryWritable(targetFolder);
                int pid = Process.GetCurrentProcess().Id;
                string arguments =
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath +
                    "\" -PendingFile \"" + PendingPath(pluginDir) +
                    "\" -WaitForPid " + pid;
                var start = new ProcessStartInfo("powershell.exe", arguments)
                {
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                };
                if (!writable) start.Verb = "runas";
                Process.Start(start);
                SpikeLog.Write("update_install", "result", "helper-started",
                    "version", pending.Version, "elevated", !writable,
                    "restart", pending.RestartAfter);
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // 1223 is the user saying no at the elevation prompt.
                SpikeLog.WriteException("update_helper_start", ex);
                errorCode = ex.NativeErrorCode == 1223
                    ? "admin-declined" : "helper-failed";
                return false;
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("update_helper_start", ex);
                errorCode = "helper-failed";
                return false;
            }
        }

        public static bool TargetWritable(PendingUpdate pending)
        {
            return pending != null && UpdateInstall.DirectoryWritable(
                Path.GetDirectoryName(pending.TargetDll));
        }

        // The helper mirrors UpdateInstall.ApplyPendingUpdate: back the
        // current DLL up first, copy beside the target, verify by hash,
        // move over, roll back from the backup on any failure, and record
        // the outcome in the pending file either way.
        private const string HelperScript = @"
param(
    [Parameter(Mandatory=$true)][string]$PendingFile,
    [Parameter(Mandatory=$true)][int]$WaitForPid
)
$ErrorActionPreference = 'Stop'
function Set-Status($pending, $status) {
    $pending.status = $status
    $pending | ConvertTo-Json | Set-Content -LiteralPath $PendingFile -Encoding UTF8
}
try {
    $pending = Get-Content -LiteralPath $PendingFile -Raw | ConvertFrom-Json
    try { Wait-Process -Id $WaitForPid -ErrorAction SilentlyContinue } catch {}
    # Give the process a moment to release the DLL handle fully.
    Start-Sleep -Milliseconds 500
    $tempTarget = $pending.targetDll + '.update-tmp'
    try {
        if (-not (Test-Path -LiteralPath $pending.stagedDll)) { throw 'staged dll missing' }
        $backupDir = Split-Path -Parent $pending.backupDll
        if (-not (Test-Path -LiteralPath $backupDir)) {
            New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
        }
        if (Test-Path -LiteralPath $pending.targetDll) {
            Copy-Item -LiteralPath $pending.targetDll -Destination $pending.backupDll -Force
        }
        Copy-Item -LiteralPath $pending.stagedDll -Destination $tempTarget -Force
        $stagedHash = (Get-FileHash -LiteralPath $pending.stagedDll -Algorithm SHA256).Hash
        $tempHash = (Get-FileHash -LiteralPath $tempTarget -Algorithm SHA256).Hash
        if ($stagedHash -ne $tempHash) { throw 'staged copy hash mismatch' }
        if (Test-Path -LiteralPath $pending.targetDll) {
            Remove-Item -LiteralPath $pending.targetDll -Force
        }
        Move-Item -LiteralPath $tempTarget -Destination $pending.targetDll -Force
        Set-Status $pending 'applied'
    } catch {
        try { if (Test-Path -LiteralPath $tempTarget) { Remove-Item -LiteralPath $tempTarget -Force } } catch {}
        try {
            if (Test-Path -LiteralPath $pending.backupDll) {
                Copy-Item -LiteralPath $pending.backupDll -Destination $pending.targetDll -Force
            }
        } catch {}
        Set-Status $pending 'failed-rolled-back'
    }
    if ($pending.restartAfter -and $pending.notepadExe -and
        (Test-Path -LiteralPath $pending.notepadExe)) {
        Start-Process -FilePath $pending.notepadExe
    }
} catch {
    # Nothing sensible left to do; the pending file keeps its old status
    # and the next plugin start reports the update as still staged.
}
";
    }
}
