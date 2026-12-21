using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Spike;
using KhaiLongNoteSync.Ui;

namespace Kbg.NppPluginNET
{
    /// <summary>
    /// The seam between the vendored framework and our code. The framework's
    /// UnmanagedExports calls into a Main class in this namespace, so Main
    /// stays here and does nothing but forward; everything real lives under
    /// KhaiLongNoteSync.Spike.
    /// </summary>
    internal static class Main
    {
        internal const string PluginName = Strings.PluginName;

        internal static void CommandMenuInit()
        {
            // Start the log first: setInfo is the earliest moment we can see,
            // and the buffer list at this point is part of the comparison.
            SpikePlugin.Init();

            PluginBase.SetCommand(0, Strings.MenuMarker, SpikePlugin.CommandMarker);
            PluginBase.SetCommand(1, Strings.MenuSnapshot, SpikePlugin.CommandSnapshot);
            PluginBase.SetCommand(2, Strings.MenuToggleLogging, SpikePlugin.CommandToggleLogging);
            PluginBase.SetCommand(3, Strings.MenuSeparator, null);
            PluginBase.SetCommand(4, Strings.MenuNewTestTab, SpikePlugin.CommandNewTestTab);
            PluginBase.SetCommand(5, Strings.MenuCreateTestFile, SpikePlugin.CommandCreateTestFile);
            PluginBase.SetCommand(6, Strings.MenuSaveTestFile, SpikePlugin.CommandSaveTestFile);
            PluginBase.SetCommand(7, Strings.MenuSeparator, null);
            PluginBase.SetCommand(8, Strings.MenuOpenLogFolder, SpikePlugin.CommandOpenLogFolder);
            PluginBase.SetCommand(9, Strings.MenuExportRedacted, SpikePlugin.CommandExportRedacted);
            PluginBase.SetCommand(10, Strings.MenuSeparator, null);
            // The Google commands. Signing in and looking inside the hidden
            // folder are here; tab syncing is not connected yet, and the
            // status command says so rather than leaving anyone to infer it.
            PluginBase.SetCommand(11, GoogleStrings.MenuSignIn, GoogleCommands.CommandSignIn);
            PluginBase.SetCommand(12, GoogleStrings.MenuStatus, GoogleCommands.CommandStatus);
            PluginBase.SetCommand(13, GoogleStrings.MenuDiagnostic, GoogleCommands.CommandDiagnostic);
            PluginBase.SetCommand(14, GoogleStrings.MenuClientId, GoogleCommands.CommandClientId);
            PluginBase.SetCommand(15, GoogleStrings.MenuSignOut, GoogleCommands.CommandSignOut);
            PluginBase.SetCommand(16, Strings.MenuSeparator, null);
            // Bilingual, and each language names itself. The framework's menu
            // is flat, so there is no submenu to hide these in, which is just
            // as well: nobody should have to go hunting for the way out.
            PluginBase.SetCommand(17, Strings.MenuLanguageAutomatic, SpikePlugin.CommandLanguageAutomatic,
                SpikePlugin.CurrentLanguagePreference == LanguagePreference.Automatic);
            PluginBase.SetCommand(18, Strings.MenuLanguageEnglish, SpikePlugin.CommandLanguageEnglish,
                SpikePlugin.CurrentLanguagePreference == LanguagePreference.English);
            PluginBase.SetCommand(19, Strings.MenuLanguageVietnamese, SpikePlugin.CommandLanguageVietnamese,
                SpikePlugin.CurrentLanguagePreference == LanguagePreference.Vietnamese);
            PluginBase.SetCommand(20, Strings.MenuAbout, SpikePlugin.CommandAbout);

            SpikeLog.Write("menu_initialised", "command_count", 21,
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
        }
    }
}
