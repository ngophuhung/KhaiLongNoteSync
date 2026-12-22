using System;
using System.Collections.Generic;
using System.IO;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The startup that must not kill the editor.
    ///
    /// These come from a real report: the plugin folder was copied into
    /// Program Files by an administrator account, and under an ordinary
    /// account Notepad++ opened, hung, and closed. The rules under test are
    /// the ones that shape the fix — prove the data root writable for this
    /// account, never prefer Program Files when a user folder exists, and
    /// let no exception escape an entry point, including through the error
    /// reporter itself.
    /// </summary>
    public static class StartupSafetyTests
    {
        public static void Register()
        {
            T.Test("startup: a read-only config root falls back to the user folder", delegate
            {
                string chosen = StartupSafety.ChooseWritableRoot(
                    new List<string>
                    {
                        @"C:\Program Files\Notepad++\plugins\config\KhaiLongNoteSync",
                        @"C:\Users\someone\AppData\Roaming\Notepad++\plugins\config\KhaiLongNoteSync",
                    },
                    delegate(string dir) { return dir.IndexOf("AppData", StringComparison.Ordinal) >= 0; });
                T.Equal(@"C:\Users\someone\AppData\Roaming\Notepad++\plugins\config\KhaiLongNoteSync",
                    chosen, "the writable user folder wins");
            });

            T.Test("startup: Program Files is skipped even when an administrator could write there", delegate
            {
                // Probing as administrator succeeds, and that is the trap:
                // the same person under their ordinary account tomorrow
                // would land in a different root and their notes would split.
                string chosen = StartupSafety.ChooseWritableRoot(
                    new List<string>
                    {
                        @"C:\Program Files (x86)\Notepad++\plugins\config\KhaiLongNoteSync",
                        @"C:\Users\someone\AppData\Roaming\Notepad++\plugins\config\KhaiLongNoteSync",
                    },
                    delegate(string dir) { return true; });
                T.True(chosen.IndexOf("AppData", StringComparison.Ordinal) >= 0,
                    "user folder preferred over a writable Program Files");
            });

            T.Test("startup: a portable install in Program Files still works when it is the only root", delegate
            {
                string only = @"D:\Program Files\Notepad++\plugins\config\KhaiLongNoteSync";
                string chosen = StartupSafety.ChooseWritableRoot(
                    new List<string> { only }, delegate(string dir) { return true; });
                T.Equal(only, chosen, "sole candidate is probed, not refused");
            });

            T.Test("startup: nothing writable means no root, not a guess", delegate
            {
                string chosen = StartupSafety.ChooseWritableRoot(
                    new List<string> { @"C:\Program Files\Notepad++\plugins\config\KhaiLongNoteSync", @"C:\Temp\KhaiLongNoteSync" },
                    delegate(string dir) { throw new UnauthorizedAccessException("read-only"); });
                T.True(chosen == null, "plugin stays inert instead of fighting the editor");
            });

            T.Test("startup: a folder merely named Program Files in a profile is not the install folder", delegate
            {
                T.True(!StartupSafety.IsUnderProgramFiles(@"C:\Users\someone\Program Files\notes"),
                    "profile folder is not Program Files");
                T.True(StartupSafety.IsUnderProgramFiles(@"C:/Program Files/Notepad++/plugins"),
                    "forward slashes still recognised");
                T.True(StartupSafety.IsUnderProgramFiles(@"c:\program files (x86)\Notepad++"),
                    "case does not matter");
            });

            T.Test("startup: a throwing entry point is swallowed and reported", delegate
            {
                string reported = null;
                bool completed = StartupSafety.Guard("ready", delegate
                {
                    throw new InvalidOperationException("boom");
                }, delegate(string where, Exception ex) { reported = where + ":" + ex.Message; });
                T.True(!completed, "guard reports the failure");
                T.Equal("ready:boom", reported, "the log callback heard about it");
            });

            T.Test("startup: a throwing error reporter cannot become the crash", delegate
            {
                bool completed = StartupSafety.Guard("set_info", delegate
                {
                    throw new IOException("disk gone");
                }, delegate(string where, Exception ex)
                {
                    throw new UnauthorizedAccessException("log folder read-only too");
                });
                T.True(!completed, "still swallowed");
            });

            // The crash these guard against, from real startup logs: five
            // launches stopped on NPPN_READONLYCHANGED with id_from=2 during
            // session restore, because the handler read idFrom as a buffer
            // id and handed 2 to the buffer API. The header puts the buffer
            // id in hwndFrom for that notification and a docStatus bitmask
            // (1 readonly, 2 dirty) in idFrom.
            T.Test("startup: READONLYCHANGED id_from=2 is a status flag, never a buffer", delegate
            {
                long buffer = 2260704773648L; // pointer-shaped, as in the logs
                T.Equal(buffer, StartupSafety.BufferIdFromNotification(1016, buffer, 2),
                    "buffer id comes from hwndFrom");
                T.Equal(0L, StartupSafety.BufferIdFromNotification(1016, 0, 2),
                    "id_from alone yields no buffer call at all");
                T.Equal(0L, StartupSafety.BufferIdFromNotification(1016, 2, 2),
                    "an implausible hwndFrom is refused too");
            });

            T.Test("startup: every notification reads its buffer from the header's field", delegate
            {
                long buffer = 2260704773648L;
                long hwndNpp = 265342L;
                // idFrom carries the buffer.
                foreach (uint code in new uint[] { 1003, 1004, 1005, 1007, 1008, 1010, 1011,
                                                   1015, 1017, 1018, 1021, 1022, 1023, 1024,
                                                   1025, 1026, 1029 })
                    T.Equal(buffer, StartupSafety.BufferIdFromNotification(code, hwndNpp, buffer),
                        "code " + code + " reads idFrom");
                // hwndFrom carries the buffer; idFrom is status or zero.
                T.Equal(buffer, StartupSafety.BufferIdFromNotification(1016, buffer, 3),
                    "READONLYCHANGED reads hwndFrom");
                T.Equal(buffer, StartupSafety.BufferIdFromNotification(1030, buffer, 0),
                    "GLOBALMODIFIED reads hwndFrom");
                // No buffer at all: READY, TBMODIFICATION, FILEBEFOREOPEN,
                // FILEBEFORELOAD (idFrom NULL), SHUTDOWN, WORDSTYLESUPDATED,
                // SHORTCUTREMAPPED (command id), BEFORESHUTDOWN,
                // CANCELSHUTDOWN, DARKMODECHANGED, CMDLINEPLUGINMSG (string
                // pointer), NATIVELANGCHANGED.
                foreach (uint code in new uint[] { 1001, 1002, 1006, 1014, 1009, 1012, 1013,
                                                   1019, 1020, 1027, 1028, 1031 })
                    T.Equal(0L, StartupSafety.BufferIdFromNotification(code, hwndNpp, buffer),
                        "code " + code + " carries no buffer");
            });

            T.Test("startup: small integers are never plausible buffer ids", delegate
            {
                foreach (long id in new long[] { -1, 0, 1, 2, 3, 100, 65535 })
                    T.True(!StartupSafety.IsPlausibleBufferId(id), id + " refused");
                T.True(StartupSafety.IsPlausibleBufferId(2260704773648L), "a pointer passes");
            });

            T.Test("startup: no editor probing before READY", delegate
            {
                T.True(!StartupSafety.MayProbeEditor(false), "restore is observe-only");
                T.True(StartupSafety.MayProbeEditor(true), "after READY probing is allowed");
            });

            T.Test("startup: the detailed diagnostic log is off by default", delegate
            {
                T.True(!StartupSafety.DetailedLogDefaultEnabled,
                    "only a menu choice turns the detailed log on");
            });

            T.Test("startup: corrupt settings and a leftover lock file do not block a fresh store", delegate
            {
                string root = T.TempDir("startup-corrupt");
                // What an administrator-created or crash-interrupted folder
                // can contain: damaged JSON and the old lock file. Neither
                // may stop the store opening under an ordinary account.
                File.WriteAllText(Path.Combine(root, "machine.json"), "{not json");
                File.WriteAllText(Path.Combine(root, "sync-settings.json"), "][");
                File.WriteAllText(Path.Combine(root, "sync-owner.lock"), "leftover");
                var store = new LocalStore(root, new CoreOptions());
                MachineIdentity machine = store.LoadOrCreateMachine("test-machine");
                T.True(CoreUtil.IsId(machine.MachineId), "a fresh identity is minted");
                T.True(Directory.Exists(store.NotesDir), "store folders exist");
            });
        }
    }
}
