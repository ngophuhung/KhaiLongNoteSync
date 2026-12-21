using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace KhaiLongNoteSync.Core
{
    public sealed class SecretGuardOptions
    {
        /// <summary>Treat warnings as blocks, for users who would rather be stopped than marked.</summary>
        public bool StrictWarnings;
        /// <summary>
        /// Block tax ids, national ids and bank account numbers. Off by
        /// default: a tax id is ten digits and a national id twelve, so
        /// length alone cries wolf all day in technical notes, and a guard
        /// that cries wolf gets switched off and then protects nothing.
        /// </summary>
        public bool BlockPersonalIds;
    }

    public sealed class SecretFinding
    {
        public string RuleCode;
        public string Severity; // "block" or "warn"
        public int LineNumber;
        // Deliberately no matched text. A finding travels into logs, state
        // files and diagnostics, and none of those should carry the secret
        // the guard just stopped from leaving the machine.
    }

    /// <summary>
    /// Pattern check that runs on content about to leave the machine.
    ///
    /// Recognisable credentials block the push outright: private keys, the
    /// token shapes of common services, long JWTs, connection strings carrying
    /// a password, a pasted .env block. Assignments like password= with a
    /// plausible value only warn by default, because notes about software are
    /// full of the word password and most of them hold no secret. Personal id
    /// numbers are opt-in for the same reason.
    ///
    /// This reduces risk; it does not remove it. A password somebody invented
    /// and typed alone on a line matches nothing here, and the documentation
    /// has to say so plainly.
    /// </summary>
    public static class SecretGuard
    {
        public const string Block = "block";
        public const string Warn = "warn";

        private sealed class Rule
        {
            public string Code;
            public Regex Pattern;
            public Rule(string code, string pattern)
            {
                Code = code;
                Pattern = new Regex(pattern, RegexOptions.Compiled);
            }
        }

        // Shapes specific enough that a match is a credential, not a topic.
        // "BEGIN CERTIFICATE" and ssh-rsa public keys are absent on purpose:
        // they are public by design and common in technical notes.
        private static readonly Rule[] BlockRules =
        {
            new Rule("private-key", @"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----"),
            new Rule("github-token", @"\b(ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{30,}\b"),
            new Rule("github-token", @"\bgithub_pat_[A-Za-z0-9_]{20,}\b"),
            new Rule("aws-access-key", @"\b(AKIA|ASIA)[0-9A-Z]{16}\b"),
            new Rule("slack-token", @"\bxox[baprs]-[A-Za-z0-9-]{10,}\b"),
            new Rule("google-api-key", @"\bAIza[0-9A-Za-z_\-]{35}\b"),
            new Rule("live-secret-key", @"\b(sk|rk)_live_[A-Za-z0-9]{16,}\b"),
            new Rule("jwt", @"\beyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\b"),
        };

        // scheme://user:password@host, with the password captured so
        // placeholders in documentation examples do not block a note.
        private static readonly Regex UriCredentials = new Regex(
            @"\b[a-z][a-z0-9+.\-]*://[^\s/:@]+:([^\s/@]+)@", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Server=...;...;Password=... in either order, on one line.
        private static readonly Regex ConnectionString = new Regex(
            @"(?i)\b(server|data source|host|addr|address|database|initial catalog|uid|user id)\s*=[^;\n]+;[^ \n]*",
            RegexOptions.Compiled);
        private static readonly Regex ConnectionPassword = new Regex(
            @"(?i)\b(password|pwd)\s*=\s*([^;\s""']+)", RegexOptions.Compiled);

        private static readonly Regex Assignment = new Regex(
            @"(?i)(password|passwd|mật khẩu|mat khau|client[_ \-]?secret|secret|api[_ \-]?key|access[_ \-]?token|auth[_ \-]?token|private[_ \-]?token)\s*[:=]\s*(?:""([^""]*)""|'([^']*)'|(\S+))",
            RegexOptions.Compiled);

        private static readonly Regex EnvLine = new Regex(
            @"^\s*(?:export\s+)?([A-Z][A-Z0-9_]*)\s*=\s*(\S.*)?$", RegexOptions.Compiled);
        private static readonly Regex SensitiveEnvKey = new Regex(
            @"(SECRET|TOKEN|PASSWORD|PASSWD|API_KEY|PRIVATE|CREDENTIAL)", RegexOptions.Compiled);

        private static readonly Regex DigitRun = new Regex(
            @"(?<![0-9])(\d{10}-\d{3}|\d{13}|\d{12}|\d{10})(?![0-9])", RegexOptions.Compiled);
        private static readonly Regex BankContext = new Regex(
            @"(?i)(số tài khoản|so tai khoan|\bstk\b|account\s*(no|number|#))\D{0,20}(\d[\d .\-]{6,24}\d)",
            RegexOptions.Compiled);

        public static List<SecretFinding> Scan(byte[] content, SecretGuardOptions options)
        {
            options = options ?? new SecretGuardOptions();
            var findings = new List<SecretFinding>();
            string text = DecodeForScan(content);
            string[] lines = text.Split('\n');

            int envLines = 0;
            int sensitiveEnvLine = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                int lineNumber = i + 1;
                if (line.Length == 0) continue;

                foreach (Rule rule in BlockRules)
                    if (rule.Pattern.IsMatch(line))
                        Add(findings, rule.Code, Block, lineNumber);

                Match uri = UriCredentials.Match(line);
                if (uri.Success && IsPlausibleValue(uri.Groups[1].Value))
                    Add(findings, "connection-string", Block, lineNumber);
                else if (ConnectionString.IsMatch(line))
                {
                    Match pwd = ConnectionPassword.Match(line);
                    if (pwd.Success && IsPlausibleValue(pwd.Groups[2].Value))
                        Add(findings, "connection-string", Block, lineNumber);
                }

                Match env = EnvLine.Match(line);
                if (env.Success && env.Groups[1].Value.Length >= 2)
                {
                    envLines++;
                    string value = env.Groups[2].Success ? env.Groups[2].Value.Trim() : "";
                    if (sensitiveEnvLine == 0 && SensitiveEnvKey.IsMatch(env.Groups[1].Value) &&
                        IsPlausibleValue(TrimQuotes(value)))
                        sensitiveEnvLine = lineNumber;
                }

                Match assign = Assignment.Match(line);
                if (assign.Success)
                {
                    string value = assign.Groups[2].Success ? assign.Groups[2].Value
                        : assign.Groups[3].Success ? assign.Groups[3].Value
                        : assign.Groups[4].Value;
                    if (IsPlausibleValue(value) && !LooksLikeCode(value))
                        Add(findings, "credential-assignment", Warn, lineNumber);
                }

                if (options.BlockPersonalIds)
                {
                    foreach (Match m in DigitRun.Matches(line))
                    {
                        string digits = m.Groups[1].Value;
                        string code = digits.Length == 12 && digits.IndexOf('-') < 0
                            ? "national-id" : "tax-id";
                        Add(findings, code, Block, lineNumber);
                    }
                    if (BankContext.IsMatch(line))
                        Add(findings, "bank-account", Block, lineNumber);
                }
            }

            // One KEY=value line is a note about configuration. A block of them
            // with a real secret inside is a pasted .env file.
            if (envLines >= 3 && sensitiveEnvLine > 0)
                Add(findings, "env-block", Block, sensitiveEnvLine);

            return findings;
        }

        public static bool IsBlocked(List<SecretFinding> findings, SecretGuardOptions options)
        {
            options = options ?? new SecretGuardOptions();
            foreach (SecretFinding f in findings)
                if (f.Severity == Block || (options.StrictWarnings && f.Severity == Warn))
                    return true;
            return false;
        }

        public static List<string> CodesOf(List<SecretFinding> findings, string severity)
        {
            var result = new List<string>();
            foreach (SecretFinding f in findings)
                if (f.Severity == severity && !result.Contains(f.RuleCode))
                    result.Add(f.RuleCode);
            return result;
        }

        private static void Add(List<SecretFinding> findings, string code, string severity, int line)
        {
            foreach (SecretFinding f in findings)
                if (f.RuleCode == code && f.LineNumber == line) return;
            findings.Add(new SecretFinding { RuleCode = code, Severity = severity, LineNumber = line });
        }

        private static string TrimQuotes(string value)
        {
            value = (value ?? "").Trim();
            if (value.Length >= 2 &&
                ((value[0] == '"' && value[value.Length - 1] == '"') ||
                 (value[0] == '\'' && value[value.Length - 1] == '\'')))
                return value.Substring(1, value.Length - 2);
            return value;
        }

        /// <summary>
        /// True when a value could be a real credential. Documentation
        /// placeholders, masks, type names and variable references are what
        /// technical notes actually contain, and blocking those is how a guard
        /// earns being switched off.
        /// </summary>
        private static bool IsPlausibleValue(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            value = value.Trim().TrimEnd(',', ';');
            if (value.Length < 4) return false;
            string lower = value.ToLowerInvariant();
            string[] placeholders =
            {
                "changeme", "change-me", "example", "placeholder", "redacted", "hidden",
                "your-password", "your_password", "your-token", "your_token", "your-secret",
                "your-api-key", "your_api_key", "password", "secret", "token", "null",
                "none", "true", "false", "string", "undefined", "todo", "xxx", "xxxx",
                "********", "*********", "..........", "123456", "12345678", "test", "demo",
            };
            foreach (string p in placeholders)
                if (lower == p) return false;
            if (lower.StartsWith("your-", StringComparison.Ordinal) ||
                lower.StartsWith("your_", StringComparison.Ordinal) ||
                lower.StartsWith("example", StringComparison.Ordinal) ||
                lower.StartsWith("<", StringComparison.Ordinal) ||
                lower.StartsWith("${", StringComparison.Ordinal) ||
                lower.StartsWith("$(", StringComparison.Ordinal) ||
                lower.StartsWith("%", StringComparison.Ordinal) ||
                lower.StartsWith("{{", StringComparison.Ordinal) ||
                lower.StartsWith("env:", StringComparison.Ordinal) ||
                lower.StartsWith("env.", StringComparison.Ordinal) ||
                lower.StartsWith("process.env", StringComparison.Ordinal) ||
                lower.StartsWith("os.environ", StringComparison.Ordinal))
                return false;
            // A mask: the same character repeated, or only stars and dots.
            bool allMask = true;
            foreach (char c in value)
                if (c != '*' && c != '.' && c != 'x' && c != 'X' && c != '-' && c != '•') { allMask = false; break; }
            if (allMask) return false;
            return true;
        }

        /// <summary>password = GetPassword(); and password: config.Password are code, not secrets.</summary>
        private static bool LooksLikeCode(string value)
        {
            if (value.IndexOf('(') >= 0) return true;
            return Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+;?$") ||
                   Regex.IsMatch(value, @"^(string|int|bool|var|char|byte|object|String|SecureString)[;,\)]?$");
        }

        private static string DecodeForScan(byte[] content)
        {
            if (content == null || content.Length == 0) return "";
            if (content.Length >= 2 && content[0] == 0xFF && content[1] == 0xFE)
                return Encoding.Unicode.GetString(content, 2, content.Length - 2);
            if (content.Length >= 2 && content[0] == 0xFE && content[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(content, 2, content.Length - 2);
            // Lossy on purpose. The patterns are ASCII, and ASCII survives a
            // lossy UTF-8 decode of ANSI or damaged bytes intact, while the
            // content itself is never rewritten from this string.
            return new UTF8Encoding(false, false).GetString(content);
        }
    }
}
