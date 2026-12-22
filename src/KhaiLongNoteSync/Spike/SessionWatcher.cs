using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// Watches how often Notepad++ rewrites session.xml and its backup folder
    /// while it runs. Metadata only: file name, modification time and size.
    /// The contents of session.xml and of every backup file are never opened —
    /// a backup file is somebody's unsaved note, and the spike has no business
    /// reading it to answer a timing question.
    ///
    /// Two mechanisms on purpose. FileSystemWatcher gives the real timing but
    /// is known to drop or coalesce events under load; a five-second poll gives
    /// a floor that cannot miss a lasting change. Both feed the same comparison
    /// against the last known state, so an event is logged once, with the
    /// source that noticed it first.
    /// </summary>
    internal sealed class SessionWatcher : IDisposable
    {
        private sealed class FileState
        {
            public DateTime Modified;
            public long Size;
            public bool SameAs(FileState other)
            {
                return other != null && Modified == other.Modified && Size == other.Size;
            }
        }

        private readonly string _configRoot;
        private readonly string _sessionPath;
        private readonly string _backupDir;
        private readonly object _gate = new object();
        private readonly Dictionary<string, FileState> _known =
            new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);

        private FileSystemWatcher _rootWatcher;
        private FileSystemWatcher _backupWatcher;
        private Timer _poll;
        private bool _backupDirExisted;
        private bool _disposed;

        public SessionWatcher(string configRoot)
        {
            _configRoot = configRoot;
            _sessionPath = string.IsNullOrEmpty(configRoot) ? null : Path.Combine(configRoot, "session.xml");
            _backupDir = string.IsNullOrEmpty(configRoot) ? null : Path.Combine(configRoot, "backup");
        }

        public string SessionPath { get { return _sessionPath; } }
        public string BackupDir { get { return _backupDir; } }

        /// <summary>
        /// Logs where we think session.xml and backup live and whether they are
        /// really there. The config root is derived by walking two levels up
        /// from the plugins config directory, which is the usual layout but not
        /// a promise — a portable install or a redirected config can differ,
        /// and the log should show that instead of quietly watching nothing.
        /// </summary>
        public void LogLocations()
        {
            SpikeLog.Write("session_locations",
                "config_root_path", _configRoot ?? SpikeLog.Unknown,
                "config_root_exists", !string.IsNullOrEmpty(_configRoot) && Directory.Exists(_configRoot),
                "session_path", _sessionPath ?? SpikeLog.Unknown,
                "session_exists", _sessionPath != null && File.Exists(_sessionPath),
                "backup_path", _backupDir ?? SpikeLog.Unknown,
                "backup_exists", _backupDir != null && Directory.Exists(_backupDir));
        }

        public void Start()
        {
            Scan("initial", true);
            try
            {
                if (!string.IsNullOrEmpty(_configRoot) && Directory.Exists(_configRoot))
                {
                    _rootWatcher = new FileSystemWatcher(_configRoot, "session.xml");
                    Wire(_rootWatcher);
                }
            }
            catch (Exception ex) { SpikeLog.WriteException("watcher_root", ex); }
            StartBackupWatcher();
            _poll = new Timer(delegate { SafeScan("poll"); }, null, 5000, 5000);
        }

        private void StartBackupWatcher()
        {
            try
            {
                if (_backupWatcher != null || _backupDir == null || !Directory.Exists(_backupDir))
                    return;
                _backupWatcher = new FileSystemWatcher(_backupDir);
                Wire(_backupWatcher);
                SpikeLog.Write("backup_watcher_started", "path", _backupDir);
            }
            catch (Exception ex) { SpikeLog.WriteException("watcher_backup", ex); }
        }

        private void Wire(FileSystemWatcher watcher)
        {
            watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size |
                                   NotifyFilters.FileName | NotifyFilters.CreationTime;
            watcher.Changed += delegate { SafeScan("watcher"); };
            watcher.Created += delegate { SafeScan("watcher"); };
            watcher.Deleted += delegate { SafeScan("watcher"); };
            watcher.Renamed += delegate { SafeScan("watcher"); };
            watcher.Error += delegate(object sender, ErrorEventArgs e)
            {
                SpikeLog.WriteException("watcher_error", e.GetException());
            };
            watcher.EnableRaisingEvents = true;
        }

        /// <summary>Forces a full metadata snapshot, for the menu command.</summary>
        public void SnapshotNow(string reason)
        {
            Scan(reason, true);
        }

        private void SafeScan(string source)
        {
            try
            {
                if (!_disposed)
                    Scan(source, false);
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("session_scan_" + source, ex);
            }
        }

        private void Scan(string source, bool full)
        {
            lock (_gate)
            {
                bool backupExists = _backupDir != null && Directory.Exists(_backupDir);
                if (backupExists != _backupDirExisted)
                {
                    _backupDirExisted = backupExists;
                    SpikeLog.Write("backup_dir_presence",
                        "source", source, "exists", backupExists, "path", _backupDir ?? SpikeLog.Unknown);
                    if (backupExists)
                        StartBackupWatcher();
                }

                var seen = new Dictionary<string, FileState>(StringComparer.OrdinalIgnoreCase);
                AddFile(seen, _sessionPath);
                if (backupExists)
                {
                    string[] files;
                    try { files = Directory.GetFiles(_backupDir); }
                    catch (Exception ex) { SpikeLog.WriteException("backup_list", ex); files = new string[0]; }
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string file in files)
                        AddFile(seen, file);
                }

                if (full)
                {
                    SpikeLog.Write("session_snapshot",
                        "source", source,
                        "session_exists", _sessionPath != null && seen.ContainsKey(_sessionPath),
                        "backup_dir_exists", backupExists,
                        "backup_file_count", Math.Max(0, seen.Count - (_sessionPath != null && seen.ContainsKey(_sessionPath) ? 1 : 0)));
                }

                foreach (KeyValuePair<string, FileState> pair in seen)
                {
                    FileState before;
                    bool knownBefore = _known.TryGetValue(pair.Key, out before);
                    if (full || !knownBefore || !pair.Value.SameAs(before))
                    {
                        bool isSession = string.Equals(pair.Key, _sessionPath, StringComparison.OrdinalIgnoreCase);
                        var fields = new SpikeLog.Fields()
                            .Add("source", source)
                            .Add("kind", isSession ? "session_xml" : "backup_file")
                            .Add("change", !knownBefore ? "appeared" : (pair.Value.SameAs(before) ? "unchanged" : "modified"))
                            .Add("mtime", pair.Value.Modified)
                            .Add("size", pair.Value.Size);
                        if (knownBefore && !pair.Value.SameAs(before))
                        {
                            fields.Add("mtime_before", before.Modified)
                                  .Add("size_before", before.Size)
                                  .Add("seconds_since_previous_mtime",
                                       Math.Round((pair.Value.Modified - before.Modified).TotalSeconds, 3));
                        }
                        // Full path in a *_path field on purpose: a backup file
                        // name can be built from a tab title or a first line, so
                        // the redactor has to be able to hide it too.
                        fields.Add("path", pair.Key);
                        SpikeLog.Write(isSession ? "session_xml" : "backup_file", fields.ToArray());
                    }
                }

                var gone = new List<string>();
                foreach (string path in _known.Keys)
                {
                    if (!seen.ContainsKey(path))
                        gone.Add(path);
                }
                foreach (string path in gone)
                {
                    bool isSession = string.Equals(path, _sessionPath, StringComparison.OrdinalIgnoreCase);
                    SpikeLog.Write(isSession ? "session_xml" : "backup_file",
                        "source", source,
                        "kind", isSession ? "session_xml" : "backup_file",
                        "change", "disappeared",
                        "mtime_before", _known[path].Modified,
                        "size_before", _known[path].Size,
                        "path", path);
                }

                _known.Clear();
                foreach (KeyValuePair<string, FileState> pair in seen)
                    _known[pair.Key] = pair.Value;
            }
        }

        private static void AddFile(Dictionary<string, FileState> seen, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                    return;
                seen[path] = new FileState { Modified = info.LastWriteTime, Size = info.Length };
            }
            catch
            {
                // A file being replaced under us is normal here; the next poll
                // one second later will see the settled state.
            }
        }

        public void Dispose()
        {
            _disposed = true;
            try { if (_poll != null) _poll.Dispose(); } catch { }
            try { if (_rootWatcher != null) _rootWatcher.Dispose(); } catch { }
            try { if (_backupWatcher != null) _backupWatcher.Dispose(); } catch { }
        }
    }
}
