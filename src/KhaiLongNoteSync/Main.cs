using System;
using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Editor;
using KhaiLongNoteSync.Spike;
using KhaiLongNoteSync.Ui;

namespace Kbg.NppPluginNET
{
    /// <summary>
    /// The seam between the vendored framework and our code. The framework's
    /// UnmanagedExports calls into a Main class in this namespace, so Main
    /// stays here and does nothing but forward; everything real lives under
    /// KhaiLongNoteSync.Editor, Ui and Spike.
    ///
    /// Every forward goes through BootLog.Guard. An exception that escapes
    /// into Notepad++'s native code is a crash with the user's unsaved tabs
    /// inside it, and "the handler probably catches its own" is not a
    /// property worth trusting at the one boundary where it matters most.
    /// </summary>
    internal static class Main
    {
        internal const string PluginName = Strings.PluginName;

        // Positions of the Google account items, so their labels and
        // greyed state can follow the account after sign-in or sign-out
        // without a restart. GoogleCommands.RefreshAccountMenu owns them.
        internal const int MenuSignInIndex = 11;
        internal const int MenuAccountIndex = 12;
        internal const int MenuSignOutIndex = 15;

        private static NppFuncItemDelegate Guarded(string where, Action action)
        {
            return delegate { BootLog.Guard(where, action); };
        }

