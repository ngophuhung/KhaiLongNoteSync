using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Google;
using KhaiLongNoteSync.Spike;
using KhaiLongNoteSync.Ui;

namespace KhaiLongNoteSync.Editor
{
    internal sealed class NoteRow
    {
        public NoteState State;
        public long Bytes;
        public bool IsOpen;
        public string LastMachine;
        public string LastTimeUtc;
        public bool FileMissing;
    }

    internal sealed class SyncSnapshot
    {
        public List<NoteRow> Rows = new List<NoteRow>();
        public List<ReviewItem> Reviews = new List<ReviewItem>();
        public string AccountEmail;
        public bool SignedIn;
        public bool HasClient;
        public string RunStatus;
        public string ErrorCode;
        public DateTime? LastSyncUtc;
        public int RemoteRevisionCount;
        public int KnownRevisionCount;
        public string MachineName;
        public bool Syncing;
        public string ProgressPhase;
        public int ProgressDone;
        public int ProgressTotal;
        public bool ReadOnlyInstance;
        public string HaltDetail;
        public int AdoptionWaiting;
        public string CurrentVersion;
        public ReleaseInfo UpdateRelease;
        public string PendingUpdateVersion;
    }

    /// <summary>
    /// The editor side of sync: which tabs are notes, when a note may be saved,
    /// when remote content may enter a tab, and what happens when the answer
    /// to any of those is "not sure".
    ///
    /// The rules that shape everything here came from a real startup log, not
    /// from the manual. Before NPPN_READY the plugin only watches, because
    /// Notepad++ reuses its initial empty buffer for a restored tab, so a
    /// buffer id seen early is not an identity. A tab name is never an
    /// identity either: "new 1" appeared twice in one session, once as a real
    /// restored note and once as the invisible buffer of an empty second
    /// view. Notes are known by the file the plugin gave them and the id in
    /// their state; untitled tabs that existed at READY belong to the
    /// adoption dialog, however much the user edits them afterwards, because
    /// quietly adopting somebody's old drafts is exactly what this plugin
    /// promised not to do.
    ///
    /// Nothing here touches a real file outside the notes folder. That is a
    /// later stage with its own design, and "saving it just in case" is how
    /// the expensive kind of bug gets in.
    /// </summary>
    internal static partial class TabSyncController
    {
        private sealed class Track
        {
            public long BufferId;
            public string NoteId;
            public bool PreExisting;
            public bool Excluded;
            public bool RealFile;
            public DateTime? FirstEditUtc;
            public DateTime? LastEditUtc;
            public bool Dirty;
            public DateTime NextConvertTryUtc = DateTime.MinValue;
        }

        private static string _pluginDir;
        private static string _configRoot;
        private static LocalStore _local;
        private static CoreOptions _options;
        private static MachineIdentity _machine;
        private static readonly Dictionary<long, Track> _buffers = new Dictionary<long, Track>();
        private static readonly object _openGate = new object();
        private static HashSet<string> _openNoteIds = new HashSet<string>();
        private static bool _ready;
        private static bool _scanning;
        private static bool _syncing;
        private static volatile string _progressPhase;
        private static volatile int _progressDone;
        private static volatile int _progressTotal;
        private static DateTime _lastProgressRefreshUtc = DateTime.MinValue;
        private static bool _inTick;
        private static bool _readOnly;
        private static Mutex _ownerMutex;
        private static bool _ownerMutexHeld;
        private static System.Windows.Forms.Timer _timer;
        private static int _adoptionWaiting;
        private static bool _adoptionCheckedThisSession;
        private static Control _uiMarshaller;
        private static bool _prepared;
        private static bool _initialised;
        private static GoogleCommands.Context _google;
        private static SyncReport _lastReport;
        private static DateTime? _lastSyncUtc;
        private static DateTime _nextPollUtc = DateTime.MaxValue;
        private static DateTime _nextFullUtc = DateTime.MaxValue;
        private static DateTime? _pushDueUtc;
        private static DateTime? _pushCapUtc;
        private static bool _autoNewTabs = true;
        private static bool _autoOpenNew = true;
        private static int _autoOpenLimit = 50;
        private static string _haltShownFor;
        private static bool _updateCheckEnabled = true;
        private static DateTime? _updateLastCheckUtc;
        private static string _updateSkippedVersion;
        private static ReleaseInfo _knownUpdate;
        private static bool _updateChecking;
        private static bool _updateCheckedThisSession;
        private static DateTime _nextUpdateCheckUtc = DateTime.MaxValue;

        public static string LastRunStatus
        {
            get { return _lastReport == null ? null : _lastReport.Status; }
        }

        public static string LastErrorCode
        {
            get { return _lastReport == null ? null : _lastReport.ErrorCode; }
        }

        public static bool AutoNewTabs { get { return _autoNewTabs; } }
        public static bool UpdateCheckEnabled { get { return _updateCheckEnabled; } }

        public static string CurrentVersion
        {
            get
            {
                try
                {
                    Version version = Assembly.GetExecutingAssembly().GetName().Version;
                    return version == null ? "0.0.0.0" : version.ToString();
                }
                catch (Exception) { return "0.0.0.0"; }
            }
        }

        // ---- lifecycle -----------------------------------------------------

        /// <summary>
        /// setInfo only hands over folders. Creating the store, minting the
        /// machine identity and claiming the instance all wait for
        /// NPPN_READY: before that, Notepad++ has no window yet, and work
        /// done then is work that can hang a window nobody has seen.
        /// </summary>
        public static void Prepare(string pluginDir, string configRoot)
        {
            _pluginDir = pluginDir;
            _configRoot = configRoot;
            _prepared = true;
        }

        private static void EnsureInitialised()
        {
            if (_initialised || !_prepared) return;
            _initialised = true;
            BootLog.Write("boot_sync_init_begin");
            try
            {
                _options = new CoreOptions();
                _local = new LocalStore(_pluginDir, _options);
                _machine = _local.LoadOrCreateMachine(Environment.MachineName);
                _options.MachineId = _machine.MachineId;
                _options.MachineName = _machine.MachineName;
                _options.ShouldDeferApply = IsOpenNote;
                _options.Progress = OnSyncProgress;
                LoadSettings();
                ClaimInstance();
                BootLog.Write("boot_sync_init_done", "read_only", _readOnly);
            }
            catch (Exception ex)
            {
                _local = null;
                BootLog.WriteException("sync_init", ex);
                SpikeLog.WriteException("sync_init", ex);
            }
        }

        /// <summary>
        /// One window owns sync. A second Notepad++ on the same machine shows
        /// state and says who is in charge, because two engines writing one
        /// store would be a conflict generator, not a feature.
        ///
        /// A named mutex scoped to this logon session, never a lock file: a
        /// file created by an administrator account, or left behind by a
        /// crash, would make every later ordinary-account window read-only
        /// forever, and opening it could block on sharing rules. WaitOne(0)
        /// cannot wait at all, and Windows releases the mutex when the
        /// process dies, however it dies.
        /// </summary>
        private static void ClaimInstance()
        {
            try
            {
                string name = "Local\\KhaiLongNoteSync-owner-"
                    + Math.Abs((_pluginDir ?? "").ToLowerInvariant().GetHashCode())
                        .ToString(System.Globalization.CultureInfo.InvariantCulture);
                bool created;
                _ownerMutex = new Mutex(false, name, out created);
                _ownerMutexHeld = _ownerMutex.WaitOne(0, false);
                _readOnly = !_ownerMutexHeld;
                SpikeLog.Write("sync_instance",
                    "role", _readOnly ? "read_only_second_window" : "owner");
            }
            catch (AbandonedMutexException)
            {
                // The previous owner died holding it. That makes this window
                // the owner, which is the whole point of a mutex over a file.
                _ownerMutexHeld = true;
                _readOnly = false;
            }
            catch (Exception ex)
            {
                // Failing to claim must not fail startup. Read-only is the
                // safe side: notes stay put and the panel says why.
                _readOnly = true;
                SpikeLog.WriteException("sync_instance_mutex", ex);
            }
        }

