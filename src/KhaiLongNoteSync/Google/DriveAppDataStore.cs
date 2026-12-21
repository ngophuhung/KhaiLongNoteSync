using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Google
{
    /// <summary>What a changes check concluded. The feed only ever says whether a full listing is worth doing.</summary>
    public enum DriveChangeState
    {
        Unchanged,
        Changed,
        /// <summary>No position, or Google refused the one we had. List the folder in full and take a fresh one.</summary>
        NeedFullListing,
    }

    public sealed class DriveAbout
    {
        public string Email;
        public string DisplayName;
        public long? LimitBytes;
        public long? UsageBytes;
    }

    public sealed class DriveOptions
    {
        /// <summary>Google's own recommendation: multipart up to 5 MB, resumable above it.</summary>
        public int MultipartLimitBytes = 5 * 1024 * 1024;
        /// <summary>Must be a multiple of 256 KB for every chunk but the last.</summary>
        public int ChunkBytes = 8 * 1024 * 1024;
        public int PageSize = 1000;
    }

    /// <summary>
    /// The revision index as Drive appProperties, and back.
    ///
    /// Drive allows 124 bytes for a custom property's key and value together,
    /// which is the constraint that shapes this. A revision id is 32 hex
    /// characters, so three parents fit in one property and a fourth does not.
    /// Parents therefore spill into p2, p3 and so on, and the count travels
    /// separately in <c>np</c>. That count is not decoration: without it, a
    /// listing that lost p2 would read as a perfectly healthy three-parent
    /// merge, and a settled conflict would come back as two heads on every
    /// machine. Truncating is never an option anywhere in here — a property
    /// that will not fit is an error before anything is sent.
    /// </summary>
    public static class DriveIndex
    {
        public const string FormatVersion = "1";
        public const int MaxPropertyBytes = 124;
        private const int ParentsPerProperty = 3;
        /// <summary>27 parents. A merge with more heads than that is not a note, it is a bug, and it should stop here.</summary>
        private const int MaxParentProperties = 9;

        public static Dictionary<string, object> ToAppProperties(RemoteRevisionIndex index)
        {
            var parents = index.ParentRevisionIds ?? new List<string>();
            if (parents.Count > ParentsPerProperty * MaxParentProperties)
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, "drive-too-many-parents",
                    "A revision with " + parents.Count + " parents will not fit in a Drive index.");
            var properties = new Dictionary<string, object>
            {
                { "kl", FormatVersion },
                { "note", index.NoteId },
                { "rev", index.RevisionId },
                { "kind", index.Kind },
                { "schema", index.Schema.ToString(CultureInfo.InvariantCulture) },
                { "hash", index.ContentHash },
                { "np", parents.Count.ToString(CultureInfo.InvariantCulture) },
            };
            if (!string.IsNullOrEmpty(index.ModifiedAtUtc)) properties["modified"] = index.ModifiedAtUtc;
            for (int i = 0; i * ParentsPerProperty < parents.Count; i++)
            {
                var slice = new List<string>();
                for (int j = i * ParentsPerProperty;
                     j < parents.Count && j < (i + 1) * ParentsPerProperty; j++)
                    slice.Add(parents[j]);
                properties["p" + (i + 1).ToString(CultureInfo.InvariantCulture)] =
                    string.Join(",", slice.ToArray());
            }
            foreach (KeyValuePair<string, object> pair in properties)
            {
                int bytes = new UTF8Encoding(false).GetByteCount(pair.Key) +
                            new UTF8Encoding(false).GetByteCount((string)pair.Value ?? "");
                if (bytes > MaxPropertyBytes)
                    throw new RemoteStoreException(RemoteErrorKind.CorruptData,
                        "drive-index-property-too-large",
                        "The Drive index property " + pair.Key + " needs " + bytes +
                        " bytes and Drive allows " + MaxPropertyBytes + ".");
            }
            return properties;
        }

        /// <summary>
        /// Read one file's properties. Returns an entry whenever the note and
        /// revision ids are sound, carrying a problem code if the rest is not,
        /// because the core can then leave that whole note alone. A file we
        /// cannot even attribute to a note returns null and becomes an unknown
        /// file, which is a review line and never a deletion.
        /// </summary>
        public static RemoteRevisionIndex FromAppProperties(string remoteFileId, long size,
            Dictionary<string, object> properties, bool trashed, out string unknownReason)
        {
            unknownReason = null;
            if (properties == null || Json.GetString(properties, "kl") == null)
            {
                unknownReason = "unknown-remote-file";
                return null;
            }
            if (Json.GetString(properties, "kl") != FormatVersion)
            {
                unknownReason = "remote-index-unsupported-format";
                return null;
            }
            string noteId = Json.GetString(properties, "note");
            string revisionId = Json.GetString(properties, "rev");
            if (!CoreUtil.IsId(noteId) || !CoreUtil.IsId(revisionId))
            {
                unknownReason = "remote-index-bad-id";
                return null;
            }

            var entry = new RemoteRevisionIndex
            {
                RemoteFileId = remoteFileId,
                NoteId = noteId,
                RevisionId = revisionId,
                Kind = Json.GetString(properties, "kind"),
                ContentHash = Json.GetString(properties, "hash"),
                Size = size,
                ModifiedAtUtc = Json.GetString(properties, "modified"),
            };
            int schema;
            entry.Schema = int.TryParse(Json.GetString(properties, "schema"),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out schema) ? schema : 0;

            int declaredParents;
            bool haveCount = int.TryParse(Json.GetString(properties, "np"),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out declaredParents);
            var parents = new List<string>();
            for (int i = 1; i <= MaxParentProperties + 1; i++)
            {
                string slice = Json.GetString(properties, "p" + i.ToString(CultureInfo.InvariantCulture));
                if (string.IsNullOrEmpty(slice)) continue;
                foreach (string id in slice.Split(','))
                    if (id.Length > 0) parents.Add(id);
            }
            entry.ParentRevisionIds = parents;

            if (trashed)
                entry.IndexProblemCode = "remote-file-trashed";
            else if (!haveCount || declaredParents < 0)
                entry.IndexProblemCode = "remote-index-parents-undeclared";
            else if (parents.Count != declaredParents)
                // Half a parent list is worse than none, because it looks
                // finished. The note waits for a human.
                entry.IndexProblemCode = "remote-index-parents-incomplete";
            else if (!LooksLikeContentHash(entry.ContentHash))
                entry.IndexProblemCode = "remote-index-bad-hash";
            else if (size < 0)
                entry.IndexProblemCode = "remote-index-missing-size";
            // A newer schema, an unknown kind and a malformed parent id are
            // left for the core, which already names those precisely and
            // taints the note for them.
            return entry;
        }

        private static bool LooksLikeContentHash(string hash)
        {
            if (string.IsNullOrEmpty(hash) || !hash.StartsWith("sha256:", StringComparison.Ordinal) ||
                hash.Length != 7 + 64) return false;
            for (int i = 7; i < hash.Length; i++)
            {
                char c = hash[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Google Drive's hidden application folder, as the core's remote store.
    ///
    /// The folder is the whole point of the narrow permission: the plugin can
    /// reach <c>appDataFolder</c> and nothing else in anybody's Drive. It also
    /// has no trash underneath it, so a delete here is final — which is why
    /// deleting a note is a tombstone revision in the core, and the only
    /// caller of <see cref="DeleteRevision"/> is pruning.
    ///
    /// Nothing here ever updates a file. Drive v3 offers no conditional write,
    /// so an update would be a race two machines could lose quietly; creating
    /// an immutable file per revision removes the window instead of narrowing
    /// it, and two machines writing in the same second produce two files and a
    /// visible conflict.
    ///
    /// Retries follow from that. A read can be repeated freely, so reads back
    /// off through throttling, server errors and a flaky network, honouring
    /// Retry-After. A create cannot: a timeout or a 500 may mean the file
    /// landed and only the answer was lost, and repeating it would leave a
    /// duplicate nobody asked for. Those come back as Transient, and the core
    /// recognises its own pre-allocated revision id in the next listing. The
    /// two exceptions are requests Google plainly did not act on — a 401,
    /// which is refused before anything happens, and a resumable chunk, which
    /// resumes the same upload session rather than starting another file.
    /// </summary>
    public sealed class DriveAppDataStore : IRemoteStore
    {
        public const string FilesEndpoint = "https://www.googleapis.com/drive/v3/files";
        public const string UploadEndpoint = "https://www.googleapis.com/upload/drive/v3/files";
        public const string ChangesEndpoint = "https://www.googleapis.com/drive/v3/changes";
        public const string AboutEndpoint = "https://www.googleapis.com/drive/v3/about";
        private const string FileFields =
            "id,name,size,md5Checksum,modifiedTime,trashed,mimeType,appProperties";

        private readonly GoogleSession _session;
        private readonly GoogleSettingsStore _settings;
        private readonly IHttpTransport _transport;
        private readonly RetryPolicy _retry;
        private readonly DriveOptions _options;

        public DriveAppDataStore(GoogleSession session, GoogleSettingsStore settings,
            IHttpTransport transport, RetryPolicy retry, DriveOptions options)
        {
            _session = session;
            _settings = settings;
            _transport = transport;
            _retry = retry ?? new RetryPolicy();
            _options = options ?? new DriveOptions();
        }

        public string AccountId { get { return _session.AccountId; } }

        // ------------------------------------------------------------------
        // Listing
        // ------------------------------------------------------------------

        /// <summary>
        /// The whole hidden folder, or an exception. Half a listing returned
        /// as if it were whole is how sync software deletes things, so a page
        /// that will not load, a token that repeats and a file that appears
        /// twice all stop the run rather than being smoothed over.
        /// </summary>
        public RemoteListing ListAll()
        {
            // The changes position is taken before the listing, not after it.
            // Taken after, anything another machine uploaded while we were
            // paging would fall between the listing and the position and never
            // be announced at all. A failure here does not cost the listing,
            // which is the thing that actually matters; it costs the shortcut.
            string startToken = null;
            try { startToken = GetStartPageToken(); }
            catch (RemoteStoreException) { startToken = null; }

            var listing = new RemoteListing();
            var seenFileIds = new HashSet<string>(StringComparer.Ordinal);
            var seenPageTokens = new HashSet<string>(StringComparer.Ordinal);
            string pageToken = null;
            do
            {
                string url = FilesEndpoint + Urls.Query(
                    "spaces", "appDataFolder",
                    "pageSize", _options.PageSize.ToString(CultureInfo.InvariantCulture),
                    "fields", "nextPageToken,files(" + FileFields + ")",
                    "pageToken", pageToken);
                HttpResponseData response = SendRead(delegate { return Get(url); }, "drive-list-not-found");
                Dictionary<string, object> page = ReadJson(response, "drive-list-unreadable");

                object filesValue;
                var files = page.TryGetValue("files", out filesValue) ? filesValue as List<object> : null;
                if (files != null)
                {
                    foreach (object item in files)
                    {
                        var file = item as Dictionary<string, object>;
                        if (file == null)
                            throw new RemoteStoreException(RemoteErrorKind.CorruptData,
                                "drive-list-unreadable", "A listing entry was not an object.");
                        string fileId = Json.GetString(file, "id");
                        if (string.IsNullOrEmpty(fileId))
                            throw new RemoteStoreException(RemoteErrorKind.CorruptData,
                                "drive-list-unreadable", "A listing entry carried no file id.");
                        if (!seenFileIds.Add(fileId))
                            throw new RemoteStoreException(RemoteErrorKind.Transient,
                                "drive-listing-duplicate-file",
                                "The same file appeared twice in one listing, so the listing cannot be trusted whole.");
                        AddFile(listing, file, fileId);
                    }
                }

                pageToken = Json.GetString(page, "nextPageToken");
                if (!string.IsNullOrEmpty(pageToken) && !seenPageTokens.Add(pageToken))
                    throw new RemoteStoreException(RemoteErrorKind.Transient, "drive-pagination-loop",
                        "Drive handed back a page token it had already given us.");
            }
            while (!string.IsNullOrEmpty(pageToken));

            if (!string.IsNullOrEmpty(startToken)) RememberChangesToken(startToken);
            else _settings.ClearChanges();
            return listing;
        }

        private static void AddFile(RemoteListing listing, Dictionary<string, object> file, string fileId)
        {
            long size;
            if (!long.TryParse(Json.GetString(file, "size"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out size))
                size = -1;
            object propertiesValue;
            var properties = file.TryGetValue("appProperties", out propertiesValue)
                ? propertiesValue as Dictionary<string, object> : null;
            string unknownReason;
            RemoteRevisionIndex entry = DriveIndex.FromAppProperties(fileId, size, properties,
                Json.GetBool(file, "trashed", false), out unknownReason);
            if (entry != null)
            {
                // Drive's own modified time only fills a gap. The envelope's
                // time is the one the interface shows, and neither of them is
                // ever an input to which version is newer.
                if (string.IsNullOrEmpty(entry.ModifiedAtUtc))
                    entry.ModifiedAtUtc = Json.GetString(file, "modifiedTime");
                listing.Revisions.Add(entry);
            }
            else
            {
                listing.UnknownFiles.Add(new RemoteUnknownFile
                {
                    RemoteFileId = fileId,
                    Name = Json.GetString(file, "name"),
                    Size = size < 0 ? 0 : size,
                    ReasonCode = unknownReason,
                });
            }
        }

        // ------------------------------------------------------------------
        // Reading and deleting one file
        // ------------------------------------------------------------------

        public byte[] Download(string remoteFileId)
        {
            string url = FilesEndpoint + "/" + Urls.Escape(remoteFileId) + Urls.Query("alt", "media");
            // No Accept header: this is the envelope itself, not JSON about it.
            HttpResponseData response = SendRead(
                delegate { return new HttpRequestData("GET", url); }, "drive-file-not-found");
            return response.Body ?? new byte[0];
        }

        /// <summary>
        /// Pruning only. A 404 counts as done, because the file being gone is
        /// the state pruning wanted and another machine may well have pruned it
        /// first; anything else is reported, since a hidden folder has no
        /// trash to undo this with.
        /// </summary>
        public void DeleteRevision(string remoteFileId)
        {
            string url = FilesEndpoint + "/" + Urls.Escape(remoteFileId);
            HttpResponseData response = Send(delegate { return new HttpRequestData("DELETE", url); },
                RequestKind.Read);
            if (response.IsSuccess || response.Status == 404) return;
            throw GoogleError.From(response, _retry.UtcNow).ToException("drive-file-not-found");
        }

        public DriveAbout GetAbout()
        {
            string url = AboutEndpoint + Urls.Query("fields",
                "user(displayName,emailAddress,permissionId),storageQuota(limit,usage,usageInDrive)");
            Dictionary<string, object> obj = ReadJson(
                SendRead(delegate { return Get(url); }, "drive-about-not-found"), "drive-about-unreadable");
            object userValue, quotaValue;
            var user = obj.TryGetValue("user", out userValue) ? userValue as Dictionary<string, object> : null;
            var quota = obj.TryGetValue("storageQuota", out quotaValue)
                ? quotaValue as Dictionary<string, object> : null;
            return new DriveAbout
            {
                Email = Json.GetString(user, "emailAddress"),
                DisplayName = Json.GetString(user, "displayName"),
                LimitBytes = ParseLong(Json.GetString(quota, "limit")),
                UsageBytes = ParseLong(Json.GetString(quota, "usage")),
            };
        }

        private static long? ParseLong(string text)
        {
            long value;
            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value : (long?)null;
        }

        // ------------------------------------------------------------------
        // The changes feed: is a full listing worth doing?
        // ------------------------------------------------------------------

        private string GetStartPageToken()
        {
            string url = ChangesEndpoint + "/startPageToken" + Urls.Query("spaces", "appDataFolder");
            Dictionary<string, object> obj = ReadJson(
                SendRead(delegate { return Get(url); }, "drive-changes-not-found"), "drive-changes-unreadable");
            return Json.GetString(obj, "startPageToken");
        }

        private void RememberChangesToken(string token)
        {
            _settings.SaveChanges(new StoredChangesState
            {
                PageToken = token,
                AccountId = _session.AccountId,
                ClientFingerprint = _session.Client == null ? null : _session.Client.Fingerprint,
            });
        }

        /// <summary>
        /// Ask whether anything moved since the last full listing.
        ///
        /// The answer is only ever "worth listing" or "not yet". Reconciliation
        /// always runs against a full listing, because an event stream we do
        /// not control should not be the only witness to somebody's notes, and
        /// a missed event would then be a note that never arrives. Google says
        /// these tokens do not expire, and a token it refuses is still treated
        /// as ordinary: drop it, list in full, take a fresh one.
        /// </summary>
        public DriveChangeState CheckForChanges()
        {
            StoredChangesState state = _settings.LoadChanges();
            if (state == null || state.AccountId != _session.AccountId ||
                (_session.Client != null && state.ClientFingerprint != _session.Client.Fingerprint))
                return DriveChangeState.NeedFullListing;

            string pageToken = state.PageToken;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (true)
            {
                string url = ChangesEndpoint + Urls.Query(
                    "pageToken", pageToken,
                    "spaces", "appDataFolder",
                    "pageSize", "1000",
                    "includeRemoved", "true",
                    "fields", "nextPageToken,newStartPageToken,changes(fileId,removed)");
                HttpResponseData response = Send(delegate { return Get(url); }, RequestKind.Read);
                if (response.Status == 400 || response.Status == 404 || response.Status == 410)
                {
                    _settings.ClearChanges();
                    return DriveChangeState.NeedFullListing;
                }
                if (!response.IsSuccess)
                    throw GoogleError.From(response, _retry.UtcNow).ToException("drive-changes-not-found");
                Dictionary<string, object> page = ReadJson(response, "drive-changes-unreadable");

                object changesValue;
                var changes = page.TryGetValue("changes", out changesValue)
                    ? changesValue as List<object> : null;
                if (changes != null && changes.Count > 0)
                {
                    // Something moved, ours or another machine's. There is no
                    // point draining the rest of the feed: the full listing
                    // that follows takes a fresh position of its own.
                    return DriveChangeState.Changed;
                }
                string next = Json.GetString(page, "nextPageToken");
                if (string.IsNullOrEmpty(next))
                {
                    string fresh = Json.GetString(page, "newStartPageToken");
                    if (!string.IsNullOrEmpty(fresh)) RememberChangesToken(fresh);
                    return DriveChangeState.Unchanged;
                }
                if (!seen.Add(next))
                {
                    _settings.ClearChanges();
                    return DriveChangeState.NeedFullListing;
                }
                pageToken = next;
            }
        }

        // ------------------------------------------------------------------
        // Creating one revision
        // ------------------------------------------------------------------

        public RemoteCreateResult CreateRevision(RemoteRevisionIndex index, byte[] envelope)
        {
            if (index == null) throw new ArgumentNullException("index");
            if (envelope == null) throw new ArgumentNullException("envelope");
            var metadata = new Dictionary<string, object>
            {
                { "name", index.RevisionId + ".klnrev" },
                { "parents", new List<object> { "appDataFolder" } },
                { "mimeType", "application/octet-stream" },
                { "appProperties", DriveIndex.ToAppProperties(index) },
            };
            return envelope.Length <= _options.MultipartLimitBytes
                ? CreateMultipart(metadata, envelope)
                : CreateResumable(metadata, envelope);
        }

        private RemoteCreateResult CreateMultipart(Dictionary<string, object> metadata, byte[] envelope)
        {
            string boundary = "kln-" + Guid.NewGuid().ToString("N");
            byte[] body = MultipartBody(boundary, Json.Stringify(metadata), envelope);
            string url = UploadEndpoint + Urls.Query(
                "uploadType", "multipart", "fields", "id,md5Checksum,size,name");
            HttpResponseData response = Send(delegate
            {
                return new HttpRequestData("POST", url)
                    .WithBody(body, "multipart/related; boundary=" + boundary);
            }, RequestKind.Create);
            if (!response.IsSuccess)
                throw GoogleError.From(response, _retry.UtcNow).ToException("drive-create-not-found");
            return ReadCreated(response);
        }

        internal static byte[] MultipartBody(string boundary, string metadataJson, byte[] envelope)
        {
            var head = new UTF8Encoding(false).GetBytes(
                "--" + boundary + "\r\n" +
                "Content-Type: application/json; charset=UTF-8\r\n\r\n" +
                metadataJson + "\r\n" +
                "--" + boundary + "\r\n" +
                "Content-Type: application/octet-stream\r\n\r\n");
            var tail = new UTF8Encoding(false).GetBytes("\r\n--" + boundary + "--\r\n");
            var body = new byte[head.Length + envelope.Length + tail.Length];
            Buffer.BlockCopy(head, 0, body, 0, head.Length);
            Buffer.BlockCopy(envelope, 0, body, head.Length, envelope.Length);
            Buffer.BlockCopy(tail, 0, body, head.Length + envelope.Length, tail.Length);
            return body;
        }

        /// <summary>
        /// A resumable session for a large envelope. Unlike a multipart create,
        /// the chunks here can be repeated safely: they address one upload
        /// session Google already opened, and asking that session how much it
        /// holds is how a flaky network costs a chunk rather than the whole
        /// note. Opening the session is the part that is not repeated, because
        /// a second session is a second file waiting to happen.
        /// </summary>
        private RemoteCreateResult CreateResumable(Dictionary<string, object> metadata, byte[] envelope)
        {
            string url = UploadEndpoint + Urls.Query(
                "uploadType", "resumable", "fields", "id,md5Checksum,size,name");
            byte[] metadataBytes = new UTF8Encoding(false).GetBytes(Json.Stringify(metadata));
            HttpResponseData opened = Send(delegate
            {
                return new HttpRequestData("POST", url)
                    .Header("X-Upload-Content-Type", "application/octet-stream")
                    .Header("X-Upload-Content-Length",
                        envelope.Length.ToString(CultureInfo.InvariantCulture))
                    .WithBody(metadataBytes, "application/json; charset=UTF-8");
            }, RequestKind.Create);
            if (!opened.IsSuccess)
                throw GoogleError.From(opened, _retry.UtcNow).ToException("drive-create-not-found");
            string sessionUri = opened.Header("Location");
            if (string.IsNullOrEmpty(sessionUri))
                throw new RemoteStoreException(RemoteErrorKind.Transient, "drive-upload-no-session",
                    "Drive opened an upload without saying where to send it.");

            long offset = 0;
            int failures = 0;
            while (true)
            {
                if (offset > envelope.Length)
                    throw new RemoteStoreException(RemoteErrorKind.Transient, "drive-upload-offset-past-end",
                        "Drive claims to hold more of this upload than there is.");
                long end = Math.Min(envelope.Length, offset + _options.ChunkBytes);
                var chunk = new byte[end - offset];
                Buffer.BlockCopy(envelope, (int)offset, chunk, 0, chunk.Length);
                string range = chunk.Length == 0
                    ? "bytes */" + envelope.Length.ToString(CultureInfo.InvariantCulture)
                    : "bytes " + offset + "-" + (end - 1) + "/" + envelope.Length;

                HttpResponseData response;
                try
                {
                    response = Send(delegate
                    {
                        return new HttpRequestData("PUT", sessionUri)
                            .Header("Content-Range", range)
                            .WithBody(chunk, "application/octet-stream");
                    }, RequestKind.Chunk);
                }
                catch (RemoteStoreException ex)
                {
                    if (ex.Kind == RemoteErrorKind.Authentication) throw;
                    if (++failures >= _retry.MaxChunkAttempts) throw;
                    _retry.WaitBeforeRetry(failures, ex.RetryAfterSeconds);
                    offset = AskSessionOffset(sessionUri, envelope.Length, out response);
                    if (response != null) return ReadCreated(response);
                    continue;
                }

                if (response.IsSuccess) return ReadCreated(response);
                if (response.Status == 308)
                {
                    failures = 0;
                    long held = OffsetFromRangeHeader(response.Header("Range"));
                    // Google may have kept less than we sent. Its word is the
                    // only one that counts, and without it we ask rather than
                    // assume the chunk arrived whole.
                    if (held >= 0) offset = held;
                    else
                    {
                        HttpResponseData finished;
                        offset = AskSessionOffset(sessionUri, envelope.Length, out finished);
                        if (finished != null) return ReadCreated(finished);
                    }
                    continue;
                }
                GoogleError error = GoogleError.From(response, _retry.UtcNow);
                if (response.Status == 404 || response.Status == 410)
                    throw new RemoteStoreException(RemoteErrorKind.Transient, "drive-upload-session-expired",
                        "The upload session is gone, so whether the file landed is a question for the next listing.");
                if (error.IsRetryableRead && ++failures < _retry.MaxChunkAttempts &&
                    _retry.WaitBeforeRetry(failures, error.RetryAfterSeconds))
                {
                    HttpResponseData finished;
                    offset = AskSessionOffset(sessionUri, envelope.Length, out finished);
                    if (finished != null) return ReadCreated(finished);
                    continue;
                }
                throw error.ToException("drive-upload-session-expired");
            }
        }

        /// <summary>
        /// How much of this upload does Drive hold? A finished upload answers
        /// with the file itself, which is how a lost final answer stops being
        /// ambiguous.
        /// </summary>
        private long AskSessionOffset(string sessionUri, long total, out HttpResponseData finished)
        {
            finished = null;
            HttpResponseData response = Send(delegate
            {
                return new HttpRequestData("PUT", sessionUri)
                    .Header("Content-Range", "bytes */" + total.ToString(CultureInfo.InvariantCulture))
                    .WithBody(new byte[0], null);
            }, RequestKind.Chunk);
            if (response.IsSuccess) { finished = response; return total; }
            if (response.Status == 308)
            {
                long held = OffsetFromRangeHeader(response.Header("Range"));
                return held < 0 ? 0 : held;
            }
            if (response.Status == 404 || response.Status == 410)
                throw new RemoteStoreException(RemoteErrorKind.Transient, "drive-upload-session-expired",
                    "The upload session is gone, so whether the file landed is a question for the next listing.");
            throw GoogleError.From(response, _retry.UtcNow).ToException("drive-upload-session-expired");
        }

        /// <summary>"bytes=0-262143" means the next byte wanted is 262144. No header at all means Google kept nothing it will vouch for.</summary>
        internal static long OffsetFromRangeHeader(string range)
        {
            if (string.IsNullOrEmpty(range)) return -1;
            int dash = range.LastIndexOf('-');
            long last;
            if (dash < 0 || !long.TryParse(range.Substring(dash + 1).Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out last))
                return -1;
            return last + 1;
        }

        private RemoteCreateResult ReadCreated(HttpResponseData response)
        {
            Dictionary<string, object> file = ReadJson(response, "drive-create-unreadable");
            string fileId = Json.GetString(file, "id");
            if (string.IsNullOrEmpty(fileId))
                throw new RemoteStoreException(RemoteErrorKind.Transient, "drive-create-no-id",
                    "Drive accepted an upload without naming the file, so the next listing has to settle it.");
            string md5 = Json.GetString(file, "md5Checksum");
            if (string.IsNullOrEmpty(md5))
            {
                // The checksum is how the core knows Drive holds the bytes we
                // sent. One metadata read is cheap next to assuming.
                try
                {
                    string url = FilesEndpoint + "/" + Urls.Escape(fileId) +
                                 Urls.Query("fields", "id,md5Checksum,size");
                    Dictionary<string, object> again = ReadJson(
                        SendRead(delegate { return Get(url); }, "drive-file-not-found"),
                        "drive-create-unreadable");
                    md5 = Json.GetString(again, "md5Checksum");
                }
                catch (RemoteStoreException) { md5 = null; }
            }
            return new RemoteCreateResult { RemoteFileId = fileId, Md5Checksum = md5 };
        }

        // ------------------------------------------------------------------
        // Sending, with the retry rules in one place
        // ------------------------------------------------------------------

        private enum RequestKind
        {
            /// <summary>Safe to repeat: listing, downloading, the changes feed, a delete of a named file.</summary>
            Read,
            /// <summary>May have landed even when it looks like it failed. Never repeated here.</summary>
            Create,
            /// <summary>One chunk of an upload session that already exists. The caller resumes it.</summary>
            Chunk,
        }

        private static HttpRequestData Get(string url)
        {
            return new HttpRequestData("GET", url).Header("Accept", "application/json");
        }

        private HttpResponseData SendRead(Func<HttpRequestData> make, string notFoundCode)
        {
            HttpResponseData response = Send(make, RequestKind.Read);
            if (!response.IsSuccess)
                throw GoogleError.From(response, _retry.UtcNow).ToException(notFoundCode);
            return response;
        }

        private HttpResponseData Send(Func<HttpRequestData> make, RequestKind kind)
        {
            bool refreshed = false;
            for (int attempt = 1; ; attempt++)
            {
                HttpRequestData request = make();
                request.Headers["Authorization"] = "Bearer " + _session.GetAccessToken();
                HttpResponseData response;
                try
                {
                    response = SendFollowingGetRedirects(request);
                }
                catch (HttpTransportException ex)
                {
                    if (kind == RequestKind.Read && attempt < _retry.MaxReadAttempts &&
                        _retry.WaitBeforeRetry(attempt, null))
                        continue;
                    throw GoogleAuthClient.Network(ex);
                }

                if (response.Status == 401 && !refreshed)
                {
                    // Refused before Google acted on it, so repeating it under a
                    // fresh token is safe even for a create. Once only: a second
                    // 401 is a sign-in problem, not a stale token.
                    refreshed = true;
                    _session.InvalidateAccessToken();
                    _session.GetAccessToken(true);
                    continue;
                }
                if (kind == RequestKind.Read && !response.IsSuccess && attempt < _retry.MaxReadAttempts)
                {
                    GoogleError error = GoogleError.From(response, _retry.UtcNow);
                    if (error.IsRetryableRead && _retry.WaitBeforeRetry(attempt, error.RetryAfterSeconds))
                        continue;
                }
                return response;
            }
        }

        /// <summary>
        /// A media download often redirects to a different Google host. The
        /// Authorization header does not go with it: the redirect address
        /// carries its own authority, and handing a bearer token to whatever
        /// host a response names is a habit worth not having. Only GET is
        /// followed, because a redirect on a create is not something to
        /// improvise around.
        /// </summary>
        private HttpResponseData SendFollowingGetRedirects(HttpRequestData request)
        {
            HttpResponseData response = _transport.Send(request);
            if (request.Method != "GET") return response;
            for (int hop = 0; hop < 5; hop++)
            {
                if (response.Status != 301 && response.Status != 302 &&
                    response.Status != 303 && response.Status != 307 && response.Status != 308)
                    return response;
                string location = response.Header("Location");
                if (string.IsNullOrEmpty(location)) return response;
                Uri target;
                if (!Uri.TryCreate(new Uri(request.Url), location, out target)) return response;
                if (target.Scheme != "https") return response;
                bool sameHost = string.Equals(target.Host, new Uri(request.Url).Host,
                    StringComparison.OrdinalIgnoreCase);
                var next = new HttpRequestData("GET", target.ToString());
                foreach (KeyValuePair<string, string> header in request.Headers)
                    if (sameHost || header.Key != "Authorization")
                        next.Headers[header.Key] = header.Value;
                request = next;
                response = _transport.Send(request);
            }
            return response;
        }

        private static Dictionary<string, object> ReadJson(HttpResponseData response, string code)
        {
            try { return Json.ParseObject(response.BodyText); }
            catch (Exception)
            {
                // A proxy's sign-in page answering in Google's place looks like
                // this. Saying the answer could not be read beats reporting an
                // empty folder.
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, code,
                    "Google's answer could not be read as JSON.");
            }
        }
    }
}
