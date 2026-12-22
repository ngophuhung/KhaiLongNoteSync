using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Spike;

namespace KhaiLongNoteSync.Editor
{
    /// <summary>One tab as Notepad++ lists it. A cloned tab appears once per view with one buffer id.</summary>
    internal sealed class TabInfo
    {
        public long BufferId;
        public int View;
        public int Index;
        public string Path;
        /// <summary>
        /// The view is actually showing something. An empty second view still
        /// lists a buffer the user cannot see, and that buffer must never
        /// become a note just because it is in a list.
        /// </summary>
        public bool ViewVisible;
    }

    /// <summary>
    /// Everything the sync layer does to Notepad++ and Scintilla, in one file,
    /// for the same reason the spike kept its surface in one file: the safety
    /// claims should be checkable by reading.
    ///
    /// Text is read only from a buffer a view is currently showing, because
    /// that is the only buffer Scintilla can answer for. There is no document
    /// pointer juggling here and no internal message. Background notes are
    /// saved by path through Notepad++ itself, and the bytes on disk are the
    /// witness.
    /// </summary>
    internal static class NppEditor
    {
        public static List<TabInfo> ListTabs()
        {
            var tabs = new List<TabInfo>();
            for (int view = 0; view < 2; view++)
            {
                int count = NppApi.OpenFileCount(view);
                bool visible = NppApi.CurrentDocIndex(view) >= 0;
                for (int index = 0; index < count; index++)
                {
                    IntPtr id = NppApi.BufferIdFromPos(index, view);
                    if (id == IntPtr.Zero) continue;
                    long ignored;
                    tabs.Add(new TabInfo
                    {
                        BufferId = id.ToInt64(),
                        View = view,
                        Index = index,
                        Path = NppApi.FullPathFromBufferId(id, out ignored) ?? "",
                        ViewVisible = visible,
                    });
                }
            }
            return tabs;
        }

        public static TabInfo FindTab(long bufferId)
        {
            TabInfo fallback = null;
            foreach (TabInfo tab in ListTabs())
            {
                if (tab.BufferId != bufferId) continue;
                if (tab.View == NppApi.CurrentView()) return tab;
                if (fallback == null) fallback = tab;
            }
            return fallback;
        }

        public static long CurrentBufferId()
        {
            return NppApi.CurrentBufferId().ToInt64();
        }

        public static int CurrentView()
        {
            int view = NppApi.CurrentView();
            return view == 1 ? 1 : 0;
        }

        public static string PathOf(long bufferId)
        {
            long ignored;
            return NppApi.FullPathFromBufferId(new IntPtr(bufferId), out ignored) ?? "";
        }

        public static int EncodingOf(long bufferId)
        {
            return NppApi.BufferEncoding(new IntPtr(bufferId));
        }

        /// <summary>Bring a buffer to the front of its view. True only when Notepad++ agrees it is current.</summary>
        public static bool Activate(long bufferId)
        {
            if (CurrentBufferId() == bufferId) return true;
            TabInfo tab = FindTab(bufferId);
            if (tab == null) return false;
            Win32.SendMessage(NppApi.NppHandle, (uint)NppMsg.NPPM_ACTIVATEDOC, tab.View, tab.Index);
            return CurrentBufferId() == bufferId;
        }

        public static bool ActivateViewIndex(int view, int index)
        {
            Win32.SendMessage(NppApi.NppHandle, (uint)NppMsg.NPPM_ACTIVATEDOC, view, index);
            return CurrentView() == view && NppApi.CurrentDocIndex(view) == index;
        }

        /// <summary>The Scintilla window showing a view, or Zero for anything else.</summary>
        public static IntPtr Scintilla(int view)
        {
            return NppApi.ScintillaForView(view == 1 ? 1 : 0);
        }

        public static long Length(IntPtr scintilla)
        {
            return NppApi.ScintillaLength(scintilla);
        }

        public static bool IsDirty(IntPtr scintilla)
        {
            return NppApi.ScintillaModify(scintilla);
        }

