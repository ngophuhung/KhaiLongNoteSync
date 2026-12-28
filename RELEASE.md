# Release process

Every release of Khai Long Note Sync is scanned on
[VirusTotal](https://www.virustotal.com/gui/home/upload) before it is
announced, and the results are published with the release. This page is the
checklist, and the honest limits of what the scan proves.

## Checklist

Releases are built by the `Release` workflow (`.github/workflows/release.yml`).
Nobody builds a release zip by hand, because the file people download has
to be the file that was scanned, and a hand-built zip is one forgotten
step away from being neither. Nobody creates the tag or the release by
hand either: pushing a new version to `main` releases it automatically,
build first, publish after.

1. Bump `AssemblyVersion`/`AssemblyFileVersion` in
   `src/KhaiLongNoteSync/Properties/AssemblyInfo.cs` and push to `main`.
   That push is the release trigger; there is no separate tagging step.
2. The workflow reads the version from the code. If that version's tag
   already exists, the push did not bump the version and the run skips
   quietly, ending green. If the tag does not exist yet, the workflow
   builds the x64 and x86 zips on the pinned `windows-2022` image
   (running the core tests as part of the build), computes each zip's
   SHA-256, and only then creates the tag and the GitHub Release with
   both zips attached and the hashes in the notes. The notes say
   "awaiting VirusTotal scan" at this point, and the release is not
   announced yet. Release runs queue instead of racing, and the tag is
   checked again right before creation, so two quick pushes cannot
   publish the same version twice.
3. Scan each zip on VirusTotal by its public release download URL (the
   URL tab on the upload page), so the exact bytes people download are
   the bytes that were scanned. Uploading the file by hand proves the
   same thing; the URL is simply harder to get wrong.
4. Record, in the release history below and in the release notes, for
   each architecture: the file name, its SHA-256, and the link to its
   VirusTotal result. The hash is what ties the scan to the file: a
   reader can hash their download and check it is the same bytes that
   were scanned.
5. If a file changes by even one byte — a rebuild, a re-zip, a renamed
   entry — the old scan no longer describes it. That is a new version
   with a new tag, not a quiet replacement of the asset.

Running the workflow by hand (Actions → Release → Run workflow, type the
version) and pushing a `v*` tag still work as fallbacks, with the same
checks: the version must match the DLL, an existing tag is never moved
or overwritten, and a release that already carries both zips is skipped
rather than rebuilt over.

Until the release workflow is in place, the same rules apply to CI
artifacts by hand: download the exact x64 and x86 zips, compute
`Get-FileHash .\<file>.zip -Algorithm SHA256` in PowerShell, upload each
zip to VirusTotal, and record the hashes and result links below before
announcing anything.

The plugin checks GitHub once a day for a newer release and announces it
in its panel. Its "Update now" button downloads this repository's zip for
the machine's architecture and installs it only after the zip's SHA-256
matches both the digest GitHub publishes for the asset and the hash in
the release notes, which is why step 5 is not paperwork: those published
hashes are what the button verifies against. Nothing downloads or
installs without the button, and installing by hand from the release
page works as before.

## What the scan does and does not prove

A clean VirusTotal result means many antivirus engines, on that day, did
not detect anything in that exact file. That is real evidence, and it is
not a certificate: it cannot prove a file is safe, only that no engine
recognised it as harmful. The source is public and the build runs in
public CI for the same reason — the scan is one check among several, not
a substitute for being able to read the code.

The DLL is not code-signed yet. Unsigned binaries, especially ones that
talk to the network and store a token, are exactly what heuristic engines
flag by mistake, and Windows SmartScreen may warn about an unknown
publisher. If some engines flag a release, the result is published as it
stands, with an explanation of what was flagged and why it is believed to
be a false positive. Hiding a flagged result would make the clean ones
worthless.

## For people downloading

Before installing, check the SHA-256 of your download against the release
notes, and open the VirusTotal link to see the scan of that exact file.
If the hash differs, do not install it: you have different bytes from the
ones that were scanned, whatever the file name says.

## Release history

### 0.1.9.0 — scanned 2026-12-28

"Update now": the new-version dialog and the panel banner gain a button
that downloads this repository's zip for the machine's architecture,
verifies its SHA-256 against the published asset digest and the release
notes (a mismatch discards the download and installs nothing), stages
the DLL beside the user's settings, backs the current DLL up, and swaps
it only after Notepad++ closes — reopening Notepad++ when asked, or
applying on the next close the user makes themselves. A plugin folder
under Program Files asks for administrator permission for the swap;
declining leaves the current version untouched. This replaces the
notice-only design of 0.1.4.0 at the author's request on 2026-12-28.

Published as the
[v0.1.9 GitHub Release](https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/v0.1.9).
Both release zips were scanned on VirusTotal on 2026-12-28 and came
back clean: **0/68** on x64 and **0/67** on x86, no engine detected
anything in either zip that day. The hash of each scanned file matches
the table in the release notes, so the scan covers the exact bytes
people download. As above, that is evidence, not a certificate.

| File | SHA-256 | VirusTotal |
| --- | --- | --- |
| `KhaiLongNoteSync-v0.1.9-x64.zip` | `c873160cac0ff938bee3fe3c62f9587303854213ff9566edff30f6d726397ad2` | [0/68, 2026-12-28 04:26 UTC](https://www.virustotal.com/gui/file/c873160cac0ff938bee3fe3c62f9587303854213ff9566edff30f6d726397ad2) |
| `KhaiLongNoteSync-v0.1.9-x86.zip` | `fb213ae4cf81f678a3521c02976496b15ffb27b0a4b9a247d69855e4e2a41574` | [0/67, 2026-12-28 04:27 UTC](https://www.virustotal.com/gui/file/fb213ae4cf81f678a3521c02976496b15ffb27b0a4b9a247d69855e4e2a41574) |

### 0.1.8.0 — scanned 2026-12-22

The panel's counts no longer sit side by side unexplained. On
2026-12-22 one machine showed 149 notes and the other 40, with a
"Drive lists N revisions; this machine remembers N" that read like a
second note count. The summary line now splits this machine's notes by
their real per-row state — "This machine: 149 notes, of which 39
synced, 109 waiting to sync, 1 held back by the secret guard" — and the
Drive line names itself and explains itself: "On Drive: 40 revisions
(a note edited many times has many revisions, so this differs from the
note count)", plus, when something is held back, that a gap between
machines equal to the held-back count is by design. The "this machine
remembers" count is gone from the ordinary interface and from the
copied panel summary, which carries the same split counts and the same
explanation in both languages.

A sync run also shows real progress now — asking Drive, checking notes
X of Y, uploaded X of Y waiting notes — instead of a bare "syncing…"
that jumped at the end. And the pushes a run decides on upload together
with at most four in flight: each envelope is immutable with its id
allocated before the upload, results are applied back one by one in
order, and a quota, auth or offline answer stops new uploads from
starting, so a bulk first push is faster without anything landing
differently or overwriting anything.

Published as the
[v0.1.8 GitHub Release](https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/v0.1.8).
Both release zips were scanned on VirusTotal on 2026-12-22 and came
back clean: **0/68** on x64 and **0/67** on x86, no engine detected
anything in either zip that day. The hash of each scanned file matches
the table in the release notes, so the scan covers the exact bytes
people download. As above, that is evidence, not a certificate.

| File | SHA-256 | VirusTotal |
| --- | --- | --- |
| `KhaiLongNoteSync-v0.1.8-x64.zip` | `6170929c9ca738eebb75b79380b878ef12084aaff70a2549bf2aacdcf052abea` | [0/68, 2026-12-22 08:09 UTC](https://www.virustotal.com/gui/file/6170929c9ca738eebb75b79380b878ef12084aaff70a2549bf2aacdcf052abea) |
| `KhaiLongNoteSync-v0.1.8-x86.zip` | `f2187eb0fb0e352e784805ae094326cfb1da28a18fc969c67fea39bafa0f3dfe` | [0/67, 2026-12-22 08:10 UTC](https://www.virustotal.com/gui/file/f2187eb0fb0e352e784805ae094326cfb1da28a18fc969c67fea39bafa0f3dfe) |

### 0.1.7.0 — scanned 2026-12-22

The Google account menu now describes the account as it stands, in the
same session: signed in, the account item names the account
("Đã đăng nhập: …" / "Signed in: …") and opens the status, sign-in is
greyed out and sign-out is live; signed out, the reverse; missing the
hidden-folder permission, the account item says so and sign-in becomes
"sign in again to grant it". The menu repaints at startup, after
sign-in, sign-out and application-ID changes, and after each sync, so a
withdrawn permission shows without a restart. Notepad++ fixes the item
list at load, so labels and greyed state change in place rather than
items appearing or disappearing; renaming now goes through the Unicode
menu APIs so Vietnamese labels survive it.

The panel's right-click menu gains "Copy this row's status" and "Copy
the panel summary", for pasting into a bug report or a question. A row
copy carries title, status, last machine, last edited time and the
reason when held back, conflicted or in error — never the note's
content. The summary carries account, machine, note count, held-back
count, last sync and the Drive revision counts. A line in the panel
confirms the copy.

The About box now says which version is running, taken from the
assembly rather than a remembered string, with the loaded DLL's
architecture, the signed-in account, this machine's name, and buttons
to the home page and the releases. The diagnostic log folder is
"logs" from this version; older logs stay in the previous folder,
untouched.

Published as the
[v0.1.7 GitHub Release](https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/v0.1.7),
the first release the automatic workflow produced on its own: the push
that landed the workflow built both zips first and only then created
the tag and the release. Both release zips were scanned on VirusTotal
on 2026-12-22 and came back clean: **0/67** on x64 and **0/68** on
x86, no engine detected anything in either zip that day. The hash of
each scanned file matches the table in the release notes, so the scan
covers the exact bytes people download. As above, that is evidence,
not a certificate.

| File | SHA-256 | VirusTotal |
| --- | --- | --- |
| `KhaiLongNoteSync-v0.1.7-x64.zip` | `bad21c2df2b1f003a3de6eaf41606a340e51902a50c42fc72f94f28145172c4b` | [0/67, 2026-12-22 07:42 UTC](https://www.virustotal.com/gui/file/bad21c2df2b1f003a3de6eaf41606a340e51902a50c42fc72f94f28145172c4b) |
| `KhaiLongNoteSync-v0.1.7-x86.zip` | `05bcedf9a6eebfac220a2fd911cd80525c4c55548ce5dde99483e7ca132dc890` | [0/68, 2026-12-22 07:43 UTC](https://www.virustotal.com/gui/file/05bcedf9a6eebfac220a2fd911cd80525c4c55548ce5dde99483e7ca132dc890) |

### 0.1.6.0 — scanned 2026-12-22

Fixes dialog text gluing words together: a multiline WinForms text box
only breaks lines on CRLF and swallows a lone LF, so the adoption
result showed the safety-copy path fused to the sentence after it.
Every read-only dialog body now has its newlines respelled at the one
door they all pass through, and the safety-copy path sits on its own
line with a blank line before the next sentence, in both languages.
The adoption result also names the panel's menu path (Plugins, then
KhaiLongNoteSync, then the panel item) and carries an Open panel
button beside Close; every other message outside the panel that
points at it now spells out that path too.

Published as the
[v0.1.6 GitHub Release](https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/v0.1.6).
Both release zips were scanned on VirusTotal on 2026-12-22 and came
back **0/68**: no engine detected anything in either zip that day.
The hash of each scanned file matches the table in the release
notes, so the scan covers the exact bytes people download. As
above, that is evidence, not a certificate.

| File | SHA-256 | VirusTotal |
| --- | --- | --- |
| `KhaiLongNoteSync-v0.1.6-x64.zip` | `e5a58fb42ea3dbc8d87dc29bdf48905aa690af9f84162d32f9d6330729f7f897` | [0/68, 2026-12-22 07:32 UTC](https://www.virustotal.com/gui/file/e5a58fb42ea3dbc8d87dc29bdf48905aa690af9f84162d32f9d6330729f7f897) |
| `KhaiLongNoteSync-v0.1.6-x86.zip` | `814f8d5f8795c1ad819ecada959a04138210eb099200ee168357d4b14e22a401` | [0/68, 2026-12-22 07:32 UTC](https://www.virustotal.com/gui/file/814f8d5f8795c1ad819ecada959a04138210eb099200ee168357d4b14e22a401) |

### 0.1.5.0 — awaiting VirusTotal scan

Fixes an adoption bookkeeping bug found in review: a ticked old tab was
marked decided before its note had actually been saved, so a failed save
could drop the tab from every future adoption dialog, and the panel's
waiting count could report 0 while tabs were still waiting. A tab is now
decided only when its note has landed or the user deliberately left it
unticked; a failed tab stays waiting and is offered again after a
restart. The daily update-check stamp likewise now records a real answer
from GitHub, not a failed attempt. CI artifacts for this version still
need their VirusTotal scan before the release is announced: scan the
exact x64 and x86 zips, then record each SHA-256 and result link here.
Until then this version is not a published release.

### 0.1.4.0 — awaiting VirusTotal scan

Adds the daily update check: the panel and a short dialog announce a
newer GitHub release, with skip-this-version and turn-off choices, and
never download or install anything. CI artifacts for this version still
need their VirusTotal scan before the release is announced: scan the
exact x64 and x86 zips (by public URL once the first tagged release
exists, by upload until then), then record each SHA-256 and result link
here. Until then this version is not a published release, whatever the
artifacts are called.

### 0.1.3.0 — awaiting VirusTotal scan

CI artifacts for this version still need their VirusTotal scan before the
release is announced: upload the exact x64 and x86 zips, then record each
SHA-256 and result link here. Until then this version is not a published
release, whatever the artifacts are called.

### 0.1.2.0 — scanned 2026-12-22

CI run 9 artifacts, scanned on VirusTotal on 2026-12-22. Both files came
back **0/67**: no engine detected anything in either zip that day. As
above, that is evidence, not a certificate — it shows many engines
recognised nothing harmful in these exact bytes, and it cannot prove a
file is safe.

| File | SHA-256 | VirusTotal |
| --- | --- | --- |
| `KhaiLongNoteSync-spike-x64.zip` | `11f1e17ed1c94d0c67f6b5d359777347aec57e0025d1e61d2603c662aba349ae` | [0/67, 2026-12-22](https://www.virustotal.com/gui/file/11f1e17ed1c94d0c67f6b5d359777347aec57e0025d1e61d2603c662aba349ae/detection) |
| `KhaiLongNoteSync-spike-x86.zip` | `19ba8130f06399d1db7742d24796ce3d6960b3ed62e725705a4d784a7e5ffbff` | [0/67, 2026-12-22](https://www.virustotal.com/gui/file/19ba8130f06399d1db7742d24796ce3d6960b3ed62e725705a4d784a7e5ffbff) |
