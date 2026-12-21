using System.Collections.Generic;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The revisions of one note, as a graph rather than a line.
    ///
    /// There is no pointer anywhere saying which revision is current, and that
    /// is deliberate: a pointer is the one thing two machines would have to
    /// fight over, and the transport offers no conditional write to settle the
    /// fight. Current is computed instead. A head is a revision nobody claims
    /// as a parent, one head is normal, two heads is a conflict that shows up
    /// in the data itself rather than needing somebody to notice in time.
    ///
    /// A missing parent is ordinary, not damage. Old revisions get pruned, and
    /// a machine that was offline for a year pushes a child of a revision that
    /// no longer exists; that child becomes a second head, which is exactly the
    /// visible conflict we want. A cycle is damage, or a forgery, and the note
    /// stops syncing until a human looks.
    /// </summary>
    public sealed class RevisionGraph
    {
        public string NoteId;
        public Dictionary<string, RemoteRevisionIndex> Revisions = new Dictionary<string, RemoteRevisionIndex>();
        /// <summary>Same revision id, different content. Never resolved by picking one.</summary>
        public List<string> DuplicateIdConflicts = new List<string>();
        /// <summary>Extra remote files carrying an identical revision, usually an upload that landed twice.</summary>
        public List<string> IdenticalDuplicateFileIds = new List<string>();
        public bool HasCycle;

        public static Dictionary<string, RevisionGraph> BuildAll(IEnumerable<RemoteRevisionIndex> entries)
        {
            var graphs = new Dictionary<string, RevisionGraph>();
            foreach (RemoteRevisionIndex entry in entries)
            {
                RevisionGraph graph;
                if (!graphs.TryGetValue(entry.NoteId, out graph))
                {
                    graph = new RevisionGraph { NoteId = entry.NoteId };
                    graphs[entry.NoteId] = graph;
                }
                graph.Add(entry);
            }
            foreach (RevisionGraph graph in graphs.Values)
                graph.HasCycle = graph.DetectCycle();
            return graphs;
        }

        public void Add(RemoteRevisionIndex entry)
        {
            RemoteRevisionIndex existing;
            if (Revisions.TryGetValue(entry.RevisionId, out existing))
            {
                bool identical = existing.ContentHash == entry.ContentHash &&
                                 existing.Kind == entry.Kind &&
                                 CoreUtil.SameIds(existing.ParentRevisionIds, entry.ParentRevisionIds);
                if (identical)
                {
                    // An upload that landed but reported failure, then landed
                    // again before a listing caught up. Same id, same bytes:
                    // one revision, and no ghost conflict.
                    IdenticalDuplicateFileIds.Add(entry.RemoteFileId);
                }
                else if (!DuplicateIdConflicts.Contains(entry.RevisionId))
                {
                    DuplicateIdConflicts.Add(entry.RevisionId);
                }
                return;
            }
            Revisions[entry.RevisionId] = entry;
        }

        public List<RemoteRevisionIndex> Heads()
        {
            var claimedAsParent = new HashSet<string>();
            foreach (RemoteRevisionIndex revision in Revisions.Values)
                foreach (string parent in revision.ParentRevisionIds)
                    claimedAsParent.Add(parent);
            var heads = new List<RemoteRevisionIndex>();
            foreach (RemoteRevisionIndex revision in Revisions.Values)
                if (!claimedAsParent.Contains(revision.RevisionId))
                    heads.Add(revision);
            heads.Sort(delegate(RemoteRevisionIndex a, RemoteRevisionIndex b)
            {
                return string.CompareOrdinal(a.RevisionId, b.RevisionId);
            });
            return heads;
        }

        /// <summary>Parents named by revisions here that are not here themselves.</summary>
        public List<string> MissingParents()
        {
            var missing = new List<string>();
            foreach (RemoteRevisionIndex revision in Revisions.Values)
                foreach (string parent in revision.ParentRevisionIds)
                    if (!Revisions.ContainsKey(parent) && !missing.Contains(parent))
                        missing.Add(parent);
            return missing;
        }

        public bool IsAncestor(string maybeAncestor, string ofRevision)
        {
            if (maybeAncestor == null || ofRevision == null) return false;
            var seen = new HashSet<string>();
            var stack = new Stack<string>();
            stack.Push(ofRevision);
            while (stack.Count > 0)
            {
                string id = stack.Pop();
                if (!seen.Add(id)) continue;
                if (id == maybeAncestor) return true;
                RemoteRevisionIndex revision;
                if (Revisions.TryGetValue(id, out revision))
                    foreach (string parent in revision.ParentRevisionIds)
                        stack.Push(parent);
            }
            return false;
        }

        /// <summary>
        /// Walk parents from a revision until a note revision turns up. Used to
        /// restore a deleted note on a machine that never held its content.
        /// </summary>
        public RemoteRevisionIndex NearestNoteRevision(string fromRevisionId)
        {
            var seen = new HashSet<string>();
            var queue = new Queue<string>();
            if (fromRevisionId != null) queue.Enqueue(fromRevisionId);
            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                if (!seen.Add(id)) continue;
                RemoteRevisionIndex revision;
                if (!Revisions.TryGetValue(id, out revision)) continue;
                if (revision.Kind == Codes.KindNote) return revision;
                foreach (string parent in revision.ParentRevisionIds) queue.Enqueue(parent);
            }
            return null;
        }

        private bool DetectCycle()
        {
            // Iterative three-colour walk. Recursion would be shorter and would
            // also blow the stack on a note with thousands of revisions, which
            // a year of daily edits produces without trying.
            var state = new Dictionary<string, int>(); // 1 = on the path, 2 = finished
            foreach (string start in Revisions.Keys)
            {
                if (state.ContainsKey(start)) continue;
                var stack = new Stack<KeyValuePair<string, int>>();
                stack.Push(new KeyValuePair<string, int>(start, 0));
                while (stack.Count > 0)
                {
                    KeyValuePair<string, int> frame = stack.Pop();
                    string id = frame.Key;
                    if (frame.Value == 1) { state[id] = 2; continue; }
                    int colour;
                    if (state.TryGetValue(id, out colour) && colour == 2) continue;
                    state[id] = 1;
                    stack.Push(new KeyValuePair<string, int>(id, 1));
                    RemoteRevisionIndex revision;
                    if (!Revisions.TryGetValue(id, out revision)) continue;
                    foreach (string parent in revision.ParentRevisionIds)
                    {
                        if (!Revisions.ContainsKey(parent)) continue;
                        int parentColour;
                        if (state.TryGetValue(parent, out parentColour))
                        {
                            if (parentColour == 1) return true;
                            continue;
                        }
                        stack.Push(new KeyValuePair<string, int>(parent, 0));
                    }
                }
            }
            return false;
        }
    }
}
