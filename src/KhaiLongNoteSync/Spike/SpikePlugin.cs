using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// A logging-only spike. It answers three API questions before any sync
    /// code exists: the order of notifications at startup, what an untitled
    /// tab looks like through the API, and how often session.xml and the
    /// backup folder change while Notepad++ runs.
    ///
    /// It never reads tab text, session.xml or a backup file, and it never
    /// edits, saves, closes or opens one of the user's tabs. The only writes
    /// are the test tab and test file behind explicit menu commands.
    /// Every entry point swallows and logs its exceptions: a spike that crashes
    /// the editor would cost more trust than the answers are worth.
    /// </summary>
    internal static class SpikePlugin
    {
        private static string _pluginsConfigDir;
        private static string _pluginDir;
        private static string _logDir;
        private static string _configRoot;
        private static SessionWatcher _watcher;
        private static string _testFilePath;
        private static int _markerCount;
        private static bool _readySeen;
        private static DateTime _lastModifiedLog = DateTime.MinValue;
        private static LanguagePreference _languagePreference = LanguagePreference.Automatic;

        public static LanguagePreference CurrentLanguagePreference { get { return _languagePreference; } }
        private static readonly DateTime StartedAt = DateTime.Now;

        // ---- lifecycle -----------------------------------------------------

        /// <summary>
        /// Called from setInfo, before the menu exists. The log has to start
        /// here rather than at NPPN_READY, because the notifications before
        /// READY are half the question.
        /// </summary>
        public static void Init()
        {
            // setInfo runs before Notepad++ has a window. The only work
            // allowed here is choosing a writable data root, opening the
            // logs, resolving the language and handing the sync layer its
            // folders. Everything that creates directories in bulk, claims
            // the instance, watches session.xml or lists buffers waits for
            // NPPN_READY, and each step leaves a boot-log milestone first,
            // so a hang names its own step.
            BootLog.Guard("init", delegate
            {
                _pluginsConfigDir = NppApi.PluginsConfigDir();
                _pluginDir = BootLog.ChooseDataRoot(_pluginsConfigDir);
                if (_pluginDir == null)
                {
                    // Nowhere writable at all. Stay inert: the menu still
                    // builds, no tab is touched, and Notepad++ opens.
                    _pluginDir = Path.Combine(Path.GetTempPath(), "KhaiLongNoteSync");
                    BootLog.Write("boot_inert_no_writable_root");
                }
                _logDir = Path.Combine(_pluginDir, "spike-logs");
                BootLog.Guard("init_spike_log", delegate { SpikeLog.Init(_logDir); });
                Ui.GoogleCommands.Init(_pluginDir);

                // Usually ...\Notepad++\plugins\config, so the Notepad++ config
                // root is two levels up. Derived, not assumed: the log records
                // the result and whether anything is actually there.
                _configRoot = string.IsNullOrEmpty(_pluginsConfigDir)
                    ? null : TwoLevelsUp(_pluginsConfigDir);
                Editor.TabSyncController.Prepare(_pluginDir, _configRoot);

                ResolveLanguage("setInfo");
                SpikeLog.Write("spike_start",
                    "phase", "setInfo",
                    "plugins_config_path", _pluginsConfigDir ?? SpikeLog.Unknown,
                    "data_root", _pluginDir,
                    "log_path", SpikeLog.LogPath ?? SpikeLog.Unknown,
                    "boot_log_path", BootLog.Path ?? SpikeLog.Unknown,
                    "version", BootLog.PluginVersion(),
                    "process_bits", IntPtr.Size * 8);
                BootLog.Write("boot_setinfo_done");
            });
        }

        private static bool _deferredDone;

        /// <summary>
        /// The heavier half of startup, run at NPPN_READY when Notepad++
        /// already has its window: the session watcher and the environment
        /// record. Buffer listing stays with the READY snapshot.
        /// </summary>
        public static void DeferredInit()
        {
            if (_deferredDone) return;
            _deferredDone = true;
            BootLog.Write("boot_ready_deferred_begin");
            if (!SpikeLog.Enabled)
            {
                // The detailed log is off, so nothing here may list buffers
                // or the backup folder. With a few hundred backup files
                // that listing alone is real startup cost, spent on a log
                // nobody asked for. The watcher starts when the user turns
                // the detailed log on from the menu.
                BootLog.Write("boot_ready_deferred_skipped_log_off");
                BootLog.Write("boot_ready_deferred_done");
                return;
            }
            BootLog.Guard("init_environment", delegate { LogEnvironment("ready"); });
            BootLog.Guard("init_watcher", delegate { EnsureWatcher(); });
            BootLog.Write("boot_ready_deferred_done");
        }

        private static void EnsureWatcher()
        {
            if (_watcher != null) return;
            _watcher = new SessionWatcher(_configRoot);
            _watcher.LogLocations();
            _watcher.Start();
        }

        private static string TwoLevelsUp(string dir)
        {
            try
            {
                DirectoryInfo parent = Directory.GetParent(dir.TrimEnd('\\', '/'));
                if (parent == null || parent.Parent == null)
                    return null;
                return parent.Parent.FullName;
            }
            catch
            {
                return null;
            }
        }

        // ---- interface language --------------------------------------------

        private static string LanguageFilePath()
        {
            return Path.Combine(_pluginDir, "language.txt");
        }

        /// <summary>
        /// Picks the interface language before the menu is built.
        ///
        /// The user's own choice wins. Otherwise the plugin follows
        /// Notepad++: a Vietnamese localisation means Vietnamese, and every
        /// other answer means English, including no answer at all, which is
        /// what an older Notepad++ or a plain English install gives. English
        /// is the fallback on purpose. A stranger who installs a public
        /// plugin must always be able to read the way out.
        /// </summary>
        private static void ResolveLanguage(string phase)
        {
            string stored = "";
            try
            {
                string path = LanguageFilePath();
                if (File.Exists(path))
                    stored = (File.ReadAllText(path) ?? "").Trim().ToLowerInvariant();
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("language_read_preference", ex);
            }
            _languagePreference =
                stored == "english" ? LanguagePreference.English :
                stored == "vietnamese" ? LanguagePreference.Vietnamese :
                LanguagePreference.Automatic;

            string nativeLang;
            long lengthReturn, copyReturn;
            UiLanguage automatic = AutomaticLanguage(out nativeLang, out lengthReturn, out copyReturn);
            UiLanguage resolved =
                _languagePreference == LanguagePreference.English ? UiLanguage.English :
                _languagePreference == LanguagePreference.Vietnamese ? UiLanguage.Vietnamese :
                automatic;
            Strings.Use(resolved);

            SpikeLog.Write("ui_language",
                "phase", phase,
                "preference", PreferenceName(_languagePreference),
                "preference_stored_value", stored,
                "native_lang_filename", nativeLang,
                "native_lang_length_return", lengthReturn,
                "native_lang_copy_return", copyReturn,
                "automatic_would_choose", LanguageName(automatic),
                "resolved", LanguageName(resolved),
                "reason", _languagePreference == LanguagePreference.Automatic
                    ? (automatic == UiLanguage.Vietnamese ? "notepadpp_is_vietnamese" : "notepadpp_not_vietnamese_or_unknown")
                    : "user_choice");
        }

        private static UiLanguage AutomaticLanguage(out string nativeLang, out long lengthReturn, out long copyReturn)
        {
            nativeLang = "";
            lengthReturn = 0;
            copyReturn = 0;
            try
            {
                nativeLang = NppApi.NativeLangFileName(out lengthReturn, out copyReturn) ?? "";
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("language_native_lang_filename", ex);
                return UiLanguage.English;
            }
            // The shipped Vietnamese localisation is vietnamese.xml, and its
            // Native-Langue filename attribute says the same thing.
            string name = nativeLang.Trim().ToLowerInvariant();
            return name == "vietnamese.xml" || name == "vietnamese"
                ? UiLanguage.Vietnamese
                : UiLanguage.English;
        }

        /// <summary>
        /// Logs what the API says at a later moment, without changing the
        /// menu. The manual recommends asking after NPPN_READY, while the
        /// menu needs an answer at setInfo, so the spike records both and the
        /// log settles whether the early answer can be trusted.
        /// </summary>
        private static void LogLanguageObserved(string phase)
        {
            try
            {
                string nativeLang;
                long lengthReturn, copyReturn;
                UiLanguage automatic = AutomaticLanguage(out nativeLang, out lengthReturn, out copyReturn);
                SpikeLog.Write("ui_language_observed",
                    "phase", phase,
                    "native_lang_filename", nativeLang,
                    "native_lang_length_return", lengthReturn,
                    "native_lang_copy_return", copyReturn,
                    "automatic_would_choose", LanguageName(automatic),
                    "preference", PreferenceName(_languagePreference),
                    "in_force", LanguageName(Strings.CurrentLanguage));
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("language_observed_" + phase, ex);
            }
        }

        private static string LanguageName(UiLanguage language)
        {
            return language == UiLanguage.Vietnamese ? "vietnamese" : "english";
        }

        private static string PreferenceName(LanguagePreference preference)
        {
            return preference == LanguagePreference.English ? "english"
                : preference == LanguagePreference.Vietnamese ? "vietnamese"
                : "automatic";
        }

        public static void CommandLanguageAutomatic()
        {
            ChooseLanguage(LanguagePreference.Automatic);
        }

        public static void CommandLanguageEnglish()
        {
            ChooseLanguage(LanguagePreference.English);
        }

        public static void CommandLanguageVietnamese()
        {
            ChooseLanguage(LanguagePreference.Vietnamese);
        }

        private static void ChooseLanguage(LanguagePreference preference)
        {
            Guard("menu_language", delegate
            {
                Directory.CreateDirectory(_pluginDir);
                File.WriteAllText(LanguageFilePath(), PreferenceName(preference) + "\n",
                    new System.Text.UTF8Encoding(false));
                _languagePreference = preference;

                string nativeLang;
                long lengthReturn, copyReturn;
                UiLanguage automatic = AutomaticLanguage(out nativeLang, out lengthReturn, out copyReturn);
                UiLanguage resolved =
                    preference == LanguagePreference.English ? UiLanguage.English :
                    preference == LanguagePreference.Vietnamese ? UiLanguage.Vietnamese :
                    automatic;
                Strings.Use(resolved);

                SpikeLog.Write("ui_language_chosen",
                    "preference", PreferenceName(preference),
                    "native_lang_filename", nativeLang,
                    "native_lang_length_return", lengthReturn,
                    "native_lang_copy_return", copyReturn,
                    "resolved", LanguageName(resolved),
                    "menu_rebuilt_on_restart", true);

                // The confirmation speaks the language just chosen. Telling
                // someone in the language they are escaping that they need a
                // restart would be its own small joke.
                StringSet chosen = Strings.For(resolved);
                MessageBox.Show(
                    preference == LanguagePreference.Automatic
                        ? chosen.LanguageAutomaticChosen
                        : chosen.LanguageChanged,
                    chosen.Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }


        public static void CleanUp()
        {
            try
            {
                Editor.TabSyncController.CleanUp();
                SpikeLog.Write("spike_cleanup",
                    "ready_seen", _readySeen,
                    "seconds_since_start", Math.Round((DateTime.Now - StartedAt).TotalSeconds, 3));
                if (_watcher != null)
                {
                    _watcher.SnapshotNow("cleanup");
                    _watcher.Dispose();
                    _watcher = null;
                }
                SpikeLog.Write("spike_end");
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("cleanup", ex);
            }
        }

        // ---- environment ---------------------------------------------------

        private static void LogEnvironment(string phase)
        {
            try
            {
                int version = NppApi.NppVersionRaw();
                int major = (version >> 16) & 0xffff;
                int low = version & 0xffff;
                string guess;
                string bg = NppApi.ColorText(NppApi.EditorBackgroundRaw(), out guess);
                string fgGuess;
                string fg = NppApi.ColorText(NppApi.EditorForegroundRaw(), out fgGuess);

                int instances = -1;
                string instancePids = SpikeLog.Unknown;
                try
                {
                    Process[] processes = Process.GetProcessesByName("notepad++");
                    instances = processes.Length;
                    var ids = new List<string>();
                    foreach (Process p in processes)
                    {
                        ids.Add(p.Id.ToString());
                        p.Dispose();
                    }
                    instancePids = string.Join(",", ids.ToArray());
                }
                catch (Exception ex)
                {
                    SpikeLog.WriteException("environment_processes", ex);
                }

                SpikeLog.Write("environment",
                    "phase", phase,
                    "pid", Process.GetCurrentProcess().Id,
                    "notepadpp_process_count", instances,
                    "notepadpp_pids", instancePids,
                    "npp_version_raw", version,
                    "npp_version_major", major,
                    "npp_version_low_word", low,
                    "windows_version_raw", NppApi.WindowsVersionRaw(),
                    "os_version", Environment.OSVersion.ToString(),
                    "process_is_64bit", Environment.Is64BitProcess,
                    "os_is_64bit", Environment.Is64BitOperatingSystem,
                    "intptr_size", IntPtr.Size,
                    "clr_version", Environment.Version.ToString(),
                    "npp_handle", NppApi.Hex(NppApi.NppHandle.ToInt64()),
                    "scintilla_main_handle", NppApi.Hex(NppApi.MainScintilla.ToInt64()),
                    "scintilla_second_handle", NppApi.Hex(NppApi.SecondScintilla.ToInt64()),
                    "editor_background", bg,
                    "editor_foreground", fg,
                    "editor_theme_guess", guess,
                    "plugins_config_path", _pluginsConfigDir ?? SpikeLog.Unknown,
                    "config_root_path", _configRoot ?? SpikeLog.Unknown);
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("environment", ex);
            }
        }

        // ---- buffers -------------------------------------------------------

        /// <summary>
        /// Lists every buffer in both views. A cloned tab should show up in
        /// both views, and whether it keeps one buffer id or gets two is
        /// something the listing itself reveals.
        ///
        /// Length and dirty come from Scintilla, which only knows the document
        /// a view is currently showing. Background buffers therefore get
        /// "unknown" — an honest gap in the API, and one the sync design has
        /// to live with rather than paper over.
        /// </summary>
        public static void SnapshotBuffers(string reason)
        {
            // Listing every buffer is detailed-log work. When the log is off
            // it must not happen at startup, shutdown or anywhere else; the
            // menu snapshot command turns the log on first if needed.
            if (!SpikeLog.Enabled) return;
            try
            {
                SpikeLog.Write("buffer_snapshot_begin",
                    "reason", reason,
                    "current_view", NppApi.CurrentView(),
                    "current_buffer_id", NppApi.CurrentBufferId().ToInt64(),
                    "open_files_all", NppApi.OpenFileCountAll());

                var seenIn = new Dictionary<long, string>();
                for (int view = 0; view < 2; view++)
                {
                    int count = NppApi.OpenFileCount(view);
                    int currentIndex = NppApi.CurrentDocIndex(view);
                    IntPtr visible = NppApi.VisibleBufferId(view);
                    IntPtr scintilla = NppApi.ScintillaForView(view);
                    SpikeLog.Write("view",
                        "reason", reason, "view", view, "view_name", view == 0 ? "main" : "second",
                        "buffer_count", count, "current_doc_index", currentIndex,
                        "visible_buffer_id", visible.ToInt64(),
                        "scintilla_handle", NppApi.Hex(scintilla.ToInt64()));

                    for (int index = 0; index < count; index++)
                    {
                        IntPtr bufferId = NppApi.BufferIdFromPos(index, view);
                        bool isVisible = bufferId != IntPtr.Zero && bufferId == visible;
                        LogBuffer(reason, view, index, bufferId, isVisible, scintilla);

                        long id = bufferId.ToInt64();
                        string where = view + ":" + index;
                        string earlier;
                        if (id != 0 && seenIn.TryGetValue(id, out earlier))
                        {
                            SpikeLog.Write("buffer_in_both_views",
                                "reason", reason, "buffer_id", id,
                                "first_view_index", earlier, "second_view_index", where);
                        }
                        else if (id != 0)
                        {
                            seenIn[id] = where;
                        }
                    }
                }
                SpikeLog.Write("buffer_snapshot_end", "reason", reason);
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("snapshot_buffers_" + reason, ex);
            }
        }

        private static void LogBuffer(string reason, int view, int index, IntPtr bufferId,
                                      bool isVisible, IntPtr scintilla)
        {
            long ret = 0;
            string path = bufferId == IntPtr.Zero ? "" : NppApi.FullPathFromBufferId(bufferId, out ret);
            int encoding = bufferId == IntPtr.Zero ? -1 : NppApi.BufferEncoding(bufferId);
            int format = bufferId == IntPtr.Zero ? -1 : NppApi.BufferFormat(bufferId);
            int lang = bufferId == IntPtr.Zero ? -1 : NppApi.BufferLangType(bufferId);

            var fields = new SpikeLog.Fields()
                .Add("reason", reason)
                .Add("view", view)
                .Add("index", index)
                .Add("buffer_id", bufferId.ToInt64())
                .Add("visible_in_view", isVisible)
                .Add("encoding", encoding)
                .Add("encoding_name", NppApi.EncodingName(encoding))
                .Add("format", format)
                .Add("format_name", NppApi.FormatName(format))
                .Add("lang", lang)
                .Add("lang_name", NppApi.LangName(lang))
                .Add("fullpath_return", ret)
                .Add("fullpath_length", path == null ? 0 : path.Length)
                .Add("looks_like_file_path", LooksLikeFilePath(path))
                .Add("file_exists", LooksLikeFilePath(path) && File.Exists(path));

            if (isVisible)
            {
                fields.Add("length", NppApi.ScintillaLength(scintilla))
                      .Add("dirty", NppApi.ScintillaModify(scintilla));
            }
            else
            {
                fields.Add("length", SpikeLog.Unknown).Add("dirty", SpikeLog.Unknown);
            }
            fields.Add("path", path ?? "");
            SpikeLog.Write("buffer", fields.ToArray());
        }

        private static bool LooksLikeFilePath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            try
            {
                return Path.IsPathRooted(path);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Buffer facts for a single id, used around notifications.</summary>
        private static void LogBufferById(string reason, IntPtr bufferId)
        {
            if (bufferId == IntPtr.Zero)
                return;
            if (!NppApi.IsUsableBufferId(bufferId))
            {
                // A status flag or index reached the buffer gate. Refusing
                // is the whole point; the line says which path produced it.
                SpikeLog.Write("buffer_id_refused",
                    "reason", reason, "buffer_id", bufferId.ToInt64());
                return;
            }
            try
            {
                long ret;
                string path = NppApi.FullPathFromBufferId(bufferId, out ret);
                int encoding = NppApi.BufferEncoding(bufferId);
                SpikeLog.Write("buffer_by_id",
                    "reason", reason,
                    "buffer_id", bufferId.ToInt64(),
                    "encoding", encoding,
                    "encoding_name", NppApi.EncodingName(encoding),
                    "format_name", NppApi.FormatName(NppApi.BufferFormat(bufferId)),
                    "lang_name", NppApi.LangName(NppApi.BufferLangType(bufferId)),
                    "fullpath_return", ret,
                    "looks_like_file_path", LooksLikeFilePath(path),
                    "path", path ?? "");
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("buffer_by_id_" + reason, ex);
            }
        }

        // ---- notifications -------------------------------------------------

        /// <summary>
        /// Notifications, with two hard rules learned from a real crash.
        ///
        /// Before NPPN_READY this only observes: it records the raw header
        /// fields when the detailed log is on, and calls no editor API at
        /// all. Session restore is the host half-loaded with the user's
        /// unsaved tabs; probing it is how a logging plugin kills the thing
        /// it was measuring.
        ///
        /// The buffer id is read from the field the header actually puts it
        /// in, via StartupSafety.BufferIdFromNotification. READONLYCHANGED
        /// and GLOBALMODIFIED carry it in hwndFrom (idFrom is a docStatus
        /// bitmask or zero), FILEBEFORELOAD carries none. Reading idFrom
        /// blindly handed the value 2 to the buffer API during restore and
        /// Notepad++ hung and closed; five startup logs stopped on that
        /// line. SCN_CHARADDED is never logged: its payload is the typed
        /// character.
        /// </summary>
        public static void OnNotification(ScNotification notification)
        {
            try
            {
                uint code = notification.Header.Code;
                string name = NppApi.NotificationName(code);
                bool isNppn = name != null && name.StartsWith("NPPN_", StringComparison.Ordinal);

                if (!StartupSafety.MayProbeEditor(_readySeen) &&
                    code != (uint)NppMsg.NPPN_READY)
                {
                    if (isNppn)
                        SpikeLog.Write("nppn",
                            "code", code,
                            "name", name,
                            "hwnd_from", notification.Header.hwndFrom.ToInt64(),
                            "id_from", notification.Header.IdFrom.ToInt64(),
                            "ready_seen_before", false,
                            "seconds_since_start", Math.Round((DateTime.Now - StartedAt).TotalSeconds, 3));
                    return;
                }

                if (isNppn)
                {
                    SpikeLog.Write("nppn",
                        "code", code,
                        "name", name,
                        "hwnd_from", notification.Header.hwndFrom.ToInt64(),
                        "id_from", notification.Header.IdFrom.ToInt64(),
                        "ready_seen_before", _readySeen,
                        "seconds_since_start", Math.Round((DateTime.Now - StartedAt).TotalSeconds, 3),
                        "current_view", SafeCurrentView(),
                        "current_buffer_id", SafeCurrentBufferId());
                    HandleNppNotification(code, name, notification);
                    return;
                }

                if (!SpikeLog.Enabled) return;
                if (code == (uint)SciMsg.SCN_MODIFIED)
                {
                    if ((DateTime.Now - _lastModifiedLog).TotalSeconds >= 1)
                    {
                        _lastModifiedLog = DateTime.Now;
                        LogScnModified(notification);
                    }
                }
                else if (code == (uint)SciMsg.SCN_SAVEPOINTREACHED ||
                         code == (uint)SciMsg.SCN_SAVEPOINTLEFT)
                {
                    IntPtr scintilla = notification.Header.hwndFrom;
                    SpikeLog.Write("scn_savepoint",
                        "code", code,
                        "name", name ?? "unknown_code",
                        "scintilla_handle", NppApi.Hex(scintilla.ToInt64()),
                        "view_name", NppApi.ViewName(scintilla),
                        "id_from", notification.Header.IdFrom.ToInt64(),
                        "current_buffer_id", SafeCurrentBufferId(),
                        "length", SafeLength(scintilla),
                        "dirty", SafeDirty(scintilla));
                }
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException("on_notification", ex);
            }
        }

        private static void HandleNppNotification(uint code, string name, ScNotification notification)
        {
            if (code == (uint)NppMsg.NPPN_READY)
            {
                _readySeen = true;
                BootLog.Write("boot_ready_seen");
                DeferredInit();
                if (SpikeLog.Enabled)
                {
                    LogLanguageObserved("ready");
                    SnapshotBuffers("ready");
                    if (_watcher != null)
                        BootLog.Guard("watcher_snapshot_ready",
                            delegate { _watcher.SnapshotNow("ready"); });
                }
                BootLog.Write("boot_ready_spike_done");
                return;
            }
            if (!SpikeLog.Enabled) return;
            if (code == (uint)NppMsg.NPPN_NATIVELANGCHANGED)
            {
                LogLanguageObserved("native_lang_changed");
            }
            if (code == (uint)NppMsg.NPPN_DARKMODECHANGED || code == (uint)NppMsg.NPPN_WORDSTYLESUPDATED)
            {
                string guess;
                string bg = NppApi.ColorText(NppApi.EditorBackgroundRaw(), out guess);
                SpikeLog.Write("editor_colours",
                    "reason", name, "editor_background", bg, "editor_theme_guess", guess);
            }
            long bufferId = StartupSafety.BufferIdFromNotification(code,
                notification.Header.hwndFrom.ToInt64(),
                notification.Header.IdFrom.ToInt64());
            if (bufferId != 0)
                LogBufferById(name, new IntPtr(bufferId));
            if (code == (uint)NppMsg.NPPN_BEFORESHUTDOWN || code == (uint)NppMsg.NPPN_SHUTDOWN)
            {
                SnapshotBuffers(name);
                if (_watcher != null)
                    _watcher.SnapshotNow(name);
            }
        }

        private static void LogScnModified(ScNotification notification)
        {
            IntPtr scintilla = notification.Header.hwndFrom;
            // Metadata only. TextPointer points at the inserted or deleted
            // text and is never dereferenced, not even for a length check.
            SpikeLog.Write("scn_modified",
                "modification_type", notification.ModificationType,
                "modification_type_name", NppApi.ModificationTypeName(notification.ModificationType),
                "position", notification.Position.Value,
                "change_length", notification.Length.ToInt64(),
                "lines_added", notification.LinesAdded.ToInt64(),
                "line_number", notification.LineNumber.ToInt64(),
                "scintilla_handle", NppApi.Hex(scintilla.ToInt64()),
                "view_name", NppApi.ViewName(scintilla),
                "id_from", notification.Header.IdFrom.ToInt64(),
                "current_view", SafeCurrentView(),
                "current_buffer_id", SafeCurrentBufferId(),
                "buffer_length", SafeLength(scintilla),
                "dirty", SafeDirty(scintilla));
        }

        private static object SafeCurrentView()
        {
            try { return NppApi.CurrentView(); } catch { return SpikeLog.Unknown; }
        }

        private static object SafeCurrentBufferId()
        {
            try { return NppApi.CurrentBufferId().ToInt64(); } catch { return SpikeLog.Unknown; }
        }

        private static object SafeLength(IntPtr scintilla)
        {
            if (scintilla == IntPtr.Zero || NppApi.ViewName(scintilla) == "other")
                return SpikeLog.Unknown;
            try { return NppApi.ScintillaLength(scintilla); } catch { return SpikeLog.Unknown; }
        }

        private static object SafeDirty(IntPtr scintilla)
        {
            if (scintilla == IntPtr.Zero || NppApi.ViewName(scintilla) == "other")
                return SpikeLog.Unknown;
            try { return NppApi.ScintillaModify(scintilla); } catch { return SpikeLog.Unknown; }
        }

        // ---- menu commands -------------------------------------------------

        private static void Guard(string where, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                SpikeLog.WriteException(where, ex);
                try
                {
                    MessageBox.Show(Strings.ErrorPrefix + ex.Message, Strings.Caption,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        public static void CommandMarker()
        {
            Guard("menu_marker", delegate
            {
                string suggested = Strings.MarkerDefaultPrefix + (_markerCount + 1);
                string label = MarkerDialog.Ask(suggested);
                if (label == null)
                {
                    SpikeLog.Write("marker_cancelled");
                    return;
                }
                _markerCount++;
                if (label.Length == 0)
                    label = suggested;
                SpikeLog.WriteAlways("marker",
                    "marker_number", _markerCount,
                    "logging_enabled", SpikeLog.Enabled,
                    "current_view", SafeCurrentView(),
                    "current_buffer_id", SafeCurrentBufferId(),
                    "label", label);
            });
        }

        public static void CommandSnapshot()
        {
            Guard("menu_snapshot", delegate
            {
                // An explicit menu command is the user asking for the
                // detailed log, so turning it on here is consent, not a
                // default. Without this the snapshot would list nothing.
                if (!SpikeLog.Enabled) SpikeLog.SetEnabled(true);
                EnsureWatcher();
                SpikeLog.Write("menu", "command", "snapshot");
                LogEnvironment("menu_snapshot");
                SnapshotBuffers("menu");
                if (_watcher != null)
                    _watcher.SnapshotNow("menu");
                MessageBox.Show(Strings.SnapshotDone, Strings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        public static void CommandToggleLogging()
        {
            Guard("menu_toggle", delegate
            {
                bool next = !SpikeLog.Enabled;
                SpikeLog.WriteAlways("logging_toggled", "enabled", next);
                SpikeLog.SetEnabled(next);
                if (next)
                {
                    EnsureWatcher();
                    LogEnvironment("logging_resumed");
                    SnapshotBuffers("logging_resumed");
                }
                MessageBox.Show(next ? Strings.LoggingOn : Strings.LoggingOff, Strings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        public static void CommandNewTestTab()
        {
            Guard("menu_new_test_tab", delegate
            {
                SpikeLog.Write("menu", "command", "new_test_tab",
                    "buffer_before", SafeCurrentBufferId());
                NppApi.FileNew();
                IntPtr bufferId = NppApi.CurrentBufferId();
                int before = NppApi.BufferEncoding(bufferId);
                long ret;
                string path = NppApi.FullPathFromBufferId(bufferId, out ret);
                SpikeLog.Write("test_tab_created",
                    "buffer_id", bufferId.ToInt64(),
                    "encoding_before", before,
                    "encoding_before_name", NppApi.EncodingName(before),
                    "format_name", NppApi.FormatName(NppApi.BufferFormat(bufferId)),
                    "fullpath_return", ret,
                    "path", path ?? "");

                long setResult = NppApi.SetBufferEncoding(bufferId, NppApi.UniCookie);
                int after = NppApi.BufferEncoding(bufferId);
                SpikeLog.Write("test_tab_encoding_set",
                    "buffer_id", bufferId.ToInt64(),
                    "requested", NppApi.UniCookie,
                    "requested_name", NppApi.EncodingName(NppApi.UniCookie),
                    "set_return", setResult,
                    "encoding_after", after,
                    "encoding_after_name", NppApi.EncodingName(after),
                    "current_buffer_id", SafeCurrentBufferId());
                MessageBox.Show(Strings.TestTabCreated, Strings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        public static void CommandCreateTestFile()
        {
            Guard("menu_create_test_file", delegate
            {
                Directory.CreateDirectory(_pluginDir);
                string path = Path.Combine(_pluginDir, "spike-test.txt");
                bool existed = File.Exists(path);
                if (!existed)
                    File.WriteAllText(path, Strings.TestFileContent, new System.Text.UTF8Encoding(false));
                _testFilePath = path;
                var info = new FileInfo(path);
                SpikeLog.Write("test_file_created",
                    "existed_before", existed,
                    "mtime", info.LastWriteTime,
                    "size", info.Length,
                    "path", path);
                bool opened = NppApi.DoOpen(path);
                SpikeLog.Write("test_file_opened",
                    "doopen_return", opened,
                    "current_buffer_id", SafeCurrentBufferId(),
                    "path", path);
                LogBufferById("test_file", NppApi.CurrentBufferId());
                MessageBox.Show(Strings.TestFileOpenedPrefix + path, Strings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        public static void CommandSaveTestFile()
        {
            Guard("menu_save_test_file", delegate
            {
                if (string.IsNullOrEmpty(_testFilePath))
                {
                    SpikeLog.Write("test_file_save_refused", "reason", "not_created_this_session");
                    MessageBox.Show(Strings.TestFileNotCreated, Strings.Caption,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                var before = new FileInfo(_testFilePath);
                bool existedBefore = before.Exists;
                DateTime mtimeBefore = existedBefore ? before.LastWriteTime : DateTime.MinValue;
                long sizeBefore = existedBefore ? before.Length : -1;

                long result = NppApi.SaveFile(_testFilePath);

                var after = new FileInfo(_testFilePath);
                SpikeLog.Write("test_file_saved",
                    "savefile_return", result,
                    "existed_before", existedBefore,
                    "mtime_before", existedBefore ? (object)mtimeBefore : SpikeLog.Unknown,
                    "size_before", sizeBefore,
                    "existed_after", after.Exists,
                    "mtime_after", after.Exists ? (object)after.LastWriteTime : SpikeLog.Unknown,
                    "size_after", after.Exists ? after.Length : -1,
                    "current_buffer_id", SafeCurrentBufferId(),
                    "path", _testFilePath);
                MessageBox.Show(Strings.TestFileSavedPrefix + _testFilePath, Strings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        public static void CommandOpenLogFolder()
        {
            Guard("menu_open_log_folder", delegate
            {
                SpikeLog.Write("menu", "command", "open_log_folder", "path", _logDir ?? "");
                Directory.CreateDirectory(_logDir);
                Process.Start("explorer.exe", "\"" + _logDir + "\"");
            });
        }

        public static void CommandExportRedacted()
        {
            Guard("menu_export_redacted", delegate
            {
                SpikeLog.Write("menu", "command", "export_redacted");
                string target;
                using (var dialog = new SaveFileDialog())
                {
                    dialog.Title = Strings.ExportDialogTitle;
                    dialog.Filter = Strings.ExportFilter;
                    dialog.DefaultExt = "log";
                    dialog.AddExtension = true;
                    dialog.OverwritePrompt = true;
                    string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (!string.IsNullOrEmpty(documents) && Directory.Exists(documents))
                        dialog.InitialDirectory = documents;
                    dialog.FileName = "KhaiLongNoteSync-log-" +
                        DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-redacted.log";
                    if (dialog.ShowDialog() != DialogResult.OK)
                    {
                        SpikeLog.Write("log_export_cancelled");
                        return;
                    }
                    target = dialog.FileName;
                }
                int redacted, kept;
                LogRedactor.Export(SpikeLog.LogPath, target, out redacted, out kept);
                SpikeLog.Write("log_exported_redacted",
                    "paths_redacted", redacted, "untitled_names_kept", kept, "path", target);
                ExportDoneDialog.Show(Strings.ExportDonePrefix + target + Strings.ExportNote, target);
            });
        }

        public static void CommandAbout()
        {
            Guard("menu_about", delegate
            {
                SpikeLog.Write("menu", "command", "about");
                MessageBox.Show(Strings.AboutText, Strings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }
    }
}
