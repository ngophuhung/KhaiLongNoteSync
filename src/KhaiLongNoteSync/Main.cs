using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Spike;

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
            PluginBase.SetCommand(10, Strings.MenuAbout, SpikePlugin.CommandAbout);

            SpikeLog.Write("menu_initialised", "command_count", 11);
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
