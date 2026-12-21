using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Google
{
    /// <summary>
    /// Encrypting a small blob so that only this Windows user can read it back.
    ///
    /// The plugin's implementation is DPAPI, which exists only on Windows, and
    /// this interface is the whole reason the rest of the Google layer still
    /// compiles and runs its tests on Linux. It is not an invitation to invent
    /// a weaker scheme for shipping: a build that cannot protect a refresh
    /// token should say so rather than write it out in the clear.
    /// </summary>
    public interface ISecretProtector
    {
        byte[] Protect(byte[] plain);
        /// <summary>Throws when the blob belongs to another user or machine, or is damaged. Callers treat that as "sign in again", never as a crash.</summary>
        byte[] Unprotect(byte[] blob);
    }

    /// <summary>Where the Google application identity in use came from.</summary>
    public static class ClientSource
    {
        /// <summary>The user pasted their own Google Cloud project into the settings.</summary>
        public const string User = "user";
        /// <summary>Embedded when a release was built, shared by everyone who installed that release.</summary>
        public const string Embedded = "embedded";
    }

    /// <summary>
    /// A Google desktop OAuth client.
    ///
    /// Google says plainly that an installed application cannot keep a secret,
    /// and the secret in a release build is inside the DLL for anyone who
    /// cares to look. That is not a reason to scatter it: it never goes in the
    /// repository, a log, a diagnostic bundle or an error message, and the
    /// real risk of leaking it is somebody else spending the project's API
    /// quota or borrowing its name on a consent screen.
    /// </summary>
    public sealed class GoogleClientCredentials
    {
        public string ClientId;
        public string ClientSecret;
        public string Source;

        /// <summary>
        /// A fingerprint of the client id, safe to store and compare. The core
        /// records this against a deliberate move to a personal project, so an
        /// empty hidden folder after the move is distinguishable from a
        /// disaster that happens to look identical.
        /// </summary>
        public string Fingerprint
        {
            get
            {
                using (var sha = SHA256.Create())
                    return "sha256:" + CoreUtil.Hex(sha.ComputeHash(
                        new UTF8Encoding(false).GetBytes(ClientId ?? "")));
            }
        }

        public string ShortFingerprint
        {
            get { string full = Fingerprint; return full.Length > 15 ? full.Substring(7, 8) : full; }
        }

        /// <summary>
        /// Shape check only. Whether the client exists, is a desktop client
        /// and belongs to a project with the Drive API switched on is
        /// something only Google can answer, and the sign-in attempt is where
        /// that answer arrives.
        /// </summary>
        public static string Validate(string clientId, string clientSecret)
        {
            string id = (clientId ?? "").Trim();
            if (id.Length == 0) return "client-id-empty";
            foreach (char c in id)
                if (char.IsWhiteSpace(c) || c == '"' || c == '\'')
                    return "client-id-has-spaces";
            if (!id.EndsWith(".apps.googleusercontent.com", StringComparison.OrdinalIgnoreCase))
                return "client-id-unexpected-shape";
            string secret = (clientSecret ?? "").Trim();
            if (secret.Length == 0) return "client-secret-empty";
            foreach (char c in secret)
                if (char.IsWhiteSpace(c)) return "client-secret-has-spaces";
            return null;
        }
    }

    /// <summary>
    /// The application identity a release build carries, if it carries one.
    ///
    /// There is no value in this file and there never will be. A release build
    /// generates EmbeddedClient.Generated.cs from the environment — in
    /// practice from GitHub Actions secrets named GOOGLE_OAUTH_CLIENT_ID and
    /// GOOGLE_OAUTH_CLIENT_SECRET — and that generated file is git-ignored and
    /// deleted again by any build that has no such environment. An ordinary
    /// build, a CI build of a pull request and a build from a fresh clone
    /// therefore have no identity at all, which the interface says out loud
    /// instead of failing somewhere inside Google's error pages.
    /// </summary>
    public static partial class EmbeddedGoogleClient
    {
        static partial void Fill(ref string clientId, ref string clientSecret);

        public static GoogleClientCredentials Credentials
        {
            get
            {
                string id = null, secret = null;
                Fill(ref id, ref secret);
                if (string.IsNullOrEmpty(id)) return null;
                return new GoogleClientCredentials
                {
                    ClientId = id.Trim(),
                    ClientSecret = string.IsNullOrEmpty(secret) ? null : secret.Trim(),
                    Source = ClientSource.Embedded,
                };
            }
        }
    }

    /// <summary>What resolving the application identity produced: credentials, or a reason there are none.</summary>
    public sealed class ClientResolution
    {
        public GoogleClientCredentials Credentials;
        /// <summary>"client-id-missing" for a build with no identity and no pasted one; something else when a pasted one could not be read.</summary>
        public string ProblemCode;
        public bool HasCredentials { get { return Credentials != null; } }
    }

    /// <summary>The signed-in account as it rests on disk. The access token is not here and never is.</summary>
    public sealed class StoredGoogleAccount
    {
        public string RefreshToken;
        public string AccountId;          // the OpenID subject
        public string Email;
        public string ClientFingerprint;  // a refresh token belongs to one client and no other
        public string SavedAtUtc;
    }

    /// <summary>The changes-feed position, tied to the account and client it came from.</summary>
    public sealed class StoredChangesState
    {
        public string PageToken;
        public string AccountId;
        public string ClientFingerprint;
    }

    /// <summary>
    /// The Google layer's files, under the plugin configuration folder
    /// Notepad++ handed out.
    ///
    ///   google/client.json    a pasted application id, with its secret protected
    ///   google/account.bin    refresh token and account, protected whole
    ///   google/changes.bin    changes-feed position, protected whole
    ///
    /// The account file is protected as one blob rather than field by field, so
    /// the email address is no more readable on disk than the token is. Nothing
    /// here is ever synced anywhere: a pasted application id stays on the
    /// machine it was pasted into, and each machine signs in for itself.
    /// </summary>
    public sealed class GoogleSettingsStore
    {
        private readonly ISecretProtector _protector;
        private readonly Func<GoogleClientCredentials> _embedded;

        public string DirectoryPath { get; private set; }

        public GoogleSettingsStore(string pluginConfigDir, ISecretProtector protector)
            : this(pluginConfigDir, protector, delegate { return EmbeddedGoogleClient.Credentials; })
        {
        }

        public GoogleSettingsStore(string pluginConfigDir, ISecretProtector protector,
            Func<GoogleClientCredentials> embeddedProvider)
        {
            DirectoryPath = Path.Combine(pluginConfigDir, "google");
            _protector = protector;
            _embedded = embeddedProvider ?? delegate { return null; };
        }

        private string ClientPath { get { return Path.Combine(DirectoryPath, "client.json"); } }
        private string AccountPath { get { return Path.Combine(DirectoryPath, "account.bin"); } }
        private string ChangesPath { get { return Path.Combine(DirectoryPath, "changes.bin"); } }

        // ------------------------------------------------------------------
        // Which application identity is in use
        // ------------------------------------------------------------------

        /// <summary>
        /// The user's own project wins over the release build's, always.
        ///
        /// A pasted identity that cannot be read is an error rather than a
        /// reason to fall back quietly. Falling back would open a different
        /// hidden folder — empty, probably — and an empty hidden folder is
        /// exactly the shape the sync core is built to treat as alarming. The
        /// user has to hear about the real cause instead.
        /// </summary>
        public ClientResolution ResolveClient()
        {
            string problem;
            GoogleClientCredentials user = LoadUserClient(out problem);
            if (user != null) return new ClientResolution { Credentials = user };
            if (problem != null) return new ClientResolution { ProblemCode = problem };
            GoogleClientCredentials embedded = _embedded();
            if (embedded != null && !string.IsNullOrEmpty(embedded.ClientId))
                return new ClientResolution { Credentials = embedded };
            return new ClientResolution { ProblemCode = "client-id-missing" };
        }

        public bool HasUserClient { get { return File.Exists(ClientPath); } }
        public bool HasEmbeddedClient
        {
            get { GoogleClientCredentials e = _embedded(); return e != null && !string.IsNullOrEmpty(e.ClientId); }
        }

        public GoogleClientCredentials LoadUserClient(out string problemCode)
        {
            problemCode = null;
            if (!File.Exists(ClientPath)) return null;
            try
            {
                Dictionary<string, object> obj = Json.ParseObject(
                    new UTF8Encoding(false, true).GetString(File.ReadAllBytes(ClientPath)));
                string id = Json.GetString(obj, "clientId");
                string protectedSecret = Json.GetString(obj, "protectedClientSecret");
                if (string.IsNullOrEmpty(id)) { problemCode = "client-file-incomplete"; return null; }
                string secret = null;
                if (!string.IsNullOrEmpty(protectedSecret))
                    secret = new UTF8Encoding(false, true).GetString(
                        _protector.Unprotect(Convert.FromBase64String(protectedSecret)));
                return new GoogleClientCredentials
                {
                    ClientId = id,
                    ClientSecret = secret,
                    Source = ClientSource.User,
                };
            }
            catch (Exception)
            {
                // Written by another Windows user, copied from another machine,
                // or simply damaged. All three need the same thing from the
                // user: paste it again.
                problemCode = "client-file-unreadable";
                return null;
            }
        }

        public void SaveUserClient(string clientId, string clientSecret)
        {
            var obj = new Dictionary<string, object>
            {
                { "clientId", (clientId ?? "").Trim() },
                { "protectedClientSecret", string.IsNullOrEmpty(clientSecret) ? null
                    : Convert.ToBase64String(_protector.Protect(
                        new UTF8Encoding(false).GetBytes(clientSecret.Trim()))) },
                { "savedAtUtc", CoreUtil.ToUtcString(DateTime.UtcNow) },
            };
            LocalStore.WriteAtomicText(ClientPath, Json.StringifyPretty(obj));
        }

        public void ClearUserClient() { DeleteIfPresent(ClientPath); }

        // ------------------------------------------------------------------
        // The signed-in account
        // ------------------------------------------------------------------

        public void SaveAccount(StoredGoogleAccount account)
        {
            var obj = new Dictionary<string, object>
            {
                { "refreshToken", account.RefreshToken },
                { "accountId", account.AccountId },
                { "email", account.Email },
                { "clientFingerprint", account.ClientFingerprint },
                { "savedAtUtc", account.SavedAtUtc ?? CoreUtil.ToUtcString(DateTime.UtcNow) },
            };
            WriteProtected(AccountPath, obj);
        }

        /// <summary>Null when nobody is signed in here. A problem code when a file exists but will not open.</summary>
        public StoredGoogleAccount LoadAccount(out string problemCode)
        {
            Dictionary<string, object> obj = ReadProtected(AccountPath, out problemCode);
            if (obj == null)
            {
                if (problemCode != null) problemCode = "account-file-unreadable";
                return null;
            }
            var account = new StoredGoogleAccount
            {
                RefreshToken = Json.GetString(obj, "refreshToken"),
                AccountId = Json.GetString(obj, "accountId"),
                Email = Json.GetString(obj, "email"),
                ClientFingerprint = Json.GetString(obj, "clientFingerprint"),
                SavedAtUtc = Json.GetString(obj, "savedAtUtc"),
            };
            if (string.IsNullOrEmpty(account.RefreshToken) || string.IsNullOrEmpty(account.AccountId))
            {
                problemCode = "account-file-unreadable";
                return null;
            }
            return account;
        }

        public void ClearAccount() { DeleteIfPresent(AccountPath); }

        // ------------------------------------------------------------------
        // The changes feed
        // ------------------------------------------------------------------

        public void SaveChanges(StoredChangesState state)
        {
            var obj = new Dictionary<string, object>
            {
                { "pageToken", state.PageToken },
                { "accountId", state.AccountId },
                { "clientFingerprint", state.ClientFingerprint },
            };
            WriteProtected(ChangesPath, obj);
        }

        /// <summary>
        /// A changes position is a convenience, not evidence, so anything
        /// unreadable here simply means "list the folder in full next time".
        /// </summary>
        public StoredChangesState LoadChanges()
        {
            string problem;
            Dictionary<string, object> obj = ReadProtected(ChangesPath, out problem);
            if (obj == null) return null;
            var state = new StoredChangesState
            {
                PageToken = Json.GetString(obj, "pageToken"),
                AccountId = Json.GetString(obj, "accountId"),
                ClientFingerprint = Json.GetString(obj, "clientFingerprint"),
            };
            return string.IsNullOrEmpty(state.PageToken) ? null : state;
        }

        public void ClearChanges() { DeleteIfPresent(ChangesPath); }

        /// <summary>Signing out, or changing application identity: the token and the feed position go together.</summary>
        public void ClearSession()
        {
            ClearAccount();
            ClearChanges();
        }

        // ------------------------------------------------------------------

        private void WriteProtected(string path, Dictionary<string, object> obj)
        {
            LocalStore.WriteAtomic(path,
                _protector.Protect(new UTF8Encoding(false).GetBytes(Json.Stringify(obj))));
        }

        private Dictionary<string, object> ReadProtected(string path, out string problemCode)
        {
            problemCode = null;
            if (!File.Exists(path)) return null;
            try
            {
                return Json.ParseObject(new UTF8Encoding(false, true).GetString(
                    _protector.Unprotect(File.ReadAllBytes(path))));
            }
            catch (Exception)
            {
                problemCode = "protected-file-unreadable";
                return null;
            }
        }

        private static void DeleteIfPresent(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { /* the next attempt, or the user, will see it still there */ }
        }
    }
}
