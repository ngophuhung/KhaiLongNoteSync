// NPP plugin platform for .Net v0.94.00 by Kasper B. Graversen etc.
using System;
using System.Runtime.InteropServices;
using Kbg.NppPluginNET.PluginInfrastructure;
using RGiesecke.DllExport;
using KhaiLongNoteSync.Spike;

namespace Kbg.NppPluginNET
{
    class UnmanagedExports
    {
        [DllExport(CallingConvention=CallingConvention.Cdecl)]
        static bool isUnicode()
        {
            return true;
        }

        [DllExport(CallingConvention = CallingConvention.Cdecl)]
        static void setInfo(NppData notepadPlusData)
        {
            // KhaiLongNoteSync: nothing may escape into native code. A
            // managed exception crossing this boundary is a crashed editor.
            BootLog.Guard("export_set_info", delegate
            {
                PluginBase.nppData = notepadPlusData;
                Main.CommandMenuInit();
            });
        }

        [DllExport(CallingConvention = CallingConvention.Cdecl)]
        static IntPtr getFuncsArray(ref int nbF)
        {
            int count = 0;
            IntPtr pointer = IntPtr.Zero;
            BootLog.Guard("export_get_funcs_array", delegate
            {
                count = PluginBase._funcItems.Items.Count;
                pointer = PluginBase._funcItems.NativePointer;
            });
            nbF = count;
            return pointer;
        }

        [DllExport(CallingConvention = CallingConvention.Cdecl)]
        static uint messageProc(uint Message, IntPtr wParam, IntPtr lParam)
        {
            return 1;
        }

        static IntPtr _ptrPluginName = IntPtr.Zero;
        [DllExport(CallingConvention = CallingConvention.Cdecl)]
        static IntPtr getName()
        {
            BootLog.Guard("export_get_name", delegate
            {
                if (_ptrPluginName == IntPtr.Zero)
                    _ptrPluginName = Marshal.StringToHGlobalUni(Main.PluginName);
            });
            return _ptrPluginName;
        }

        [DllExport(CallingConvention = CallingConvention.Cdecl)]
        static void beNotified(IntPtr notifyCode)
        {
            if (notifyCode == IntPtr.Zero)
                return;
            ScNotification notification;
            try
            {
                notification = (ScNotification)Marshal.PtrToStructure(notifyCode, typeof(ScNotification));
            }
            catch (Exception ex)
            {
                BootLog.WriteException("export_be_notified_marshal", ex);
                return;
            }
            // KhaiLongNoteSync: forward every notification first, including
            // NPPN_TBMODIFICATION and NPPN_SHUTDOWN, which the template handled
            // itself. The spike observes startup and shutdown in order, and
            // shutdown must be logged before cleanup runs.
            BootLog.Guard("export_be_notified", delegate
            {
                Main.OnNotification(notification);
                if (notification.Header.Code == (uint)NppMsg.NPPN_TBMODIFICATION)
                {
                    PluginBase._funcItems.RefreshItems();
                    Main.SetToolBarIcons();
                }
                else if (notification.Header.Code == (uint)NppMsg.NPPN_SHUTDOWN)
                {
                    Main.PluginCleanUp();
                    if (_ptrPluginName != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(_ptrPluginName);
                        _ptrPluginName = IntPtr.Zero;
                    }
                }
            });
        }
    }
}
