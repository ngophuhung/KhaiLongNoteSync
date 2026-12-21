using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Google
{
    /// <summary>
    /// The little loopback listener Google comes back to, alive for one sign-in
    /// attempt and not a minute longer.
    ///
    /// It binds 127.0.0.1 on port zero, which asks the operating system for a
    /// free ephemeral port. That is better than picking a random number and
    /// hoping: there is no port to be busy, nothing to configure, and no
    /// well-known address for another program to squat on. Google accepts any
    /// port on the loopback interface for a desktop client, which is the whole
    /// reason this flow needs no redirect address registered anywhere.
    ///
    /// A raw socket rather than HttpListener, on purpose. HttpListener on
    /// Windows goes through HTTP.sys, where a standard user can run into URL
    /// reservations and firewall prompts for the privilege of hearing one
    /// request from their own browser. One request line and one small page do
    /// not need that machinery.
    ///
    /// The listener reads a request line and headers, capped, and answers with
    /// a page that reflects nothing from the request. The code in that request
    /// line never reaches a log, an exception message or the page itself.
    /// </summary>
    public sealed class LoopbackReceiver : IDisposable
    {
        private TcpListener _listener;
        private TcpClient _pending;

        public int Port { get; private set; }
        public string RedirectUri { get; private set; }

        private LoopbackReceiver() { }

        public static LoopbackReceiver Start()
        {
            Exception last = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    var receiver = new LoopbackReceiver { _listener = listener };
                    receiver.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    receiver.RedirectUri = "http://127.0.0.1:" + receiver.Port + "/";
                    return receiver;
                }
                catch (SocketException ex)
                {
                    last = ex;
                    Thread.Sleep(50);
                }
            }
            throw new RemoteStoreException(RemoteErrorKind.Transient, "auth-loopback-unavailable",
                "The plugin could not open a loopback port to hear Google's answer.", last);
        }

        /// <summary>
        /// Wait for Google's redirect and return its query string, holding the
        /// connection open so the caller can answer with a page that tells the
        /// truth about how the sign-in went. Requests that are not the
        /// redirect — a favicon, a browser prefetch, something else on the
        /// machine poking at the port — get a 404 and the wait continues.
        /// </summary>
        public string WaitForCallbackQuery(TimeSpan timeout, Func<bool> cancelled)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                if (cancelled != null && cancelled())
                    throw new RemoteStoreException(RemoteErrorKind.Authentication, "auth-sign-in-cancelled",
                        "The sign-in was cancelled.");
                if (DateTime.UtcNow > deadline)
                    throw new RemoteStoreException(RemoteErrorKind.Authentication, "auth-sign-in-timed-out",
                        "Google did not come back in time.");
                if (!_listener.Pending())
                {
                    Thread.Sleep(80);
                    continue;
                }

                TcpClient client = _listener.AcceptTcpClient();
                string query;
                try
                {
                    query = ReadRequestQuery(client);
                }
                catch (Exception)
                {
                    CloseQuietly(client);
                    continue;
                }
                if (query == null)
                {
                    Respond(client, 404, "Not found.", "text/plain; charset=utf-8");
                    CloseQuietly(client);
                    continue;
                }
                _pending = client;
                return query;
            }
        }

        /// <summary>Answer the browser and let the connection go. Bilingual, because we do not know which language that browser is in.</summary>
        public void Complete(bool success)
        {
            if (_pending == null) return;
            try { Respond(_pending, success ? 200 : 400, Page(success), "text/html; charset=utf-8"); }
            catch (Exception) { /* the browser went away; the sign-in itself already happened */ }
            finally
            {
                CloseQuietly(_pending);
                _pending = null;
            }
        }

        internal static string Page(bool success)
        {
            string title = success ? "You're signed in · Đã đăng nhập xong"
                                   : "Sign-in didn't finish · Đăng nhập chưa xong";
            string english = success
                ? "Google has signed Khai Long Note Sync in on this machine. You can close this tab and go back to Notepad++, where the plugin will tell you which account it is using."
                : "The sign-in didn't finish, and the plugin hasn't stored anything. Go back to Notepad++ — it will say what happened and what to try next.";
            string vietnamese = success
                ? "Google đã đăng nhập cho Khai Long Note Sync trên máy này. Bạn đóng thẻ này được rồi, quay lại Notepad++ nhé: plugin sẽ báo rõ nó đang dùng tài khoản nào."
                : "Việc đăng nhập chưa xong, và plugin chưa lưu gì cả. Bạn quay lại Notepad++ nhé: plugin sẽ nói rõ chuyện gì đã xảy ra và nên thử gì tiếp theo.";
            return "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">" +
                   "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
                   "<meta name=\"referrer\" content=\"no-referrer\">" +
                   "<title>Khai Long Note Sync</title><style>" +
                   "body{font-family:Segoe UI,system-ui,sans-serif;margin:0;padding:3rem 1.5rem;" +
                   "line-height:1.6;color:#1c1c1c;background:#fafafa}" +
                   "main{max-width:34rem;margin:0 auto}h1{font-size:1.4rem;font-weight:600}" +
                   "p{margin:1rem 0}hr{border:0;border-top:1px solid #ddd;margin:1.5rem 0}" +
                   "@media(prefers-color-scheme:dark){body{color:#ececec;background:#1b1b1b}hr{border-color:#3a3a3a}}" +
                   "</style></head><body><main><h1>" + title + "</h1><p>" + english +
                   "</p><hr><p lang=\"vi\">" + vietnamese + "</p></main></body></html>";
        }

        /// <summary>
        /// The query of a GET that carries a code or an error, or null for
        /// anything else. Reads up to the blank line and no further, with a
        /// ceiling, because this socket is reachable by every program on the
        /// machine while it is open.
        /// </summary>
        private static string ReadRequestQuery(TcpClient client)
        {
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 5000;
            NetworkStream stream = client.GetStream();
            var buffer = new byte[16384];
            int total = 0;
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer, total, buffer.Length - total);
                if (read <= 0) break;
                total += read;
                string soFar = Encoding.ASCII.GetString(buffer, 0, total);
                if (soFar.IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0 ||
                    soFar.IndexOf("\n\n", StringComparison.Ordinal) >= 0) break;
            }
            if (total == 0) return null;
            string head = Encoding.ASCII.GetString(buffer, 0, total);
            int lineEnd = head.IndexOf('\n');
            string requestLine = (lineEnd < 0 ? head : head.Substring(0, lineEnd)).Trim();
            string[] parts = requestLine.Split(' ');
            if (parts.Length < 2 || parts[0] != "GET") return null;
            int question = parts[1].IndexOf('?');
            if (question < 0) return null;
            string path = parts[1].Substring(0, question);
            if (path != "/" && path.Length != 0) return null;
            string query = parts[1].Substring(question + 1);
            // The redirect carries a code or an error. Anything else is not it.
            if (query.IndexOf("code=", StringComparison.Ordinal) < 0 &&
                query.IndexOf("error=", StringComparison.Ordinal) < 0) return null;
            return query;
        }

        private static void Respond(TcpClient client, int status, string body, string contentType)
        {
            byte[] payload = new UTF8Encoding(false).GetBytes(body);
            string reason = status == 200 ? "OK" : status == 404 ? "Not Found" : "Bad Request";
            string head = "HTTP/1.1 " + status + " " + reason + "\r\n" +
                          "Content-Type: " + contentType + "\r\n" +
                          "Content-Length: " + payload.Length + "\r\n" +
                          "Cache-Control: no-store\r\n" +
                          "Referrer-Policy: no-referrer\r\n" +
                          "Connection: close\r\n\r\n";
            NetworkStream stream = client.GetStream();
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        private static void CloseQuietly(TcpClient client)
        {
            try { if (client != null) client.Close(); } catch (Exception) { }
        }

        public void Dispose()
        {
            CloseQuietly(_pending);
            _pending = null;
            try { if (_listener != null) _listener.Stop(); } catch (Exception) { }
            _listener = null;
        }
    }

    /// <summary>
    /// One sign-in attempt, end to end, with the browser handed in as a
    /// delegate. That seam is what lets a test run the whole flow against a
    /// fake Google and a real loopback socket, by playing the browser's part
    /// itself, and it keeps every Windows shell detail in the interface layer.
    /// </summary>
    public sealed class GoogleSignIn
    {
        private readonly GoogleAuthClient _auth;
        public TimeSpan Timeout = TimeSpan.FromMinutes(5);

        public GoogleSignIn(GoogleAuthClient auth) { _auth = auth; }

        /// <param name="openBrowser">Opens a URL in the system browser.</param>
        /// <param name="cancelled">Polled while waiting, so the progress dialog's Cancel button means something.</param>
        public GoogleAccountInfo Run(GoogleSession session, Action<string> openBrowser, Func<bool> cancelled)
        {
            if (session.Client == null)
                throw new RemoteStoreException(RemoteErrorKind.Authentication, "client-id-missing",
                    "This build has no Google application identity.");
            string verifier = Pkce.NewVerifier();
            string state = Pkce.NewState();
            using (LoopbackReceiver receiver = LoopbackReceiver.Start())
            {
                string url = GoogleOAuth.BuildAuthorizationUrl(session.Client, receiver.RedirectUri,
                    state, Pkce.ChallengeS256(verifier));
                openBrowser(url);

                string query = receiver.WaitForCallbackQuery(Timeout, cancelled);
                string code;
                try
                {
                    code = GoogleOAuth.CodeFromCallback(query, state);
                }
                catch (RemoteStoreException)
                {
                    receiver.Complete(false);
                    throw;
                }
                if (cancelled != null && cancelled())
                {
                    receiver.Complete(false);
                    throw new RemoteStoreException(RemoteErrorKind.Authentication, "auth-sign-in-cancelled",
                        "The sign-in was cancelled.");
                }

                TokenResponse token;
                GoogleAccountInfo info;
                try
                {
                    token = _auth.ExchangeCode(session.Client, code, receiver.RedirectUri, verifier);
                    info = _auth.GetUserInfo(token.AccessToken);
                }
                catch (RemoteStoreException)
                {
                    // The browser is still sitting there. Tell it the truth
                    // rather than leaving a spinner over a dead socket.
                    receiver.Complete(false);
                    throw;
                }
                session.AdoptSignIn(token, info);
                receiver.Complete(true);
                return info;
            }
        }
    }
}
