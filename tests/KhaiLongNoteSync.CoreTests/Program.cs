using System;

namespace KhaiLongNoteSync.CoreTests
{
    public static class Program
    {
        /// <summary>
        /// Runs the core tests. An optional argument filters by name, which is
        /// how you rerun the one that failed without waiting for the rest.
        /// Exit code 0 means every test passed; CI relies on that, not on the
        /// text.
        /// </summary>
        public static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            EnvelopeAndLocalTests.Register();
            SecretGuardTests.Register();
            TwoMachineTests.Register();
            TroubleTests.Register();
            GoogleAuthTests.Register();
            DriveTests.Register();
            EditorLogicTests.Register();
            StartupSafetyTests.Register();
            UpdateCheckTests.Register();
            UpdateInstallTests.Register();
            AccountMenuTests.Register();
            StatusCopyTests.Register();
            AboutTextTests.Register();
            Console.WriteLine("Khai Long Note Sync - sync core and Google layer tests");
            Console.WriteLine();
            return T.Run(args.Length > 0 ? args[0] : null);
        }
    }
}
