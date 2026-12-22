using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The data model of the sync core, and the stable string codes everything
    /// else talks in.
    ///
    /// Two rules shape this file. First, the core never produces a sentence a
    /// user reads: outcomes, reasons and states are short codes like
    /// "conflict-edit-vs-delete", and the interface layer translates them, so
    /// logs stay in one language whatever the interface is set to. Second,
    /// times are for display only. Nothing here compares clocks to decide
    /// which version of a note is newer; note ids, revision ids and content
    /// hashes decide that, because a machine's clock can be wrong by an hour
    /// or a day and the sync result must not care.
    /// </summary>
    public static class Codes
    {
        // Revision kinds, as they appear in envelope headers and the index.
        public const string KindNote = "note";
        public const string KindDelete = "delete";

        // Per-note state on this machine.
        public const string StateSynced = "synced";
        public const string StatePendingPush = "pendingPush";
        public const string StatePendingApply = "pendingApply";
        public const string StateConflict = "conflict";
        public const string StateBlocked = "blocked";
        public const string StateReview = "review";
        public const string StateDeleted = "deleted";
        public const string StateError = "error";
        public const string StateLocalOnly = "localOnly";

        // Whole-run status.
        public const string RunCompleted = "completed";
        public const string RunOffline = "offline";
        public const string RunTransient = "transient-error";
        public const string RunAuthRequired = "auth-required";
        public const string RunQuota = "quota-throttled";
        public const string RunHaltedShrink = "halted-remote-shrink";
        public const string RunHaltedAccount = "halted-account-mismatch";

        public const int CurrentSchema = 1;
    }

    public static class CoreUtil
    {
        /// <summary>
        /// Random id, 32 lowercase hex characters, no hyphens. Random on
        /// purpose: a counter lets two offline machines both invent "revision
        /// 12" for different content, and a timestamp trusts the clock. The
        /// hyphen-free form also keeps a list of parent ids short enough for
        /// the index properties the transport can attach to a remote file.
        /// </summary>
        public static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        public static bool IsId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 32) return false;
            foreach (char c in value)
            {
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!hex) return false;
            }
            return true;
        }

        public static string ContentHash(byte[] content)
        {
            using (var sha = SHA256.Create())
                return "sha256:" + Hex(sha.ComputeHash(content ?? new byte[0]));
        }

        /// <summary>MD5 of a whole envelope, to compare with what the transport says it stored.</summary>
        public static string Md5Hex(byte[] data)
        {
            using (var md5 = MD5.Create())
                return Hex(md5.ComputeHash(data ?? new byte[0]));
        }

        public static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static string ToUtcString(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        public static bool TryParseUtc(string text, out DateTime utc)
        {
            utc = DateTime.MinValue;
            if (string.IsNullOrEmpty(text)) return false;
            DateTime parsed;
            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                return false;
            utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            return true;
        }

        public static bool SameIds(List<string> a, List<string> b)
        {
            if ((a == null ? 0 : a.Count) != (b == null ? 0 : b.Count)) return false;
            if (a == null) return true;
            var set = new HashSet<string>(a);
            foreach (string id in b)
                if (!set.Contains(id)) return false;
            return true;
        }
    }

    /// <summary>Header of one immutable revision. This is the truth; any index the transport keeps is only an index.</summary>
    public sealed class RevisionHeader
    {
        public int Schema = Codes.CurrentSchema;
        public string Kind = Codes.KindNote;
        public string NoteId;
        public string Title;
        public string RevisionId;
        public List<string> ParentRevisionIds = new List<string>();
        public string ContentHash;
        public long ContentBytes;
        public string Encoding = "utf-8";
        public string LineEnding = "crlf";
        public string Language = "txt";
        public string CreatedByMachine;
        public string CreatedAtUtc;
        public string ModifiedByMachine;
        public string ModifiedByName;
        public string ModifiedAtUtc;
        /// <summary>Null in phase 1. The slot exists so phase 2 encryption needs no painful conversion.</summary>
        public string Encryption;

        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                { "schema", (long)Schema },
                { "kind", Kind },
                { "noteId", NoteId },
                { "title", Title },
                { "revisionId", RevisionId },
                { "parentRevisionIds", Json.ToObjectList(ParentRevisionIds) },
                { "contentHash", ContentHash },
                { "contentBytes", ContentBytes },
                { "encoding", Encoding },
                { "lineEnding", LineEnding },
                { "language", Language },
                { "createdByMachine", CreatedByMachine },
                { "createdAtUtc", CreatedAtUtc },
                { "modifiedByMachine", ModifiedByMachine },
                { "modifiedByName", ModifiedByName },
                { "modifiedAtUtc", ModifiedAtUtc },
                { "encryption", Encryption },
            };
        }

        public static RevisionHeader FromJson(Dictionary<string, object> obj)
        {
            object encryption;
            obj.TryGetValue("encryption", out encryption);
            return new RevisionHeader
            {
                Schema = (int)Json.GetLong(obj, "schema", 0),
                Kind = Json.GetString(obj, "kind"),
                NoteId = Json.GetString(obj, "noteId"),
                Title = Json.GetString(obj, "title"),
                RevisionId = Json.GetString(obj, "revisionId"),
                ParentRevisionIds = Json.GetStringList(obj, "parentRevisionIds"),
                ContentHash = Json.GetString(obj, "contentHash"),
                ContentBytes = Json.GetLong(obj, "contentBytes", -1),
                Encoding = Json.GetString(obj, "encoding"),
                LineEnding = Json.GetString(obj, "lineEnding"),
                Language = Json.GetString(obj, "language"),
                CreatedByMachine = Json.GetString(obj, "createdByMachine"),
                CreatedAtUtc = Json.GetString(obj, "createdAtUtc"),
                ModifiedByMachine = Json.GetString(obj, "modifiedByMachine"),
                ModifiedByName = Json.GetString(obj, "modifiedByName"),
                ModifiedAtUtc = Json.GetString(obj, "modifiedAtUtc"),
                // Anything non-null here means a future build encrypted this.
                // Keep a marker rather than the value; the engine refuses it.
                Encryption = encryption == null ? null : (encryption as string ?? "present"),
            };
        }

        public RemoteRevisionIndex ToIndex(string remoteFileId, long size)
        {
            return new RemoteRevisionIndex
            {
                RemoteFileId = remoteFileId,
                NoteId = NoteId,
                RevisionId = RevisionId,
                ParentRevisionIds = new List<string>(ParentRevisionIds),
                Kind = Kind,
                ContentHash = ContentHash,
                Schema = Schema,
                Size = size,
                ModifiedAtUtc = ModifiedAtUtc,
            };
        }
    }

    /// <summary>
    /// What a listing tells the core about one remote revision before anything
    /// is downloaded. The transport fills this from whatever index it can
    /// attach to a file (Google Drive appProperties, for instance). It is
    /// enough to build the whole revision graph and decide what to fetch; when
    /// a downloaded envelope disagrees with it, the envelope wins and the
    /// revision goes to the review list unapplied.
    /// </summary>
    public sealed class RemoteRevisionIndex
    {
        public string RemoteFileId;
        public string NoteId;
        public string RevisionId;
        /// <summary>
        /// Usually one id, several for a conflict resolution. A transport with
        /// a size limit per index property (Drive allows 124 bytes for a key
        /// and value together) fits three 32-character ids in one property and
        /// must spill a fourth into a second property rather than truncate:
        /// a dropped parent turns a settled conflict back into two heads.
        /// </summary>
        public List<string> ParentRevisionIds = new List<string>();
        public string Kind;
        public string ContentHash;
        public int Schema;
        public long Size;
        /// <summary>Display and pruning age only. Never an input to "which is newer".</summary>
        public string ModifiedAtUtc;
        /// <summary>
        /// Damage the transport could see and the core could not: half the
        /// parent list missing from a size-limited index, a hash that is not
        /// a hash, a file in the trash that should not have a trash. Null for
        /// a healthy entry. When it is set the engine sends the revision to
        /// review and leaves the whole note untouched this run, which is why
        /// a damaged-but-identifiable file belongs here rather than among the
        /// unknown files: an unknown file is only a review line, and the note
        /// it belongs to would go on syncing as if that revision were not there.
        /// </summary>
        public string IndexProblemCode;
    }

    /// <summary>A file in the remote store the transport could not even index. Listed, never deleted, never silently skipped.</summary>
    public sealed class RemoteUnknownFile
    {
        public string RemoteFileId;
        public string Name;
        public long Size;
        public string ReasonCode;
    }

    public sealed class RemoteListing
    {
        public List<RemoteRevisionIndex> Revisions = new List<RemoteRevisionIndex>();
        public List<RemoteUnknownFile> UnknownFiles = new List<RemoteUnknownFile>();
    }

    public sealed class RemoteCreateResult
    {
        public string RemoteFileId;
        /// <summary>MD5 hex of the stored bytes as the transport reports it. Null only if the transport truly cannot say.</summary>
        public string Md5Checksum;
    }

    public enum RemoteErrorKind
    {
        /// <summary>No network, DNS dead, connection refused. Queue and wait.</summary>
        Offline,
        /// <summary>5xx, timeout mid-request, anything a later retry may fix. The write may or may not have landed.</summary>
        Transient,
        /// <summary>Token rejected, consent revoked, client gone. A human has to sign in again.</summary>
        Authentication,
        /// <summary>Rate limit or shared project quota. Back off; this is not the user's fault.</summary>
        Quota,
        /// <summary>The store returned something that is not what it claimed to be.</summary>
        CorruptData,
    }

    public sealed class RemoteStoreException : Exception
    {
        public RemoteErrorKind Kind { get; private set; }
        public string Code { get; private set; }
        /// <summary>Seconds the transport asks us to wait, when it said so.</summary>
        public int? RetryAfterSeconds { get; set; }

        public RemoteStoreException(RemoteErrorKind kind, string code, string message)
            : base(message ?? code)
        {
            Kind = kind;
            Code = code;
        }

        public RemoteStoreException(RemoteErrorKind kind, string code, string message, Exception inner)
            : base(message ?? code, inner)
        {
            Kind = kind;
            Code = code;
        }
    }

    /// <summary>
    /// The whole surface the core needs from a transport. Phase 1 implements it
    /// once, for Google Drive's hidden app folder, but nothing in the core knows
    /// that.
    ///
    /// The contract that matters:
    ///  - <see cref="ListAll"/> is the source of truth. A changes feed may tell
    ///    the transport when to bother, but reconciliation always runs against a
    ///    full listing, because an event stream we do not control should not be
    ///    the only witness. A listing must be complete or throw; returning half
    ///    a listing as if it were whole is how sync software deletes things.
    ///  - <see cref="CreateRevision"/> only ever creates. There is deliberately
    ///    no update: every revision is an immutable file, so two machines
    ///    writing in the same second produce two files and a visible conflict
    ///    instead of one machine quietly overwriting the other.
    ///  - <see cref="DeleteRevision"/> exists for pruning old revisions and for
    ///    nothing else. Deleting a note is a tombstone revision.
    ///  - Failures are <see cref="RemoteStoreException"/> with a kind the core
    ///    can act on. A create that throws may still have landed; the core
    ///    handles that by recognising its own pre-allocated revision id in the
    ///    next listing, so the transport should not invent its own retries that
    ///    create duplicates under new ids.
    /// </summary>
    public interface IRemoteStore
    {
        /// <summary>Stable id of the signed-in account (the OAuth subject, say), or null when unknown.</summary>
        string AccountId { get; }

        RemoteListing ListAll();
        byte[] Download(string remoteFileId);
        RemoteCreateResult CreateRevision(RemoteRevisionIndex index, byte[] envelope);
        void DeleteRevision(string remoteFileId);
    }

    /// <summary>
    /// What this machine remembers about one note. The base revision and base
    /// hash are the last version this machine and the remote agreed on, and
    /// they are what makes the three-way comparison possible at all. Without a
    /// base the core refuses to guess and asks.
    /// </summary>
    public sealed class NoteState
    {
        public string NoteId;
        public string Title;
        /// <summary>File name only, never a path. The same name is used in notes/ and trash/.</summary>
        public string LocalFile;
        public string BaseRevisionId;
        public string BaseHash;
        public string BaseKind;
        public string BaseTitle;
        public List<string> BaseParentRevisionIds = new List<string>();
        public string LastSyncedAtUtc;
        public string SyncState = Codes.StatePendingPush;
        public string BlockedReason;
        public bool ExcludedByUser;
        public bool DismissedOnThisMachine;
        public string AccountId;
        /// <summary>The user deleted it here (or a tombstone was applied). A file that merely vanished is not this.</summary>
        public bool DeletedLocally;
        public bool InTrash;
        /// <summary>Per-note "send it anyway" for the secret guard.</summary>
        public bool SecretOverride;
        public string Encoding = "utf-8";
        public string LineEnding = "crlf";
        public string Language = "txt";
        public string CreatedByMachine;
        public string CreatedAtUtc;
        /// <summary>
        /// The machine behind the version this one is holding, by the name
        /// its owner gave it, and when that version was written. Display
        /// only, like every other time here: the panel says "last edited on
        /// the office machine" from these, and nothing compares them.
        /// Null means genuinely not known - a state file written before
        /// these fields existed, or a tombstone applied from the index
        /// without its envelope - and the interface says so rather than
        /// being handed a plausible guess.
        /// </summary>
        public string LastMachineName;
        public string LastModifiedAtUtc;
        /// <summary>Remote heads this note is in conflict with, while it is.</summary>
        public List<string> ConflictRevisionIds = new List<string>();
        public string ReviewReason;
        public List<string> WarningCodes = new List<string>();

        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                { "noteId", NoteId },
                { "title", Title },
                { "localFile", LocalFile },
                { "baseRevisionId", BaseRevisionId },
                { "baseHash", BaseHash },
                { "baseKind", BaseKind },
                { "baseTitle", BaseTitle },
                { "baseParentRevisionIds", Json.ToObjectList(BaseParentRevisionIds) },
                { "lastSyncedAtUtc", LastSyncedAtUtc },
                { "syncState", SyncState },
                { "blockedReason", BlockedReason },
                { "excludedByUser", ExcludedByUser },
                { "dismissedOnThisMachine", DismissedOnThisMachine },
                { "accountId", AccountId },
                { "deletedLocally", DeletedLocally },
                { "inTrash", InTrash },
                { "secretOverride", SecretOverride },
                { "encoding", Encoding },
                { "lineEnding", LineEnding },
                { "language", Language },
                { "createdByMachine", CreatedByMachine },
                { "createdAtUtc", CreatedAtUtc },
                { "lastMachineName", LastMachineName },
                { "lastModifiedAtUtc", LastModifiedAtUtc },
                { "conflictRevisionIds", Json.ToObjectList(ConflictRevisionIds) },
                { "reviewReason", ReviewReason },
                { "warningCodes", Json.ToObjectList(WarningCodes) },
            };
        }

        public static NoteState FromJson(Dictionary<string, object> obj)
        {
            return new NoteState
            {
                NoteId = Json.GetString(obj, "noteId"),
                Title = Json.GetString(obj, "title"),
                LocalFile = Json.GetString(obj, "localFile"),
                BaseRevisionId = Json.GetString(obj, "baseRevisionId"),
                BaseHash = Json.GetString(obj, "baseHash"),
                BaseKind = Json.GetString(obj, "baseKind"),
                BaseTitle = Json.GetString(obj, "baseTitle"),
                BaseParentRevisionIds = Json.GetStringList(obj, "baseParentRevisionIds"),
                LastSyncedAtUtc = Json.GetString(obj, "lastSyncedAtUtc"),
                SyncState = Json.GetString(obj, "syncState") ?? Codes.StateError,
                BlockedReason = Json.GetString(obj, "blockedReason"),
                ExcludedByUser = Json.GetBool(obj, "excludedByUser", false),
                DismissedOnThisMachine = Json.GetBool(obj, "dismissedOnThisMachine", false),
                AccountId = Json.GetString(obj, "accountId"),
                DeletedLocally = Json.GetBool(obj, "deletedLocally", false),
                InTrash = Json.GetBool(obj, "inTrash", false),
                SecretOverride = Json.GetBool(obj, "secretOverride", false),
                Encoding = Json.GetString(obj, "encoding") ?? "utf-8",
                LineEnding = Json.GetString(obj, "lineEnding") ?? "crlf",
                Language = Json.GetString(obj, "language") ?? "txt",
                CreatedByMachine = Json.GetString(obj, "createdByMachine"),
                CreatedAtUtc = Json.GetString(obj, "createdAtUtc"),
                // Missing in state files written before the panel asked, and
                // GetString answers null, which is the truth for those notes
                // until something next happens to them.
                LastMachineName = Json.GetString(obj, "lastMachineName"),
                LastModifiedAtUtc = Json.GetString(obj, "lastModifiedAtUtc"),
                ConflictRevisionIds = Json.GetStringList(obj, "conflictRevisionIds"),
                ReviewReason = Json.GetString(obj, "reviewReason"),
                WarningCodes = Json.GetStringList(obj, "warningCodes"),
            };
        }

        public void SetBase(string revisionId, string hash, string kind, string title, List<string> parents)
        {
            BaseRevisionId = revisionId;
            BaseHash = hash;
            BaseKind = kind;
            BaseTitle = title;
            BaseParentRevisionIds = parents == null ? new List<string>() : new List<string>(parents);
        }
    }

    /// <summary>Something a human should look at. Codes and ids only, never note content.</summary>
    public sealed class ReviewItem
    {
        public string Code;
        public string NoteId;
        public string RevisionId;
        public string RemoteFileId;
        public string LocalFile;
    }

    public sealed class NoteOutcome
    {
        public string NoteId;
        public string Action;
        public string Reason;
        public List<string> WarningCodes = new List<string>();
    }

    public sealed class SyncReport
    {
        public string Status = Codes.RunCompleted;
        public string ErrorCode;
        public int? RetryAfterSeconds;
        public List<NoteOutcome> Outcomes = new List<NoteOutcome>();
        public List<ReviewItem> ReviewItems = new List<ReviewItem>();
        public int Pushed;
        public int Pulled;
        public int Conflicts;
        public int Blocked;
        public int Queued;
        public int DeletedApplied;
        /// <summary>Numbers behind a halt, so the interface can show exactly what looked wrong.</summary>
        public int KnownRevisionCount;
        public int RemoteRevisionCount;
        public int LocalNoteCount;

        public NoteOutcome Add(string noteId, string action, string reason)
        {
            var outcome = new NoteOutcome { NoteId = noteId, Action = action, Reason = reason };
            Outcomes.Add(outcome);
            return outcome;
        }

        public void Review(string code, string noteId, string revisionId, string remoteFileId, string localFile)
        {
            ReviewItems.Add(new ReviewItem
            {
                Code = code,
                NoteId = noteId,
                RevisionId = revisionId,
                RemoteFileId = remoteFileId,
                LocalFile = localFile,
            });
        }
    }

    public sealed class MachineIdentity
    {
        public string MachineId;
        public string MachineName;
    }

    /// <summary>
    /// Where a sync run has got to, for the panel. Phases: "listing" (asking
    /// Drive what it holds), "checking" (comparing notes one by one),
    /// "pushing" (uploading queued revisions). Done/Total count notes or
    /// uploads in that phase. Without this the panel could only say
    /// "syncing…" for minutes on a first bulk push and then jump, which
    /// reads as running, stopping, and running again.
    /// </summary>
    public sealed class SyncProgress
    {
        public string Phase;
        public int Done;
        public int Total;
    }

    public sealed class CoreOptions
    {
        public string MachineId;
        public string MachineName;
        /// <summary>Account this store belongs to, when known. A different signed-in account halts sync.</summary>
        public string AccountId;
        /// <summary>
        /// Fingerprint of the application client id in use (never the secret).
        /// A deliberate move to a personal client is recorded against this, so
        /// an empty remote store after the move is distinguishable from a
        /// disaster that happens to look identical.
        /// </summary>
        public string ClientFingerprint;
        public SecretGuardOptions Secrets = new SecretGuardOptions();
        public int HistoryLimit = 30;
        /// <summary>Injected so tests can skew clocks and age revisions. Display and pruning only.</summary>
        public Func<DateTime> UtcNow = delegate { return DateTime.UtcNow; };
        public Func<string> NewId = CoreUtil.NewId;
        /// <summary>
        /// Asked before remote content is written over a local file. The
        /// editor layer returns true for a note open in a background tab, so
        /// the file is not changed behind the editor's back; the content waits
        /// in pending/ until the tab is activated.
        /// </summary>
        public Func<string, bool> ShouldDeferApply;
        /// <summary>
        /// Called as a run moves, from whatever thread the run is on. The
        /// editor marshals it to the panel; a throwing callback is ignored
        /// by the engine, because a progress line must never break a sync.
        /// </summary>
        public Action<SyncProgress> Progress;
        /// <summary>
        /// How many queued revisions may upload at once. Each envelope is
        /// immutable with its id allocated before the upload, and results
        /// are applied back one by one in order, so parallelism changes
        /// only how long a bulk first push takes — never what lands, and
        /// never an overwrite. Four is enough to hide Drive latency
        /// without looking like a quota attack.
        /// </summary>
        public int MaxParallelUploads = 4;
    }
}
