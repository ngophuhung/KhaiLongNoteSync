using System.Collections.Generic;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The guard gets tested from both sides, because both failures are real.
    /// Missing a private key sends somebody's credential to the cloud; blocking
    /// ordinary technical notes teaches the user to switch the guard off, and
    /// then it protects nothing at all.
    ///
    /// Every sample is invented, and the credential shapes are assembled at run
    /// time rather than written out. This repository is public and secret
    /// scanners read it: a test fixture that looks like a live token is a false
    /// alarm for every scanner and every reader, forever.
    /// </summary>
    public static class SecretGuardTests
    {
        private static string PrivateKeyBlock()
        {
            return "-----BEGIN " + "OPENSSH PRIVATE " + "KEY-----\n" +
                   "b3BlbnNzaC1rZXktdjEAAAAABG5vbmUAAAAEbm9uZQAAAAAAAAABAAAAMwAAAAtzc2gtZW\n" +
                   "-----END " + "OPENSSH PRIVATE " + "KEY-----";
        }

        private static string Assignment(string key, string value)
        {
            return key + "=" + value;
        }

        private static List<SecretFinding> Scan(string text)
        {
            return SecretGuard.Scan(T.Utf8(text), new SecretGuardOptions());
        }

        private static void Blocks(string text, string code, string what)
        {
            List<SecretFinding> findings = Scan(text);
            T.True(SecretGuard.IsBlocked(findings, new SecretGuardOptions()), what + " is blocked");
            T.True(SecretGuard.CodesOf(findings, SecretGuard.Block).Contains(code),
                what + " reports " + code + " (got " +
                string.Join(",", SecretGuard.CodesOf(findings, SecretGuard.Block).ToArray()) + ")");
        }

        private static void Passes(string text, string what)
        {
            List<SecretFinding> findings = Scan(text);
            T.False(SecretGuard.IsBlocked(findings, new SecretGuardOptions()),
                what + " is not blocked (findings: " + Describe(findings) + ")");
        }

        private static string Describe(List<SecretFinding> findings)
        {
            var parts = new List<string>();
            foreach (SecretFinding f in findings) parts.Add(f.RuleCode + "/" + f.Severity + "@" + f.LineNumber);
            return string.Join(" ", parts.ToArray());
        }

        public static void Register()
        {
            T.Test("secrets: private keys and recognisable tokens never leave", delegate
            {
                Blocks("ghi chú máy chủ\n" + PrivateKeyBlock(), "private-key", "a private key");
                Blocks("-----BEGIN " + "RSA PRIVATE " + "KEY-----", "private-key", "an RSA key");
                Blocks("token: " + "gh" + "p_" + new string('a', 20) + new string('7', 16), "github-token", "a GitHub token");
                Blocks("github" + "_pat_" + new string('B', 30), "github-token", "a fine-grained GitHub token");
                Blocks("aws key " + "AK" + "IA" + "1234567890ABCDEF", "aws-access-key", "an AWS access key");
                Blocks("slack " + "xox" + "b-1234567890-abcdefghij", "slack-token", "a Slack token");
                Blocks("key " + "AI" + "za" + new string('c', 35), "google-api-key", "a Google API key");
                Blocks("stripe " + "sk" + "_live_" + new string('d', 24), "live-secret-key", "a live secret key");
                Blocks("ey" + "J" + new string('e', 20) + "." + new string('f', 30) + "." + new string('g', 20),
                    "jwt", "a JWT");
            });

            T.Test("secrets: connection strings carrying a password", delegate
            {
                Blocks("postgres://appuser:" + "Tr0ub4dor3" + "@db.example.invalid:5432/app",
                    "connection-string", "a database URL");
                Blocks("Server=db.example.invalid;Database=app;User Id=app;" +
                       Assignment("Pass" + "word", "Tr0ub4dor3") + ";",
                    "connection-string", "an ADO.NET string");
                Blocks("https://admin:" + "hunter2xyz" + "@panel.example.invalid/",
                    "connection-string", "credentials in a URL");
            });

            T.Test("secrets: a pasted .env block, but not a note about configuration", delegate
            {
                string env = "APP_ENV=production\nAPP_DEBUG=false\nDB_HOST=db.example.invalid\n" +
                             Assignment("DB_" + "PASS" + "WORD", "Tr0ub4dor3") + "\nCACHE_DRIVER=file";
                Blocks(env, "env-block", "a whole .env");
                Passes("APP_ENV=production\nnhớ đổi lại sau khi test", "one setting in a note");
                Passes("APP_ENV=production\nAPP_DEBUG=false\nCACHE_DRIVER=file\nQUEUE=sync",
                    "settings with nothing sensitive in them");
                Passes("APP_ENV=production\nAPP_DEBUG=false\n" +
                       Assignment("DB_" + "PASS" + "WORD", "changeme") + "\nCACHE_DRIVER=file",
                    "an .env example with placeholders");
            });

            T.Test("secrets: password assignments warn, and strict mode turns that into a block", delegate
            {
                string text = "tài khoản test\n" + Assignment("pass" + "word", "Tr0ub4dor3");
                List<SecretFinding> findings = Scan(text);
                T.False(SecretGuard.IsBlocked(findings, new SecretGuardOptions()), "warns by default");
                T.True(SecretGuard.CodesOf(findings, SecretGuard.Warn).Contains("credential-assignment"),
                    "and says why");
                T.Equal(2, findings[0].LineNumber, "with the line, so the user can find it");
                T.True(SecretGuard.IsBlocked(findings, new SecretGuardOptions { StrictWarnings = true }),
                    "strict mode blocks it");
                T.True(Scan("mật khẩu: Tr0ub4dor3").Count > 0, "Vietnamese wording counts too");
                T.True(Scan(Assignment("api_" + "key", "\"9f8e7d6c5b4a\"")).Count > 0, "quoted api key");
            });

            T.Test("secrets: ordinary technical notes do not trip the guard", delegate
            {
                string[] notes =
                {
                    "The password field needs a show/hide toggle.\npassword: the user types it twice.",
                    "string password = GetPassword();\nvar secret = config.ClientSecret;",
                    "password: string;\napi_key: string | null",
                    Assignment("pass" + "word", "********") + "\n" + Assignment("secret", "<your-secret-here>"),
                    Assignment("pass" + "word", "${DB_PASSWORD}") + "\n" + Assignment("token", "process.env.TOKEN"),
                    Assignment("pass" + "word", "changeme") + ", " + Assignment("secret", "your-secret"),
                    "-----BEGIN CERTIFICATE-----\nMIIB...public by design...\n-----END CERTIFICATE-----",
                    "ssh-rsa AAAAB3NzaC1yc2EAAAADAQABAAABAQC7 public key of the build machine",
                    "sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08",
                    "commit a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4, build 20261221150322",
                    "https://example.invalid/docs?token=abc&page=2",
                    "Đổi mật khẩu 6 tháng một lần, khóa sau 5 lần sai trong 5 phút.",
                    "Hạn mức 325000 đơn vị mỗi phút, hỏi mỗi 20 giây dùng khoảng 300.",
                    "eyJ is how a JWT header starts, which is why the guard looks for it.",
                    "base64 of the logo: iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8",
                    "guid 7e2a9c41-5b3d-4f08-9a16-2c4e8d7b1f30, port 5432, timeout 30000",
                    "TODO: password reset email still says the old product name.",
                };
                foreach (string note in notes)
                    Passes(note, "technical note <" + note.Split('\n')[0] + ">");
            });

            T.Test("secrets: personal id numbers are opt-in, because length alone cries wolf", delegate
            {
                string text = "mã số 0123456789 và căn cước 012345678901, chi nhánh 0123456789-001";
                Passes(text, "id numbers by default");
                var options = new SecretGuardOptions { BlockPersonalIds = true };
                List<SecretFinding> findings = SecretGuard.Scan(T.Utf8(text), options);
                T.True(SecretGuard.IsBlocked(findings, options), "blocked once the user asks for it");
                T.True(SecretGuard.CodesOf(findings, SecretGuard.Block).Contains("tax-id"), "tax id named");
                T.True(SecretGuard.CodesOf(findings, SecretGuard.Block).Contains("national-id"), "national id named");
                T.True(SecretGuard.IsBlocked(
                        SecretGuard.Scan(T.Utf8("số tài khoản: 0123456789012"), options), options),
                    "a bank account with its label");
                // A long digit run is not a ten-digit id hiding inside a bigger number.
                T.False(SecretGuard.IsBlocked(
                        SecretGuard.Scan(T.Utf8("số seri 01234567890123456789"), options), options),
                    "a twenty-digit serial is not an id");
            });

            T.Test("secrets: findings carry a code and a line, never the secret", delegate
            {
                string invented = "Tr0ub4dor3XYZ";
                List<SecretFinding> findings = Scan(Assignment("pass" + "word", invented) + "\n" + PrivateKeyBlock());
                foreach (SecretFinding finding in findings)
                {
                    T.False(finding.RuleCode.Contains(invented), "code is clean");
                    T.False(finding.Severity.Contains(invented), "severity is clean");
                }
                T.True(findings.Count >= 2, "both problems reported in one pass");
            });

            T.Test("secrets: UTF-16 and ANSI notes are scanned too", delegate
            {
                var utf16 = new List<byte> { 0xFF, 0xFE };
                utf16.AddRange(System.Text.Encoding.Unicode.GetBytes("ghi chú\n" + PrivateKeyBlock()));
                T.True(SecretGuard.IsBlocked(
                        SecretGuard.Scan(utf16.ToArray(), new SecretGuardOptions()), new SecretGuardOptions()),
                    "UTF-16 private key");
                var ansi = new List<byte> { 0x47, 0x68, 0x69, 0x20, 0x63, 0x68, 0xF3, 0x0A };
                ansi.AddRange(System.Text.Encoding.ASCII.GetBytes(PrivateKeyBlock()));
                T.True(SecretGuard.IsBlocked(
                        SecretGuard.Scan(ansi.ToArray(), new SecretGuardOptions()), new SecretGuardOptions()),
                    "ANSI note, ASCII pattern intact");
            });

            T.Test("secrets: a blocked note stays local and usable, and the override is per note", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("blocked-a", remote);
                var b = new Machine("blocked-b", remote);
                NoteState secret = a.Local.CreateNote(T.Utf8("khóa máy chủ\n" + PrivateKeyBlock()), null);
                NoteState ordinary = a.Create("ghi chú thường");
                SyncReport report = a.Sync();

                T.Equal(1, report.Blocked, "one note blocked");
                T.Equal(Codes.StateBlocked, a.State(secret.NoteId).SyncState, "and it says so");
                T.True(a.State(secret.NoteId).BlockedReason.Contains("private-key"), "with the rule code");
                T.False(remote.AllStoredText().Contains("PRIVATE"), "nothing of it reached the store");
                T.True(a.Content(secret.NoteId) != null, "the local note is still there to edit");
                b.Sync();
                T.True(b.Has(ordinary.NoteId), "other notes sync as usual");
                T.False(b.Has(secret.NoteId), "the blocked one does not");

                // Removing the secret is the ordinary way out.
                a.Edit(secret.NoteId, "khóa máy chủ\nđã chuyển vào trình quản lý mật khẩu");
                a.Sync();
                T.Equal(Codes.StateSynced, a.State(secret.NoteId).SyncState, "cleaned note syncs");

                // And the deliberate way out is per note, not a global off switch.
                NoteState forced = a.Local.CreateNote(T.Utf8("khóa thử nghiệm\n" + PrivateKeyBlock()), null);
                a.Sync();
                T.Equal(Codes.StateBlocked, a.State(forced.NoteId).SyncState, "blocked first");
                NoteState state = a.State(forced.NoteId);
                state.SecretOverride = true;
                a.Local.SaveState(state);
                a.Sync();
                T.Equal(Codes.StateSynced, a.State(forced.NoteId).SyncState, "override lets this one through");
                NoteState another = a.Local.CreateNote(T.Utf8("khóa khác\n" + PrivateKeyBlock()), null);
                a.Sync();
                T.Equal(Codes.StateBlocked, a.State(another.NoteId).SyncState, "the next one is still blocked");
            });

            T.Test("secrets: a warning travels with the note instead of stopping it", delegate
            {
                var remote = new FakeRemoteStore();
                var a = new Machine("warn-a", remote);
                NoteState note = a.Local.CreateNote(
                    T.Utf8("tài khoản test\n" + Assignment("pass" + "word", "Tr0ub4dor3")), null);
                SyncReport report = a.Sync();
                T.Equal(1, report.Pushed, "pushed");
                T.True(a.State(note.NoteId).WarningCodes.Contains("credential-assignment"),
                    "and marked, so the panel can show it");
            });
        }
    }
}
