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
    /// </summary>
    internal static class Main
    {
        internal const string PluginName = Strings.PluginName;

        internal static void CommandMenuInit()
        {
            // Start the log first: setInfo is the earliest moment we can see,
            // and the buffer list at this point is part of the comparison.
            SpikePlugin.Init();

            // Sync first, because that is the plugin now. The spike's test
            // commands are gone from the menu; its log stays, since a log the
            // user can export is how the next real bug gets understood.
            SyncPanel.CommandId = 0;
            PluginBase.SetCommand(0, SyncStrings.MenuPanel, SyncPanel.ShowPanel);
            PluginBase.SetCommand(1, SyncStrings.MenuSyncNow, TabSyncController.SyncNowInteractive);
            PluginBase.SetCommand(2, SyncStrings.MenuNewNote, TabSyncController.CommandNewNote);
            PluginBase.SetCommand(3, SyncStrings.MenuSyncThisTab, TabSyncController.CommandSyncThisTab);
            PluginBase.SetCommand(4, SyncStrings.MenuDontSyncThisTab, TabSyncController.CommandDontSyncThisTab);
            PluginBase.SetCommand(5, SyncStrings.MenuAdopt, TabSyncController.AdoptInteractive);
            PluginBase.SetCommand(6, SyncStrings.MenuExportAll, TabSyncController.ExportAllInteractive);
            PluginBase.SetCommand(7, SyncStrings.MenuAutoNewTabs, TabSyncController.CommandToggleAutoNewTabs,
                TabSyncController.AutoNewTabs);
            PluginBase.SetCommand(8, Strings.MenuSeparator, null);
            PluginBase.SetCommand(9, GoogleStrings.MenuSignIn, GoogleCommands.CommandSignIn);
            PluginBase.SetCommand(10, GoogleStrings.MenuStatus, GoogleCommands.CommandStatus);
            PluginBase.SetCommand(11, GoogleStrings.MenuDiagnostic, GoogleCommands.CommandDiagnostic);
            PluginBase.SetCommand(12, GoogleStrings.MenuClientId, GoogleCommands.CommandClientId);
            PluginBase.SetCommand(13, GoogleStrings.MenuSignOut, GoogleCommands.CommandSignOut);
            PluginBase.SetCommand(14, Strings.MenuSeparator, null);
            PluginBase.SetCommand(15, Strings.MenuMarker, SpikePlugin.CommandMarker);
            PluginBase.SetCommand(16, Strings.MenuSnapshot, SpikePlugin.CommandSnapshot);
            PluginBase.SetCommand(17, Strings.MenuToggleLogging, SpikePlugin.CommandToggleLogging);
            PluginBase.SetCommand(18, Strings.MenuOpenLogFolder, SpikePlugin.CommandOpenLogFolder);
            PluginBase.SetCommand(19, Strings.MenuExportRedacted, SpikePlugin.CommandExportRedacted);
            PluginBase.SetCommand(20, Strings.MenuSeparator, null);
            // Bilingual, and each language names itself. The framework's menu
            // is flat, so there is no submenu to hide these in, which is just
            // as well: nobody should have to go hunting for the way out.
            PluginBase.SetCommand(21, Strings.MenuLanguageAutomatic, SpikePlugin.CommandLanguageAutomatic,
                SpikePlugin.CurrentLanguagePreference == LanguagePreference.Automatic);
            PluginBase.SetCommand(22, Strings.MenuLanguageEnglish, SpikePlugin.CommandLanguageEnglish,
                SpikePlugin.CurrentLanguagePreference == LanguagePreference.English);
            PluginBase.SetCommand(23, Strings.MenuLanguageVietnamese, SpikePlugin.CommandLanguageVietnamese,
                SpikePlugin.CurrentLanguagePreference == LanguagePreference.Vietnamese);
            PluginBase.SetCommand(24, Strings.MenuAbout, SpikePlugin.CommandAbout);

            SpikeLog.Write("menu_initialised", "command_count", 25,
                "ui_language", Strings.CurrentLanguage == UiLanguage.Vietnamese ? "vietnamese" : "english");
            SpikePlugin.SnapshotBuffers("command_menu_init");
        }

        internal static void SetToolBarIcons()
        {
            // No toolbar icon for a spike. NPPN_TBMODIFICATION still reaches
            // OnNotification, which is what we actually want from it.
        }

        internal static void PluginCleanUp()
        {
            SpikePlugin.CleanUp();
        }

        internal static void OnNotification(ScNotification notification)
        {
            SpikePlugin.OnNotification(notification);
            TabSyncController.OnNotification(notification);
        }
    }
}