        /// <summary>
        /// The bytes a view is showing, exactly as Scintilla holds them.
        /// Callers compare these with file bytes only for UTF-8 buffers; other
        /// encodings go through a save and a reload instead of a guess.
        /// </summary>
        public static byte[] GetText(IntPtr scintilla)
        {
            long length = Length(scintilla);
            if (length < 0) length = 0;
            if (length > 256L * 1024 * 1024) throw new InvalidOperationException("tab-too-large");
            int size = (int)length + 1;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                long copied = Win32.SendMessage(scintilla, SciMsg.SCI_GETTEXT,
                    new IntPtr(size), buffer).ToInt64();
                if (copied < 0) copied = 0;
                if (copied > length) copied = length;
                var bytes = new byte[(int)copied];
                if (copied > 0) Marshal.Copy(buffer, bytes, 0, (int)copied);
                return bytes;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        /// <summary>
        /// Replace only the part that differs, inside one undo action, and put
        /// the caret, the anchor and the scroll position back where they were
        /// in terms of the surrounding text. A sync that lands while somebody
        /// is reading should be one Ctrl+Z away and should not move the page.
        /// </summary>
        public static bool ApplyMinimal(IntPtr scintilla, byte[] current, byte[] wanted)
        {
            MinimalEdit edit = EditorLogic.ComputeMinimalEdit(current, wanted);
            if (edit.IsEmpty) return true;

            long caret = Send(scintilla, SciMsg.SCI_GETCURRENTPOS);
            long anchor = Send(scintilla, SciMsg.SCI_GETANCHOR);
            long firstLine = Send(scintilla, SciMsg.SCI_GETFIRSTVISIBLELINE);

            IntPtr buffer = Marshal.AllocHGlobal(Math.Max(1, edit.NewBytes.Length + 1));
            try
            {
                if (edit.NewBytes.Length > 0)
                    Marshal.Copy(edit.NewBytes, 0, buffer, edit.NewBytes.Length);
                Marshal.WriteByte(buffer, edit.NewBytes.Length, 0);
                Send(scintilla, SciMsg.SCI_BEGINUNDOACTION);
                try
                {
                    Win32.SendMessage(scintilla, SciMsg.SCI_SETTARGETRANGE,
                        new IntPtr(edit.Start), new IntPtr(edit.Start + edit.OldLength));
                    Win32.SendMessage(scintilla, SciMsg.SCI_REPLACETARGET,
                        new IntPtr(edit.NewBytes.Length), buffer);
                }
                finally { Send(scintilla, SciMsg.SCI_ENDUNDOACTION); }
            }
            finally { Marshal.FreeHGlobal(buffer); }

            long newLength = wanted == null ? 0 : wanted.Length;
            Win32.SendMessage(scintilla, SciMsg.SCI_SETANCHOR,
                new IntPtr(Shift(anchor, edit, newLength)), IntPtr.Zero);
            Win32.SendMessage(scintilla, SciMsg.SCI_SETCURRENTPOS,
                new IntPtr(Shift(caret, edit, newLength)), IntPtr.Zero);
            Win32.SendMessage(scintilla, SciMsg.SCI_SETFIRSTVISIBLELINE,
                new IntPtr(firstLine), IntPtr.Zero);

            byte[] after = GetText(scintilla);
            return Same(after, wanted ?? new byte[0]);
        }

        /// <summary>A position before the edit stays; after it, it moves by the size change; inside it, it lands at the end of the new text.</summary>
        private static long Shift(long position, MinimalEdit edit, long newLength)
        {
            long moved;
            if (position <= edit.Start) moved = position;
            else if (position >= (long)edit.Start + edit.OldLength)
                moved = position + edit.NewBytes.Length - edit.OldLength;
            else moved = edit.Start + edit.NewBytes.Length;
            if (moved < 0) moved = 0;
            if (moved > newLength) moved = newLength;
            return moved;
        }

        public static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static long Send(IntPtr scintilla, SciMsg msg)
        {
            return Win32.SendMessage(scintilla, msg, IntPtr.Zero, IntPtr.Zero).ToInt64();
        }

        // ---- files, always through Notepad++ -------------------------------

        /// <summary>Save the current buffer as this path and keep the tab attached to it.</summary>
        public static bool SaveCurrentAs(string path)
        {
            return Win32.SendMessage(NppApi.NppHandle, (uint)NppMsg.NPPM_SAVECURRENTFILEAS,
                0, path).ToInt64() != 0;
        }

        /// <summary>Save an open file by path, background tabs included. The message returns nothing, so the disk is the check.</summary>
        public static void SaveFile(string path)
        {
            NppApi.SaveFile(path);
        }

        public static bool DoOpen(string path)
        {
            return NppApi.DoOpen(path);
        }

        public static bool ReloadBuffer(long bufferId)
        {
            if (!StartupSafety.IsPlausibleBufferId(bufferId)) return false;
            Win32.SendMessage(NppApi.NppHandle, (uint)NppMsg.NPPM_RELOADBUFFERID,
                new IntPtr(bufferId), 0);
            return true;
        }

        /// <summary>Close the current tab through the editor's own command. Used only for a clean note tab the user asked to delete.</summary>
        public static void CloseCurrent()
        {
            Win32.SendMessage(NppApi.NppHandle, (uint)NppMsg.NPPM_MENUCOMMAND,
                0, (int)NppMenuCmd.IDM_FILE_CLOSE);
        }

        public static void FileNew()
        {
            NppApi.FileNew();
        }

        public static void SetUtf8(long bufferId)
        {
            NppApi.SetBufferEncoding(new IntPtr(bufferId), NppApi.UniCookie);
        }
    }
}