        public static void OnReady()
        {
            if (_ready) return;
            _ready = true;
            BootLog.Write("boot_sync_ready_begin");
            EnsureInitialised();
            if (_local == null)
            {
                BootLog.Write("boot_sync_ready_inert");
                return;
            }
            try
            {
                // Notepad++ is a native program: there is no WinForms
                // SynchronizationContext on its UI thread for a plugin to
                // borrow, and SynchronizationContext.Current is null here.
                // Posting through a null context used to run sync results
                // on the background thread, where SendMessage into the
                // editor and WinForms calls can hang or crash the host.
                // A hidden control created on this thread is the marshaller.
                _uiMarshaller = new Control();
                IntPtr handle = _uiMarshaller.Handle;
                BootLog.Write("boot_ui_marshaller", "handle_created", handle != IntPtr.Zero);
                // The listing at READY is the first one worth believing.
                foreach (TabInfo tab in NppEditor.ListTabs())
                {
                    if (_buffers.ContainsKey(tab.BufferId)) continue;
                    _buffers[tab.BufferId] = Classify(tab.BufferId, tab.Path, true);
                }
                RefreshOpenNotes();
                int notes = 0, untitled = 0;
                foreach (Track track in _buffers.Values)
                {
                    if (track.NoteId != null) notes++;
                    else if (!track.RealFile) untitled++;
                }
                SpikeLog.Write("sync_ready", "buffers", _buffers.Count, "note_tabs", notes,
                    "untitled_preexisting", untitled, "read_only", _readOnly,
                    "signed_in", SignedIn(), "auto_new_tabs", _autoNewTabs);

                _timer = new System.Windows.Forms.Timer();
                _timer.Interval = 1000;
                _timer.Tick += delegate { Tick(); };
                _timer.Start();
                GoogleCommands.RefreshAccountMenu();

                if (!_readOnly) ArmPendingUpdate();
                if (!_readOnly)
                {
                    // The daily update check waits well past startup and
                    // runs on its own thread; a slow proxy must never be
                    // something Notepad++ waits for. The first sync usually
                    // triggers it sooner, in FinishSync.
                    _nextUpdateCheckUtc = DateTime.UtcNow.AddSeconds(60);
                }
                if (!_readOnly && SignedIn())
                {
                    // Not inside NPPN_READY itself. The first sync waits for
                    // the timer, by which time Notepad++ has finished
                    // opening and the user can see what is happening.
                    _nextPollUtc = DateTime.UtcNow.AddSeconds(35);
                    _nextFullUtc = DateTime.UtcNow.AddSeconds(15);
                }
                BootLog.Write("boot_sync_ready_done");
            }
            catch (Exception ex)
            {
                BootLog.WriteException("sync_ready", ex);
                SpikeLog.WriteException("sync_ready", ex);
            }
        }

