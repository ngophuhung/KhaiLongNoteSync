using System;
using System.Collections.Generic;
using System.Text;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Google;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The hidden folder, and above all the cases where being helpful would be
    /// wrong: a listing that is not whole, a create whose answer was lost, a
    /// parent list that lost its second half, a Drive that is full rather than
    /// throttled.
    /// </summary>
    public static class DriveTests
    {
        public static void Register()
        {
            T.Test("drive: a listing pages to the end and takes its changes position first", Paging);
            T.Test("drive: a listing that loops or repeats a file is refused whole", UntrustworthyListing);
            T.Test("drive: files we cannot attribute are listed, and damaged ones stop their note", UnknownAndDamaged);
            T.Test("drive: four parents spill into a second property, and nothing is truncated", ParentSpill);
            T.Test("drive: an impossible parent count stops before anything is sent", TooManyParents);
            T.Test("drive: a multipart create carries the metadata and the envelope untouched", Multipart);
            T.Test("drive: a create without a checksum asks once more", MissingChecksum);
            T.Test("drive: a create that may have landed is never repeated", AmbiguousCreate);
            T.Test("drive: a 401 on a create refreshes and tries again, because Google acted on neither", Create401);
            T.Test("drive: a large envelope goes up in chunks, and Drive says where to resume", Resumable);
            T.Test("drive: a lost chunk answer is settled by asking the session", ResumableTrouble);
            T.Test("drive: a vanished upload session is a question for the next listing", SessionExpired);
            T.Test("drive: reads back off through throttling and honour Retry-After", ReadRetries);
            T.Test("drive: a long throttle is reported rather than slept through", LongThrottle);
            T.Test("drive: a full Drive is not a shared-quota slowdown", StorageFull);
            T.Test("drive: a stale token refreshes once, and a second 401 is a sign-in problem", Read401);
            T.Test("drive: a download redirect to another host does not carry the token", DownloadRedirect);
            T.Test("drive: a missing revision file is damaged data, not an empty note", Download404);
            T.Test("drive: no network is offline, after the retries", Offline);
            T.Test("drive: the changes feed says whether listing is worth it", Changes);
            T.Test("drive: a refused changes token means list in full, not an error to show", ChangesTokenRefused);
            T.Test("drive: pruning a file another machine already pruned is done", Delete);
            T.Test("drive: a proxy sign-in page is not an empty folder", NotJson);
            T.Test("drive: about, for the diagnostic", About);
            T.Test("drive: two machines sync through the real Drive code", TwoMachines);
            T.Test("drive: an ambiguous upload is recognised in the next listing", AmbiguousUploadSettled);
        }

        private static HttpResponseData StartToken(string token)
        {
            return G.Json(200, new Dictionary<string, object> { { "startPageToken", token } });
        }

        private static bool IsStartToken(HttpRequestData r)
        {
            return r.Url.StartsWith(DriveAppDataStore.ChangesEndpoint + "/startPageToken", StringComparison.Ordinal);
        }

        private static void Paging()
        {
            var f = new GoogleFixture(true);
            var pages = new List<Dictionary<string, object>>();
            for (int page = 0; page < 3; page++)
            {
                var files = new List<object>();
                for (int i = 0; i < 2; i++)
                    files.Add(G.DriveFile("file-" + page + "-" + i, G.Index(1), 100 + i));
                var body = new Dictionary<string, object> { { "files", files } };
                if (page < 2) body["nextPageToken"] = "page-" + (page + 1);
                pages.Add(body);
            }
            int served = 0;
            f.Handler = delegate(HttpRequestData request)
            {
                if (IsStartToken(request)) return StartToken("position-1");
                Dictionary<string, string> q = G.QueryOf(request.Url);
                T.Equal("appDataFolder", q["spaces"], "the hidden folder and nothing else");
                T.True(q["fields"].IndexOf("appProperties", StringComparison.Ordinal) >= 0, "the index");
                T.True(q["fields"].IndexOf("nextPageToken", StringComparison.Ordinal) >= 0, "and the way on");
                T.Equal("Bearer " + G.AccessToken(1), request.Headers["Authorization"], "bearer");
                string token;
                q.TryGetValue("pageToken", out token);
                T.Equal(served == 0 ? null : "page-" + served, token, "each page asks for the next");
                return G.Json(200, pages[served++]);
            };

            RemoteListing listing = f.Drive.ListAll();
            T.Equal(6, listing.Revisions.Count, "every page");
            T.Equal(0, listing.UnknownFiles.Count, "nothing strange");
            T.True(IsStartToken(f.Http.Requests[1]),
                "the changes position is taken before paging, or an upload during it is never announced");
            T.Equal("position-1", f.Settings.LoadChanges().PageToken, "and kept");
            T.Equal(G.AccountId, f.Drive.AccountId, "the core knows whose folder this is");
        }

        private static void UntrustworthyListing()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate(HttpRequestData request)
            {
                if (IsStartToken(request)) return StartToken("p");
                return G.Json(200, new Dictionary<string, object>
                {
                    { "files", new List<object> { G.DriveFile("file-" + Guid.NewGuid(), G.Index(0), 10) } },
                    { "nextPageToken", "the-same-page-forever" },
                });
            };
            T.Equal("drive-pagination-loop", T.Throws<RemoteStoreException>(
                delegate { f.Drive.ListAll(); }, "a token that repeats").Code, "loop");

            var g = new GoogleFixture(true);
            int served = 0;
            g.Handler = delegate(HttpRequestData request)
            {
                if (IsStartToken(request)) return StartToken("p");
                served++;
                var body = new Dictionary<string, object>
                {
                    { "files", new List<object> { G.DriveFile("file-1", G.Index(0), 10) } },
                };
                if (served == 1) body["nextPageToken"] = "page-2";
                return G.Json(200, body);
            };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { g.Drive.ListAll(); }, "the same file twice");
            T.Equal("drive-listing-duplicate-file", ex.Code, "duplicate");
            T.Equal(RemoteErrorKind.Transient, ex.Kind, "a later listing may be sound");
        }

        private static void UnknownAndDamaged()
        {
            var f = new GoogleFixture(true);
            RemoteRevisionIndex healthy = G.Index(2);
            RemoteRevisionIndex halfParents = G.Index(4);
            RemoteRevisionIndex badHash = G.Index(1);
            RemoteRevisionIndex trashed = G.Index(1);

            var files = new List<object> { G.DriveFile("ok", healthy, 10) };

            Dictionary<string, object> half = G.DriveFile("half", halfParents, 10);
            ((Dictionary<string, object>)half["appProperties"]).Remove("p2");
            files.Add(half);

            Dictionary<string, object> hash = G.DriveFile("hash", badHash, 10);
            ((Dictionary<string, object>)hash["appProperties"])["hash"] = "sha256:short";
            files.Add(hash);

            Dictionary<string, object> trash = G.DriveFile("trash", trashed, 10);
            trash["trashed"] = true;
            files.Add(trash);

            files.Add(new Dictionary<string, object>
                { { "id", "stranger" }, { "name", "something-else.bin" }, { "size", "9" } });
            files.Add(new Dictionary<string, object>
            {
                { "id", "future" }, { "name", "x" }, { "size", "9" },
                { "appProperties", new Dictionary<string, object> { { "kl", "9" } } },
            });
            files.Add(new Dictionary<string, object>
            {
                { "id", "noid" }, { "name", "y" }, { "size", "9" },
                { "appProperties", new Dictionary<string, object>
                    { { "kl", "1" }, { "note", "not-an-id" }, { "rev", CoreUtil.NewId() } } },
            });

            f.Handler = delegate(HttpRequestData request)
            {
                return IsStartToken(request) ? StartToken("p")
                    : G.Json(200, new Dictionary<string, object> { { "files", files } });
            };
            RemoteListing listing = f.Drive.ListAll();

            T.Equal(4, listing.Revisions.Count, "everything attributable to a note");
            T.Equal(3, listing.UnknownFiles.Count, "and the rest listed rather than skipped");
            var reasons = new List<string>();
            foreach (RemoteUnknownFile unknown in listing.UnknownFiles) reasons.Add(unknown.ReasonCode);
            T.True(reasons.Contains("unknown-remote-file"), "a stranger");
            T.True(reasons.Contains("remote-index-unsupported-format"), "a future format");
            T.True(reasons.Contains("remote-index-bad-id"), "no sound id");

            var problems = new Dictionary<string, string>();
            foreach (RemoteRevisionIndex entry in listing.Revisions)
                problems[entry.RemoteFileId] = entry.IndexProblemCode;
            T.Equal(null, problems["ok"], "healthy");
            T.Equal("remote-index-parents-incomplete", problems["half"],
                "three of four parents looks finished, which is why the count travels");
            T.Equal("remote-index-bad-hash", problems["hash"], "a hash that is not one");
            T.Equal("remote-file-trashed", problems["trash"], "a hidden folder should not have a trash");

            // And the core acts on it: that note is left alone and goes to
            // review, instead of syncing as if the damaged revision were absent.
            var machine = new Machine("damaged", new FixedListing(listing));
            SyncReport report = machine.Sync();
            bool reviewed = false;
            foreach (ReviewItem item in report.ReviewItems)
                if (item.Code == "remote-index-parents-incomplete" && item.NoteId == halfParents.NoteId)
                    reviewed = true;
            T.True(reviewed, "the damaged revision is a review line naming its note");
            T.False(machine.Has(halfParents.NoteId), "and nothing was pulled for that note");
        }

        private sealed class FixedListing : IRemoteStore
        {
            private readonly RemoteListing _listing;
            public FixedListing(RemoteListing listing) { _listing = listing; }
            public string AccountId { get { return G.AccountId; } }
            public RemoteListing ListAll() { return _listing; }
            public byte[] Download(string id)
            {
                throw new RemoteStoreException(RemoteErrorKind.Transient, "not-in-this-test", "no");
            }
            public RemoteCreateResult CreateRevision(RemoteRevisionIndex i, byte[] e)
            {
                throw new RemoteStoreException(RemoteErrorKind.Transient, "not-in-this-test", "no");
            }
            public void DeleteRevision(string id) { }
        }

        private static void ParentSpill()
        {
            foreach (int count in new[] { 0, 1, 3, 4, 7, 27 })
            {
                RemoteRevisionIndex index = G.Index(count);
                Dictionary<string, object> properties = DriveIndex.ToAppProperties(index);
                foreach (KeyValuePair<string, object> pair in properties)
                {
                    int bytes = new UTF8Encoding(false).GetByteCount(pair.Key) +
                                new UTF8Encoding(false).GetByteCount((string)pair.Value);
                    T.True(bytes <= DriveIndex.MaxPropertyBytes,
                        pair.Key + " is " + bytes + " bytes with " + count + " parents");
                }
                T.Equal(count.ToString(), (string)properties["np"], "the count travels");
                T.Equal(count > 3, properties.ContainsKey("p2"), "a fourth parent spills");
                string unknown;
                RemoteRevisionIndex back = DriveIndex.FromAppProperties("f", 10, properties, false, out unknown);
                T.True(back != null && back.IndexProblemCode == null, "it reads back healthy");
                T.Equal(count, back.ParentRevisionIds.Count, "every parent, in order");
                for (int i = 0; i < count; i++)
                    T.Equal(index.ParentRevisionIds[i], back.ParentRevisionIds[i], "parent " + i);
                T.Equal(index.ContentHash, back.ContentHash, "the hash whole");
                T.Equal(index.Kind, back.Kind, "kind");
                T.Equal(index.Schema, back.Schema, "schema");
            }
        }

        private static void TooManyParents()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate { throw new InvalidOperationException("nothing should be sent"); };
            T.Equal("drive-too-many-parents", T.Throws<RemoteStoreException>(
                delegate { f.Drive.CreateRevision(G.Index(28), T.Utf8("x")); }, "28 parents").Code, "refused");
        }

        private static void Multipart()
        {
            var f = new GoogleFixture(true);
            RemoteRevisionIndex index = G.Index(4);
            // Bytes that are not text at all, including a boundary lookalike and
            // a trailing CRLF, because a note is copied and never interpreted.
            var envelope = new List<byte>(T.Utf8("KLNREV1\n--kln-not-the-boundary\r\n"));
            for (int i = 0; i < 256; i++) envelope.Add((byte)i);
            envelope.Add(13); envelope.Add(10);
            byte[] bytes = envelope.ToArray();

            f.Handler = delegate(HttpRequestData request)
            {
                T.Equal("POST", request.Method, "create");
                T.Equal("multipart", G.QueryOf(request.Url)["uploadType"], "multipart under 5 MB");
                T.True(G.QueryOf(request.Url)["fields"].IndexOf("md5Checksum", StringComparison.Ordinal) >= 0,
                    "the checksum is asked for");
                string name;
                Dictionary<string, object> properties;
                byte[] received = FakeDrive.ReadMultipart(request, out name, out properties);
                T.BytesEqual(bytes, received, "the envelope arrived byte for byte");
                T.Equal(index.RevisionId + ".klnrev", name, "named for its revision");
                var parents = (List<object>)FakeDrive.LastMetadata["parents"];
                T.Equal(1, parents.Count, "one parent folder");
                T.Equal("appDataFolder", (string)parents[0], "the hidden one");
                T.Equal(index.NoteId, (string)properties["note"], "the index rode along");
                T.True(properties.ContainsKey("p2"), "including the fourth parent");
                return G.Json(200, new Dictionary<string, object>
                {
                    { "id", "drive-file-1" },
                    { "md5Checksum", CoreUtil.Md5Hex(bytes) },
                    { "size", bytes.Length.ToString() },
                });
            };
            RemoteCreateResult result = f.Drive.CreateRevision(index, bytes);
            T.Equal("drive-file-1", result.RemoteFileId, "the file");
            T.Equal(CoreUtil.Md5Hex(bytes), result.Md5Checksum, "Drive's word on the bytes");
            T.Equal(1, f.Http.Count(G.IsUpload), "one request, no update anywhere");
        }

        private static void MissingChecksum()
        {
            var f = new GoogleFixture(true);
            byte[] bytes = T.Utf8("envelope");
            f.Handler = delegate(HttpRequestData request)
            {
                if (G.IsUpload(request))
                    return G.Json(200, new Dictionary<string, object> { { "id", "file-1" } });
                T.True(request.Url.IndexOf("/file-1", StringComparison.Ordinal) >= 0, "asks about that file");
                return G.Json(200, new Dictionary<string, object>
                    { { "id", "file-1" }, { "md5Checksum", CoreUtil.Md5Hex(bytes) } });
            };
            T.Equal(CoreUtil.Md5Hex(bytes), f.Drive.CreateRevision(G.Index(0), bytes).Md5Checksum,
                "assuming the bytes arrived is not good enough");
        }

        private static void AmbiguousCreate()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate { return G.DriveError(500, "backendError"); };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Drive.CreateRevision(G.Index(0), T.Utf8("x")); }, "a 500 on a create");
            T.Equal(RemoteErrorKind.Transient, ex.Kind, "the core queues it and lists again");
            T.Equal(1, f.Http.Count(G.IsUpload), "exactly one attempt, because it may have landed");
            T.Equal(0, f.Sleeps.Count, "and no backoff, because there is no retry to back off");

            var g = new GoogleFixture(true);
            g.Handler = delegate { throw new HttpTransportException(false, "network-timeout", null); };
            T.Equal("network-timeout", T.Throws<RemoteStoreException>(
                delegate { g.Drive.CreateRevision(G.Index(0), T.Utf8("x")); }, "a lost answer").Code, "timeout");
            T.Equal(1, g.Http.Count(G.IsUpload), "still one");

            var h = new GoogleFixture(true);
            h.Handler = delegate
            {
                return G.With(G.DriveError(403, "userRateLimitExceeded"), "Retry-After", "12");
            };
            RemoteStoreException quota = T.Throws<RemoteStoreException>(
                delegate { h.Drive.CreateRevision(G.Index(0), T.Utf8("x")); }, "throttled");
            T.Equal(RemoteErrorKind.Quota, quota.Kind, "quota, not a fault of the user's");
            T.Equal(12, quota.RetryAfterSeconds, "with Google's own timing");
            T.Equal(1, h.Http.Count(G.IsUpload), "the queue holds it until the next run");
        }

        private static void Create401()
        {
            var f = new GoogleFixture(true);
            int uploads = 0;
            byte[] bytes = T.Utf8("envelope");
            f.Handler = delegate(HttpRequestData request)
            {
                uploads++;
                if (uploads == 1)
                {
                    T.Equal("Bearer " + G.AccessToken(1), request.Headers["Authorization"], "the stale token");
                    return G.DriveError(401, "authError");
                }
                T.Equal("Bearer " + G.AccessToken(2), request.Headers["Authorization"], "a fresh one");
                return G.Json(200, new Dictionary<string, object>
                    { { "id", "file-1" }, { "md5Checksum", CoreUtil.Md5Hex(bytes) } });
            };
            T.Equal("file-1", f.Drive.CreateRevision(G.Index(0), bytes).RemoteFileId, "it landed on the second");
            T.Equal(2, f.Http.Count(G.IsToken), "one refresh for the 401");
        }

        private static GoogleFixture ResumableFixture()
        {
            return new GoogleFixture(true, null, new DriveOptions
            {
                MultipartLimitBytes = 100,
                ChunkBytes = 64,
            });
        }

        private static void Resumable()
        {
            GoogleFixture f = ResumableFixture();
            var envelope = new byte[200];
            for (int i = 0; i < envelope.Length; i++) envelope[i] = (byte)(i % 251);
            var ranges = new List<string>();
            var received = new List<byte>();
            const string session = "https://www.googleapis.com/upload/drive/v3/files?upload_id=invented-session";

            f.Handler = delegate(HttpRequestData request)
            {
                if (request.Method == "POST")
                {
                    T.Equal("resumable", G.QueryOf(request.Url)["uploadType"], "over the limit");
                    T.Equal("200", request.Headers["X-Upload-Content-Length"], "the whole length up front");
                    T.Equal("application/octet-stream", request.Headers["X-Upload-Content-Type"], "type");
                    Dictionary<string, object> metadata = Json.ParseObject(G.BodyText(request));
                    T.Equal("appDataFolder", (string)((List<object>)metadata["parents"])[0], "hidden folder");
                    return G.With(G.Bytes(200, new byte[0]), "Location", session);
                }
                T.Equal(session, request.Url, "the session Google opened");
                ranges.Add(request.Headers["Content-Range"]);
                received.AddRange(request.Body);
                if (received.Count >= envelope.Length)
                    return G.Json(200, new Dictionary<string, object>
                        { { "id", "big-1" }, { "md5Checksum", CoreUtil.Md5Hex(envelope) } });
                // Keep eight bytes fewer than were sent, once, the way a
                // connection that dropped mid-chunk would.
                int held = ranges.Count == 2 ? received.Count - 8 : received.Count;
                received.RemoveRange(held, received.Count - held);
                return G.With(G.Bytes(308, new byte[0]), "Range", "bytes=0-" + (held - 1));
            };

            RemoteCreateResult result = f.Drive.CreateRevision(G.Index(1), envelope);
            T.Equal("big-1", result.RemoteFileId, "finished");
            T.Equal("bytes 0-63/200", ranges[0], "first chunk");
            T.Equal("bytes 64-127/200", ranges[1], "second");
            T.Equal("bytes 120-183/200", ranges[2], "resumed where Drive said, not where we hoped");
            T.Equal("bytes 184-199/200", ranges[3], "the short last chunk");
            T.BytesEqual(envelope, received.ToArray(), "every byte, once");
            T.Equal(1, f.Http.Count(delegate(HttpRequestData r) { return r.Method == "POST" && G.IsUpload(r); }),
                "one session, because a second session is a second file");
        }

        private static void ResumableTrouble()
        {
            GoogleFixture f = ResumableFixture();
            var envelope = new byte[150];
            const string session = "https://www.googleapis.com/upload/drive/v3/files?upload_id=invented";
            int puts = 0;
            f.Handler = delegate(HttpRequestData request)
            {
                if (request.Method == "POST") return G.With(G.Bytes(200, new byte[0]), "Location", session);
                puts++;
                string range = request.Headers["Content-Range"];
                if (puts == 1) return G.With(G.Bytes(308, new byte[0]), "Range", "bytes=0-63");
                if (puts == 2) throw new HttpTransportException(false, "network-timeout", null);
                if (puts == 3)
                {
                    T.Equal("bytes */150", range, "asking the session how much it holds");
                    T.Equal(0, request.Body.Length, "with no body");
                    return G.With(G.Bytes(308, new byte[0]), "Range", "bytes=0-99");
                }
                T.Equal("bytes 100-149/150", range, "the chunk that was in flight partly arrived");
                return G.Json(200, new Dictionary<string, object>
                    { { "id", "big-2" }, { "md5Checksum", CoreUtil.Md5Hex(envelope) } });
            };
            T.Equal("big-2", f.Drive.CreateRevision(G.Index(0), envelope).RemoteFileId,
                "a flaky network costs a chunk, not the note");
            T.True(f.Sleeps.Count >= 1, "and it backed off first");
        }

        private static void SessionExpired()
        {
            GoogleFixture f = ResumableFixture();
            f.Handler = delegate(HttpRequestData request)
            {
                return request.Method == "POST"
                    ? G.With(G.Bytes(200, new byte[0]), "Location",
                        "https://www.googleapis.com/upload/drive/v3/files?upload_id=gone")
                    : G.DriveError(404, "notFound");
            };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Drive.CreateRevision(G.Index(0), new byte[200]); }, "the session is gone");
            T.Equal("drive-upload-session-expired", ex.Code, "named");
            T.Equal(RemoteErrorKind.Transient, ex.Kind,
                "transient, so the core lists before it believes anything");
        }

        private static void ReadRetries()
        {
            var f = new GoogleFixture(true);
            int attempts = 0;
            f.Handler = delegate(HttpRequestData request)
            {
                if (IsStartToken(request)) return StartToken("p");
                attempts++;
                if (attempts == 1) return G.With(G.DriveError(429, "rateLimitExceeded"), "Retry-After", "3");
                if (attempts == 2) return G.DriveError(503, "backendError");
                if (attempts == 3) throw new HttpTransportException(false, "network-failed", null);
                return G.Json(200, new Dictionary<string, object> { { "files", new List<object>() } });
            };
            T.Equal(0, f.Drive.ListAll().Revisions.Count, "it got there in the end");
            T.Equal(4, attempts, "four attempts for a read");
            T.Equal(3, f.Sleeps.Count, "waiting between them");
            T.True(f.Sleeps[0] >= TimeSpan.FromSeconds(3),
                "Retry-After wins over our guess: " + f.Sleeps[0]);
            T.True(f.Sleeps[2] > f.Sleeps[1], "and the guess grows");
        }

        private static void LongThrottle()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate(HttpRequestData request)
            {
                return IsStartToken(request) ? StartToken("p")
                    : G.With(G.DriveError(403, "rateLimitExceeded"), "Retry-After", "600");
            };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Drive.ListAll(); }, "the shared quota, at a busy moment");
            T.Equal(RemoteErrorKind.Quota, ex.Kind, "quota");
            T.Equal("quota-rate-limit", ex.Code, "code");
            T.Equal(600, ex.RetryAfterSeconds, "the scheduler gets the number");
            T.Equal(0, f.Sleeps.Count, "nobody sleeps for ten minutes inside a sync run");
        }

        private static void StorageFull()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate { return G.DriveError(403, "storageQuotaExceeded"); };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Drive.CreateRevision(G.Index(0), T.Utf8("x")); }, "the account is full");
            T.Equal("drive-storage-full", ex.Code,
                "waiting will not fix this, and the interface must not say it will");
            T.Equal(1, f.Http.Count(G.IsUpload), "not retried");
        }

        private static void Read401()
        {
            var f = new GoogleFixture(true);
            int lists = 0;
            f.Handler = delegate(HttpRequestData request)
            {
                if (IsStartToken(request)) return StartToken("p");
                lists++;
                return lists == 1 ? G.DriveError(401, "authError")
                    : G.Json(200, new Dictionary<string, object> { { "files", new List<object>() } });
            };
            f.Drive.ListAll();
            T.Equal(2, lists, "refreshed and read again");

            var g = new GoogleFixture(true);
            g.Handler = delegate(HttpRequestData request)
            {
                return IsStartToken(request) ? StartToken("p") : G.DriveError(401, "authError");
            };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { g.Drive.ListAll(); }, "401 under a fresh token too");
            T.Equal(RemoteErrorKind.Authentication, ex.Kind, "a person is needed");
            T.Equal("auth-token-rejected", ex.Code, "code");
        }

        private static void DownloadRedirect()
        {
            var f = new GoogleFixture(true);
            byte[] envelope = T.Utf8("the envelope");
            f.Handler = delegate(HttpRequestData request)
            {
                if (request.Url.StartsWith(DriveAppDataStore.FilesEndpoint, StringComparison.Ordinal))
                {
                    T.Equal("media", G.QueryOf(request.Url)["alt"], "the bytes, not metadata");
                    return G.With(G.Bytes(302, new byte[0]), "Location",
                        "https://storage.example.invalid/download?sig=invented");
                }
                T.False(request.Headers.ContainsKey("Authorization"),
                    "a bearer token does not go to whatever host a response names");
                return G.Bytes(200, envelope);
            };
            T.BytesEqual(envelope, f.Drive.Download("file-1"), "the envelope whole");
        }

        private static void Download404()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate { return G.DriveError(404, "notFound"); };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Drive.Download("gone"); }, "listed, then gone");
            T.Equal(RemoteErrorKind.CorruptData, ex.Kind, "the store is not what it claimed");
            T.Equal("drive-file-not-found", ex.Code, "code");
        }

        private static void Offline()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate { throw new HttpTransportException(true, "network-unreachable", null); };
            RemoteStoreException ex = T.Throws<RemoteStoreException>(
                delegate { f.Drive.ListAll(); }, "no network at all");
            T.Equal(RemoteErrorKind.Offline, ex.Kind,
                "offline, which the core reads as queue and wait — never as deleted");
            T.Equal("network-unreachable", ex.Code, "code");
        }

        private static void Changes()
        {
            var f = new GoogleFixture(true);
            var drive = new FakeDrive();
            f.Handler = drive.Handle;
            T.Equal(DriveChangeState.NeedFullListing, f.Drive.CheckForChanges(),
                "no position yet, so there is nothing to compare against");

            f.Drive.ListAll();
            T.Equal(DriveChangeState.Unchanged, f.Drive.CheckForChanges(), "quiet");
            T.Equal("0", f.Settings.LoadChanges().PageToken, "the fresh position is kept");

            drive.Version = 7;   // another machine uploaded something
            T.Equal(DriveChangeState.Changed, f.Drive.CheckForChanges(), "worth listing");
            HttpRequestData request = f.Http.Last(delegate(HttpRequestData r)
                { return r.Url.StartsWith(DriveAppDataStore.ChangesEndpoint + "?", StringComparison.Ordinal); });
            T.Equal("appDataFolder", G.QueryOf(request.Url)["spaces"], "only our folder's changes");
            T.Equal("true", G.QueryOf(request.Url)["includeRemoved"], "removals count too");

            // A position belonging to somebody else means nothing here.
            f.Settings.SaveChanges(new StoredChangesState
                { PageToken = "7", AccountId = "somebody-else", ClientFingerprint = f.Client.Fingerprint });
            T.Equal(DriveChangeState.NeedFullListing, f.Drive.CheckForChanges(), "another account's position");
        }

        private static void ChangesTokenRefused()
        {
            foreach (int status in new[] { 400, 404, 410 })
            {
                var f = new GoogleFixture(true);
                f.Settings.SaveChanges(new StoredChangesState
                {
                    PageToken = "stale",
                    AccountId = G.AccountId,
                    ClientFingerprint = f.Client.Fingerprint,
                });
                f.Handler = delegate { return G.DriveError(status, "badRequest"); };
                T.Equal(DriveChangeState.NeedFullListing, f.Drive.CheckForChanges(),
                    "HTTP " + status + " is ordinary, not an error to show anybody");
                T.True(f.Settings.LoadChanges() == null, "the stale position is dropped");
            }
        }

        private static void Delete()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate(HttpRequestData request)
            {
                T.Equal("DELETE", request.Method, "delete");
                return G.DriveError(404, "notFound");
            };
            f.Drive.DeleteRevision("already-gone");   // must not throw

            var g = new GoogleFixture(true);
            g.Handler = delegate { return G.DriveError(403, "insufficientPermissions"); };
            RemoteStoreException denied = T.Throws<RemoteStoreException>(
                delegate { g.Drive.DeleteRevision("x"); }, "permission withdrawn");
            T.Equal("auth-insufficient-permission", denied.Code,
                "403 insufficientPermissions becomes the tick-box message, not a raw code");
            T.Equal(RemoteErrorKind.Authentication, denied.Kind, "signing in again is the fix");
            T.True(GoogleOAuth.IsDrivePermissionProblem(denied.Code),
                "the panel offers sign-in again for this code");
        }

        private static void NotJson()
        {
            var f = new GoogleFixture(true);
            f.Handler = delegate(HttpRequestData request)
            {
                return IsStartToken(request) ? StartToken("p")
                    : G.Text(200, "<html><title>Sign in to the proxy</title></html>", "text/html");
            };
            T.Equal("drive-list-unreadable", T.Throws<RemoteStoreException>(
                delegate { f.Drive.ListAll(); }, "a work proxy answering in Google's place").Code,
                "unreadable, never an empty folder");
        }

        private static void About()
        {
            var f = new GoogleFixture(true);
            f.Handler = new FakeDrive().Handle;
            DriveAbout about = f.Drive.GetAbout();
            T.Equal(G.Email, about.Email, "the account");
            T.Equal(16106127360L, about.LimitBytes, "limit");
            T.Equal(1234567L, about.UsageBytes, "usage");
        }

        /// <summary>
        /// The one that matters most: the core's two machines, syncing through
        /// the real Drive layer and a hidden folder that pages two files at a
        /// time. Vietnamese with its diacritics, CRLF, and a byte order mark all
        /// have to survive, because a round trip that normalises any of them
        /// manufactures ghost conflicts forever.
        /// </summary>
        private static void TwoMachines()
        {
            var drive = new FakeDrive();
            var a = new GoogleFixture(true); a.Handler = drive.Handle;
            var b = new GoogleFixture(true); b.Handler = drive.Handle;
            var first = new Machine("machine-a", a.Drive);
            var second = new Machine("machine-b", b.Drive);

            var content = new List<byte> { 0xEF, 0xBB, 0xBF };
            content.AddRange(T.Utf8("Đồng bộ ghi chú\r\nđường dẫn, mốc thử\r\n"));
            NoteState note = first.CreateBytes(content.ToArray(), "Ghi chú đầu");
            NoteState other = first.Create("ghi chú thứ hai");
            NoteState third = first.Create("ghi chú thứ ba");

            SyncReport pushed = first.Sync();
            T.Equal(Codes.RunCompleted, pushed.Status, "the first run completed");
            T.Equal(3, pushed.Pushed, "three notes up");
            T.Equal(3, drive.Files.Count, "three immutable files");
            T.Equal(DriveChangeState.NeedFullListing, b.Drive.CheckForChanges(),
                "the second machine has no position yet, so it lists in full");

            SyncReport pulled = second.Sync();
            T.Equal(3, pulled.Pulled, "three notes down, over two pages of listing");
            T.BytesEqual(content.ToArray(), second.Content(note.NoteId),
                "BOM, CRLF and diacritics exactly as they were");
            T.Equal("ghi chú thứ hai", second.NoteText(other.NoteId), "the second note");
            T.Equal(DriveChangeState.Unchanged, b.Drive.CheckForChanges(), "quiet after a full listing");

            second.Edit(note.NoteId, "sửa ở máy thứ hai\r\n");
            T.Equal(1, second.Sync().Pushed, "the edit goes up as a new revision");
            T.Equal(4, drive.Files.Count, "nothing was updated in place");
            T.Equal(DriveChangeState.Changed, a.Drive.CheckForChanges(), "the first machine hears about it");
            T.Equal(1, first.Sync().Pulled, "and pulls it");
            T.Equal("sửa ở máy thứ hai\r\n", first.NoteText(note.NoteId), "the edit arrived");

            // Both edit the same note without seeing each other. Two heads, a
            // visible conflict, and neither version lost — through Drive.
            first.Edit(third.NoteId, "bản của máy một");
            second.Edit(third.NoteId, "bản của máy hai");
            first.Sync();
            SyncReport conflicted = second.Sync();
            T.True(conflicted.Conflicts >= 1 || second.State(third.NoteId).SyncState == Codes.StateConflict,
                "a conflict a person can see, not a winner picked by a clock");
            T.Equal("bản của máy hai", second.NoteText(third.NoteId), "its own version is still in the tab");
        }

        private static void AmbiguousUploadSettled()
        {
            var drive = new FakeDrive();
            var f = new GoogleFixture(true);
            bool loseTheAnswer = true;
            f.Handler = delegate(HttpRequestData request)
            {
                HttpResponseData response = drive.Handle(request);
                if (loseTheAnswer && G.IsUpload(request))
                {
                    loseTheAnswer = false;
                    // The file is in the folder. Only the answer is missing,
                    // which is precisely what a dropped connection looks like.
                    throw new HttpTransportException(false, "network-timeout", null);
                }
                return response;
            };
            var machine = new Machine("ambiguous", f.Drive);
            NoteState note = machine.Create("ghi chú có lần tải lên mơ hồ");
            machine.Sync();
            T.Equal(1, drive.Files.Count, "it landed");
            T.True(machine.Local.HasQueued(note.NoteId), "and the queue still holds it, honestly");

            SyncReport second = machine.Sync();
            T.Equal(1, drive.Files.Count,
                "the core recognised its own revision id in the listing instead of uploading a twin");
            T.False(machine.Local.HasQueued(note.NoteId), "the queue is settled");
            T.Equal(Codes.RunCompleted, second.Status, "and the run is clean");
        }
    }
}
