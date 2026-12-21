using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Google;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// Google, stood in for at the HTTP seam.
    ///
    /// The real transport moves one request and reports what came back, so a
    /// test can be Google by answering requests — no network, no account, no
    /// recorded traffic. That matters beyond convenience: nobody's real token,
    /// address or application id has any business in a public repository, and
    /// every value here is assembled from obviously invented pieces.
    ///
    /// Two fakes live here. <see cref="FakeHttp"/> answers however a test tells
    /// it to, which is what the trouble cases need. <see cref="FakeDrive"/> is
    /// a small working hidden folder — paging, multipart parsing, changes
    /// tokens and all — so two simulated machines can sync through the real
    /// Drive code rather than around it.
    /// </summary>
    public sealed class FakeHttp : IHttpTransport
    {
        public readonly List<HttpRequestData> Requests = new List<HttpRequestData>();
        public Func<HttpRequestData, HttpResponseData> Handler;

        public HttpResponseData Send(HttpRequestData request)
        {
            Requests.Add(request);
            if (Handler == null) throw new InvalidOperationException("no fake handler for " + request.Url);
            return Handler(request);
        }

        public int Count(Func<HttpRequestData, bool> match)
        {
            int count = 0;
            foreach (HttpRequestData request in Requests) if (match(request)) count++;
            return count;
        }

        public HttpRequestData Last(Func<HttpRequestData, bool> match)
        {
            for (int i = Requests.Count - 1; i >= 0; i--)
                if (match(Requests[i])) return Requests[i];
            return null;
        }
    }

    /// <summary>Not encryption and not pretending to be: it only has to make plaintext absent and damage detectable.</summary>
    public sealed class FakeProtector : ISecretProtector
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("FAKE-PROTECTED:");

        public byte[] Protect(byte[] plain)
        {
            var result = new byte[Magic.Length + plain.Length];
            Buffer.BlockCopy(Magic, 0, result, 0, Magic.Length);
            for (int i = 0; i < plain.Length; i++) result[Magic.Length + i] = (byte)(plain[i] ^ 0x5A);
            return result;
        }

        public byte[] Unprotect(byte[] blob)
        {
            if (blob == null || blob.Length < Magic.Length) throw new InvalidOperationException("not protected");
            for (int i = 0; i < Magic.Length; i++)
                if (blob[i] != Magic[i]) throw new InvalidOperationException("not protected by this user");
            var plain = new byte[blob.Length - Magic.Length];
            for (int i = 0; i < plain.Length; i++) plain[i] = (byte)(blob[Magic.Length + i] ^ 0x5A);
            return plain;
        }
    }

    public static class G
    {
        // Invented, and assembled rather than written out, so nothing here can
        // be mistaken for a credential by a person or a secret scanner.
        public static readonly string ClientId =
            "000000000000-" + "invented" + "testclient" + ".apps.googleusercontent.com";
        public static readonly string ClientSecret = "invented-" + "test-" + "secret-value";
        public static readonly string OtherClientId =
            "111111111111-" + "invented" + "otherclient" + ".apps.googleusercontent.com";
        public static string AccessToken(int n) { return "invented-access-" + "token-" + n; }
        public static string RefreshToken(int n) { return "invented-refresh-" + "token-" + n; }
        public const string AccountId = "invented-subject-1";
        public const string Email = "someone@example.invalid";

        public static HttpResponseData Json(int status, Dictionary<string, object> body)
        {
            return Text(status, KhaiLongNoteSync.Core.Json.Stringify(body), "application/json");
        }

        public static HttpResponseData Text(int status, string body, string contentType)
        {
            var response = new HttpResponseData
            {
                Status = status,
                Body = new UTF8Encoding(false).GetBytes(body ?? ""),
            };
            if (contentType != null) response.Headers["Content-Type"] = contentType;
            return response;
        }

        public static HttpResponseData Bytes(int status, byte[] body)
        {
            return new HttpResponseData { Status = status, Body = body ?? new byte[0] };
        }

        public static HttpResponseData With(HttpResponseData response, string name, string value)
        {
            response.Headers[name] = value;
            return response;
        }

        /// <summary>Drive's error shape, with the reason the layer actually reads.</summary>
        public static HttpResponseData DriveError(int status, string reason)
        {
            return Json(status, new Dictionary<string, object>
            {
                { "error", new Dictionary<string, object>
                    {
                        { "code", (long)status },
                        { "message", "invented" },
                        { "errors", new List<object>
                            { new Dictionary<string, object>
                                { { "domain", "usageLimits" }, { "reason", reason } } } },
                    } },
            });
        }

        public static HttpResponseData OAuthError(int status, string error)
        {
            return Json(status, new Dictionary<string, object>
            {
                { "error", error }, { "error_description", "invented" },
            });
        }

        public static HttpResponseData Token(string access, string refresh, int expiresIn, string scope)
        {
            var body = new Dictionary<string, object>
            {
                { "access_token", access },
                { "expires_in", (long)expiresIn },
                { "token_type", "Bearer" },
                { "scope", scope ?? GoogleOAuth.Scopes },
            };
            if (refresh != null) body["refresh_token"] = refresh;
            return Json(200, body);
        }

        public static HttpResponseData UserInfo()
        {
            return Json(200, new Dictionary<string, object>
            {
                { "sub", AccountId }, { "email", Email }, { "email_verified", true },
            });
        }

        public static string BodyText(HttpRequestData request)
        {
            return request.Body == null ? "" : new UTF8Encoding(false, false).GetString(request.Body);
        }

        public static Dictionary<string, string> QueryOf(string url)
        {
            int question = url.IndexOf('?');
            return Urls.ParseQuery(question < 0 ? "" : url.Substring(question + 1));
        }

        public static bool IsToken(HttpRequestData r) { return r.Url == GoogleOAuth.TokenEndpoint; }
        public static bool IsList(HttpRequestData r)
        {
            return r.Method == "GET" && r.Url.StartsWith(DriveAppDataStore.FilesEndpoint + "?", StringComparison.Ordinal);
        }
        public static bool IsUpload(HttpRequestData r)
        {
            return r.Url.StartsWith(DriveAppDataStore.UploadEndpoint, StringComparison.Ordinal);
        }

        /// <summary>One healthy revision index, with as many parents as a test wants.</summary>
        public static RemoteRevisionIndex Index(int parents)
        {
            var index = new RemoteRevisionIndex
            {
                NoteId = CoreUtil.NewId(),
                RevisionId = CoreUtil.NewId(),
                Kind = Codes.KindNote,
                ContentHash = CoreUtil.ContentHash(T.Utf8("ghi chú thử")),
                Schema = Codes.CurrentSchema,
                Size = 123,
                ModifiedAtUtc = "2026-12-21T03:00:00Z",
            };
            for (int i = 0; i < parents; i++) index.ParentRevisionIds.Add(CoreUtil.NewId());
            return index;
        }

        /// <summary>A file object as Drive's listing would carry it.</summary>
        public static Dictionary<string, object> DriveFile(string fileId, RemoteRevisionIndex index, long size)
        {
            return new Dictionary<string, object>
            {
                { "id", fileId },
                { "name", index.RevisionId + ".klnrev" },
                { "size", size.ToString(CultureInfo.InvariantCulture) },
                { "trashed", false },
                { "modifiedTime", "2026-12-21T03:00:01.000Z" },
                { "appProperties", DriveIndex.ToAppProperties(index) },
            };
        }
    }

    /// <summary>
    /// One machine's Google layer, wired to a fake transport and a clock a test
    /// can move. Signed in by default, because most Drive tests are not about
    /// signing in; the token endpoint answers refreshes unless a test takes it
    /// over.
    /// </summary>
    public sealed class GoogleFixture
    {
        public string Dir;
        public FakeHttp Http = new FakeHttp();
        public FakeProtector Protector = new FakeProtector();
        public GoogleSettingsStore Settings;
        public RetryPolicy Retry;
        public GoogleAuthClient Auth;
        public GoogleSession Session;
        public DriveAppDataStore Drive;
        public DateTime Clock = new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);
        public readonly List<TimeSpan> Sleeps = new List<TimeSpan>();
        public int AccessTokenNumber;
        /// <summary>What the test wants Google to do with anything that is not a token refresh.</summary>
        public Func<HttpRequestData, HttpResponseData> Handler;
        /// <summary>Set to take over the token endpoint too.</summary>
        public Func<HttpRequestData, HttpResponseData> TokenHandler;

        public GoogleFixture(bool signedIn) : this(signedIn, null, null) { }

        public GoogleFixture(bool signedIn, GoogleClientCredentials embedded, DriveOptions options)
        {
            Dir = T.TempDir("google");
            Settings = new GoogleSettingsStore(Dir, Protector, delegate { return embedded; });
            Retry = new RetryPolicy
            {
                Sleep = delegate(TimeSpan delay) { Sleeps.Add(delay); },
                RandomUnit = delegate { return 0.5; },
                UtcNow = delegate { return Clock; },
            };
            Auth = new GoogleAuthClient(Http, Retry);
            var client = new GoogleClientCredentials
            {
                ClientId = G.ClientId,
                ClientSecret = G.ClientSecret,
                Source = ClientSource.User,
            };
            if (signedIn)
            {
                Settings.SaveAccount(new StoredGoogleAccount
                {
                    RefreshToken = G.RefreshToken(1),
                    AccountId = G.AccountId,
                    Email = G.Email,
                    ClientFingerprint = client.Fingerprint,
                    SavedAtUtc = "2026-12-21T02:00:00Z",
                });
            }
            Session = new GoogleSession(client, Settings, Auth, delegate { return Clock; });
            Drive = new DriveAppDataStore(Session, Settings, Http, Retry, options);
            Http.Handler = delegate(HttpRequestData request)
            {
                if (G.IsToken(request))
                {
                    if (TokenHandler != null) return TokenHandler(request);
                    return G.Token(G.AccessToken(++AccessTokenNumber), null, 3600, null);
                }
                if (Handler == null)
                    throw new InvalidOperationException("unexpected request " + request.Method + " " + request.Url);
                return Handler(request);
            };
        }

        public GoogleClientCredentials Client { get { return Session.Client; } }
    }

    /// <summary>
    /// A small working hidden folder behind the HTTP seam.
    ///
    /// It pages two files at a time whatever page size was asked for, because a
    /// listing that fits on one page proves nothing about paging, and it
    /// parses the multipart body rather than accepting it on trust. What it
    /// does not do is imitate Google's errors; those are the scripted fake's
    /// job, where a test can say exactly which trouble it wants.
    /// </summary>
    public sealed class FakeDrive
    {
        public sealed class Stored
        {
            public string Id;
            public string Name;
            public Dictionary<string, object> Properties;
            public byte[] Bytes;
        }

        public readonly List<Stored> Files = new List<Stored>();
        public int Version;
        private int _counter;

        public HttpResponseData Handle(HttpRequestData request)
        {
            Dictionary<string, string> query = G.QueryOf(request.Url);
            string path = request.Url.Split('?')[0];

            if (path == DriveAppDataStore.ChangesEndpoint + "/startPageToken")
                return G.Json(200, new Dictionary<string, object>
                    { { "startPageToken", Version.ToString(CultureInfo.InvariantCulture) } });

            if (path == DriveAppDataStore.ChangesEndpoint)
            {
                string token;
                query.TryGetValue("pageToken", out token);
                int at;
                if (!int.TryParse(token, out at)) return G.DriveError(400, "badRequest");
                var changes = new List<object>();
                if (at != Version)
                    changes.Add(new Dictionary<string, object>
                        { { "fileId", "something" }, { "removed", false } });
                return G.Json(200, new Dictionary<string, object>
                {
                    { "changes", changes },
                    { "newStartPageToken", Version.ToString(CultureInfo.InvariantCulture) },
                });
            }

            if (path == DriveAppDataStore.AboutEndpoint)
                return G.Json(200, new Dictionary<string, object>
                {
                    { "user", new Dictionary<string, object>
                        { { "emailAddress", G.Email }, { "displayName", "Someone" } } },
                    { "storageQuota", new Dictionary<string, object>
                        { { "limit", "16106127360" }, { "usage", "1234567" } } },
                });

            if (request.Method == "POST" && path == DriveAppDataStore.UploadEndpoint)
            {
                string name;
                Dictionary<string, object> properties;
                byte[] bytes = ReadMultipart(request, out name, out properties);
                var stored = new Stored
                {
                    Id = "drive-file-" + (++_counter),
                    Name = name,
                    Properties = properties,
                    Bytes = bytes,
                };
                Files.Add(stored);
                Version++;
                return G.Json(200, new Dictionary<string, object>
                {
                    { "id", stored.Id },
                    { "name", stored.Name },
                    { "md5Checksum", CoreUtil.Md5Hex(bytes) },
                    { "size", bytes.Length.ToString(CultureInfo.InvariantCulture) },
                });
            }

            if (request.Method == "GET" && path == DriveAppDataStore.FilesEndpoint)
            {
                string token;
                query.TryGetValue("pageToken", out token);
                int start = 0;
                if (!string.IsNullOrEmpty(token)) int.TryParse(token, out start);
                var page = new List<object>();
                for (int i = start; i < Files.Count && page.Count < 2; i++)
                    page.Add(new Dictionary<string, object>
                    {
                        { "id", Files[i].Id },
                        { "name", Files[i].Name },
                        { "size", Files[i].Bytes.Length.ToString(CultureInfo.InvariantCulture) },
                        { "trashed", false },
                        { "modifiedTime", "2026-12-21T03:00:01.000Z" },
                        { "appProperties", Files[i].Properties },
                    });
                var body = new Dictionary<string, object> { { "files", page } };
                if (start + page.Count < Files.Count)
                    body["nextPageToken"] = (start + page.Count).ToString(CultureInfo.InvariantCulture);
                return G.Json(200, body);
            }

            if (path.StartsWith(DriveAppDataStore.FilesEndpoint + "/", StringComparison.Ordinal))
            {
                string id = Uri.UnescapeDataString(
                    path.Substring(DriveAppDataStore.FilesEndpoint.Length + 1));
                Stored stored = Files.Find(delegate(Stored f) { return f.Id == id; });
                if (stored == null) return G.DriveError(404, "notFound");
                if (request.Method == "DELETE")
                {
                    Files.Remove(stored);
                    Version++;
                    return G.Bytes(204, new byte[0]);
                }
                string alt;
                if (query.TryGetValue("alt", out alt) && alt == "media")
                    return G.Bytes(200, stored.Bytes);
                return G.Json(200, new Dictionary<string, object>
                {
                    { "id", stored.Id },
                    { "md5Checksum", CoreUtil.Md5Hex(stored.Bytes) },
                    { "size", stored.Bytes.Length.ToString(CultureInfo.InvariantCulture) },
                });
            }
            throw new InvalidOperationException("fake Drive does not know " + request.Method + " " + request.Url);
        }

        /// <summary>Split a multipart/related body the way a server would, bytes intact.</summary>
        public static byte[] ReadMultipart(HttpRequestData request, out string name,
            out Dictionary<string, object> properties)
        {
            string contentType = request.Headers["Content-Type"];
            string boundary = contentType.Substring(contentType.IndexOf("boundary=", StringComparison.Ordinal) + 9);
            byte[] marker = Encoding.ASCII.GetBytes("--" + boundary);
            List<int> at = new List<int>();
            for (int i = 0; i + marker.Length <= request.Body.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < marker.Length; j++)
                    if (request.Body[i + j] != marker[j]) { match = false; break; }
                if (match) at.Add(i);
            }
            if (at.Count != 3)
                throw new InvalidOperationException("multipart body has " + at.Count + " boundaries, expected 3");
            string metadataJson = PartText(request.Body, at[0] + marker.Length, at[1]);
            Dictionary<string, object> metadata = Json.ParseObject(metadataJson);
            name = Json.GetString(metadata, "name");
            object propertiesValue;
            properties = metadata.TryGetValue("appProperties", out propertiesValue)
                ? propertiesValue as Dictionary<string, object> : null;
            LastMetadata = metadata;
            return PartBytes(request.Body, at[1] + marker.Length, at[2]);
        }

        public static Dictionary<string, object> LastMetadata;

        private static int BodyStart(byte[] body, int from)
        {
            for (int i = from; i + 3 < body.Length; i++)
                if (body[i] == 13 && body[i + 1] == 10 && body[i + 2] == 13 && body[i + 3] == 10)
                    return i + 4;
            throw new InvalidOperationException("multipart part has no blank line");
        }

        private static byte[] PartBytes(byte[] body, int from, int until)
        {
            int start = BodyStart(body, from);
            int end = until - 2;   // the CRLF that belongs to the boundary
            var result = new byte[Math.Max(0, end - start)];
            Buffer.BlockCopy(body, start, result, 0, result.Length);
            return result;
        }

        private static string PartText(byte[] body, int from, int until)
        {
            return new UTF8Encoding(false).GetString(PartBytes(body, from, until));
        }
    }
}
