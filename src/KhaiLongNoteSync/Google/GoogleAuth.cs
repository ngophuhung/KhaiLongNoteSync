using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Google
{
    /// <summary>
    /// Signing in with Google, the way a desktop application is supposed to.
    ///
    /// The plugin opens the system browser at Google's own page with PKCE, the
    /// user picks an account and consents there, and Google comes back to a
    /// loopback address the plugin is listening on for those few minutes. The
    /// plugin never sees a password, never embeds a browser of its own, and
    /// two-step verification or a security key work normally because that
    /// really is Google's page.
    ///
    /// Three permissions, and the middle two are only about knowing who signed
    /// in. <c>drive.appdata</c> is the hidden application folder and nothing
    /// else in Drive; <c>openid</c> plus the email permission give a stable
    /// account id and an address to show. Without those the plugin could not
    /// tell "you signed in with your other account" from "the other machine
    /// deleted everything", and confusing those two is the classic way sync
    /// software empties a folder.
    ///
    /// Who signed in comes from Google's userinfo endpoint over the access
    /// token, not from reading the id_token. Decoding a JWT without checking
    /// its signature would be trusting whatever arrived, and checking the
    /// signature properly means fetching and caching Google's keys and keeping
    /// that machinery correct forever. One authenticated call to Google, which
    /// answers only for a token Google itself issued, is the surer road for a
    /// plugin this size.
    /// </summary>
    public static class GoogleOAuth
    {
        public const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        public const string TokenEndpoint = "https://oauth2.googleapis.com/token";
        public const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";
        public const string UserInfoEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";

        public const string DriveAppDataScope = "https://www.googleapis.com/auth/drive.appdata";
        public const string EmailScope = "https://www.googleapis.com/auth/userinfo.email";
        public const string Scopes = "openid " + EmailScope + " " + DriveAppDataScope;

        /// <summary>
        /// True only when the granted scope list carries the hidden-folder
        /// permission as a whole token. A substring check would accept a
        /// look-alike scope, and a missing scope list is not evidence the
        /// box was ticked.
        /// </summary>
        public static bool HasDriveAppDataScope(string grantedScope)
        {
            if (string.IsNullOrEmpty(grantedScope)) return false;
            foreach (string scope in grantedScope.Split(new[] { ' ', '\t', '\r', '\n' },
                         StringSplitOptions.RemoveEmptyEntries))
                if (scope == DriveAppDataScope) return true;
            return false;
        }

        public static bool IsDrivePermissionProblem(string code)
        {
            return code == "auth-drive-permission-not-granted" ||
                   code == "auth-insufficient-permission";
        }

        /// <summary>
        /// The sign-in URL.
        ///
        /// <c>access_type=offline</c> is what asks for a refresh token at all,
        /// and <c>prompt</c> carries both halves of what a deliberate sign-in
        /// needs: <c>select_account</c> so the user chooses rather than
        /// inheriting whichever account the browser happened to be on, and
        /// <c>consent</c> because Google otherwise hands back a refresh token
        /// only the first time an application is authorised. Without that, a
        /// user who signs out on this machine and signs in again gets a
        /// session that quietly dies an hour later. Signing in is rare and
        /// always something the user just asked for, so asking properly is
        /// worth the extra click.
        /// </summary>
        public static string BuildAuthorizationUrl(GoogleClientCredentials client, string redirectUri,
            string state, string codeChallenge)
        {
            return AuthorizationEndpoint + Urls.Query(
                "client_id", client.ClientId,
                "redirect_uri", redirectUri,
                "response_type", "code",
                "scope", Scopes,
                "code_challenge", codeChallenge,
                "code_challenge_method", "S256",
                "state", state,
                "access_type", "offline",
                "prompt", "select_account consent");
        }

        /// <summary>
        /// Read what came back to the loopback address. The state has to match
        /// the one this attempt invented before anything else is believed: the
        /// loopback port is open to every program on the machine for those few
        /// minutes, and a code somebody else delivered would sign the user
        /// into an account that is not theirs.
        /// </summary>
        public static string CodeFromCallback(string query, string expectedState)
        {
            Dictionary<string, string> values = Urls.ParseQuery(query);
            string state;
            values.TryGetValue("state", out state);
            if (string.IsNullOrEmpty(expectedState) ||
                !FixedTimeEquals(state ?? "", expectedState))
                throw new RemoteStoreException(RemoteErrorKind.Authentication, "auth-state-mismatch",
                    "The sign-in answer did not belong to this attempt.");
            string error;
            if (values.TryGetValue("error", out error) && !string.IsNullOrEmpty(error))
                throw new RemoteStoreException(RemoteErrorKind.Authentication,
                    error == "access_denied" ? "auth-access-denied" : "auth-google-refused",
                    "Google returned " + error + ".");
            string code;
            if (!values.TryGetValue("code", out code) || string.IsNullOrEmpty(code))
                throw new RemoteStoreException(RemoteErrorKind.Authentication, "auth-no-code",
                    "Google came back without a sign-in code.");
            return code;
        }

        internal static bool FixedTimeEquals(string a, string b)
        {
            if (a.Length != b.Length) return false;
            int difference = 0;
            for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }
    }

    /// <summary>PKCE and the other one-attempt random values, from the system generator and nowhere else.</summary>
    public static class Pkce
    {
        public static string NewVerifier()
        {
            // 64 random bytes become 86 base64url characters, comfortably
            // inside the 43 to 128 the specification allows.
            return Base64Url(RandomBytes(64));
        }

        public static string ChallengeS256(string verifier)
        {
            using (var sha = SHA256.Create())
                return Base64Url(sha.ComputeHash(new UTF8Encoding(false).GetBytes(verifier)));
        }

        public static string NewState()
        {
            return Base64Url(RandomBytes(32));
        }

        private static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using (RandomNumberGenerator generator = RandomNumberGenerator.Create())
                generator.GetBytes(bytes);
            return bytes;
        }

        public static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }

    public sealed class TokenResponse
    {
        public string AccessToken;
        public string RefreshToken;      // usually only on the first exchange
        public int ExpiresInSeconds;
        public string Scope;
    }

    public sealed class GoogleAccountInfo
    {
        public string AccountId;         // the OpenID subject: stable, and not an email address
        public string Email;
        public bool EmailVerified;
    }

    /// <summary>The token and identity calls. No token, code or secret ever appears in an exception message here.</summary>
    public sealed class GoogleAuthClient
    {
        private readonly IHttpTransport _transport;
        private readonly RetryPolicy _retry;

        public GoogleAuthClient(IHttpTransport transport, RetryPolicy retry)
        {
            _transport = transport;
            _retry = retry ?? new RetryPolicy();
        }

        /// <summary>
        /// Trade the one-time code for tokens. Deliberately not retried: a code
        /// works once, so repeating an exchange whose answer was lost earns an
        /// invalid_grant and turns "the network hiccuped" into "your sign-in
        /// was refused". The user signs in again instead, which is honest.
        /// </summary>
        public TokenResponse ExchangeCode(GoogleClientCredentials client, string code,
            string redirectUri, string codeVerifier)
        {
            var request = new HttpRequestData("POST", GoogleOAuth.TokenEndpoint)
                .WithBody(Urls.Form(
                    "code", code,
                    "client_id", client.ClientId,
                    "client_secret", client.ClientSecret,
                    "redirect_uri", redirectUri,
                    "grant_type", "authorization_code",
                    "code_verifier", codeVerifier),
                    "application/x-www-form-urlencoded");
            HttpResponseData response = SendOnce(request);
            if (!response.IsSuccess) throw TokenError(response);
            TokenResponse token = ReadToken(response);
            if (string.IsNullOrEmpty(token.RefreshToken))
                throw new RemoteStoreException(RemoteErrorKind.Authentication, "auth-no-refresh-token",
                    "Google did not return a refresh token, so this sign-in would not last.");
            // Google's consent screen lets the user untick the Drive
            // permission and still finish. That sign-in looks successful and
            // then fails at the first Drive call, so it is better caught here,
            // where the interface can say exactly which box to tick.
            if (!GoogleOAuth.HasDriveAppDataScope(token.Scope))
                throw new RemoteStoreException(RemoteErrorKind.Authentication,
                    "auth-drive-permission-not-granted",
                    "The Drive permission was not granted.");
            return token;
        }

        /// <summary>A fresh access token. This one is retried, because asking twice costs nothing.</summary>
        public TokenResponse Refresh(GoogleClientCredentials client, string refreshToken)
        {
            var request = new HttpRequestData("POST", GoogleOAuth.TokenEndpoint)
                .WithBody(Urls.Form(
                    "client_id", client.ClientId,
                    "client_secret", client.ClientSecret,
                    "grant_type", "refresh_token",
                    "refresh_token", refreshToken),
                    "application/x-www-form-urlencoded");
            HttpResponseData response = SendWithRetry(request);
            if (!response.IsSuccess) throw TokenError(response);
            TokenResponse token = ReadToken(response);
            // A refresh answer may omit the scope list when nothing changed;
            // when it does list scopes and the hidden folder is not among
            // them, the grant no longer covers syncing and must say so.
            if (!string.IsNullOrEmpty(token.Scope) &&
                !GoogleOAuth.HasDriveAppDataScope(token.Scope))
                throw new RemoteStoreException(RemoteErrorKind.Authentication,
                    "auth-drive-permission-not-granted",
                    "The Drive permission was not granted.");
            return token;
        }

        public GoogleAccountInfo GetUserInfo(string accessToken)
        {
            var request = new HttpRequestData("GET", GoogleOAuth.UserInfoEndpoint)
                .Header("Authorization", "Bearer " + accessToken)
                .Header("Accept", "application/json");
            HttpResponseData response = SendWithRetry(request);
            if (!response.IsSuccess)
                throw GoogleError.From(response, _retry.UtcNow).ToException("auth-userinfo-not-found");
            Dictionary<string, object> obj;
            try { obj = Json.ParseObject(response.BodyText); }
            catch (Exception)
            {
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, "auth-userinfo-unreadable",
                    "Google's account answer could not be read.");
            }
            var info = new GoogleAccountInfo
            {
                AccountId = Json.GetString(obj, "sub"),
                Email = Json.GetString(obj, "email"),
                EmailVerified = Json.GetBool(obj, "email_verified", false),
            };
            if (string.IsNullOrEmpty(info.AccountId))
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, "auth-userinfo-no-subject",
                    "Google's account answer carried no account id.");
            return info;
        }

        /// <summary>
        /// Ask Google to forget this grant entirely. Best effort by nature: a
        /// machine with no network cannot revoke anything, and the caller has
        /// to tell the user that rather than pretend.
        /// </summary>
        public void Revoke(string token)
        {
            var request = new HttpRequestData("POST", GoogleOAuth.RevokeEndpoint)
                .WithBody(Urls.Form("token", token), "application/x-www-form-urlencoded");
            HttpResponseData response = SendOnce(request);
            // 400 here usually means the token was already gone, which is the
            // outcome the user asked for.
            if (!response.IsSuccess && response.Status != 400)
                throw GoogleError.From(response, _retry.UtcNow).ToException("auth-revoke-not-found");
        }

        private TokenResponse ReadToken(HttpResponseData response)
        {
            Dictionary<string, object> obj;
            try { obj = Json.ParseObject(response.BodyText); }
            catch (Exception)
            {
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, "auth-token-unreadable",
                    "Google's token answer could not be read.");
            }
            var token = new TokenResponse
            {
                AccessToken = Json.GetString(obj, "access_token"),
                RefreshToken = Json.GetString(obj, "refresh_token"),
                ExpiresInSeconds = (int)Json.GetLong(obj, "expires_in", 3600),
                Scope = Json.GetString(obj, "scope"),
            };
            if (string.IsNullOrEmpty(token.AccessToken))
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, "auth-token-missing",
                    "Google's token answer carried no access token.");
            if (token.ExpiresInSeconds <= 0) token.ExpiresInSeconds = 3600;
            return token;
        }

        private RemoteStoreException TokenError(HttpResponseData response)
        {
            GoogleError error = GoogleError.From(response, _retry.UtcNow);
            string code;
            switch (error.OAuthError)
            {
                case "invalid_grant":
                    // Revoked, expired after months unused, password changed,
                    // or a Workspace administrator stepped in. All of them need
                    // a person to sign in again; none of them means the notes
                    // are gone.
                    code = "auth-invalid-grant"; break;
                case "invalid_client":
                case "unauthorized_client":
                    code = "auth-invalid-client"; break;
                case "invalid_request":
                    code = "auth-invalid-request"; break;
                default:
                    return error.ToException("auth-token-not-found");
            }
            var ex = new RemoteStoreException(RemoteErrorKind.Authentication, code,
                code + " (HTTP " + response.Status + ")");
            ex.RetryAfterSeconds = error.RetryAfterSeconds;
            return ex;
        }

        private HttpResponseData SendOnce(HttpRequestData request)
        {
            try { return _transport.Send(request); }
            catch (HttpTransportException ex) { throw Network(ex); }
        }

        private HttpResponseData SendWithRetry(HttpRequestData request)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    HttpResponseData response = _transport.Send(request);
                    GoogleError error = response.IsSuccess ? null : GoogleError.From(response, _retry.UtcNow);
                    if (error == null || !error.IsRetryableRead || attempt >= _retry.MaxReadAttempts ||
                        !_retry.WaitBeforeRetry(attempt, error.RetryAfterSeconds))
                        return response;
                }
                catch (HttpTransportException ex)
                {
                    if (attempt >= _retry.MaxReadAttempts || !_retry.WaitBeforeRetry(attempt, null))
                        throw Network(ex);
                }
            }
        }

        internal static RemoteStoreException Network(HttpTransportException ex)
        {
            return new RemoteStoreException(
                ex.Offline ? RemoteErrorKind.Offline : RemoteErrorKind.Transient, ex.Code, ex.Code, ex);
        }
    }

    /// <summary>
    /// The signed-in state of this machine, and the one place an access token
    /// lives.
    ///
    /// The refresh token rests on disk protected for this Windows user. The
    /// access token stays in memory with its expiry, gets refreshed a minute
    /// before it runs out rather than after a call fails, and dies with the
    /// process. A refresh token Google has rejected is remembered as rejected
    /// for the rest of the process, so a sync run does not ask Google the same
    /// hopeless question once per note; the file stays, because knowing which
    /// account to sign back into is worth more than tidiness.
    /// </summary>
    public sealed class GoogleSession
    {
        private readonly object _gate = new object();
        private readonly GoogleSettingsStore _settings;
        private readonly GoogleAuthClient _auth;
        private readonly Func<DateTime> _utcNow;

        private StoredGoogleAccount _account;
        private string _accessToken;
        private DateTime _accessTokenExpiresUtc;
        private string _deadCode;

        public GoogleClientCredentials Client { get; private set; }
        /// <summary>Why this machine is not signed in, when there is a more useful answer than "it isn't".</summary>
        public string ProblemCode { get; private set; }

        public GoogleSession(GoogleClientCredentials client, GoogleSettingsStore settings,
            GoogleAuthClient auth, Func<DateTime> utcNow)
        {
            Client = client;
            _settings = settings;
            _auth = auth;
            _utcNow = utcNow ?? delegate { return DateTime.UtcNow; };
            Reload();
        }

        public void Reload()
        {
            lock (_gate)
            {
                _accessToken = null;
                _deadCode = null;
                string problem;
                StoredGoogleAccount stored = _settings.LoadAccount(out problem);
                ProblemCode = problem;
                if (stored != null && Client != null &&
                    stored.ClientFingerprint != Client.Fingerprint)
                {
                    // A refresh token belongs to the client it was issued to.
                    // Sending it under another application identity would fail
                    // at Google and explain nothing, so the machine is simply
                    // signed out until somebody signs in under the new one.
                    stored = null;
                    ProblemCode = "auth-client-changed";
                }
                _account = stored;
            }
        }

        public bool IsSignedIn { get { lock (_gate) return _account != null; } }
        public string AccountId { get { lock (_gate) return _account == null ? null : _account.AccountId; } }
        public string Email { get { lock (_gate) return _account == null ? null : _account.Email; } }
        /// <summary>True once Google has rejected the refresh token in this process.</summary>
        public string RejectedCode { get { lock (_gate) return _deadCode; } }

        public string GetAccessToken()
        {
            return GetAccessToken(false);
        }

        public string GetAccessToken(bool forceRefresh)
        {
            lock (_gate)
            {
                if (Client == null)
                    throw new RemoteStoreException(RemoteErrorKind.Authentication, "client-id-missing",
                        "This build has no Google application identity.");
                if (_account == null)
                    throw new RemoteStoreException(RemoteErrorKind.Authentication,
                        ProblemCode ?? "auth-not-signed-in", "Nobody is signed in on this machine.");
                if (_deadCode != null && !forceRefresh)
                    throw new RemoteStoreException(RemoteErrorKind.Authentication, _deadCode,
                        "Google has already rejected this sign-in.");
                DateTime now = _utcNow().ToUniversalTime();
                if (!forceRefresh && _accessToken != null && _accessTokenExpiresUtc > now.AddSeconds(60))
                    return _accessToken;

                TokenResponse token;
                try
                {
                    token = _auth.Refresh(Client, _account.RefreshToken);
                }
                catch (RemoteStoreException ex)
                {
                    if (ex.Kind == RemoteErrorKind.Authentication)
                    {
                        _deadCode = ex.Code;
                        _accessToken = null;
                    }
                    throw;
                }
                _deadCode = null;
                AdoptAccessToken(token);
                if (!string.IsNullOrEmpty(token.RefreshToken) &&
                    token.RefreshToken != _account.RefreshToken)
                {
                    // Google does not normally rotate a desktop refresh token.
                    // If it ever does, the new one is the only one that works,
                    // so it goes to disk before anything else happens.
                    _account.RefreshToken = token.RefreshToken;
                    _settings.SaveAccount(_account);
                }
                return _accessToken;
            }
        }

        /// <summary>Forget the access token in memory. The next call refreshes, which is the right answer to a 401.</summary>
        public void InvalidateAccessToken()
        {
            lock (_gate) { _accessToken = null; }
        }

        internal void AdoptSignIn(TokenResponse token, GoogleAccountInfo info)
        {
            lock (_gate)
            {
                _account = new StoredGoogleAccount
                {
                    RefreshToken = token.RefreshToken,
                    AccountId = info.AccountId,
                    Email = info.Email,
                    ClientFingerprint = Client.Fingerprint,
                    SavedAtUtc = CoreUtil.ToUtcString(_utcNow()),
                };
                _settings.SaveAccount(_account);
                // A changes position from whoever was signed in before means
                // nothing for this account.
                _settings.ClearChanges();
                _deadCode = null;
                ProblemCode = null;
                AdoptAccessToken(token);
            }
        }

        private void AdoptAccessToken(TokenResponse token)
        {
            _accessToken = token.AccessToken;
            _accessTokenExpiresUtc = _utcNow().ToUniversalTime().AddSeconds(token.ExpiresInSeconds);
        }

        /// <summary>
        /// Sign out on this machine, and optionally ask Google to withdraw the
        /// grant altogether. Those are very different things — the second one
        /// signs every machine out — so the caller has to have asked.
        /// Returns a problem code when revoking could not be done; the local
        /// token is removed either way, because keeping a token the user just
        /// told us to drop would be worse.
        /// </summary>
        public string SignOut(bool revokeAtGoogle)
        {
            string problem = null;
            lock (_gate)
            {
                if (revokeAtGoogle && _account != null)
                {
                    try { _auth.Revoke(_account.RefreshToken); }
                    catch (RemoteStoreException ex) { problem = ex.Code; }
                }
                _settings.ClearSession();
                _account = null;
                _accessToken = null;
                _deadCode = null;
                ProblemCode = null;
            }
            return problem;
        }
    }
}
