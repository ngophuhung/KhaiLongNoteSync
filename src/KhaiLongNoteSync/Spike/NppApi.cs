using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// The whole Notepad++/Scintilla surface the spike touches, in one place,
    /// so the safety claim is checkable by reading one file.
    ///
    /// Reads: buffer lists, paths, encoding/format/language, versions, colours,
    /// and length/dirty of the buffer a view is currently showing.
    /// Writes: exactly four, all behind a menu command the user clicks, all
    /// aimed at the spike's own test tab or test file — FileNew,
    /// SetBufferEncoding, DoOpen and SaveFile.
    ///
    /// Nothing here reads tab text. There is no SCI_GETTEXT, no SCI_GETCHARAT,
    /// no line or selection text anywhere in the spike.
    /// </summary>
    internal static class NppApi
    {
        private static readonly NotepadPPGateway Gateway = new NotepadPPGateway();

        public static IntPtr NppHandle { get { return PluginBase.nppData._nppHandle; } }
        public static IntPtr MainScintilla { get { return PluginBase.nppData._scintillaMainHandle; } }
        public static IntPtr SecondScintilla { get { return PluginBase.nppData._scintillaSecondHandle; } }

        public static IntPtr ScintillaForView(int view)
        {
            return view == 0 ? MainScintilla : SecondScintilla;
        }

        public static string ViewName(IntPtr scintilla)
        {
            if (scintilla == MainScintilla) return "main";
            if (scintilla == SecondScintilla) return "second";
            return "other";
        }

        private static IntPtr Send(NppMsg msg, int w, int l)
        {
            return Win32.SendMessage(NppHandle, (uint)msg, w, l);
        }

        private static IntPtr Send(NppMsg msg, IntPtr w, int l)
        {
            return Win32.SendMessage(NppHandle, (uint)msg, w, l);
        }

        /// <summary>
        /// Handle of the Plugins submenu, for renaming and greying this
        /// plugin's own items in place after sign-in or sign-out.
        /// </summary>
        public static IntPtr PluginsMenuHandle()
        {
            return Send(NppMsg.NPPM_GETMENUHANDLE, (int)NppMsg.NPPPLUGINMENU, 0);
        }

        // ---- buffers -------------------------------------------------------

        /// <summary>NPPM_GETNBOPENFILES(0, view + 1): 1 is primary, 2 second, 0 all.</summary>
        public static int OpenFileCount(int view)
        {
            return Send(NppMsg.NPPM_GETNBOPENFILES, 0, view + 1).ToInt32();
        }

        public static int OpenFileCountAll()
        {
            return Send(NppMsg.NPPM_GETNBOPENFILES, 0, 0).ToInt32();
        }

        /// <summary>NPPM_GETBUFFERIDFROMPOS(index, view 0/1).</summary>
        public static IntPtr BufferIdFromPos(int index, int view)
        {
            return Send(NppMsg.NPPM_GETBUFFERIDFROMPOS, index, view);
        }

        public static IntPtr CurrentBufferId()
        {
            return Send(NppMsg.NPPM_GETCURRENTBUFFERID, 0, 0);
        }

        public static int CurrentView()
        {
            return Send(NppMsg.NPPM_GETCURRENTVIEW, 0, 0).ToInt32();
        }

        /// <summary>Index of the document a view is showing, or -1.</summary>
        public static int CurrentDocIndex(int view)
        {
            return Send(NppMsg.NPPM_GETCURRENTDOCINDEX, 0, view).ToInt32();
        }

        /// <summary>
        /// The buffer a view is currently showing. This is the only buffer per
        /// view whose length and dirty flag Scintilla can answer for, because
        /// the Scintilla window holds one document at a time.
        /// </summary>
        public static IntPtr VisibleBufferId(int view)
        {
            int index = CurrentDocIndex(view);
            if (index < 0)
                return IntPtr.Zero;
            return BufferIdFromPos(index, view);
        }

        /// <summary>
        /// Raw NPPM_GETFULLPATHFROMBUFFERID result plus its return value. For a
        /// tab with no file we want to see exactly what comes back — a bare
        /// "new 1", a renamed title, or something else — so nothing is
        /// normalised here.
        /// </summary>
        /// <summary>
        /// The one gate every buffer-id call passes. An id that cannot be a
        /// native pointer (a status flag or index read from the wrong
        /// notification field) is refused here, without a SendMessage,
        /// because the native side does not fail politely for those: it
        /// hangs or takes the editor down, and no managed guard catches it.
        /// </summary>
        public static bool IsUsableBufferId(IntPtr bufferId)
        {
            return StartupSafety.IsPlausibleBufferId(bufferId.ToInt64());
        }

        public static string FullPathFromBufferId(IntPtr bufferId, out long returnValue)
        {
            returnValue = 0;
            if (!IsUsableBufferId(bufferId)) return "";
            var sb = new StringBuilder(4096);
            IntPtr ret = Win32.SendMessage(NppHandle, (uint)NppMsg.NPPM_GETFULLPATHFROMBUFFERID, bufferId, sb);
            returnValue = ret.ToInt64();
            return sb.ToString();
        }

        public static int BufferEncoding(IntPtr bufferId)
        {
            if (!IsUsableBufferId(bufferId)) return -1;
            return Send(NppMsg.NPPM_GETBUFFERENCODING, bufferId, 0).ToInt32();
        }

        public static int BufferFormat(IntPtr bufferId)
        {
            if (!IsUsableBufferId(bufferId)) return -1;
            return Send(NppMsg.NPPM_GETBUFFERFORMAT, bufferId, 0).ToInt32();
        }

        public static int BufferLangType(IntPtr bufferId)
        {
            if (!IsUsableBufferId(bufferId)) return -1;
            return Send(NppMsg.NPPM_GETBUFFERLANGTYPE, bufferId, 0).ToInt32();
        }

        // ---- Scintilla, visible buffer only --------------------------------

        public static long ScintillaLength(IntPtr scintilla)
        {
            return Win32.SendMessage(scintilla, SciMsg.SCI_GETLENGTH, IntPtr.Zero, IntPtr.Zero).ToInt64();
        }

        public static bool ScintillaModify(IntPtr scintilla)
        {
            return Win32.SendMessage(scintilla, SciMsg.SCI_GETMODIFY, IntPtr.Zero, IntPtr.Zero).ToInt64() != 0;
        }

        // ---- environment ---------------------------------------------------

        public static string PluginsConfigDir()
        {
            try
            {
                string dir = Gateway.GetPluginConfigPath();
                if (!string.IsNullOrEmpty(dir))
                    return dir.TrimEnd('\\', '/');
            }
            catch
            {
                // Fall through to the direct message below.
            }
            var sb = new StringBuilder(4096);
            Win32.SendMessage(NppHandle, (uint)NppMsg.NPPM_GETPLUGINSCONFIGDIR, sb.Capacity, sb);
            return sb.ToString().TrimEnd('\\', '/');
        }

        public static int NppVersionRaw()
        {
            return Send(NppMsg.NPPM_GETNPPVERSION, 0, 0).ToInt32();
        }

        /// <summary>
        /// NPPM_GETNATIVELANGFILENAME (Notepad++ 8.7 and later): the file name
        /// of the localisation Notepad++ is showing, such as "english.xml" or
        /// "vietnamese.xml", as an ANSI string. The manual says to call it
        /// after NPPN_READY and to ask for the length first with a null buffer.
        /// The menu is built before READY, though, so the spike asks at setInfo
        /// as well and logs both answers raw; an empty answer, an older
        /// Notepad++ that does not know the message, and English all end up in
        /// the same safe place.
        /// </summary>
        public static string NativeLangFileName(out long lengthReturn, out long copyReturn)
        {
            copyReturn = 0;
            IntPtr length = Win32.SendMessage(NppHandle, (uint)NppMsg.NPPM_GETNATIVELANGFILENAME,
                IntPtr.Zero, IntPtr.Zero);
            lengthReturn = length.ToInt64();
            if (lengthReturn <= 0 || lengthReturn > 4096)
                return "";
            int size = (int)lengthReturn + 1;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++)
                    Marshal.WriteByte(buffer, i, 0);
                copyReturn = Win32.SendMessage(NppHandle, (uint)NppMsg.NPPM_GETNATIVELANGFILENAME,
                    new IntPtr(size), buffer).ToInt64();
                return Marshal.PtrToStringAnsi(buffer) ?? "";
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public static int WindowsVersionRaw()
        {
            return Send(NppMsg.NPPM_GETWINDOWSVERSION, 0, 0).ToInt32();
        }

        /// <summary>COLORREF (0x00BBGGRR) of the editor default background.</summary>
        public static int EditorBackgroundRaw()
        {
            return Send(NppMsg.NPPM_GETEDITORDEFAULTBACKGROUNDCOLOR, 0, 0).ToInt32();
        }

        public static int EditorForegroundRaw()
        {
            return Send(NppMsg.NPPM_GETEDITORDEFAULTFOREGROUNDCOLOR, 0, 0).ToInt32();
        }

        // ---- the four writes, menu commands only ---------------------------

        public static void FileNew()
        {
            Gateway.FileNew();
        }

        public static long SetBufferEncoding(IntPtr bufferId, int uniMode)
        {
            if (!IsUsableBufferId(bufferId)) return 0;
            return Send(NppMsg.NPPM_SETBUFFERENCODING, bufferId, uniMode).ToInt64();
        }

        public static bool DoOpen(string path)
        {
            return Gateway.OpenFile(path);
        }

        public static long SaveFile(string path)
        {
            return Win32.SendMessage(NppHandle, (uint)NppMsg.NPPM_SAVEFILE, 0, path).ToInt64();
        }

        // ---- decoding for the log ------------------------------------------

        /// <summary>Notepad++ UniMode. Note 1 is UTF-8 with BOM, 4 is without.</summary>
        public static string EncodingName(int uniMode)
        {
            switch (uniMode)
            {
                case 0: return "uni8Bit";
                case 1: return "uniUTF8_BOM";
                case 2: return "uni16BE";
                case 3: return "uni16LE";
                case 4: return "uniCookie_UTF8_noBOM";
                case 5: return "uni7Bit";
                case 6: return "uni16BE_noBOM";
                case 7: return "uni16LE_noBOM";
                default: return "uniMode_" + uniMode.ToString(CultureInfo.InvariantCulture);
            }
        }

        public const int UniCookie = 4;

        public static string FormatName(int format)
        {
            switch (format)
            {
                case 0: return "win_CRLF";
                case 1: return "unix_LF";
                case 2: return "mac_CR";
                case 3: return "os_default";
                default: return "format_" + format.ToString(CultureInfo.InvariantCulture);
            }
        }

        public static string LangName(int lang)
        {
            if (Enum.IsDefined(typeof(LangType), lang))
                return ((LangType)lang).ToString();
            return "lang_" + lang.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Notification name for a code, or null when the framework enum does
        /// not know it. NPPN_* live in NppMsg, SCN_* in SciMsg; both enums also
        /// hold message constants, so we only accept the right prefixes.
        /// </summary>
        public static string NotificationName(uint code)
        {
            string name = Enum.GetName(typeof(NppMsg), code);
            if (name != null && name.StartsWith("NPPN_", StringComparison.Ordinal))
                return name;
            name = Enum.GetName(typeof(SciMsg), code);
            if (name != null && name.StartsWith("SCN_", StringComparison.Ordinal))
                return name;
            return null;
        }

        /// <summary>SC_MOD_* / SC_PERFORMED_* bits, spelled out for the log.</summary>
        public static string ModificationTypeName(int type)
        {
            var parts = new StringBuilder();
            AppendBit(parts, type, 0x1, "INSERTTEXT");
            AppendBit(parts, type, 0x2, "DELETETEXT");
            AppendBit(parts, type, 0x4, "CHANGESTYLE");
            AppendBit(parts, type, 0x8, "CHANGEFOLD");
            AppendBit(parts, type, 0x10, "PERFORMED_USER");
            AppendBit(parts, type, 0x20, "PERFORMED_UNDO");
            AppendBit(parts, type, 0x40, "PERFORMED_REDO");
            AppendBit(parts, type, 0x100, "MULTISTEPUNDOREDO");
            AppendBit(parts, type, 0x200, "CHANGEMARKER");
            AppendBit(parts, type, 0x400, "BEFOREINSERT");
            AppendBit(parts, type, 0x800, "BEFOREDELETE");
            AppendBit(parts, type, 0x1000, "MULTILINEUNDOREDO");
            AppendBit(parts, type, 0x2000, "STARTACTION");
            AppendBit(parts, type, 0x4000, "CHANGEINDICATOR");
            AppendBit(parts, type, 0x8000, "CHANGELINESTATE");
            AppendBit(parts, type, 0x10000, "CHANGEMARGIN");
            AppendBit(parts, type, 0x20000, "CHANGEANNOTATION");
            AppendBit(parts, type, 0x40000, "CONTAINER");
            AppendBit(parts, type, 0x80000, "LEXERSTATE");
            AppendBit(parts, type, 0x100000, "INSERTCHECK");
            AppendBit(parts, type, 0x200000, "CHANGETABSTOPS");
            AppendBit(parts, type, 0x400000, "LASTSTEPINUNDOREDO");
            return parts.Length == 0 ? "none" : parts.ToString();
        }

        private static void AppendBit(StringBuilder sb, int type, int bit, string name)
        {
            if ((type & bit) == 0)
                return;
            if (sb.Length > 0)
                sb.Append('|');
            sb.Append(name);
        }

        public static string Hex(long value)
        {
            return "0x" + value.ToString("x", CultureInfo.InvariantCulture);
        }

        /// <summary>COLORREF to #RRGGBB plus a rough light/dark guess.</summary>
        public static string ColorText(int colorRef, out string lightOrDark)
        {
            int r = colorRef & 0xff;
            int g = (colorRef >> 8) & 0xff;
            int b = (colorRef >> 16) & 0xff;
            double luminance = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            lightOrDark = luminance < 0.5 ? "dark" : "light";
            return string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}", r, g, b);
        }
    }
}