        internal static void CommandMenuInit()
        {
            BootLog.Guard("command_menu_init", delegate
            {
                // Start the log first: setInfo is the earliest moment we can
                // see, and the boot log's first milestone has to precede
                // anything that could hang.
                SpikePlugin.Init();
                BootLog.Write("boot_menu_build_begin");

                // Sync first, because that is the plugin now. The spike's
                // test commands are gone from the menu; its log stays, since
                // a log the user can export is how the next real bug gets
                // understood.
                SyncPanel.CommandId = 0;
                PluginBase.SetCommand(0, SyncStrings.MenuPanel,
                    Guarded("menu_panel", SyncPanel.ShowPanel));
                PluginBase.SetCommand(1, SyncStrings.MenuSyncNow,
                    Guarded("menu_sync_now", TabSyncController.SyncNowInteractive));
                PluginBase.SetCommand(2, SyncStrings.MenuNewNote,
                    Guarded("menu_new_note", TabSyncController.CommandNewNote));
                PluginBase.SetCommand(3, SyncStrings.MenuSyncThisTab,
                    Guarded("menu_sync_this_tab", TabSyncController.CommandSyncThisTab));
                PluginBase.SetCommand(4, SyncStrings.MenuDontSyncThisTab,
                    Guarded("menu_dont_sync_this_tab", TabSyncController.CommandDontSyncThisTab));
                PluginBase.SetCommand(5, SyncStrings.MenuAdopt,
                    Guarded("menu_adopt", TabSyncController.AdoptInteractive));
                PluginBase.SetCommand(6, SyncStrings.MenuExportAll,
                    Guarded("menu_export_all", TabSyncController.ExportAllInteractive));
                PluginBase.SetCommand(7, SyncStrings.MenuAutoNewTabs,
                    Guarded("menu_auto_new_tabs", TabSyncController.CommandToggleAutoNewTabs),
                    TabSyncController.AutoNewTabs);
                PluginBase.SetCommand(8, SyncStrings.MenuCheckUpdates,
                    Guarded("menu_check_updates", TabSyncController.CommandCheckUpdates));
                PluginBase.SetCommand(9, SyncStrings.MenuAutoUpdateCheck,
                    Guarded("menu_auto_update_check", TabSyncController.CommandToggleUpdateCheck),
                    TabSyncController.UpdateCheckEnabled);
                PluginBase.SetCommand(10, Strings.MenuSeparator, null);
                PluginBase.SetCommand(MenuSignInIndex, GoogleStrings.MenuSignIn,
                    Guarded("menu_sign_in", GoogleCommands.CommandSignIn));
                PluginBase.SetCommand(MenuAccountIndex, GoogleStrings.MenuStatus,
                    Guarded("menu_status", GoogleCommands.CommandStatus));
                PluginBase.SetCommand(13, GoogleStrings.MenuDiagnostic,
                    Guarded("menu_diagnostic", GoogleCommands.CommandDiagnostic));
                PluginBase.SetCommand(14, GoogleStrings.MenuClientId,
                    Guarded("menu_client_id", GoogleCommands.CommandClientId));
                PluginBase.SetCommand(MenuSignOutIndex, GoogleStrings.MenuSignOut,
                    Guarded("menu_sign_out", GoogleCommands.CommandSignOut));
                PluginBase.SetCommand(16, Strings.MenuSeparator, null);
                PluginBase.SetCommand(17, Strings.MenuMarker,
                    Guarded("menu_marker", SpikePlugin.CommandMarker));
                PluginBase.SetCommand(18, Strings.MenuSnapshot,
                    Guarded("menu_snapshot", SpikePlugin.CommandSnapshot));
                PluginBase.SetCommand(19, Strings.MenuToggleLogging,
                    Guarded("menu_toggle_logging", SpikePlugin.CommandToggleLogging));
                PluginBase.SetCommand(20, Strings.MenuOpenLogFolder,
                    Guarded("menu_open_log_folder", SpikePlugin.CommandOpenLogFolder));
                PluginBase.SetCommand(21, Strings.MenuExportRedacted,
                    Guarded("menu_export_redacted", SpikePlugin.CommandExportRedacted));
                PluginBase.SetCommand(22, Strings.MenuSeparator, null);
                // Bilingual, and each language names itself. The framework's
                // menu is flat, so there is no submenu to hide these in,
                // which is just as well: nobody should have to go hunting
                // for the way out.
                PluginBase.SetCommand(23, Strings.MenuLanguageAutomatic,
                    Guarded("menu_language_automatic", SpikePlugin.CommandLanguageAutomatic),
                    SpikePlugin.CurrentLanguagePreference == LanguagePreference.Automatic);
                PluginBase.SetCommand(24, Strings.MenuLanguageEnglish,
                    Guarded("menu_language_english", SpikePlugin.CommandLanguageEnglish),
                    SpikePlugin.CurrentLanguagePreference == LanguagePreference.English);
                PluginBase.SetCommand(25, Strings.MenuLanguageVietnamese,
                    Guarded("menu_language_vietnamese", SpikePlugin.CommandLanguageVietnamese),
                    SpikePlugin.CurrentLanguagePreference == LanguagePreference.Vietnamese);
                PluginBase.SetCommand(26, Strings.MenuAbout,
                    Guarded("menu_about", SpikePlugin.CommandAbout));

                SpikeLog.Write("menu_initialised", "command_count", 27,
                    "ui_language", Strings.CurrentLanguage == UiLanguage.Vietnamese ? "vietnamese" : "english");
                BootLog.Write("boot_menu_build_done");
                // No buffer snapshot here any more: at setInfo there are no
                // buffers yet, and listing them was work done before the
                // window existed for an answer nobody needed.
            });
        }

        internal static void SetToolBarIcons()
        {
            // No toolbar icon. NPPN_TBMODIFICATION still reaches
            // OnNotification, which is what we actually want from it.
        }

        internal static void PluginCleanUp()
        {
            BootLog.Write("boot_cleanup_begin");
            BootLog.Guard("plugin_cleanup", SpikePlugin.CleanUp);
            BootLog.Write("boot_cleanup_done");
        }

        internal static void OnNotification(ScNotification notification)
        {
            BootLog.Guard("notification_spike",
                delegate { SpikePlugin.OnNotification(notification); });
            BootLog.Guard("notification_sync",
                delegate { TabSyncController.OnNotification(notification); });
        }
    }
}
