using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Google
{
    /// <summary>
    /// The whole HTTP surface the Google layer needs, small enough that a test
    /// can stand in for Google without a network, a socket or an account.
    ///
    /// The transport moves one request and reports exactly what came back. It
    /// does not follow redirects, retry, refresh a token or interpret an error
    /// body, because every one of those decisions depends on what the request
    /// was: a listing can be retried freely, while a create that may already
    /// have landed must not be. Keeping the transport dumb is what lets the
    /// layer above make that distinction in one visible place, and lets the
    /// tests prove it did.
    /// </summary>
    public interface IHttpTransport
    {
        /// <summary>Send one request. Network failures throw <see cref="HttpTransportException"/>; an HTTP error status is a response, not an exception.</summary>
        HttpResponseData Send(HttpRequestData request);
    }

    public sealed class HttpRequestData
    {
        public string Method;
        public string Url;
        public readonly Dictionary<string, string> Headers =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Null for no body at all. An empty array is a body of length zero, which the resumable-upload status query needs.</summary>
        public byte[] Body;

        public HttpRequestData(string method, string url)
        {
            Method = method;
            Url = url;
        }

        public HttpRequestData Header(string name, string value)
        {
            if (value != null) Headers[name] = value;
            return this;
        }

        public HttpRequestData WithBody(byte[] body, string contentType)
        {
            Body = body ?? new byte[0];
            if (contentType != null) Headers["Content-Type"] = contentType;
            return this;
        }
    }

    public sealed class HttpResponseData
    {
        public int Status;
        public readonly Dictionary<string, string> Headers =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public byte[] Body = new byte[0];

        public string Header(string name)
        {
            string value;
            return Headers.TryGetValue(name, out value) ? value : null;
        }

        public string BodyText
        {
            get { return Body == null || Body.Length == 0 ? "" : new UTF8Encoding(false, false).GetString(Body); }
        }

        public bool IsSuccess { get { return Status >= 200 && Status < 300; } }
    }

    /// <summary>
    /// The network itself failed, as opposed to Google answering with an error.
    /// The distinction the caller needs is offline versus ambiguous: a name
    /// that will not resolve means the request never left, while a timeout
    /// mid-request means a write may well have landed.
    /// </summary>
    public sealed class HttpTransportException : Exception
    {
        public bool Offline { get; private set; }
        public string Code { get; private set; }

        public HttpTransportException(bool offline, string code, Exception inner)
            : base(code, inner)
        {
            Offline = offline;
            Code = code;
        }
    }

    /// <summary>
    /// The real transport: one long-lived <see cref="HttpClient"/> on the
    /// framework, no Google client library.
    ///
    /// A package was tempting and wrong here. This code compiles into a DLL
    /// Notepad++ loads into its own process, where every extra dependency is a
    /// binding problem waiting for another plugin to ship a different version
    /// of it, and the official library brings a good deal more than the six
    /// Drive calls this plugin makes. The calls themselves are plain REST with
    /// JSON we already know how to read.
    ///
    /// Three settings are deliberate. The system proxy stays in charge,
    /// because a work machine may only reach the internet through one and a
    /// plugin that insists on a direct connection simply would not work there.
    /// TLS 1.2 is switched on if the process has not got it, by adding to the
    /// protocols already allowed rather than replacing them: this is somebody
    /// else's process, and quietly narrowing what the rest of it may negotiate
    /// would be rude at best. And redirects are not followed here, so the
    /// caller can drop the Authorization header when a download redirects to
    /// a different host instead of trusting the framework to do it.
    /// </summary>
    public sealed class HttpClientTransport : IHttpTransport
    {
        private readonly HttpClient _client;

        public HttpClientTransport() : this(TimeSpan.FromMinutes(3))
        {
        }

        /// <summary>
        /// A caller that would rather give up than wait — the daily update
        /// check, which nobody is watching — passes its own patience.
        /// </summary>
        public HttpClientTransport(TimeSpan timeout)
        {
            try
            {
                if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) == 0)
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch (Exception) { /* an old runtime without the flag; the request itself will say so */ }

            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = true,          // the Windows system proxy, credentials included
                UseDefaultCredentials = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            };
            _client = new HttpClient(handler);
            // Generous, because a resumable chunk on a slow work network is
            // legitimately slow. A dead connection usually fails much sooner
            // than this; the timeout exists so a hung one cannot hold a sync
            // run forever.
            _client.Timeout = timeout;
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("KhaiLongNoteSync/0.1");
        }

        public HttpResponseData Send(HttpRequestData request)
        {
            using (var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url))
            {
                if (request.Body != null)
                    message.Content = new ByteArrayContent(request.Body);
                foreach (KeyValuePair<string, string> header in request.Headers)
                {
                    // Content headers belong to the content, everything else to
                    // the request. TryAddWithoutValidation keeps values like
                    // "bytes */1234" exactly as written.
                    if (header.Key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase) &&
                        message.Content != null)
                        message.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                    else
                        message.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                HttpResponseMessage response;
                try
                {
                    response = _client.SendAsync(message, HttpCompletionOption.ResponseContentRead)
                        .GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    throw Classify(ex);
                }
                using (response)
                {
                    var result = new HttpResponseData { Status = (int)response.StatusCode };
                    foreach (KeyValuePair<string, IEnumerable<string>> header in response.Headers)
                        result.Headers[header.Key] = string.Join(", ", new List<string>(header.Value).ToArray());
                    if (response.Content != null)
                    {
                        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Content.Headers)
                            result.Headers[header.Key] = string.Join(", ", new List<string>(header.Value).ToArray());
                        try { result.Body = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult(); }
                        catch (Exception ex) { throw Classify(ex); }
                    }
                    return result;
                }
            }
        }

        /// <summary>
        /// Offline or ambiguous, from whatever the framework wrapped the real
        /// failure in. The shapes differ between .NET Framework and the modern
        /// runtime the tests run on, so this walks the inner exceptions looking
        /// for either one.
        /// </summary>
        internal static HttpTransportException Classify(Exception ex)
        {
            for (Exception current = ex; current != null; current = current.InnerException)
            {
                var web = current as WebException;
                if (web != null)
                {
                    switch (web.Status)
                    {
                        case WebExceptionStatus.NameResolutionFailure:
                        case WebExceptionStatus.ConnectFailure:
                        case WebExceptionStatus.ProxyNameResolutionFailure:
                            return new HttpTransportException(true, "network-unreachable", ex);
                        case WebExceptionStatus.Timeout:
                            return new HttpTransportException(false, "network-timeout", ex);
                        case WebExceptionStatus.SecureChannelFailure:
                        case WebExceptionStatus.TrustFailure:
                            return new HttpTransportException(false, "network-tls-failed", ex);
                    }
                }
                var socket = current as SocketException;
                if (socket != null)
                {
                    switch (socket.SocketErrorCode)
                    {
                        case SocketError.HostNotFound:
                        case SocketError.NoData:
                        case SocketError.ConnectionRefused:
                        case SocketError.NetworkUnreachable:
                        case SocketError.HostUnreachable:
                        case SocketError.NetworkDown:
                            return new HttpTransportException(true, "network-unreachable", ex);
                        case SocketError.TimedOut:
                            return new HttpTransportException(false, "network-timeout", ex);
                    }
                }
                if (current is System.Threading.Tasks.TaskCanceledException ||
                    current is OperationCanceledException)
                    return new HttpTransportException(false, "network-timeout", ex);
            }
            if (ex is HttpRequestException || ex is IOException)
                return new HttpTransportException(false, "network-failed", ex);
            return new HttpTransportException(false, "network-failed", ex);
        }
    }

    /// <summary>URL and form encoding, in one place so no call site invents its own.</summary>
    public static class Urls
    {
        public static string Escape(string value)
        {
            return Uri.EscapeDataString(value ?? "");
        }

        /// <summary>Build a query string from alternating name and value. A null value drops the pair.</summary>
        public static string Query(params string[] namesAndValues)
        {
            var sb = new StringBuilder();
            for (int i = 0; i + 1 < namesAndValues.Length; i += 2)
            {
                if (namesAndValues[i + 1] == null) continue;
                sb.Append(sb.Length == 0 ? '?' : '&');
                sb.Append(Escape(namesAndValues[i])).Append('=').Append(Escape(namesAndValues[i + 1]));
            }
            return sb.ToString();
        }

        public static byte[] Form(params string[] namesAndValues)
        {
            var sb = new StringBuilder();
            for (int i = 0; i + 1 < namesAndValues.Length; i += 2)
            {
                if (namesAndValues[i + 1] == null) continue;
                if (sb.Length > 0) sb.Append('&');
                sb.Append(Escape(namesAndValues[i])).Append('=').Append(Escape(namesAndValues[i + 1]));
            }
            return new UTF8Encoding(false).GetBytes(sb.ToString());
        }

        public static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(query)) return result;
            if (query[0] == '?') query = query.Substring(1);
            foreach (string pair in query.Split('&'))
            {
                if (pair.Length == 0) continue;
                int equals = pair.IndexOf('=');
                string name = equals < 0 ? pair : pair.Substring(0, equals);
                string value = equals < 0 ? "" : pair.Substring(equals + 1);
                result[Uri.UnescapeDataString(name.Replace('+', ' '))] =
                    Uri.UnescapeDataString(value.Replace('+', ' '));
            }
            return result;
        }
    }

    /// <summary>
    /// How long to wait before trying a read again.
    ///
    /// Injected rather than hard-coded, so tests can prove the arithmetic
    /// without spending real seconds asleep, and so a later scheduler can hand
    /// the waiting to itself instead. Google's own Retry-After wins over our
    /// guess whenever it sends one; ignoring it is how a throttled application
    /// earns a longer throttle, and this application's quota is shared by
    /// everyone who installed it.
    /// </summary>
    public sealed class RetryPolicy
    {
        /// <summary>Total attempts for a read, first one included.</summary>
        public int MaxReadAttempts = 4;
        /// <summary>Attempts for one resumable chunk, which resumes the same upload session and so is safe to repeat.</summary>
        public int MaxChunkAttempts = 5;
        public TimeSpan FirstDelay = TimeSpan.FromMilliseconds(600);
        /// <summary>A Retry-After longer than this is not worth sleeping through inside a run; the caller reports it instead.</summary>
        public int MaxSleepSeconds = 30;
        public Action<TimeSpan> Sleep = delegate(TimeSpan delay) { Thread.Sleep(delay); };
        public Func<double> RandomUnit = DefaultRandom;
        public Func<DateTime> UtcNow = delegate { return DateTime.UtcNow; };

        private static readonly Random Shared = new Random();
        private static double DefaultRandom() { lock (Shared) return Shared.NextDouble(); }

        /// <summary>Delay before attempt number <paramref name="attempt"/> (1 is the first retry), or null when waiting is not sensible.</summary>
        public TimeSpan? DelayBeforeRetry(int attempt, int? retryAfterSeconds)
        {
            if (retryAfterSeconds.HasValue)
            {
                if (retryAfterSeconds.Value > MaxSleepSeconds) return null;
                // Google said when. Add a little noise on top so a hundred
                // machines throttled together do not all come back together.
                double seconds = Math.Max(0, retryAfterSeconds.Value) + RandomUnit() * 0.5;
                return TimeSpan.FromSeconds(seconds);
            }
            double baseMs = FirstDelay.TotalMilliseconds * Math.Pow(2, Math.Max(0, attempt - 1));
            double jittered = baseMs * (0.5 + RandomUnit());   // half to one and a half times
            return TimeSpan.FromMilliseconds(Math.Min(jittered, MaxSleepSeconds * 1000));
        }

        public bool WaitBeforeRetry(int attempt, int? retryAfterSeconds)
        {
            TimeSpan? delay = DelayBeforeRetry(attempt, retryAfterSeconds);
            if (!delay.HasValue) return false;
            if (delay.Value > TimeSpan.Zero) Sleep(delay.Value);
            return true;
        }
    }

    /// <summary>
    /// What Google said went wrong, read from either error shape it uses: the
    /// Drive one with a reason per error, and the OAuth one with a bare
    /// "invalid_grant". Only the codes travel further. The human-readable
    /// message stays here, because error text from a server is exactly the
    /// sort of thing that ends up in a log with something private inside it.
    /// </summary>
    public sealed class GoogleError
    {
        public int Status;
        public string Reason;       // Drive: rateLimitExceeded, storageQuotaExceeded, ...
        public string OAuthError;   // OAuth: invalid_grant, invalid_client, ...
        public int? RetryAfterSeconds;

        public static GoogleError From(HttpResponseData response, Func<DateTime> utcNow)
        {
            var error = new GoogleError
            {
                Status = response.Status,
                RetryAfterSeconds = ParseRetryAfter(response.Header("Retry-After"), utcNow),
            };
            try
            {
                Dictionary<string, object> obj = Json.ParseObject(response.BodyText);
                object inner;
                var errorObject = obj.TryGetValue("error", out inner)
                    ? inner as Dictionary<string, object> : null;
                if (errorObject != null)
                {
                    object errorsValue;
                    var errors = errorObject.TryGetValue("errors", out errorsValue)
                        ? errorsValue as List<object> : null;
                    if (errors != null && errors.Count > 0)
                        error.Reason = Json.GetString(errors[0] as Dictionary<string, object>, "reason");
                    if (error.Reason == null)
                        error.Reason = Json.GetString(errorObject, "status");
                }
                else
                {
                    error.OAuthError = Json.GetString(obj, "error");
                }
            }
            catch (Exception) { /* an HTML error page from a proxy, say. The status still tells us enough. */ }
            return error;
        }

        public static int? ParseRetryAfter(string value, Func<DateTime> utcNow)
        {
            if (string.IsNullOrEmpty(value)) return null;
            int seconds;
            if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds))
                return Math.Max(0, seconds);
            DateTime when;
            if (DateTime.TryParse(value.Trim(), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when))
            {
                double delta = (when - utcNow().ToUniversalTime()).TotalSeconds;
                return delta <= 0 ? 0 : (int)Math.Ceiling(delta);
            }
            return null;
        }

        /// <summary>Rate limiting, as opposed to a Drive that is simply full. Only the first one improves by waiting.</summary>
        public bool IsRateLimit
        {
            get
            {
                return Status == 429 || Reason == "rateLimitExceeded" ||
                       Reason == "userRateLimitExceeded" || Reason == "quotaExceeded";
            }
        }

        public bool IsRetryableRead
        {
            get
            {
                if (IsRateLimit) return true;
                return Status == 500 || Status == 502 || Status == 503 || Status == 504;
            }
        }

        /// <summary>
        /// One exception the core can act on. <paramref name="notFoundCode"/>
        /// lets the caller say what a 404 meant where it happened, because a
        /// missing revision file and a stale changes token are not the same
        /// news at all.
        /// </summary>
        public RemoteStoreException ToException(string notFoundCode)
        {
            RemoteErrorKind kind;
            string code;
            if (Status == 401 || Reason == "authError")
            {
                kind = RemoteErrorKind.Authentication; code = "auth-token-rejected";
            }
            else if (Reason == "storageQuotaExceeded")
            {
                // The account's Drive is full. Nothing about waiting fixes it,
                // and the interface must not call it a shared-quota slowdown.
                kind = RemoteErrorKind.Quota; code = "drive-storage-full";
            }
            else if (IsRateLimit)
            {
                kind = RemoteErrorKind.Quota;
                code = Reason == "userRateLimitExceeded" ? "quota-user-rate-limit"
                     : Status == 429 ? "quota-too-many-requests" : "quota-rate-limit";
            }
            else if (Reason == "dailyLimitExceeded")
            {
                kind = RemoteErrorKind.Quota; code = "quota-daily-limit";
            }
            else if (Reason == "insufficientPermissions" || Reason == "insufficientFilePermissions" ||
                     Reason == "appNotAuthorizedToFile")
            {
                kind = RemoteErrorKind.Authentication; code = "auth-insufficient-permission";
            }
            else if (Status == 404)
            {
                kind = RemoteErrorKind.CorruptData; code = notFoundCode ?? "drive-file-not-found";
            }
            else if (Status == 403)
            {
                kind = RemoteErrorKind.Transient; code = "drive-forbidden";
            }
            else if (Status >= 500)
            {
                kind = RemoteErrorKind.Transient; code = "google-server-error";
            }
            else if (Status == 400)
            {
                kind = RemoteErrorKind.Transient; code = "google-bad-request";
            }
            else
            {
                kind = RemoteErrorKind.Transient; code = "google-http-" + Status.ToString(CultureInfo.InvariantCulture);
            }
            var ex = new RemoteStoreException(kind, code,
                code + " (HTTP " + Status.ToString(CultureInfo.InvariantCulture) +
                (Reason == null ? "" : ", " + Reason) + ")");
            ex.RetryAfterSeconds = RetryAfterSeconds;
            return ex;
        }
    }
}
