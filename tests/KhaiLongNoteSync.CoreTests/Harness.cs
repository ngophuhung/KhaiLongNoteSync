using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// A test runner small enough to read in one sitting.
    ///
    /// No test framework on purpose. The same sources have to run as a net48
    /// executable inside the existing Windows CI, where the plugin project is
    /// an old-style project with no package restore to spare, and as a net8.0
    /// console program on Linux. A console program that prints a line per test
    /// and exits non-zero on failure does both, and it cannot break because a
    /// test adapter changed its mind about a target framework.
    /// </summary>
    public static class T
    {
        private static readonly List<KeyValuePair<string, Action>> Tests =
            new List<KeyValuePair<string, Action>>();

        public static void Test(string name, Action body)
        {
            Tests.Add(new KeyValuePair<string, Action>(name, body));
        }

        public static int Run(string filter)
        {
            int passed = 0, failed = 0;
            var failures = new List<string>();
            foreach (KeyValuePair<string, Action> test in Tests)
            {
                if (!string.IsNullOrEmpty(filter) &&
                    test.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                try
                {
                    test.Value();
                    passed++;
                    Console.WriteLine("  ok    " + test.Key);
                }
                catch (Exception ex)
                {
                    failed++;
                    failures.Add(test.Key + "\n        " + ex.GetType().Name + ": " + ex.Message);
                    Console.WriteLine("  FAIL  " + test.Key);
                    Console.WriteLine("        " + ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    CleanupTempDirs();
                }
            }
            Console.WriteLine();
            Console.WriteLine("Core tests: " + passed + " passed, " + failed + " failed, " +
                              (passed + failed) + " total.");
            if (failed > 0)
            {
                Console.WriteLine("Failing:");
                foreach (string failure in failures) Console.WriteLine("  - " + failure);
            }
            return failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------
        // Assertions. Messages say what was expected, because a bare "assert
        // failed" in CI output helps nobody.
        // ------------------------------------------------------------------

        public sealed class TestFailure : Exception
        {
            public TestFailure(string message) : base(message) { }
        }

        public static void True(bool condition, string what)
        {
            if (!condition) throw new TestFailure("expected true: " + what);
        }

        public static void False(bool condition, string what)
        {
            if (condition) throw new TestFailure("expected false: " + what);
        }

        public static void Equal(object expected, object actual, string what)
        {
            if (!object.Equals(expected, actual))
                throw new TestFailure(what + ": expected <" + Show(expected) + ">, got <" + Show(actual) + ">");
        }

        public static void BytesEqual(byte[] expected, byte[] actual, string what)
        {
            if (expected == null || actual == null)
            {
                if (expected != actual) throw new TestFailure(what + ": one side is null");
                return;
            }
            if (expected.Length != actual.Length)
                throw new TestFailure(what + ": expected " + expected.Length + " bytes, got " + actual.Length);
            for (int i = 0; i < expected.Length; i++)
                if (expected[i] != actual[i])
                    throw new TestFailure(what + ": first difference at byte " + i +
                                          " (expected " + expected[i] + ", got " + actual[i] + ")");
        }

        public static TException Throws<TException>(Action body, string what) where TException : Exception
        {
            try { body(); }
            catch (TException ex) { return ex; }
            catch (Exception ex)
            {
                throw new TestFailure(what + ": expected " + typeof(TException).Name +
                                      ", got " + ex.GetType().Name + " (" + ex.Message + ")");
            }
            throw new TestFailure(what + ": expected " + typeof(TException).Name + ", nothing was thrown");
        }

        private static string Show(object value)
        {
            if (value == null) return "null";
            string text = value.ToString();
            return text.Length > 160 ? text.Substring(0, 160) + "..." : text;
        }

        // ------------------------------------------------------------------
        // Fixtures
        // ------------------------------------------------------------------

        private static readonly List<string> TempDirs = new List<string>();

        public static string TempDir(string label)
        {
            string path = Path.Combine(Path.GetTempPath(),
                "kln-tests-" + Guid.NewGuid().ToString("N").Substring(0, 10), label);
            Directory.CreateDirectory(path);
            TempDirs.Add(Path.GetDirectoryName(path));
            return path;
        }

        private static void CleanupTempDirs()
        {
            foreach (string dir in TempDirs)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception) { /* a leftover temp folder is not a test result */ }
            }
            TempDirs.Clear();
        }

        public static byte[] Utf8(string text)
        {
            return new UTF8Encoding(false).GetBytes(text);
        }

        public static string Text(byte[] bytes)
        {
            return bytes == null ? null : new UTF8Encoding(false, false).GetString(bytes);
        }
    }

    /// <summary>
    /// One simulated machine: its own folder, its own clock, its own options,
    /// sharing a <see cref="FakeRemoteStore"/> with whoever else is in the test.
    /// Two of these against one store is the central test of the whole core,
    /// because sync bugs live in the order things happen between machines, not
    /// inside any single function.
    /// </summary>
    public sealed class Machine
    {
        public string Root;
        public CoreOptions Options;
        public LocalStore Local;
        public SyncEngine Engine;
        public DateTime Clock = new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);

        public Machine(string name, IRemoteStore remote)
        {
            Root = T.TempDir(name);
            Options = new CoreOptions
            {
                MachineId = CoreUtil.NewId(),
                MachineName = name,
                ClientFingerprint = "client-fingerprint-1",
                UtcNow = delegate { return Clock; },
            };
            Local = new LocalStore(Root, Options);
            Engine = new SyncEngine(Local, remote, Options);
        }

        public NoteState Create(string text)
        {
            return Local.CreateNote(T.Utf8(text), null);
        }

        public NoteState CreateBytes(byte[] content, string title)
        {
            return Local.CreateNote(content, title);
        }

        public NoteState State(string noteId)
        {
            NoteState state;
            return Local.LoadStates().States.TryGetValue(noteId, out state) ? state : null;
        }

        public bool Has(string noteId) { return State(noteId) != null; }

        public byte[] Content(string noteId)
        {
            NoteState state = State(noteId);
            if (state == null) return null;
            string path = Local.NotePath(state);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public string NoteText(string noteId) { return T.Text(Content(noteId)); }

        /// <summary>Edit the file on disk, the way the editor does. The engine only ever reads the file.</summary>
        public void Edit(string noteId, string text)
        {
            LocalStore.WriteAtomic(Local.NotePath(State(noteId)), T.Utf8(text));
        }

        public void EditBytes(string noteId, byte[] content)
        {
            LocalStore.WriteAtomic(Local.NotePath(State(noteId)), content);
        }

        public SyncReport Sync() { return Engine.Reconcile(); }
    }
}
