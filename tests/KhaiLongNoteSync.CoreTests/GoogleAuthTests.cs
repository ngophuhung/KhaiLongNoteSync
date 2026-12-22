using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Google;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// Signing in, staying signed in, and the ways both stop working.
    ///
    /// The loopback test uses a real socket and plays the browser's part
    /// itself, because the listener is exactly the piece that behaves
    /// differently on a real machine than it does in anybody's head. Everything
    /// Google-shaped is the fake transport.
    /// </summary>
    public static class GoogleAuthTests
    {
        public static void Register()
        {
            T.Test("google auth: PKCE matches the specification's own example", PkceVector);
            T.Test("google auth: verifiers and states are long, url-safe and never repeat", PkceShape);
            T.Test("google auth: the sign-in URL asks for exactly three permissions", AuthorizationUrl);
            T.Test("google auth: an answer that is not ours is refused before its code is read", CallbackRefusals);
            T.Test("google auth: a whole sign-in, browser and all, over a real loopback socket", WholeSignIn);
            T.Test("google auth: a favicon is not a sign-in, and the wait goes on", FaviconFirst);
            T.Test("google auth: waiting ends on cancel and on timeout, with different codes", CancelAndTimeout);
            T.Test("google auth: unticking the Drive permission is caught at sign-in", DrivePermissionUnticked);
            T.Test("google auth: a refresh that lost the Drive permission stops syncing by name", RefreshPermissionLost);
            T.Test("google auth: a sign-in without a refresh token is not stored", NoRefreshToken);
            T.Test("google auth: the access token lives in memory and refreshes before it runs out", AccessTokenCache);
            T.Test("google auth: a rejected refresh token needs a person, once", InvalidGrant);
            T.Test("google auth: a client Google does not know says so", InvalidClient);
            T.Test("google auth: signing out here, and signing out everywhere", SignOut);
            T.Test("google auth: revoking with no network still drops the local token", RevokeOffline);
            T.Test("google auth: a damaged or foreign account file means sign in again", DamagedAccount);
            T.Test("google client: a build with no identity says so instead of failing at Google", NoClientId);
            T.Test("google client: the user's own project wins, and its secret is not on disk in the clear", UserClientWins);
            T.Test("google client: an unreadable pasted identity never falls back to the built-in one", NoQuietFallback);
            T.Test("google client: changing identity signs this machine out", ClientChanged);
            T.Test("google client: shape checks catch a half-pasted id", ValidateShape);
#if KLN_WINDOWS
            T.Test("google auth: DPAPI protects a token for this Windows user", DpapiRoundTrip);
#endif
        }

        private static void PkceVector()
        {
            // RFC 7636 appendix B. A hand-rolled base64url that is subtly wrong
            // still looks plausible, so it gets checked against the published
            // pair rather than against itself.
            T.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
                Pkce.ChallengeS256("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"), "S256 challenge");
        }

        private static void PkceShape()
        {
            var seen = new HashSet<string>();
            for (int i = 0; i < 50; i++)
            {
                string verifier = Pkce.NewVerifier();
                T.True(verifier.Length >= 43 && verifier.Length <= 128, "verifier length " + verifier.Length);
                foreach (char c in verifier)
                    T.True(char.IsLetterOrDigit(c) || c == '-' || c == '_', "verifier character " + c);
                T.True(seen.Add(verifier), "verifiers do not repeat");
                T.True(seen.Add(Pkce.NewState()), "states do not repeat");
            }
        }

        private static void AuthorizationUrl()
        {
            var client = new GoogleClientCredentials { ClientId = G.ClientId, ClientSecret = G.ClientSecret };
            string url = GoogleOAuth.BuildAuthorizationUrl(client, "http://127.0.0.1:51234/",
                "the-state", "the-challenge");
            T.True(url.StartsWith(GoogleOAuth.AuthorizationEndpoint + "?", StringComparison.Ordinal), "endpoint");
            Dictionary<string, string> q = G.QueryOf(url);
            T.Equal(G.ClientId, q["client_id"], "client id");
            T.Equal("http://127.0.0.1:51234/", q["redirect_uri"], "loopback redirect");
            T.Equal("code", q["response_type"], "response type");
            T.Equal("S256", q["code_challenge_method"], "challenge method");
            T.Equal("the-challenge", q["code_challenge"], "challenge");
            T.Equal("the-state", q["state"], "state");
            T.Equal("offline", q["access_type"], "a refresh token is the point");
            T.True(q["prompt"].IndexOf("consent", StringComparison.Ordinal) >= 0,
                "consent, or a second sign-in gets no refresh token");
            T.True(q["prompt"].IndexOf("select_account", StringComparison.Ordinal) >= 0,
                "the user chooses the account");
            string[] scopes = q["scope"].Split(' ');
            T.Equal(3, scopes.Length, "three permissions and no more");
            T.Equal("openid", scopes[0], "openid");
            T.Equal(GoogleOAuth.EmailScope, scopes[1], "email");
            T.Equal(GoogleOAuth.DriveAppDataScope, scopes[2], "the hidden folder only");
            T.True(url.IndexOf(G.ClientSecret, StringComparison.Ordinal) < 0,
                "the secret never travels in a browser URL");
        }

        private static void CallbackRefusals()
        {
            T.Equal("the-code", GoogleOAuth.CodeFromCallback("state=s1&code=the-code", "s1"), "the happy path");
            RemoteStoreException wrong = T.Throws<RemoteStoreException>(
                delegate { GoogleOAuth.CodeFromCallback("state=somebody-else&code=the-code", "s1"); },
                "another program on the machine");
            T.Equal("auth-state-mismatch", wrong.Code, "state mismatch code");
            T.Equal(RemoteErrorKind.Authentication, wrong.Kind, "kind");
            T.True(wrong.Message.IndexOf("the-code", StringComparison.Ordinal) < 0,
                "the code is not in the message");
            T.Equal("auth-state-mismatch", T.Throws<RemoteStoreException>(
                delegate { GoogleOAuth.CodeFromCallback("code=the-code", "s1"); }, "no state at all").Code,
                "a missing state is a mismatch");
            T.Equal("auth-access-denied", T.Throws<RemoteStoreException>(
                delegate { GoogleOAuth.CodeFromCallback("state=s1&error=access_denied", "s1"); },
                "the user said no").Code, "denied");
            T.Equal("auth-no-code", T.Throws<RemoteStoreException>(
                delegate { GoogleOAuth.CodeFromCallback("state=s1", "s1"); }, "nothing useful").Code, "no code");
        }


        /// <summary>
        /// Can this process reach its own loopback listener? A sandboxed
        /// development machine may intercept outbound TCP and send even
        /// 127.0.0.1 to a proxy, in which case the listener is fine and the
        /// test's browser is what cannot get there. The socket tests say so
        /// and step aside there; on Windows CI, which is where the plugin
        /// runs, they run for real.
        /// </summary>
        private static bool? _loopbackWorks;
        private static bool LoopbackWorks()
        {
            if (_loopbackWorks.HasValue) return _loopbackWorks.Value;
            try
            {
                var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                listener.Start();
                int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
                var thread = new Thread(delegate()
                {
                    try
                    {
                        using (var client = new TcpClient())
                        {
                            client.Connect(System.Net.IPAddress.Loopback, port);
                            Thread.Sleep(1500);
                        }
                    }
                    catch (Exception) { }
                });
                thread.IsBackground = true;
                thread.Start();
                bool pending = false;
                for (int i = 0; i < 30 && !pending; i++) { pending = listener.Pending(); Thread.Sleep(50); }
                listener.Stop();
                _loopbackWorks = pending;
            }
            catch (Exception) { _loopbackWorks = false; }
            if (!_loopbackWorks.Value)
                Console.WriteLine("        (this machine intercepts loopback TCP, so the socket tests " +
                                  "step aside here; they run on Windows CI)");
            return _loopbackWorks.Value;
        }

        /// <summary>Play the browser: one raw HTTP request to the loopback address, page and all.</summary>
        private static string Browse(string url)
        {
            var uri = new Uri(url);
            try
            {
            using (var client = new TcpClient())
            {
                client.Connect(uri.Host, uri.Port);
                client.ReceiveTimeout = 10000;
                NetworkStream stream = client.GetStream();
                byte[] request = Encoding.ASCII.GetBytes(
                    "GET " + uri.PathAndQuery + " HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
                stream.Write(request, 0, request.Length);
                stream.Flush();
                using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
                    return reader.ReadToEnd();
            }
            }
            catch (Exception ex) { return "browse failed: " + ex.Message; }
        }

        /// <summary>The redirect Google would make, built from the URL the plugin opened.</summary>
        private static string RedirectFor(string authorizationUrl, string extra)
        {
            Dictionary<string, string> q = G.QueryOf(authorizationUrl);
            return q["redirect_uri"] + "?state=" + Urls.Escape(q["state"]) + extra;
        }

        private static void WholeSignIn()
        {
            if (!LoopbackWorks()) return;
            var f = new GoogleFixture(false);
            string opened = null;
            string page = null;
            f.TokenHandler = delegate(HttpRequestData request)
            {
                Dictionary<string, string> form = Urls.ParseQuery(G.BodyText(request));
                T.Equal("authorization_code", form["grant_type"], "grant type");
                T.Equal("invented-code", form["code"], "the code came back through the loopback");
                T.Equal(G.ClientId, form["client_id"], "client id");
                T.Equal(G.ClientSecret, form["client_secret"], "client secret");
                T.True(form["redirect_uri"].StartsWith("http://127.0.0.1:", StringComparison.Ordinal),
                    "the redirect is the loopback one");
                // The verifier has to be the other half of the challenge the
                // browser was sent with, or Google refuses the exchange.
                T.Equal(G.QueryOf(opened)["code_challenge"], Pkce.ChallengeS256(form["code_verifier"]),
                    "verifier matches the challenge");
                return G.Token(G.AccessToken(1), G.RefreshToken(1), 3600, null);
            };
            f.Handler = delegate(HttpRequestData request)
            {
                T.Equal(GoogleOAuth.UserInfoEndpoint, request.Url, "identity comes from userinfo");
                T.Equal("Bearer " + G.AccessToken(1), request.Headers["Authorization"], "bearer token");
                return G.UserInfo();
            };

            var signIn = new GoogleSignIn(f.Auth) { Timeout = TimeSpan.FromSeconds(20) };
            GoogleAccountInfo info = signIn.Run(f.Session, delegate(string url)
            {
                opened = url;
                var thread = new Thread(delegate()
                {
                    page = Browse(RedirectFor(url, "&code=invented-code&scope=whatever"));
                });
                thread.IsBackground = true;
                thread.Start();
            }, null);

            T.Equal(G.AccountId, info.AccountId, "the subject is the account id");
            T.True(f.Session.IsSignedIn, "signed in");
            T.Equal(G.Email, f.Session.Email, "the address to show");
            for (int i = 0; i < 100 && page == null; i++) Thread.Sleep(20);
            T.True(page != null && page.IndexOf("200 OK", StringComparison.Ordinal) >= 0, "the browser got a page");
            T.True(page.IndexOf("signed in", StringComparison.OrdinalIgnoreCase) >= 0, "in English");
            T.True(page.IndexOf("đăng nhập", StringComparison.Ordinal) >= 0, "and in Vietnamese");
            T.True(page.IndexOf("invented-code", StringComparison.Ordinal) < 0,
                "the page reflects nothing from the request");
            T.True(page.IndexOf("no-store", StringComparison.Ordinal) >= 0, "and is not cached");

            string accountFile = Path.Combine(f.Settings.DirectoryPath, "account.bin");
            string onDisk = Encoding.ASCII.GetString(File.ReadAllBytes(accountFile));
            T.True(onDisk.IndexOf(G.RefreshToken(1), StringComparison.Ordinal) < 0,
                "the refresh token is not readable on disk");
            T.True(onDisk.IndexOf(G.Email, StringComparison.Ordinal) < 0,
                "neither is the address, because the file is protected whole");
            T.Equal(G.AccessToken(1), f.Session.GetAccessToken(), "the access token is already in memory");
            T.Equal(1, f.Http.Count(G.IsToken), "one exchange, no extra refresh");
        }

        private static void FaviconFirst()
        {
            if (!LoopbackWorks()) return;
            var f = new GoogleFixture(false);
            f.TokenHandler = delegate { return G.Token(G.AccessToken(1), G.RefreshToken(1), 3600, null); };
            f.Handler = delegate { return G.UserInfo(); };
            string favicon = null;
            var signIn = new GoogleSignIn(f.Auth) { Timeout = TimeSpan.FromSeconds(20) };
            signIn.Run(f.Session, delegate(string url)
            {
                string redirect = G.QueryOf(url)["redirect_uri"];
                var thread = new Thread(delegate()
                {
                    favicon = Browse(redirect + "favicon.ico");
                    Browse(RedirectFor(url, "&code=invented-code"));
                });
                thread.IsBackground = true;
                thread.Start();
            }, null);
            T.True(f.Session.IsSignedIn, "the real redirect still landed");
            T.True(favicon != null && favicon.IndexOf("404", StringComparison.Ordinal) >= 0,
                "the favicon got a 404 rather than ending the attempt");
        }

        private static void CancelAndTimeout()
        {
            var f = new GoogleFixture(false);
            var signIn = new GoogleSignIn(f.Auth) { Timeout = TimeSpan.FromSeconds(20) };
            RemoteStoreException cancelled = T.Throws<RemoteStoreException>(delegate
            {
                signIn.Run(f.Session, delegate { }, delegate { return true; });
            }, "the user pressed Cancel");
            T.Equal("auth-sign-in-cancelled", cancelled.Code, "cancelled");

            signIn.Timeout = TimeSpan.FromMilliseconds(300);
            RemoteStoreException timedOut = T.Throws<RemoteStoreException>(delegate
            {
                signIn.Run(f.Session, delegate { }, delegate { return false; });
            }, "the browser never came back");
            T.Equal("auth-sign-in-timed-out", timedOut.Code, "timed out");
            T.False(f.Session.IsSignedIn, "nothing was stored either way");
        }

        private static void DrivePermissionUnticked()
        {
            var f = new GoogleFixture(false);
            f.TokenHandler = delegate
            {
                return G.Token(G.AccessToken(1), G.RefreshToken(1), 3600,
                    "openid " + GoogleOAuth.EmailScope);
            };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(delegate
            {
                f.Auth.ExchangeCode(f.Client, "invented-code", "http://127.0.0.1:1/", "verifier");
            }, "consent without Drive");
            T.Equal("auth-drive-permission-not-granted", ex.Code, "named precisely");
            T.False(f.Session.IsSignedIn, "not stored as signed in");
            T.False(File.Exists(Path.Combine(f.Settings.DirectoryPath, "account.bin")),
                "the refresh token was not stored as ready");

            // No scope list at all is not evidence the box was ticked, and a
            // look-alike scope is not the hidden-folder permission.
            foreach (string scope in new[] { "", "openid",
                         "openid " + GoogleOAuth.DriveAppDataScope + ".readonly" })
            {
                var g = new GoogleFixture(false);
                string granted = scope;
                g.TokenHandler = delegate
                {
                    return G.Token(G.AccessToken(1), G.RefreshToken(1), 3600, granted);
                };
                T.Equal("auth-drive-permission-not-granted",
                    T.Throws<RemoteStoreException>(delegate
                    {
                        g.Auth.ExchangeCode(g.Client, "invented-code", "http://127.0.0.1:1/", "verifier");
                    }, "scope [" + granted + "]").Code, "missing or look-alike scope refused");
            }
            T.True(GoogleOAuth.HasDriveAppDataScope(GoogleOAuth.Scopes), "the real grant passes");
            T.False(GoogleOAuth.HasDriveAppDataScope(null), "no list, no pass");
        }

        private static void RefreshPermissionLost()
        {
            var f = new GoogleFixture(true);
            f.TokenHandler = delegate
            {
                return G.Token(G.AccessToken(1), G.RefreshToken(2), 3600,
                    "openid " + GoogleOAuth.EmailScope);
            };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Session.GetAccessToken(); }, "grant lost the hidden folder");
            T.Equal("auth-drive-permission-not-granted", ex.Code, "named, not a generic Drive error");
            T.Equal(RemoteErrorKind.Authentication, ex.Kind, "a person must sign in again");
            T.Equal("auth-drive-permission-not-granted", f.Session.RejectedCode,
                "the panel and status can name it without asking Google again");
        }

        private static void NoRefreshToken()
        {
            var f = new GoogleFixture(false);
            f.TokenHandler = delegate { return G.Token(G.AccessToken(1), null, 3600, null); };
            T.Equal("auth-no-refresh-token", T.Throws<RemoteStoreException>(delegate
            {
                f.Auth.ExchangeCode(f.Client, "invented-code", "http://127.0.0.1:1/", "verifier");
            }, "an hour of access is not a sign-in").Code, "code");
            T.False(File.Exists(Path.Combine(f.Settings.DirectoryPath, "account.bin")), "nothing stored");
        }

        private static void AccessTokenCache()
        {
            var f = new GoogleFixture(true);
            T.Equal(G.AccessToken(1), f.Session.GetAccessToken(), "first refresh");
            T.Equal(G.AccessToken(1), f.Session.GetAccessToken(), "then memory");
            T.Equal(1, f.Http.Count(G.IsToken), "one call to Google");
            Dictionary<string, string> form = Urls.ParseQuery(G.BodyText(f.Http.Requests[0]));
            T.Equal("refresh_token", form["grant_type"], "grant type");
            T.Equal(G.RefreshToken(1), form["refresh_token"], "the stored token");

            f.Clock = f.Clock.AddMinutes(50);
            T.Equal(G.AccessToken(1), f.Session.GetAccessToken(), "still good with ten minutes left");
            f.Clock = f.Clock.AddMinutes(9).AddSeconds(30);
            T.Equal(G.AccessToken(2), f.Session.GetAccessToken(),
                "refreshed inside the last minute rather than after a call fails");

            foreach (string file in Directory.GetFiles(f.Settings.DirectoryPath))
                T.True(Encoding.ASCII.GetString(File.ReadAllBytes(file))
                           .IndexOf(G.AccessToken(2), StringComparison.Ordinal) < 0,
                    "the access token never reaches disk: " + Path.GetFileName(file));
        }

        private static void InvalidGrant()
        {
            var f = new GoogleFixture(true);
            f.TokenHandler = delegate { return G.OAuthError(400, "invalid_grant"); };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Session.GetAccessToken(); }, "revoked, or unused for months");
            T.Equal(RemoteErrorKind.Authentication, ex.Kind, "a person has to sign in again");
            T.Equal("auth-invalid-grant", ex.Code, "code");
            T.Equal(1, f.Http.Count(G.IsToken), "asked once");
            T.Throws<RemoteStoreException>(delegate { f.Session.GetAccessToken(); }, "and again");
            T.Equal(1, f.Http.Count(G.IsToken),
                "the rejection is remembered, so a run does not ask once per note");
            T.True(f.Session.IsSignedIn, "the account is still known, which is what the interface shows");
            T.Equal("auth-invalid-grant", f.Session.RejectedCode, "with the reason");
        }

        private static void InvalidClient()
        {
            var f = new GoogleFixture(true);
            f.TokenHandler = delegate { return G.OAuthError(401, "invalid_client"); };
            T.Equal("auth-invalid-client", T.Throws<RemoteStoreException>(
                delegate { f.Session.GetAccessToken(); }, "a deleted or mistyped client").Code, "code");
        }

        private static void SignOut()
        {
            var f = new GoogleFixture(true);
            f.Settings.SaveChanges(new StoredChangesState
                { PageToken = "42", AccountId = G.AccountId, ClientFingerprint = f.Client.Fingerprint });
            T.Equal(null, f.Session.SignOut(false), "local sign-out is clean");
            T.Equal(0, f.Http.Requests.Count, "and tells Google nothing");
            T.False(f.Session.IsSignedIn, "signed out here");
            T.True(f.Settings.LoadChanges() == null, "the changes position went with the token");

            var g = new GoogleFixture(true);
            g.Handler = delegate(HttpRequestData request)
            {
                T.Equal(GoogleOAuth.RevokeEndpoint, request.Url, "revoke endpoint");
                T.Equal(G.RefreshToken(1), Urls.ParseQuery(G.BodyText(request))["token"], "the grant itself");
                return G.Bytes(200, new byte[0]);
            };
            T.Equal(null, g.Session.SignOut(true), "revoked");
            T.False(g.Session.IsSignedIn, "and gone here too");
        }

        private static void RevokeOffline()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate
            {
                throw new HttpTransportException(true, "network-unreachable", null);
            };
            string problem = f.Session.SignOut(true);
            T.Equal("network-unreachable", problem, "the caller can tell the user Google still lists the app");
            T.False(f.Session.IsSignedIn, "but the local token is gone, as asked");
        }

        private static void DamagedAccount()
        {
            var f = new GoogleFixture(true);
            File.WriteAllBytes(Path.Combine(f.Settings.DirectoryPath, "account.bin"),
                T.Utf8("copied from another machine"));
            f.Session.Reload();
            T.False(f.Session.IsSignedIn, "not signed in");
            T.Equal("account-file-unreadable", f.Session.ProblemCode, "with a reason worth showing");
            T.Equal("account-file-unreadable", T.Throws<RemoteStoreException>(
                delegate { f.Session.GetAccessToken(); }, "and the same reason at the point of use").Code, "code");
        }

        private static void NoClientId()
        {
            string dir = T.TempDir("google");
            var settings = new GoogleSettingsStore(dir, new FakeProtector(), delegate { return null; });
            ClientResolution resolution = settings.ResolveClient();
            T.False(resolution.HasCredentials, "an ordinary build has no identity");
            T.Equal("client-id-missing", resolution.ProblemCode, "and the interface can say exactly that");
            T.False(settings.HasEmbeddedClient, "no embedded client");
            T.True(EmbeddedGoogleClient.Credentials == null,
                "the test build carries none either, which is the point of the generated file");
        }

        private static void UserClientWins()
        {
            string dir = T.TempDir("google");
            var embedded = new GoogleClientCredentials
                { ClientId = G.OtherClientId, ClientSecret = "invented", Source = ClientSource.Embedded };
            var settings = new GoogleSettingsStore(dir, new FakeProtector(), delegate { return embedded; });
            T.Equal(G.OtherClientId, settings.ResolveClient().Credentials.ClientId, "the release identity first");

            settings.SaveUserClient("  " + G.ClientId + "  ", G.ClientSecret);
            ClientResolution resolution = settings.ResolveClient();
            T.Equal(G.ClientId, resolution.Credentials.ClientId, "the pasted one wins, trimmed");
            T.Equal(G.ClientSecret, resolution.Credentials.ClientSecret, "with its secret");
            T.Equal(ClientSource.User, resolution.Credentials.Source, "and says where it came from");
            string onDisk = File.ReadAllText(Path.Combine(settings.DirectoryPath, "client.json"));
            T.True(onDisk.IndexOf(G.ClientSecret, StringComparison.Ordinal) < 0, "the secret is protected");
            T.True(onDisk.IndexOf(G.ClientId, StringComparison.Ordinal) >= 0,
                "the id is not a secret and stays readable, so the user can see what they pasted");

            settings.ClearUserClient();
            T.Equal(G.OtherClientId, settings.ResolveClient().Credentials.ClientId, "clearing it goes back");
        }

        private static void NoQuietFallback()
        {
            string dir = T.TempDir("google");
            var embedded = new GoogleClientCredentials
                { ClientId = G.OtherClientId, ClientSecret = "invented", Source = ClientSource.Embedded };
            var settings = new GoogleSettingsStore(dir, new FakeProtector(), delegate { return embedded; });
            settings.SaveUserClient(G.ClientId, G.ClientSecret);
            File.WriteAllText(Path.Combine(settings.DirectoryPath, "client.json"), "{ not json");
            ClientResolution resolution = settings.ResolveClient();
            T.False(resolution.HasCredentials,
                "falling back would open a different, empty hidden folder and blame the notes");
            T.Equal("client-file-unreadable", resolution.ProblemCode, "the real cause, instead");
        }

        private static void ClientChanged()
        {
            var f = new GoogleFixture(true);
            var other = new GoogleClientCredentials
                { ClientId = G.OtherClientId, ClientSecret = G.ClientSecret, Source = ClientSource.User };
            var session = new GoogleSession(other, f.Settings, f.Auth, delegate { return f.Clock; });
            T.False(session.IsSignedIn, "a refresh token belongs to the client it was issued to");
            T.Equal("auth-client-changed", session.ProblemCode, "and that is the explanation");
            T.True(other.Fingerprint != f.Client.Fingerprint, "fingerprints differ");
            T.True(other.Fingerprint.IndexOf(G.OtherClientId, StringComparison.Ordinal) < 0,
                "a fingerprint is not the id");
        }

        private static void ValidateShape()
        {
            T.Equal(null, GoogleClientCredentials.Validate(G.ClientId, G.ClientSecret), "a real shape passes");
            T.Equal("client-id-empty", GoogleClientCredentials.Validate("  ", G.ClientSecret), "empty");
            T.Equal("client-id-unexpected-shape",
                GoogleClientCredentials.Validate("123456789", G.ClientSecret), "half of an id");
            T.Equal("client-id-has-spaces",
                GoogleClientCredentials.Validate("\"" + G.ClientId + "\"", G.ClientSecret),
                "copied out of JSON with its quotes");
            T.Equal("client-secret-empty", GoogleClientCredentials.Validate(G.ClientId, ""), "no secret");
        }

#if KLN_WINDOWS
        private static void DpapiRoundTrip()
        {
            var protector = new KhaiLongNoteSync.Windows.DpapiSecretProtector();
            byte[] plain = T.Utf8("invented token, đồng bộ ghi chú");
            byte[] blob = protector.Protect(plain);
            T.True(Encoding.ASCII.GetString(blob).IndexOf("invented", StringComparison.Ordinal) < 0,
                "not readable");
            T.BytesEqual(plain, protector.Unprotect(blob), "and it comes back whole");
            blob[blob.Length - 1] ^= 0xFF;
            bool refused = false;
            try { protector.Unprotect(blob); } catch (Exception) { refused = true; }
            T.True(refused, "a tampered blob is refused rather than half-read");
        }
#endif
    }
}
