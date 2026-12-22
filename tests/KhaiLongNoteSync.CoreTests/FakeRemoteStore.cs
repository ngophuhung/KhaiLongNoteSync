using System;
using System.Collections.Generic;
using System.Threading;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The remote store, in memory, with the bad behaviour switched on by hand.
    ///
    /// A faithful happy-path fake would prove very little. The cases that lose
    /// notes are an upload that lands while its answer does not, a listing that
    /// comes back empty or half there, an envelope damaged in storage, a file
    /// written by a newer build, a token that died overnight. Each of those is
    /// a field here, so a test can state the trouble in one line and then assert
    /// that nothing was deleted, overwritten or quietly re-pushed.
    /// </summary>
    public sealed class FakeRemoteStore : IRemoteStore
    {
        public sealed class Stored
        {
            public RemoteRevisionIndex Index;
            public byte[] Envelope;
        }

        public readonly Dictionary<string, Stored> Files = new Dictionary<string, Stored>();
        public readonly List<RemoteUnknownFile> Unknown = new List<RemoteUnknownFile>();
        public string AccountId { get; set; }

        // Trouble, in the order a test usually wants it.
        public bool Offline;
        public RemoteStoreException ListFailure;
        public RemoteStoreException NextCreateFailure;
        /// <summary>Store the bytes, then throw. The client cannot tell this from a clean failure.</summary>
        public bool AmbiguousNextCreate;
        public bool EmptyListing;
        /// <summary>Drop these note ids from the listing while keeping them stored, like a truncated answer.</summary>
        public readonly HashSet<string> HideNotesFromListing = new HashSet<string>();
        public bool HideHalfOfListing;
        public bool WrongChecksumNextCreate;
        public int CreateCalls;
        public int DeleteCalls;
        public int ListCalls;

        private int _counter;
        private readonly object _gate = new object();
        /// <summary>Simulated upload latency, so parallel uploads actually overlap.</summary>
        public int CreateDelayMs;
        public int MaxConcurrentCreates;
        private int _concurrentCreates;

        public FakeRemoteStore()
        {
            AccountId = "account-1";
        }

        private void Guard()
        {
            if (Offline)
                throw new RemoteStoreException(RemoteErrorKind.Offline, "network-unreachable", "simulated");
        }

        public RemoteListing ListAll()
        {
            ListCalls++;
            Guard();
            if (ListFailure != null) throw ListFailure;
            var listing = new RemoteListing();
            if (EmptyListing) return listing;
            var entries = new List<RemoteRevisionIndex>();
            foreach (Stored stored in Files.Values)
                if (!HideNotesFromListing.Contains(stored.Index.NoteId))
                    entries.Add(Copy(stored.Index));
            entries.Sort(delegate(RemoteRevisionIndex a, RemoteRevisionIndex b)
            {
                return string.CompareOrdinal(a.RemoteFileId, b.RemoteFileId);
            });
            if (HideHalfOfListing && entries.Count > 2)
                entries.RemoveRange(0, entries.Count / 2 + 1);
            listing.Revisions = entries;
            listing.UnknownFiles = new List<RemoteUnknownFile>(Unknown);
            return listing;
        }

        public byte[] Download(string remoteFileId)
        {
            Guard();
            Stored stored;
            if (!Files.TryGetValue(remoteFileId, out stored))
                throw new RemoteStoreException(RemoteErrorKind.CorruptData, "remote-file-gone", "simulated");
            return (byte[])stored.Envelope.Clone();
        }

        public RemoteCreateResult CreateRevision(RemoteRevisionIndex index, byte[] envelope)
        {
            int now = Interlocked.Increment(ref _concurrentCreates);
            lock (_gate) { if (now > MaxConcurrentCreates) MaxConcurrentCreates = now; }
            try
            {
                if (CreateDelayMs > 0) Thread.Sleep(CreateDelayMs);
                lock (_gate) { return CreateRevisionLocked(index, envelope); }
            }
            finally { Interlocked.Decrement(ref _concurrentCreates); }
        }

        private RemoteCreateResult CreateRevisionLocked(RemoteRevisionIndex index, byte[] envelope)
        {
            CreateCalls++;
            Guard();
            if (NextCreateFailure != null && !AmbiguousNextCreate)
            {
                RemoteStoreException failure = NextCreateFailure;
                NextCreateFailure = null;
                throw failure;
            }
            string fileId = "remote-" + (++_counter).ToString("D5");
            RemoteRevisionIndex stored = Copy(index);
            stored.RemoteFileId = fileId;
            stored.Size = envelope.Length;
            Files[fileId] = new Stored { Index = stored, Envelope = (byte[])envelope.Clone() };

            if (AmbiguousNextCreate)
            {
                AmbiguousNextCreate = false;
                RemoteStoreException failure = NextCreateFailure ??
                    new RemoteStoreException(RemoteErrorKind.Transient, "response-lost", "simulated");
                NextCreateFailure = null;
                throw failure;
            }
            string md5 = CoreUtil.Md5Hex(envelope);
            if (WrongChecksumNextCreate)
            {
                WrongChecksumNextCreate = false;
                md5 = CoreUtil.Md5Hex(new byte[] { 1, 2, 3 });
            }
            return new RemoteCreateResult { RemoteFileId = fileId, Md5Checksum = md5 };
        }

        public void DeleteRevision(string remoteFileId)
        {
            DeleteCalls++;
            Guard();
            Files.Remove(remoteFileId);
        }

        // ------------------------------------------------------------------
        // Arranging damage directly
        // ------------------------------------------------------------------

        public int RevisionCount { get { return Files.Count; } }

        public List<Stored> RevisionsOf(string noteId)
        {
            var result = new List<Stored>();
            foreach (Stored stored in Files.Values)
                if (stored.Index.NoteId == noteId) result.Add(stored);
            return result;
        }

        /// <summary>Flip content bytes in storage, leaving the index claiming the original hash.</summary>
        public void CorruptContentOf(string noteId)
        {
            foreach (Stored stored in RevisionsOf(noteId))
                if (stored.Envelope.Length > 20)
                    stored.Envelope[stored.Envelope.Length - 1] ^= 0xFF;
        }

        /// <summary>Make the index disagree with the envelope it describes.</summary>
        public void LieAboutHashOf(string noteId)
        {
            foreach (Stored stored in RevisionsOf(noteId))
                stored.Index.ContentHash = CoreUtil.ContentHash(T.Utf8("something else entirely"));
        }

        public void AddRawRevision(RemoteRevisionIndex index, byte[] envelope)
        {
            string fileId = "remote-" + (++_counter).ToString("D5");
            index.RemoteFileId = fileId;
            index.Size = envelope == null ? 0 : envelope.Length;
            Files[fileId] = new Stored { Index = index, Envelope = envelope ?? new byte[0] };
        }

        public void AddUnknownFile(string name, string reason)
        {
            Unknown.Add(new RemoteUnknownFile
            {
                RemoteFileId = "remote-unknown-" + (++_counter).ToString("D5"),
                Name = name,
                Size = 123,
                ReasonCode = reason,
            });
        }

        /// <summary>Everything the store holds, as text, for asserting a secret never arrived.</summary>
        public string AllStoredText()
        {
            var parts = new List<string>();
            foreach (Stored stored in Files.Values) parts.Add(T.Text(stored.Envelope));
            return string.Join("\n", parts.ToArray());
        }

        private static RemoteRevisionIndex Copy(RemoteRevisionIndex entry)
        {
            return new RemoteRevisionIndex
            {
                RemoteFileId = entry.RemoteFileId,
                NoteId = entry.NoteId,
                RevisionId = entry.RevisionId,
                ParentRevisionIds = new List<string>(entry.ParentRevisionIds),
                Kind = entry.Kind,
                ContentHash = entry.ContentHash,
                Schema = entry.Schema,
                Size = entry.Size,
                ModifiedAtUtc = entry.ModifiedAtUtc,
            };
        }
    }
}