        public static void CleanUp()
        {
            BootLog.Guard("sync_cleanup", delegate
            {
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); _timer = null; }
                SyncPanel.ShutdownPanel();
                if (_uiMarshaller != null) { _uiMarshaller.Dispose(); _uiMarshaller = null; }
                if (_ownerMutex != null)
                {
                    if (_ownerMutexHeld)
                    {
                        try { _ownerMutex.ReleaseMutex(); } catch { }
                        _ownerMutexHeld = false;
                    }
                    _ownerMutex.Dispose();
                    _ownerMutex = null;
                }
            });
        }

        // ---- settings ------------------------------------------------------

        private static string SettingsPath { get { return Path.Combine(_pluginDir, "sync-settings.json"); } }

        private static void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                Dictionary<string, object> obj = Json.ParseObject(File.ReadAllText(SettingsPath, Encoding.UTF8));
                _autoNewTabs = Json.GetBool(obj, "autoNewTabs", true);
                _autoOpenNew = Json.GetBool(obj, "autoOpenNewNotes", true);
                object limit;
                if (obj.TryGetValue("autoOpenLimit", out limit) && limit is long)
                    _autoOpenLimit = (int)Math.Max(0, Math.Min(500, (long)limit));
                _updateCheckEnabled = Json.GetBool(obj, "updateCheckEnabled", true);
                DateTime lastCheck;
                if (CoreUtil.TryParseUtc(Json.GetString(obj, "updateLastCheckUtc"), out lastCheck))
                    _updateLastCheckUtc = lastCheck;
                _updateSkippedVersion = Json.GetString(obj, "updateSkippedVersion");
                string knownVersion = Json.GetString(obj, "updateKnownVersion");
                if (knownVersion != null &&
                    UpdateCheck.CompareVersions(knownVersion, CurrentVersion) > 0 &&
                    (_updateSkippedVersion == null ||
                     UpdateCheck.CompareVersions(knownVersion, _updateSkippedVersion) > 0))
                {
                    DateTime published;
                    _knownUpdate = new ReleaseInfo
                    {
                        Version = UpdateCheck.NormaliseVersion(knownVersion) ?? knownVersion,
                        Tag = Json.GetString(obj, "updateKnownTag"),
                        HtmlUrl = UpdateCheck.SafeReleaseUrl(Json.GetString(obj, "updateKnownUrl")),
                        PublishedUtc = CoreUtil.TryParseUtc(
                            Json.GetString(obj, "updateKnownPublishedUtc"), out published)
                            ? (DateTime?)published : null,
                    };
                }
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_settings_load", ex); }
        }

        private static void SaveSettings()
        {
            try
            {
                LocalStore.WriteAtomicText(SettingsPath, Json.StringifyPretty(new Dictionary<string, object>
                {
                    { "autoNewTabs", _autoNewTabs },
                    { "autoOpenNewNotes", _autoOpenNew },
                    { "autoOpenLimit", (long)_autoOpenLimit },
                    { "updateCheckEnabled", _updateCheckEnabled },
                    { "updateLastCheckUtc", _updateLastCheckUtc.HasValue
                        ? CoreUtil.ToUtcString(_updateLastCheckUtc.Value) : null },
                    { "updateSkippedVersion", _updateSkippedVersion },
                    { "updateKnownVersion", _knownUpdate == null ? null : _knownUpdate.Version },
                    { "updateKnownTag", _knownUpdate == null ? null : _knownUpdate.Tag },
                    { "updateKnownUrl", _knownUpdate == null ? null : _knownUpdate.HtmlUrl },
                    { "updateKnownPublishedUtc", _knownUpdate != null && _knownUpdate.PublishedUtc.HasValue
                        ? CoreUtil.ToUtcString(_knownUpdate.PublishedUtc.Value) : null },
                }));
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_settings_save", ex); }
        }

        // ---- Google --------------------------------------------------------

        private static GoogleCommands.Context Google()
        {
            // Cached even while signed out. Rebuilding on every call meant
            // the one-second timer re-read the client file and re-ran DPAPI
            // every second for a signed-out user, which is exactly the
            // steady drip of disk and crypto work a startup hang is made of.
            // Account changes clear the cache explicitly.
            if (_google == null)
                _google = GoogleCommands.Build();
            return _google;
        }

        public static void OnAccountChanged()
        {
            OnAccountChanged(false);
        }

        /// <summary>
        /// A fresh sign-in syncs at once and reports what it found, because
        /// "signed in" alone leaves the user to guess whether anything moved
        /// and to go hunting for a check command. The report is the sync
        /// summary itself, with a button into the panel.
        /// </summary>
        public static bool OnAccountChanged(bool reportResult)
        {
            _google = null;
            _haltShownFor = null;
            bool started = false;
            if (_ready && !_readOnly && SignedIn())
            {
                _nextPollUtc = DateTime.UtcNow.AddSeconds(20);
                started = StartSync(reportResult, reportResult ? "sign-in" : "account-changed");
            }
            SyncPanel.RefreshPanel();
            GoogleCommands.RefreshAccountMenu();
            return started;
        }

        private static bool SignedIn()
        {
            try
            {
                GoogleCommands.Context context = Google();
                return context.Session != null && context.Session.IsSignedIn;
            }
            catch { return false; }
        }

        private static SyncEngine Engine()
        {
            GoogleCommands.Context context = Google();
            if (context.Session != null)
                _options.AccountId = context.Session.AccountId;
            if (context.Client.HasCredentials)
                _options.ClientFingerprint = context.Client.Credentials.Fingerprint;
            return new SyncEngine(_local, context.Drive, _options);
        }

        // ---- classification ------------------------------------------------

        private static Track Classify(long bufferId, string path, bool preExisting)
        {
            var track = new Track { BufferId = bufferId, PreExisting = preExisting };
            if (!EditorLogic.IsUntitledPath(path))
            {
                string noteId = NoteIdForPath(path);
                if (noteId != null) track.NoteId = noteId;
                else track.RealFile = true;
            }
            return track;
        }

        private static string NoteIdForPath(string path)
        {
            if (_local == null || !EditorLogic.IsPathInside(path, _local.NotesDir)) return null;
            string name = Path.GetFileName(path.Replace('/', '\\'));
            foreach (NoteState state in _local.LoadStates().States.Values)
                if (string.Equals(state.LocalFile, name, StringComparison.OrdinalIgnoreCase))
                    return state.NoteId;
            return null;
        }

        private static Track TrackFor(long bufferId)
        {
            Track track;
            if (_buffers.TryGetValue(bufferId, out track)) return track;
            track = Classify(bufferId, NppEditor.PathOf(bufferId), false);
            _buffers[bufferId] = track;
            return track;
        }

        private static bool IsOpenNote(string noteId)
        {
            lock (_openGate) return _openNoteIds.Contains(noteId);
        }

        private static void RefreshOpenNotes()
        {
            var open = new HashSet<string>();
            Dictionary<string, NoteState> states = _local.LoadStates().States;
            foreach (TabInfo tab in NppEditor.ListTabs())
            {
                if (EditorLogic.IsUntitledPath(tab.Path)) continue;
                if (!EditorLogic.IsPathInside(tab.Path, _local.NotesDir)) continue;
                string name = Path.GetFileName(tab.Path.Replace('/', '\\'));
                foreach (NoteState state in states.Values)
                    if (string.Equals(state.LocalFile, name, StringComparison.OrdinalIgnoreCase))
                        open.Add(state.NoteId);
            }
            lock (_openGate) _openNoteIds = open;
        }

        // ---- notifications -------------------------------------------------

        public static void OnNotification(ScNotification notification)
        {
            try
            {
                uint code = notification.Header.Code;
                if (code == (uint)NppMsg.NPPN_READY) { OnReady(); return; }
                if (!_ready || _scanning || _local == null) return;

                if (code == (uint)SciMsg.SCN_MODIFIED)
                {
                    // Insert or delete only. Styling, folding and markers are
                    // not the user writing a note, and this handler runs on
                    // every keystroke, so it marks a flag and leaves.
                    if ((notification.ModificationType & 0x3) == 0) return;
                    IntPtr scintilla = notification.Header.hwndFrom;
                    int view = scintilla == NppApi.SecondScintilla ? 1
                        : scintilla == NppApi.MainScintilla ? 0 : -1;
                    if (view < 0) return;
                    long id = NppApi.VisibleBufferId(view).ToInt64();
                    if (id != 0) MarkEdited(id);
                    return;
                }
                if (code == (uint)NppMsg.NPPN_BUFFERACTIVATED)
                {
                    long id = StartupSafety.BufferIdFromNotification(code,
                        notification.Header.hwndFrom.ToInt64(),
                        notification.Header.IdFrom.ToInt64());
                    if (id == 0) id = NppEditor.CurrentBufferId();
                    if (id != 0) OnActivated(id);
                    return;
                }
                if (code == (uint)NppMsg.NPPN_FILEOPENED)
                {
                    long id = StartupSafety.BufferIdFromNotification(code,
                        notification.Header.hwndFrom.ToInt64(),
                        notification.Header.IdFrom.ToInt64());
                    if (id != 0 && !_buffers.ContainsKey(id)) TrackFor(id);
                    RefreshOpenNotes();
                    return;
                }
                if (code == (uint)NppMsg.NPPN_FILEBEFORECLOSE)
                {
                    long id = StartupSafety.BufferIdFromNotification(code,
                        notification.Header.hwndFrom.ToInt64(),
                        notification.Header.IdFrom.ToInt64());
                    Track track;
                    if (_buffers.TryGetValue(id, out track) && track.NoteId != null)
                    {
                        SaveNoteTab(track);
                        SchedulePush();
                    }
                    return;
                }
                if (code == (uint)NppMsg.NPPN_FILECLOSED)
                {
                    _buffers.Remove(StartupSafety.BufferIdFromNotification(code,
                        notification.Header.hwndFrom.ToInt64(),
                        notification.Header.IdFrom.ToInt64()));
                    RefreshOpenNotes();
                    SyncPanel.RefreshPanel();
                    return;
                }
                if (code == (uint)NppMsg.NPPN_GLOBALMODIFIED)
                {
                    // Replace All may have touched background notes, and the
                    // manual does not promise one event per buffer. Saving
                    // every open note by path before the next run is the net;
                    // this just makes sure a run is coming.
                    SchedulePush();
                    return;
                }
                if (code == (uint)NppMsg.NPPN_BEFORESHUTDOWN)
                {
                    SaveAllOpenNotes();
                    if (!_readOnly && SignedIn() && (_pushDueUtc.HasValue || AnyDirty()))
                    {
                        // A short, bounded wait. Leaving notes only on this
                        // machine because the window closed quickly would be
                        // the common case, not an edge case; hanging the
                        // shutdown on a dead network would be worse.
                        StartSync(false, "before-shutdown");
                        DateTime until = DateTime.UtcNow.AddSeconds(10);
                        while (_syncing && DateTime.UtcNow < until)
                        {
                            Application.DoEvents();
                            Thread.Sleep(50);
                        }
                    }
                }
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_notification", ex); }
        }

        private static bool AnyDirty()
        {
            foreach (Track track in _buffers.Values)
                if (track.Dirty) return true;
            return false;
        }

        private static void MarkEdited(long bufferId)
        {
            Track track = TrackFor(bufferId);
            if (track.RealFile || track.Excluded) return;
            DateTime now = DateTime.UtcNow;
            if (!track.FirstEditUtc.HasValue) track.FirstEditUtc = now;
            track.LastEditUtc = now;
            track.Dirty = true;
            if (track.NoteId != null) SchedulePush();
        }

        private static void SchedulePush()
        {
            DateTime now = DateTime.UtcNow;
            if (!_pushCapUtc.HasValue) _pushCapUtc = now.AddMinutes(2);
            _pushDueUtc = now.AddSeconds(15);
            if (_pushDueUtc > _pushCapUtc) _pushDueUtc = _pushCapUtc;
        }

        private static void OnActivated(long bufferId)
        {
            Track track = TrackFor(bufferId);
            RefreshOpenNotes();
            if (track.NoteId != null)
            {
                TryApplyPendingCurrent(track);
                return;
            }
            if (track.RealFile || track.Excluded) return;
            // A pre-existing untitled tab that turns out to be empty is the
            // spare buffer, not an old draft. Once the user types in it, it
            // is a new note like any Ctrl+N tab. One with text stays in the
            // adoption dialog's hands.
            IntPtr scintilla = NppEditor.Scintilla(NppEditor.CurrentView());
            if (track.PreExisting && NppEditor.CurrentBufferId() == bufferId &&
                NppEditor.Length(scintilla) == 0)
                track.PreExisting = false;
            if (!track.PreExisting && _autoNewTabs && NppEditor.Length(scintilla) == 0)
            {
                try { NppEditor.SetUtf8(bufferId); } catch { }
            }
        }

        // ---- the second hand -----------------------------------------------

        private static void Tick()
        {
            if (_inTick || _scanning || _local == null) return;
            _inTick = true;
            try
            {
                DateTime now = DateTime.UtcNow;
                if (!_syncing && !_readOnly)
                {
                    MaybeConvertCurrent(now);
                    AutosaveDue(now);
                    Track current;
                    if (_buffers.TryGetValue(NppEditor.CurrentBufferId(), out current) &&
                        current.NoteId != null)
                        TryApplyPendingCurrent(current);
                }
                if (!_readOnly && !_updateCheckedThisSession && now >= _nextUpdateCheckUtc)
                    StartUpdateCheck(false);
                if (_readOnly || _syncing || !SignedIn()) return;
                if (_pushDueUtc.HasValue && now >= _pushDueUtc.Value)
                {
                    _pushDueUtc = null;
                    _pushCapUtc = null;
                    StartSync(false, "push-due");
                }
                else if (now >= _nextFullUtc)
                {
                    _nextFullUtc = now.AddMinutes(10);
                    StartSync(false, "periodic-full");
                }
                else if (now >= _nextPollUtc)
                {
                    _nextPollUtc = now.AddSeconds(20);
                    PollChanges();
                }
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_tick", ex); }
            finally { _inTick = false; }
        }

        private static void AutosaveDue(DateTime now)
        {
            foreach (Track track in new List<Track>(_buffers.Values))
            {
                if (track.NoteId == null || !track.Dirty) continue;
                bool quiet = track.LastEditUtc.HasValue &&
                             (now - track.LastEditUtc.Value).TotalSeconds >= 2;
                bool capped = track.FirstEditUtc.HasValue &&
                              (now - track.FirstEditUtc.Value).TotalSeconds >= 15;
                if (quiet || capped) SaveNoteTab(track);
            }
        }

        private static void SaveNoteTab(Track track)
        {
            try
            {
                string path = NppEditor.PathOf(track.BufferId);
                if (!EditorLogic.IsUntitledPath(path) &&
                    EditorLogic.IsPathInside(path, _local.NotesDir))
                    NppEditor.SaveFile(path);
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_save_note", ex); }
            track.Dirty = false;
            track.FirstEditUtc = null;
        }

        private static void SaveAllOpenNotes()
        {
            foreach (TabInfo tab in NppEditor.ListTabs())
            {
                if (EditorLogic.IsUntitledPath(tab.Path)) continue;
                if (EditorLogic.IsPathInside(tab.Path, _local.NotesDir))
                    NppEditor.SaveFile(tab.Path);
            }
            foreach (Track track in _buffers.Values)
            {
                if (track.NoteId == null) continue;
                track.Dirty = false;
                track.FirstEditUtc = null;
            }
        }

        // ---- a new tab becomes a note --------------------------------------

        private static void MaybeConvertCurrent(DateTime now)
        {
            if (!_autoNewTabs || !SignedIn()) return;
            long id = NppEditor.CurrentBufferId();
            Track track;
            if (id == 0 || !_buffers.TryGetValue(id, out track)) return;
            if (track.NoteId != null || track.RealFile || track.Excluded || track.PreExisting) return;
            if (!track.LastEditUtc.HasValue || now < track.NextConvertTryUtc) return;
            bool quiet = (now - track.LastEditUtc.Value).TotalSeconds >= 2;
            bool capped = track.FirstEditUtc.HasValue &&
                          (now - track.FirstEditUtc.Value).TotalSeconds >= 15;
            if (!quiet && !capped) return;
            string problem;
            if (ConvertBufferToNote(track, out problem) != null) SchedulePush();
            else if (problem != "empty") track.NextConvertTryUtc = now.AddSeconds(30);
        }

        /// <summary>
        /// Give the current untitled buffer a real file in the notes folder,
        /// through Notepad++'s own Save As, so the tab, its undo history and
        /// its caret all survive becoming a note. Returns the note id, or
        /// null with a stable problem code. Nothing is recorded until the
        /// file exists and the tab points at it.
        /// </summary>
        private static string ConvertBufferToNote(Track track, out string problem)
        {
            problem = null;
            if (NppEditor.CurrentBufferId() != track.BufferId) { problem = "not-current"; return null; }
            string path = NppEditor.PathOf(track.BufferId);
            if (!EditorLogic.IsUntitledPath(path)) { problem = "already-a-file"; return null; }
            IntPtr scintilla = NppEditor.Scintilla(NppEditor.CurrentView());
            byte[] text = NppEditor.GetText(scintilla);
            if (!EditorLogic.HasMeaningfulContent(text)) { problem = "empty"; return null; }

            string noteId = CoreUtil.NewId();
            string title = LocalStore.TitleFromContent(text);
            var state = new NoteState
            {
                NoteId = noteId,
                Title = title,
                LocalFile = LocalStore.FileNameFor(title, noteId),
                SyncState = Codes.StatePendingPush,
                AccountId = Google().Session == null ? null : Google().Session.AccountId,
                CreatedByMachine = _machine.MachineId,
                CreatedAtUtc = CoreUtil.ToUtcString(DateTime.UtcNow),
                Encoding = EncodingName(NppEditor.EncodingOf(track.BufferId)),
                LineEnding = LocalStore.DetectLineEnding(text),
                LastMachineName = _machine.MachineName,
                LastModifiedAtUtc = CoreUtil.ToUtcString(DateTime.UtcNow),
            };
            string target = _local.NotePath(state);
            if (File.Exists(target)) { problem = "target-exists"; return null; }
            Directory.CreateDirectory(_local.NotesDir);
            if (!NppEditor.SaveCurrentAs(target) || !File.Exists(target))
            {
                problem = "save-as-failed";
                SpikeLog.Write("sync_convert", "result", problem, "buffer_id", track.BufferId);
                return null;
            }
            string nowPath = NppEditor.PathOf(track.BufferId);
            if (!EditorLogic.IsPathInside(nowPath, _local.NotesDir))
            {
                // The file exists but the tab does not point at it. Recording a
                // note here would sync a file the user is not editing.
                problem = "tab-not-attached";
                SpikeLog.Write("sync_convert", "result", problem, "buffer_id", track.BufferId);
                return null;
            }
            _local.SaveState(state);
            track.NoteId = noteId;
            track.PreExisting = false;
            track.Dirty = false;
            track.FirstEditUtc = null;
            RefreshOpenNotes();
            SpikeLog.Write("sync_convert", "result", "note_created", "note_id", noteId,
                "bytes", new FileInfo(target).Length);
            SyncPanel.RefreshPanel();
            return noteId;
        }

        private static string EncodingName(int uniMode)
        {
            switch (uniMode)
            {
                case 1: return "utf-8-bom";
                case 2: return "utf-16be-bom";
                case 3: return "utf-16le-bom";
                case 4: return "utf-8";
                case 6: return "utf-16be";
                case 7: return "utf-16le";
                case 0: return "ansi";
                default: return "utf-8";
            }
        }

        // ---- running a sync ------------------------------------------------

        private static void PollChanges()
        {
            GoogleCommands.Context context = Google();
            if (context.Drive == null) return;
            _syncing = true; // one network conversation at a time, polls included
            var thread = new Thread(new ThreadStart(delegate
            {
                DriveChangeState state;
                try { state = context.Drive.CheckForChanges(); }
                catch (RemoteStoreException ex)
                {
                    Post(delegate
                    {
                        _syncing = false;
                        BackOff(ex);
                        SpikeLog.Write("sync_poll", "result", "failed", "code", ex.Code);
                    });
                    return;
                }
                catch (Exception ex)
                {
                    SpikeLog.WriteException("sync_poll", ex);
                    Post(delegate { _syncing = false; });
                    return;
                }
                Post(delegate
                {
                    _syncing = false;
                    if (state != DriveChangeState.Unchanged) StartSync(false, "changes-feed");
                });
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        private static void BackOff(RemoteStoreException ex)
        {
            int seconds = ex.RetryAfterSeconds.HasValue && ex.RetryAfterSeconds.Value > 0
                ? ex.RetryAfterSeconds.Value
                : ex.Kind == RemoteErrorKind.Quota ? 120 : 60;
            _nextPollUtc = DateTime.UtcNow.AddSeconds(Math.Max(20, seconds));
        }

        /// <summary>
        /// Progress from the engine thread. Stored for the snapshot and
        /// painted at most a few times a second: a bulk push reports every
        /// upload, and repainting the panel for each one would spend the
        /// time the parallelism just saved.
        /// </summary>
        private static void OnSyncProgress(SyncProgress progress)
        {
            _progressPhase = progress.Phase;
            _progressDone = progress.Done;
            _progressTotal = progress.Total;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastProgressRefreshUtc).TotalMilliseconds < 400 &&
                progress.Done < progress.Total) return;
            _lastProgressRefreshUtc = now;
            SyncPanel.RefreshPanel();
        }

        public static bool StartSync(bool interactive, string reason)
        {
            if (_local == null || _readOnly) return false;
            if (_syncing)
            {
                if (interactive) Info(SyncStrings.SyncAlreadyRunning);
                return false;
            }
            if (!SignedIn())
            {
                if (interactive) Info(SyncStrings.NotSignedInBody);
                return false;
            }
            // Every open note saved by path first, background ones included.
            // This is the net under Replace All and under any notification
            // that never arrived: the engine compares files, so the files
            // have to be current before it looks.
            SaveAllOpenNotes();
            RefreshOpenNotes();
            _syncing = true;
            _progressPhase = null;
            _progressDone = 0;
            _progressTotal = 0;
            SyncPanel.RefreshPanel();
            SyncEngine engine = Engine();
            var thread = new Thread(new ThreadStart(delegate
            {
                SyncReport report = null;
                Exception failure = null;
                try { report = engine.Reconcile(); }
                catch (Exception ex) { failure = ex; }
                Post(delegate { FinishSync(report, failure, interactive, reason); });
            }));
            thread.IsBackground = true;
            thread.Start();
            return true;
        }

        private static void FinishSync(SyncReport report, Exception failure, bool interactive, string reason)
        {
            _syncing = false;
            if (failure != null)
            {
                SpikeLog.WriteException("sync_run", failure);
                if (interactive) Info(Strings.ErrorPrefix + failure.Message);
                SyncPanel.RefreshPanel();
                return;
            }
            _lastReport = report;
            _lastSyncUtc = DateTime.UtcNow;
            // A sync is where a withdrawn permission first shows; the menu
            // follows it without waiting for a restart.
            GoogleCommands.RefreshAccountMenu();
            _nextPollUtc = DateTime.UtcNow.AddSeconds(20);
            if (report.Status == Codes.RunQuota || report.Status == Codes.RunOffline ||
                report.Status == Codes.RunTransient)
                _nextPollUtc = DateTime.UtcNow.AddSeconds(
                    report.RetryAfterSeconds.HasValue && report.RetryAfterSeconds.Value > 20
                        ? report.RetryAfterSeconds.Value : 60);
            SpikeLog.Write("sync_run", "reason", reason, "status", report.Status,
                "error", report.ErrorCode ?? "none", "pushed", report.Pushed,
                "pulled", report.Pulled, "conflicts", report.Conflicts,
                "blocked", report.Blocked, "queued", report.Queued,
                "reviews", report.ReviewItems.Count, "deleted_applied", report.DeletedApplied,
                "remote_revisions", report.RemoteRevisionCount);

            OpenNewNotes(report);
            Track current;
            if (_buffers.TryGetValue(NppEditor.CurrentBufferId(), out current) && current.NoteId != null)
                TryApplyPendingCurrent(current);
            SyncPanel.RefreshPanel();

            bool halted = report.Status == Codes.RunHaltedShrink ||
                          report.Status == Codes.RunHaltedAccount;
            if (halted && _haltShownFor != report.Status + "/" + report.ErrorCode)
            {
                _haltShownFor = report.Status + "/" + report.ErrorCode;
                SyncPanel.ShowPanel(); // visible, not modal: the choice can wait, the fact cannot
            }
            if (interactive)
            {
                string body = SyncStrings.SyncSummary(report.Status, report.ErrorCode, report.Pushed,
                    report.Pulled, report.Conflicts, report.Blocked, report.Queued,
                    report.ReviewItems.Count, report.DeletedApplied);
                if (reason == "sign-in")
                {
                    GoogleCommands.Context context = Google();
                    string email = context.Session == null ? null : context.Session.Email;
                    if (!string.IsNullOrEmpty(email))
                        body = GoogleStrings.SignedInShort(email) + "\n\n" + body;
                }
                SyncDialogs.ShowReport(SyncStrings.Caption, body,
                    report.Status != Codes.RunCompleted || report.Conflicts > 0 ||
                    report.Blocked > 0 || report.ReviewItems.Count > 0, true);
            }
            if (!_updateCheckedThisSession) StartUpdateCheck(false);
            if (!_adoptionCheckedThisSession && report.Status == Codes.RunCompleted &&
                (reason == "sign-in" || reason == "periodic-full" || reason == "account-changed"))
            {
                _adoptionCheckedThisSession = true;
                MaybeAutoAdopt();
            }
        }

        /// <summary>Notes that just arrived open as tabs, and the caret goes back where it was.</summary>
        private static void OpenNewNotes(SyncReport report)
        {
            if (!_autoOpenNew) return;
            var arrived = new List<string>();
            foreach (NoteOutcome outcome in report.Outcomes)
                if (outcome.Action == "pulled" && outcome.Reason == "new-note-from-other-machine")
                    arrived.Add(outcome.NoteId);
            if (arrived.Count == 0) return;
            int openTabs = NppEditor.ListTabs().Count;
            long wasCurrent = NppEditor.CurrentBufferId();
            int wasView = NppEditor.CurrentView();
            int wasIndex = NppApi.CurrentDocIndex(wasView);
            Dictionary<string, NoteState> states = _local.LoadStates().States;
            int opened = 0;
            foreach (string noteId in arrived)
            {
                if (openTabs + opened >= _autoOpenLimit) break;
                NoteState state;
                if (!states.TryGetValue(noteId, out state) || state.InTrash) continue;
                string path = _local.NotePath(state);
                if (File.Exists(path) && NppEditor.DoOpen(path)) opened++;
            }
            if (opened > 0)
            {
                if (wasCurrent == 0 || !NppEditor.Activate(wasCurrent))
                    if (wasIndex >= 0) NppEditor.ActivateViewIndex(wasView, wasIndex);
                SpikeLog.Write("sync_open_new", "arrived", arrived.Count, "opened", opened);
                RefreshOpenNotes();
            }
        }

        // ---- remote content into an open tab -------------------------------

        /// <summary>
        /// Apply what waited in pending/, only to the tab in front of the user
        /// and only while it is clean. A dirty tab is never overwritten: the
        /// content keeps waiting, and the next run's three-way comparison
        /// turns a real disagreement into a conflict somebody can see.
        /// </summary>
        private static void TryApplyPendingCurrent(Track track)
        {
            if (_syncing || _scanning || track.NoteId == null) return;
            if (NppEditor.CurrentBufferId() != track.BufferId) return;
            string pending = _local.PendingPath(track.NoteId);
            if (!File.Exists(pending)) return;
            IntPtr scintilla = NppEditor.Scintilla(NppEditor.CurrentView());
            if (NppEditor.IsDirty(scintilla) || track.Dirty) return;
            // Not while the user is mid-thought, even if the tab looks clean
            // because autosave just ran.
            if (track.LastEditUtc.HasValue &&
                (DateTime.UtcNow - track.LastEditUtc.Value).TotalSeconds < 3) return;

            try
            {
                Envelope.Decoded decoded = Envelope.Decode(File.ReadAllBytes(pending));
                NoteState state;
                if (!_local.LoadStates().States.TryGetValue(track.NoteId, out state)) return;

                if (decoded.Header.Kind == Codes.KindDelete)
                {
                    string result = Engine().ApplyPending(track.NoteId);
                    SpikeLog.Write("sync_pending", "kind", "delete", "result", result);
                    if (result == "ok")
                    {
                        CloseNoteTabs(track.NoteId);
                        SyncPanel.RefreshPanel();
                    }
                    return;
                }

                int encoding = NppEditor.EncodingOf(track.BufferId);
                bool utf8 = encoding == 1 || encoding == 4;
                if (utf8)
                {
                    byte[] current = NppEditor.GetText(scintilla);
                    byte[] wanted = StripBom(decoded.Content);
                    if (!NppEditor.ApplyMinimal(scintilla, current, wanted))
                    {
                        SpikeLog.Write("sync_pending", "result", "minimal-apply-mismatch");
                        return; // the tab keeps what it has; pending stays for review
                    }
                    // The disk still holds the old clean version, so the engine
                    // can vouch for the change and move the base. Then the tab,
                    // which already shows the new text, saves over it.
                    string result = Engine().ApplyPending(track.NoteId);
                    if (result == "ok")
                    {
                        NoteState after;
                        if (_local.LoadStates().States.TryGetValue(track.NoteId, out after))
                        {
                            string path = _local.NotePath(after);
                            // Normalising keeps case, and Windows does not care
                            // about it, so the comparison must not either.
                            if (string.Equals(EditorLogic.NormalizeWindowsPath(NppEditor.PathOf(track.BufferId)),
                                    EditorLogic.NormalizeWindowsPath(path), StringComparison.OrdinalIgnoreCase))
                                NppEditor.SaveFile(path);
                            else
                                NppEditor.SaveCurrentAs(path); // a rename arrived with the content
                        }
                    }
                    SpikeLog.Write("sync_pending", "kind", "note", "result", result);
                }
                else
                {
                    // Bytes in Scintilla and bytes in the file are not the same
                    // language here. The tab is clean, so let the engine write
                    // the file and ask Notepad++ to reload its own buffer.
                    string result = Engine().ApplyPending(track.NoteId);
                    if (result == "ok") NppEditor.ReloadBuffer(track.BufferId);
                    SpikeLog.Write("sync_pending", "kind", "note-reload", "result", result);
                }
                track.Dirty = false;
                SyncPanel.RefreshPanel();
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_pending_apply", ex); }
        }

        private static byte[] StripBom(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 3) return bytes ?? new byte[0];
            if (bytes[0] != 0xEF || bytes[1] != 0xBB || bytes[2] != 0xBF) return bytes;
            var rest = new byte[bytes.Length - 3];
            Buffer.BlockCopy(bytes, 3, rest, 0, rest.Length);
            return rest;
        }

        private static void CloseNoteTabs(string noteId)
        {
            long wasCurrent = NppEditor.CurrentBufferId();
            for (int guard = 0; guard < 4; guard++)
            {
                long found = 0;
                foreach (KeyValuePair<long, Track> pair in _buffers)
                    if (pair.Value.NoteId == noteId) { found = pair.Key; break; }
                if (found == 0)
                {
                    foreach (TabInfo tab in NppEditor.ListTabs())
                        if (NoteIdForPath(tab.Path) == noteId) { found = tab.BufferId; break; }
                }
                if (found == 0 || !NppEditor.Activate(found)) break;
                NppEditor.CloseCurrent();
                _buffers.Remove(found);
            }
            if (wasCurrent != 0) NppEditor.Activate(wasCurrent);
            RefreshOpenNotes();
        }

        // ---- snapshot for the panel ----------------------------------------

        public static SyncSnapshot GetSnapshot()
        {
            var snapshot = new SyncSnapshot
            {
                ReadOnlyInstance = _readOnly,
                Syncing = _syncing,
                ProgressPhase = _progressPhase,
                ProgressDone = _progressDone,
                ProgressTotal = _progressTotal,
            };
            if (_local == null) return snapshot;
            try
            {
                GoogleCommands.Context context = Google();
                snapshot.HasClient = context.Client.HasCredentials;
                snapshot.SignedIn = context.Session != null && context.Session.IsSignedIn;
                snapshot.AccountEmail = context.Session == null ? null : context.Session.Email;
                if (context.Session != null &&
                    GoogleOAuth.IsDrivePermissionProblem(context.Session.RejectedCode))
                {
                    snapshot.RunStatus = Codes.RunAuthRequired;
                    snapshot.ErrorCode = context.Session.RejectedCode;
                }
                snapshot.MachineName = _machine.MachineName;
                snapshot.AdoptionWaiting = _adoptionWaiting;
                snapshot.CurrentVersion = CurrentVersion;
                snapshot.UpdateRelease = _knownUpdate;
                PendingUpdate pending = UpdateInstaller.LoadPending(_pluginDir);
                snapshot.PendingUpdateVersion =
                    pending != null && pending.IsStillPending(CurrentVersion)
                        ? pending.Version : null;
                snapshot.LastSyncUtc = _lastSyncUtc;
                if (_lastReport != null)
                {
                    snapshot.RunStatus = _lastReport.Status;
                    snapshot.ErrorCode = _lastReport.ErrorCode;
                    snapshot.RemoteRevisionCount = _lastReport.RemoteRevisionCount;
                    snapshot.KnownRevisionCount = _lastReport.KnownRevisionCount;
                    if (_lastReport.Status == Codes.RunHaltedShrink ||
                        _lastReport.Status == Codes.RunHaltedAccount)
                        snapshot.HaltDetail = SyncStrings.DescribeRunStatus(
                            _lastReport.Status, _lastReport.ErrorCode);
                }

                LocalStore.LoadedStates loaded = _local.LoadStates();
                foreach (NoteState state in loaded.States.Values)
                {
                    string path = state.InTrash ? _local.TrashPath(state) : _local.NotePath(state);
                    bool exists = File.Exists(path);
                    snapshot.Rows.Add(new NoteRow
                    {
                        State = state,
                        Bytes = exists ? new FileInfo(path).Length : 0,
                        IsOpen = IsOpenNote(state.NoteId),
                        LastMachine = state.LastMachineName,
                        LastTimeUtc = state.LastModifiedAtUtc ?? state.LastSyncedAtUtc ?? state.CreatedAtUtc,
                        FileMissing = !exists && !state.InTrash,
                    });
                }
                snapshot.Rows.Sort(delegate(NoteRow a, NoteRow b)
                {
                    return string.Compare(a.State.Title ?? "", b.State.Title ?? "",
                        StringComparison.CurrentCultureIgnoreCase);
                });

                // What this machine can see for itself, plus what the last run
                // saw on the other side. A review list that only exists after
                // a successful network run would hide exactly the local
                // damage somebody opens the panel to find.
                var seen = new HashSet<string>();
                Action<ReviewItem> add = delegate(ReviewItem item)
                {
                    string key = (item.Code ?? "") + "|" + (item.NoteId ?? "") + "|" +
                                 (item.LocalFile ?? "") + "|" + (item.RemoteFileId ?? "");
                    if (seen.Add(key)) snapshot.Reviews.Add(item);
                };
                foreach (string corrupt in loaded.CorruptNoteIds)
                    add(new ReviewItem { Code = "state-file-unreadable", NoteId = corrupt });
                foreach (NoteRow row in snapshot.Rows)
                {
                    if (row.FileMissing)
                        add(new ReviewItem
                        {
                            Code = "local-file-missing",
                            NoteId = row.State.NoteId,
                            LocalFile = row.State.LocalFile,
                        });
                    if (row.State.SyncState == Codes.StateReview && row.State.ReviewReason != null)
                        add(new ReviewItem
                        {
                            Code = row.State.ReviewReason,
                            NoteId = row.State.NoteId,
                            LocalFile = row.State.LocalFile,
                        });
                }
                foreach (string orphan in _local.OrphanNoteFiles(loaded.States))
                    add(new ReviewItem { Code = "local-file-without-state", LocalFile = orphan });
                if (_lastReport != null)
                    foreach (ReviewItem item in _lastReport.ReviewItems) add(item);
            }
            catch (Exception ex) { SpikeLog.WriteException("sync_snapshot", ex); }
            return snapshot;
        }

        // ---- commands ------------------------------------------------------

        private static void Info(string body)
        {
            MessageBox.Show(body, SyncStrings.Caption, MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private static bool Writable()
        {
            if (!_readOnly) return true;
            Info(SyncStrings.ReadOnlyInstanceBody);
            return false;
        }

        private static void Post(Action action)
        {
            Control marshaller = _uiMarshaller;
            if (marshaller == null || marshaller.IsDisposed)
            {
                // No UI thread to return to. Dropping the result is safe:
                // the next timer tick reconciles from disk. Running it here,
                // on a background thread, is the unsafe option.
                SpikeLog.Write("sync_ui_post", "result", "dropped_no_marshaller");
                return;
            }
            try
            {
                marshaller.BeginInvoke((MethodInvoker)delegate
                {
                    BootLog.Guard("sync_ui_post", action);
                });
            }
            catch (Exception ex)
            {
                BootLog.WriteException("sync_ui_post_begin", ex);
                SpikeLog.WriteException("sync_ui_post_begin", ex);
            }
        }

        public static void SyncNowInteractive()
        {
            if (!Writable()) return;
            if (!SignedIn())
            {
                if (MessageBox.Show(SyncStrings.NotSignedInBody, SyncStrings.NotSignedInTitle,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    GoogleCommands.SignInInteractive();
                return;
            }
            StartSync(true, "manual");
        }

        public static void SignInInteractive()
        {
            GoogleCommands.SignInInteractive();
        }

        public static void CommandNewNote()
        {
            NppEditor.FileNew();
            long id = NppEditor.CurrentBufferId();
            if (id != 0)
            {
                Track track = TrackFor(id);
                track.PreExisting = false;
                track.Excluded = false;
                try { NppEditor.SetUtf8(id); } catch { }
            }
            if (!SignedIn()) Info(SyncStrings.NewNoteHint);
        }

        public static void CommandSyncThisTab()
        {
            if (!Writable()) return;
            long id = NppEditor.CurrentBufferId();
            if (id == 0) return;
            Track track = TrackFor(id);
            if (track.RealFile) { Info(SyncStrings.TabIsRealFile); return; }
            if (track.NoteId != null)
            {
                NoteState existing;
                if (_local.LoadStates().States.TryGetValue(track.NoteId, out existing) &&
                    existing.ExcludedByUser)
                {
                    IncludeNoteInteractive(track.NoteId);
                    return;
                }
                SaveNoteTab(track);
                SyncNowInteractive();
                return;
            }
            if (!SignedIn()) { Info(SyncStrings.NotSignedInBody); return; }
            track.Excluded = false;
            string problem;
            string noteId = ConvertBufferToNote(track, out problem);
            if (noteId == null)
            {
                Info(problem == "empty" ? SyncStrings.TabEmpty : Strings.ErrorPrefix + problem);
                return;
            }
            NoteState state;
            _local.LoadStates().States.TryGetValue(noteId, out state);
            Info(SyncStrings.NoteNowSyncing(state == null ? "" : state.Title));
            StartSync(false, "sync-this-tab");
        }

        public static void CommandDontSyncThisTab()
        {
            long id = NppEditor.CurrentBufferId();
            if (id == 0) return;
            Track track = TrackFor(id);
            if (track.NoteId != null) { ExcludeNoteInteractive(track.NoteId); return; }
            track.Excluded = true;
            Info(SyncStrings.TabExcludedDone);
        }

        public static void CommandToggleAutoNewTabs()
        {
            _autoNewTabs = !_autoNewTabs;
            SaveSettings();
            Info(_autoNewTabs ? SyncStrings.AutoNewTabsOn : SyncStrings.AutoNewTabsOff);
        }

        // ---- update check and one-click update ------------------------------
        //
        // One public GitHub API call, at most once a day, on a background
        // thread, and every failure is a log line. When a newer release is
        // known the panel and one dialog say so. "Update now" — added
        // 2026-12-28 at the author's request, replacing the notice-only
        // design — downloads this repository's zip for this architecture,
        // verifies its SHA-256 against the published digest and release
        // notes, stages it, and lets a helper swap the DLL after
        // Notepad++ closes, with the old DLL backed up first. Nothing
        // downloads or installs without that button.

        public static void CommandCheckUpdates()
        {
            EnsureInitialised();
            if (_local == null) { Info(SyncStrings.UpdateCheckFailed); return; }
            if (!_updateCheckEnabled)
            {
                // The menu item still checks by hand; it just says first
                // that the daily check is off, so the two are not confused.
                Info(SyncStrings.UpdateCheckOff);
            }
            StartUpdateCheck(true);
        }

        public static void CommandToggleUpdateCheck()
        {
            EnsureInitialised();
            _updateCheckEnabled = !_updateCheckEnabled;
            if (!_updateCheckEnabled) _knownUpdate = null;
            SaveSettings();
            SyncPanel.RefreshPanel();
            Info(_updateCheckEnabled
                ? SyncStrings.MenuAutoUpdateCheck + ": " + SyncStrings.OpenYes
                : SyncStrings.UpdateCheckOff);
        }

        public static void SkipKnownUpdate()
        {
            if (_knownUpdate == null || _readOnly) return;
            _updateSkippedVersion = _knownUpdate.Version;
            string version = _knownUpdate.Version;
            _knownUpdate = null;
            SaveSettings();
            SyncPanel.RefreshPanel();
            Info(SyncStrings.UpdateSkippedDone(version));
        }

        public static void OpenKnownUpdatePage()
        {
            if (_knownUpdate != null) OpenReleasePage(_knownUpdate.HtmlUrl);
        }

        /// <summary>
        /// "Update now": fetch the latest release afresh (the known update
        /// may have been remembered from settings without its assets),
        /// download and verify the zip for this architecture with progress,
        /// then ask when Notepad++ should close. Every refusal is shown;
        /// nothing installs on a hash mismatch.
        /// </summary>
        public static void UpdateNowInteractive()
        {
            EnsureInitialised();
            if (_local == null || _readOnly) return;
            string architecture = UpdateInstall.ArchitectureOf(Environment.Is64BitProcess);
            string current = CurrentVersion;
            var thread = new Thread(new ThreadStart(delegate
            {
                ReleaseInfo release = null;
                string error = null;
                try
                {
                    var transport = new HttpClientTransport(TimeSpan.FromSeconds(30));
                    HttpResponseData response = transport.Send(
                        new HttpRequestData("GET", UpdateCheck.LatestReleaseApiUrl)
                            .Header("Accept", "application/vnd.github+json")
                            .Header("User-Agent", "KhaiLongNoteSync/" + current));
                    UpdateCheckResult result = UpdateCheck.Evaluate(
                        response.Status, response.BodyText, current, null);
                    if (result.Code == "update-available") release = result.Release;
                    else error = "download-failed";
                }
                catch (Exception ex)
                {
                    SpikeLog.WriteException("update_fetch_release", ex);
                    error = "download-failed";
                }
                if (release == null)
                {
                    Post(delegate { SyncDialogs.ShowUpdateFailed(error); });
                    return;
                }
                SyncDialogs.UpdateProgressDialog progress = null;
                Post(delegate
                {
                    progress = new SyncDialogs.UpdateProgressDialog(
                        release.Version, architecture);
                    progress.Show();
                });
                // Give the UI thread a moment to create the dialog.
                for (int i = 0; i < 50 && progress == null; i++) Thread.Sleep(20);
                string stageError;
                PendingUpdate pending = UpdateInstaller.DownloadAndStage(
                    _pluginDir, release, architecture, progress, out stageError);
                Post(delegate
                {
                    if (progress != null) progress.Dispose();
                    if (pending == null)
                    {
                        SyncDialogs.ShowUpdateFailed(stageError);
                        SyncPanel.RefreshPanel();
                        return;
                    }
                    bool needsAdmin = !UpdateInstaller.TargetWritable(pending);
                    string choice = SyncDialogs.AskApplyStagedUpdate(
                        pending.Version, needsAdmin);
                    pending.RestartAfter = choice == "now";
                    string helperError;
                    if (!UpdateInstaller.StartHelper(_pluginDir, pending, out helperError))
                    {
                        SyncDialogs.ShowUpdateFailed(helperError);
                        SyncPanel.RefreshPanel();
                        return;
                    }
                    _knownUpdate = null;
                    SaveSettings();
                    SyncPanel.RefreshPanel();
                    if (choice == "now")
                    {
                        // Ask Notepad++ to close itself, the ordinary way,
                        // so unsaved tabs go through its own session saving.
                        try
                        {
                            Win32.SendMessage(NppApi.NppHandle, 0x0010,
                                IntPtr.Zero, IntPtr.Zero);
                        }
                        catch (Exception ex)
                        {
                            SpikeLog.WriteException("update_close_npp", ex);
                        }
                    }
                });
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        /// <summary>
        /// A staged update from an earlier session: if the running version
        /// has caught up, clear the state; if it is still newer, arm the
        /// helper for this session's close, so "apply when I close it"
        /// survives restarts in between.
        /// </summary>
        private static void ArmPendingUpdate()
        {
            try
            {
                PendingUpdate pending = UpdateInstaller.LoadPending(_pluginDir);
                if (pending == null) return;
                if (pending.Status == "applied" ||
                    UpdateCheck.CompareVersions(pending.Version, CurrentVersion) <= 0)
                {
                    UpdateInstaller.ClearPending(_pluginDir);
                    return;
                }
                if (!pending.IsStillPending(CurrentVersion)) return;
                string error;
                if (!UpdateInstaller.StartHelper(_pluginDir, pending, out error))
                    SpikeLog.Write("update_install", "result", "helper-not-armed",
                        "code", error ?? "unknown");
            }
            catch (Exception ex) { SpikeLog.WriteException("update_arm_pending", ex); }
        }

        private static void OpenReleasePage(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(UpdateCheck.SafeReleaseUrl(url))
                {
                    UseShellExecute = true,
                });
            }
            catch (Exception ex) { SpikeLog.WriteException("update_open_release", ex); }
        }

        private static void StartUpdateCheck(bool interactive)
        {
            if (_local == null || _readOnly || _updateChecking) return;
            if (!interactive &&
                !UpdateCheck.IsDue(_updateCheckEnabled, _updateLastCheckUtc, DateTime.UtcNow))
            {
                _updateCheckedThisSession = true;
                return;
            }
            _updateChecking = true;
            _updateCheckedThisSession = true;
            // The daily stamp is written only when GitHub actually answers
            // (see FinishUpdateCheck). Stamping the attempt here would let
            // one offline moment silence update checks for a whole day.
            string current = CurrentVersion;
            string skipped = _updateSkippedVersion;
            var thread = new Thread(new ThreadStart(delegate
            {
                UpdateCheckResult result = null;
                try
                {
                    var transport = new HttpClientTransport(TimeSpan.FromSeconds(15));
                    HttpResponseData response = transport.Send(
                        new HttpRequestData("GET", UpdateCheck.LatestReleaseApiUrl)
                            .Header("Accept", "application/vnd.github+json")
                            .Header("User-Agent", "KhaiLongNoteSync/" + current));
                    result = UpdateCheck.Evaluate(response.Status, response.BodyText,
                        current, skipped);
                }
                catch (Exception ex)
                {
                    // Offline, a proxy that says no, a timeout: all the same
                    // to the user, which is nothing at all.
                    SpikeLog.WriteException("update_check", ex);
                    result = new UpdateCheckResult { Code = "check-failed" };
                }
                Post(delegate { FinishUpdateCheck(result, interactive); });
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        private static void FinishUpdateCheck(UpdateCheckResult result, bool interactive)
        {
            _updateChecking = false;
            if (result == null) result = new UpdateCheckResult { Code = "check-failed" };
            SpikeLog.Write("update_check", "result", result.Code,
                "http_status", result.HttpStatus,
                "version", result.Release == null ? "none" : result.Release.Version,
                "current", CurrentVersion);
            if (result.Code != "check-failed")
            {
                _updateLastCheckUtc = DateTime.UtcNow;
                SaveSettings();
            }
            if (result.Code == "update-available")
            {
                _knownUpdate = result.Release;
                SaveSettings();
                SyncPanel.RefreshPanel();
                string choice = SyncDialogs.ShowUpdateAvailable(CurrentVersion, result.Release);
                if (choice == "update") UpdateNowInteractive();
                else if (choice == "open") OpenReleasePage(result.Release.HtmlUrl);
                else if (choice == "skip") SkipKnownUpdate();
                else if (choice == "off")
                {
                    _updateCheckEnabled = false;
                    _knownUpdate = null;
                    SaveSettings();
                    SyncPanel.RefreshPanel();
                }
                return;
            }
            if (result.Code == "up-to-date" || result.Code == "no-release" ||
                result.Code == "skipped-version")
            {
                if (_knownUpdate != null &&
                    (result.Release == null ||
                     UpdateCheck.CompareVersions(_knownUpdate.Version, CurrentVersion) <= 0))
                {
                    _knownUpdate = null;
                    SaveSettings();
                }
                SyncPanel.RefreshPanel();
            }
            if (!interactive) return;
            if (result.Code == "up-to-date") Info(SyncStrings.UpdateUpToDate(CurrentVersion));
            else if (result.Code == "no-release") Info(SyncStrings.UpdateNoRelease(CurrentVersion));
            else if (result.Code == "skipped-version" && result.Release != null)
                Info(SyncStrings.UpdateSkippedDone(result.Release.Version));
            else Info(SyncStrings.UpdateCheckFailed);
        }

        public static void OpenNote(string noteId)
        {
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            if (state.InTrash) return;
            string path = _local.NotePath(state);
            if (!File.Exists(path)) { Info(SyncStrings.NoteFileMissing); return; }
            foreach (TabInfo tab in NppEditor.ListTabs())
                if (NoteIdForPath(tab.Path) == noteId)
                {
                    NppEditor.Activate(tab.BufferId);
                    return;
                }
            NppEditor.DoOpen(path);
            long id = NppEditor.CurrentBufferId();
            if (id != 0) TrackFor(id);
            RefreshOpenNotes();
            SyncPanel.RefreshPanel();
        }

        public static void DeleteNoteInteractive(string noteId)
        {
            if (!Writable()) return;
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            if (!SyncDialogs.ConfirmDeleteEverywhere(state.Title)) return;
            SaveAllOpenNotes();
            CloseNoteTabs(noteId);
            Engine().DeleteNote(noteId);
            SpikeLog.Write("sync_delete", "note_id", noteId);
            Info(SyncStrings.DeleteDone(state.Title));
            SyncPanel.RefreshPanel();
            if (SignedIn()) StartSync(false, "delete");
        }

        public static void RestoreNoteInteractive(string noteId)
        {
            if (!Writable()) return;
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            string result;
            try { result = Engine().RestoreNote(noteId); }
            catch (Exception ex)
            {
                SpikeLog.WriteException("sync_restore", ex);
                Info(SyncStrings.RestoreFailed);
                return;
            }
            if (result != "ok") { Info(SyncStrings.RestoreFailed); return; }
            Info(SyncStrings.RestoreDone(state.Title));
            OpenNote(noteId);
            SyncPanel.RefreshPanel();
            if (SignedIn()) StartSync(false, "restore");
        }

        public static void AllowBlockedInteractive(string noteId)
        {
            if (!Writable()) return;
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            if (!SyncDialogs.ConfirmAllowBlocked(state.Title, state.BlockedReason)) return;
            state.SecretOverride = true;
            state.BlockedReason = null;
            if (state.SyncState == Codes.StateBlocked) state.SyncState = Codes.StatePendingPush;
            _local.SaveState(state);
            SpikeLog.Write("sync_secret_override", "note_id", noteId);
            Info(SyncStrings.BlockedAllowed(state.Title));
            if (SignedIn()) StartSync(false, "secret-override");
            SyncPanel.RefreshPanel();
        }

        public static void ExcludeNoteInteractive(string noteId)
        {
            if (!Writable()) return;
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            if (!SyncDialogs.ConfirmExclude(state.Title)) return;
            state.ExcludedByUser = true;
            state.SyncState = Codes.StateLocalOnly;
            _local.SaveState(state);
            Info(SyncStrings.TabExcludedNoteDone);
            SyncPanel.RefreshPanel();
        }

        /// <summary>Undo an exclusion. The note rejoins through the ordinary run, so a disagreement with the other machine becomes a conflict, not an overwrite.</summary>
        public static void IncludeNoteInteractive(string noteId)
        {
            if (!Writable()) return;
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            state.ExcludedByUser = false;
            if (state.SyncState == Codes.StateLocalOnly) state.SyncState = Codes.StatePendingPush;
            _local.SaveState(state);
            SpikeLog.Write("sync_include", "note_id", noteId);
            Info(SyncStrings.NoteNowSyncing(state.Title));
            SyncPanel.RefreshPanel();
            if (SignedIn()) StartSync(false, "include-note");
        }

        public static void ResolveConflictInteractive(string noteId)
        {
            if (!Writable()) return;
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state) ||
                state.ConflictRevisionIds.Count == 0)
            {
                Info(SyncStrings.NoConflict);
                return;
            }
            SaveAllOpenNotes();
            string path = _local.NotePath(state);
            string mine = File.Exists(path) ? DecodeForDisplay(File.ReadAllBytes(path)) : "";
            var theirs = new List<SyncDialogs.ConflictVersion>();
            foreach (string revisionId in state.ConflictRevisionIds)
            {
                RevisionHeader header = _local.LoadConflictHeader(noteId, revisionId);
                if (header == null) continue;
                byte[] content = _local.LoadConflictContent(noteId, revisionId);
                theirs.Add(new SyncDialogs.ConflictVersion
                {
                    RevisionId = revisionId,
                    Text = content == null ? "" : DecodeForDisplay(content),
                    Machine = header.ModifiedByName ?? header.ModifiedByMachine,
                    TimeUtc = header.ModifiedAtUtc,
                    IsDelete = header.Kind == Codes.KindDelete,
                });
            }
            if (theirs.Count == 0) { Info(SyncStrings.NoConflict); return; }

            SyncDialogs.ConflictChoice choice = SyncDialogs.AskConflict(state.Title, mine,
                _machine.MachineName, state.LastModifiedAtUtc, theirs);
            if (choice == null || choice.Action == "later") return;

            string result;
            string copyId = null;
            if (choice.Action == "mine") result = Engine().ResolveKeepMine(noteId);
            else if (choice.Action == "theirs") result = Engine().ResolveKeepTheirs(noteId, choice.RevisionId);
            else
            {
                copyId = Engine().ResolveKeepBoth(noteId, choice.RevisionId);
                result = copyId == null ? "blocked-secret" : "ok";
            }
            SpikeLog.Write("sync_conflict_resolved", "note_id", noteId,
                "action", choice.Action, "result", result);
            if (result != "ok")
            {
                Info(result == "blocked-secret"
                    ? SyncStrings.ConflictBlockedSecret : Strings.ErrorPrefix + result);
                SyncPanel.RefreshPanel();
                return;
            }
            // The tab must end up showing the decision, not the version that
            // lost it.
            RefreshOpenTab(noteId);
            if (copyId != null) OpenNote(copyId);
            Info(copyId != null ? SyncStrings.ConflictKeptBoth : SyncStrings.ConflictResolved);
            SyncPanel.RefreshPanel();
            if (SignedIn()) StartSync(false, "conflict-resolved");
        }

        private static void RefreshOpenTab(string noteId)
        {
            NoteState state;
            if (!_local.LoadStates().States.TryGetValue(noteId, out state)) return;
            if (state.InTrash) { CloseNoteTabs(noteId); return; }
            string path = _local.NotePath(state);
            if (!File.Exists(path)) return;
            foreach (TabInfo tab in NppEditor.ListTabs())
            {
                if (NoteIdForPath(tab.Path) != noteId &&
                    !string.Equals(EditorLogic.NormalizeWindowsPath(tab.Path),
                        EditorLogic.NormalizeWindowsPath(path), StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!NppEditor.Activate(tab.BufferId)) return;
                IntPtr scintilla = NppEditor.Scintilla(NppEditor.CurrentView());
                int encoding = NppEditor.EncodingOf(tab.BufferId);
                if (encoding == 1 || encoding == 4)
                {
                    NppEditor.ApplyMinimal(scintilla, NppEditor.GetText(scintilla),
                        StripBom(File.ReadAllBytes(path)));
                    NppEditor.SaveFile(path);
                }
                else NppEditor.ReloadBuffer(tab.BufferId);
                return;
            }
        }

        private static string DecodeForDisplay(byte[] bytes)
        {
            if (bytes == null) return "";
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            return new UTF8Encoding(false, false).GetString(StripBom(bytes));
        }

        public static void ExportAllInteractive()
        {
            string name = "KhaiLongNoteSync-export-" +
                          DateTime.Now.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture);
            string folder = SyncDialogs.AskExportFolder(name);
            if (string.IsNullOrEmpty(folder)) return;
            SaveAllOpenNotes();
            int count = _local.ExportAll(folder, new LocalStore.ExportOptions());
            SpikeLog.Write("sync_export", "notes", count);
            SyncDialogs.ShowExportDone(folder, count);
        }

        public static void ConfirmHaltInteractive()
        {
            if (!Writable() || _lastReport == null) return;
            SyncSnapshot snapshot = GetSnapshot();
            string action = SyncDialogs.AskHalt(_lastReport.Status, snapshot.AccountEmail,
                _lastReport.LocalNoteCount, _lastReport.RemoteRevisionCount,
                _lastReport.KnownRevisionCount,
                _lastSyncUtc.HasValue
                    ? SyncStrings.FormatTimeUtc(CoreUtil.ToUtcString(_lastSyncUtc.Value)) : null);
            SpikeLog.Write("sync_halt_choice", "status", _lastReport.Status, "action", action ?? "later");
            if (action == "signin")
            {
                GoogleCommands.CommandSignIn();
                OnAccountChanged();
            }
            else if (action == "push-all")
            {
                Engine().ConfirmRemoteReset();
                _haltShownFor = null;
                StartSync(true, "halt-confirmed-empty");
            }
            else if (action == "accept-listing")
            {
                Engine().AcceptRemoteListing();
                _haltShownFor = null;
                StartSync(true, "halt-accepted-listing");
            }
            SyncPanel.RefreshPanel();
        }
    }
}
