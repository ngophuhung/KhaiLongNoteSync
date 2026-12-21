# Sync core and Google layer tests

The sync core in `src/KhaiLongNoteSync/Core` knows nothing about Notepad++,
HTTP or Google. That separation exists so the logic that can lose a note — the
three-way comparison, conflicts, tombstones, the offline queue, the secret
guard, the refusal to read an empty store as a mass deletion — runs under
automated tests instead of being checked by hand in an editor.

The central tests put two simulated machines, each with its own folder and its
own clock, against one in-memory store. The store can be told to misbehave: go
offline, let an upload land while its answer does not, return an empty or
truncated listing, damage bytes in storage, present a file from a newer build.
Sync bugs live in the order things happen between machines, so that is what the
tests drive.

The Google layer in `src/KhaiLongNoteSync/Google` gets the same treatment, at
the HTTP seam. A test stands in for Google by answering requests, which is how
the cases that matter become reachable at all: a listing that loops or repeats
a file, a create whose answer was lost, four parents spilling out of a
124-byte Drive property, a Drive that's full rather than throttled, a refresh
token Google has rejected, a consent screen where the Drive box was unticked.
A second fake is a small working hidden folder — paging two files at a time,
parsing multipart bodies rather than accepting them on trust — so two
simulated machines sync through the real Drive code instead of around it.

No test touches the network, and no test carries a real token, address or
application ID; every such value is assembled from obviously invented pieces.
The one real socket is the loopback listener, where the test plays the
browser's part itself. On a machine that intercepts outbound TCP, that test
says so and steps aside; on Windows CI it runs for real, alongside the DPAPI
test, which needs an actual Windows user.

The editor's pure decisions live here too, in `Core/EditorLogic.cs`, because
they are the ones that can pair a draft with the wrong backup file: which
paths count as untitled, the smallest edit that turns one version into
another without cutting a Vietnamese character in half, a session file with
missing attributes, and adoption candidates where the same tab name appears
twice. A name is never an identity in any of it. Deferred deletions are here
as well — a tombstone that arrives while a tab is open waits, and typing
while it waits makes it a conflict rather than a deletion.

None of this is a substitute for a real account. The layer hasn't been through
one yet, and the first real sign-in may still teach us something.

## Running them

On Linux, or anywhere with the .NET SDK:

```bash
dotnet run --project tests/KhaiLongNoteSync.CoreTests/KhaiLongNoteSync.CoreTests.Net8.csproj
```

Pass a word after `--` to run only the tests whose names contain it.

On Windows there is nothing extra to do. The test project is in the solution as
a net48 console program that runs itself after it builds, so building the
solution — which is what CI does, in Debug and Release, x64 and x86 — runs the
tests and fails the build if any of them fail. Set `RunCoreTests` to `false` if
you want a build without them.

There is no test framework and no package restore here. The runner prints a
line per test and exits non-zero on failure, which works in both places and
cannot break because an adapter changed its mind about a target framework.
