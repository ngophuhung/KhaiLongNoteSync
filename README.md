# Khai Long Note Sync

*Tiếng Việt: [README.vi.md](README.vi.md)*

> **Status: tab sync is wired up, a real Google sign-in has succeeded,
> and syncing between two real machines is verified.**
>
> All three pieces now exist. The sync core decides what two machines owe
> each other, the Google layer signs you in through your system browser and
> talks to the hidden application folder in Drive, and the editor side turns
> new note tabs into local files, adopts old unsaved tabs through a dialog
> you control, autosaves, polls the Changes feed, and applies remote content
> without stealing your caret. A status panel shows every note, every
> conflict and everything that needs a human to look at it.
>
> Here is the part that matters before you trust it with anything: a real
> sign-in against a real Google account succeeded on 2026-12-22, consent
> screen and all, and that afternoon syncing between two real machines
> was verified end to end: both machines converged on the same 149
> notes, with 1 note held back by the secret guard on the machine it
> came from. The logic that can lose a note is covered by automated
> tests, and the plugin builds clean in CI. Try it with a harmless note
> first. Don't adopt a screen full of old drafts on the first run.
>
> Two safety properties are worth knowing up front. Until you sign in, the
> plugin doesn't touch a single tab. And tabs that were already open when
> Notepad++ started are never adopted quietly, however much you edit them —
> they wait for the adoption dialog, because old drafts are exactly where
> the sensitive things live.

## Why this exists

A lot of people use Notepad++ the same way I do: press Ctrl+N, type a note,
never save it anywhere, and trust that the tab will still be there tomorrow.
It usually is — on that one machine. The note lives in Notepad++'s backup
folder, so the moment you sit down at a different computer, it's gone from
view even though nothing actually deleted it.

Khai Long Note Sync is meant to make those unsaved note tabs follow you
between your Windows machines through Google Drive. You type a note at one
desk, open Notepad++ at another, and the tab is there, ready to keep editing.
No picking a folder, no remembering a filename, no emailing yourself text.

## What the finished plugin is supposed to do

This is the design, not a feature list of the current build. I'm not
promising a release date.

- **Sign in with Google, once per machine.** The plugin talks to the Drive
  API itself. You don't need Google Drive for Desktop, there's no virtual
  drive letter, and your tabs never open a file that lives in the cloud —
  each machine keeps ordinary local files, so a dead network connection
  can't make Notepad++ hang or claim a file vanished.
- **Notes live in the app's hidden folder.** The plugin asks for one narrow
  permission, `drive.appdata`, which gives it access to a hidden
  per-application folder (`appDataFolder`) and nothing else. It cannot see
  the rest of your Drive — not your documents, not your photos, not even the
  names of your files. That's something you can verify yourself on Google's
  consent screen, rather than something you have to take my word for. On that
  screen, tick the box "See, create, and delete its own configuration data in
  your Google Drive": Google lets you finish signing in without it, but then
  syncing cannot work, and the plugin will say so and ask you to sign in again. The
  trade-off is real too: hidden notes don't show up in Drive on the web or on
  your phone, so the design includes a full local copy on every machine, an
  export-everything command. Periodic backups are still on the list, not in
  the build. Hidden also doesn't mean
  encrypted; encryption of the cloud copy is planned for a later phase, and
  the design says so out loud.
- **Conflicts keep both versions.** Every version of a note is stored as its
  own immutable file, so no machine ever overwrites another machine's work.
  If you edit the same note in two places, the plugin shows you both versions
  and lets you choose. It won't quietly pick a winner based on which computer
  had the more optimistic clock. Deleting works the same way: closing a tab
  just closes it on that machine, while deleting everywhere is a separate,
  explicit action that stays recoverable for a while.
- **Existing unsaved tabs get adopted, carefully.** A one-time flow backs up
  `session.xml` and the backup folder first, shows you the tabs it found so
  you can choose, and checks its own counts afterward. Nothing gets deleted
  and `session.xml` isn't edited, so the backup it took first is a real way
  back, though there's no one-click undo button yet.
- **A status panel you can actually inspect.** Which notes are synced, which
  are waiting for a network, which conflict, which machine edited last and
  when. Sync you can't see is sync you won't trust, and if you don't trust it
  you'll go back to copying files by hand.
- **A guard against syncing secrets.** Unsaved tabs are exactly where people
  paste tokens and private keys "just for a minute." The plugin is designed
  to hold back notes that clearly contain credentials, keep them local, and
  tell you why. That reduces the risk; it doesn't eliminate it, and the
  documentation won't pretend otherwise.

What it deliberately won't do: real-time collaboration, syncing your
Notepad++ settings or plugins, syncing project folders (that's Git's job),
or touching real files you're editing. Carrying unsaved edits of real files
between machines is a later phase, precisely because a bug there could damage
the original file, while a bug in notes sync produces at worst an extra
conflict to sort out.

## Shared quota, in plain terms

This part matters, so I'll explain it the way I'd want it explained to me.

Google gives every application a Drive API quota — a limit on how many API
calls it can make in a given period. Released builds of this plugin all share
one Google application identity, which means everyone using the plugin draws
from the same quota. If only a handful of people use it, you'll never notice.
If it ever gets popular, syncing can get slower for everyone at busy moments,
because Google throttles calls past the limit. I can't make it faster when
that happens. The quota is Google's to set, there's no server of mine in the
middle to upgrade, and no amount of cleverness in the plugin changes the
arithmetic.

If that ever bothers you, there's a clean way out, and it's already in the
menu: create your own Google Cloud project — it takes a few minutes — and
paste your own application ID under "Google application ID (advanced)". Your
quota then belongs to you alone. The same setting is how a build from source
signs in at all, since only official releases carry an ID, and the plugin says
so in plain words when it hasn't got one.
[`docs/google-application-id.md`](docs/google-application-id.md) walks through
creating the project, including the billing trap in the next paragraph.

Because the hidden folder is tied to the application identity, switching IDs
means the plugin finds an empty hidden folder. The design treats that
specific, deliberate move as a migration rather than mistaking an empty
folder for "everything was deleted", and the sync core already refuses to act
on an empty folder without recorded intent — but the migration step itself
isn't built, and the settings dialog says so instead of pretending otherwise.
Nothing syncs in this build, so today there's nothing to move.

Two related facts worth stating clearly:

- **Your notes stay in your Drive.** They sit in the hidden app folder of the
  Google account you signed in with. I can't see their contents, their titles,
  or how many you have. The most the project owner can see is aggregate API
  usage — how many calls the application made, not who made them or what was
  in them.
- **The plugin's Google Cloud project has no billing attached, isn't
  registered for any paid tier, and has only the Drive API enabled.** On the
  standard tier, the Drive API doesn't generate a bill; calls past the quota
  get throttled instead. Getting charged would require deliberately signing
  up for Google's Scaled Tier, which this project will never do. If you create
  your own project for the advanced setting above and your Google account
  already has a billing account, be aware that Google Cloud Console may
  attach that billing account to your new project without asking. Remove
  billing from the project right after creating it, then check with your own
  eyes that it's really gone. You don't need billing for any of this.

## The diagnostic log

The sync design rests on three Notepad++ behaviours the official documentation
doesn't pin down, and a logging spike on a real machine answered the first of
them properly:

1. In what order do Notepad++'s startup notifications arrive when a session
   with unsaved tabs is restored?
2. How does Notepad++ name a tab that has no file yet, and is a buffer's ID
   stable enough to track a tab by?
3. When does Notepad++ actually write `session.xml` and the backup folder —
   continuously, or only on exit?

The log stayed after the spike's test commands left the menu, because a log
you can export is how the next real bug gets understood. It is **off by
default**: listing buffers and the backup folder at every startup is cost
and risk spent on a log nobody asked for, so the detailed log only runs
when you turn it on from the menu. A compact `startup.log` still records
the boot milestones, so a startup failure names its step either way. The menu still offers
a milestone marker, a snapshot of the current tab and session state, a logging
toggle, the log folder, and an export with file paths redacted. It records
metadata and sync outcomes, never note text.

**Interface language.** The plugin follows Notepad++ by default: a Vietnamese
Notepad++ gets a Vietnamese plugin, and everything else gets English,
including an older Notepad++ that can't answer the question. You can also pick
for yourself under the bilingual **Language / Ngôn ngữ** items at the bottom of
the plugin menu, where each language names itself, so nobody has to read the
current menu to find their way out of it. Dialogs switch immediately; menu
labels change the next time Notepad++ starts, because the menu is built when
the plugin loads, and the confirmation dialog says so in the language you just
chose. Log keys stay in stable English whatever you pick, so logs from two
machines still line up.

Logs land in `<plugin config folder>\KhaiLongNoteSync\spike-logs\`, named
`spike-YYYYMMDD-HHmmss-pid<PID>.log`. They contain metadata, which includes
the paths of files you have open. Read a log before you send it anywhere, and
use the redacted export if you're posting in public.

A step-by-step test guide, in Vietnamese, lives in
[`docs/huong-dan-test-spike.md`](docs/huong-dan-test-spike.md). It starts with
backing up your session and recommends trying the first round on a throwaway
portable copy of Notepad++ before letting any of this near notes you care
about. That recommendation isn't boilerplate. Please take it.

CI builds two artifacts, `KhaiLongNoteSync-spike-x64` and
`KhaiLongNoteSync-spike-x86`, each containing
`KhaiLongNoteSync/KhaiLongNoteSync.dll`. Pick the one that matches your
Notepad++ (Help → Debug Info will tell you; x64 Notepad++ needs the x64
DLL, x86 needs x86, and the wrong one simply will not load). Copy the
whole `KhaiLongNoteSync` folder into Notepad++'s `plugins` folder, so the
DLL ends up at `plugins\KhaiLongNoteSync\KhaiLongNoteSync.dll` — for a
typical install that is
`C:\Program Files\Notepad++\plugins\KhaiLongNoteSync\KhaiLongNoteSync.dll`
(x64) or the `Program Files (x86)` equivalent (x86). Copying it into the
Notepad++ folder itself, rather than its `plugins` subfolder, means
Notepad++ never sees it.

**Check the download before you install it.** The DLL is not code-signed
yet, so Windows SmartScreen may warn about an unknown publisher, and an
unsigned binary that talks to the network is exactly what some antivirus
heuristics flag by mistake. Every release is therefore scanned on
[VirusTotal](https://www.virustotal.com/gui/home/upload) and the release
notes publish each zip's SHA-256 next to its scan result: hash your
download (`Get-FileHash` in PowerShell), compare it with the notes, and
open the VirusTotal link to see the scan of those exact bytes. A clean
scan means many engines detected nothing that day; it is evidence, not a
certificate, and [RELEASE.md](RELEASE.md) says plainly what it does and
does not prove, including what happens when an engine flags a release.
The hashes and scan links for each release live in the
[release history](RELEASE.md#release-history) — version 0.1.9.0, scanned
2026-12-28, came back 0/68 on x64 and 0/67 on x86
([x64](https://www.virustotal.com/gui/file/c873160cac0ff938bee3fe3c62f9587303854213ff9566edff30f6d726397ad2),
[x86](https://www.virustotal.com/gui/file/fb213ae4cf81f678a3521c02976496b15ffb27b0a4b9a247d69855e4e2a41574)).
Since 0.1.9.0 the new-version dialog and panel also carry an
**Update now** button, described below.

Releases are automatic: bumping the version in the code and pushing to `main` builds both zips first and only then creates the tag and the release, so there is never an empty release waiting for files. A push that does not bump the version releases nothing.

**New versions announce themselves, and "Update now" installs them.**
Once a day, after the first sync, the plugin asks GitHub's public API
whether a newer release exists — no token, no account, and a failed or
rate-limited check is a log line, not a dialog. When there is one, the
panel and a short dialog offer **Update now**, the release page, skipping
that version, or turning the daily check off. Update now downloads this
project's zip for your architecture, verifies its SHA-256 against the
digest GitHub publishes for the file and the hash in the release notes —
a mismatch discards the download and installs nothing — stages the new
DLL beside your settings, backs the current DLL up, and swaps it only
after Notepad++ closes, reopening Notepad++ if you asked it to. A plugin
folder under Program Files makes Windows ask for administrator permission
for that swap; declining leaves the current version untouched. Installing
by hand from the release page, checking the SHA-256 and VirusTotal link
as above, works exactly as before. Nothing downloads or installs without
the button: a plugin that quietly fetched code from the network would
deserve every antivirus flag it got.

Copying into Program Files needs an administrator account; running
Notepad++ afterwards does not. The plugin never writes to its install
folder. Its data and logs go to the current user's own
`%APPDATA%\Notepad++\plugins\config\KhaiLongNoteSync` (or the plugins
config folder Notepad++ reports, when that is writable for the account
running it), so an install copied in as administrator still works under
an ordinary account.

### If Notepad++ hangs or closes on startup

Remove or rename the `plugins\KhaiLongNoteSync` folder and Notepad++
opens without the plugin; your notes and tabs are untouched either way.
Then look at
`%APPDATA%\Notepad++\plugins\config\KhaiLongNoteSync\logs\startup.log`:
it records one line per startup milestone with the plugin version and
architecture, and the last line is the step that did not finish. Check
the file before attaching it anywhere, since it contains local paths.

## Building from source

The plugin is C# on .NET Framework 4.8, built on the
[NppCSharpPluginPack](https://github.com/molsonkiko/NppCSharpPluginPack)
framework. CI runs on a pinned `windows-2022` runner, because newer runner
images have been reported to lack the .NET Framework 4.8 Developer Pack, and
the framework's IL-rewriting step is old enough that I don't want to discover
its limits by accident.

To build locally, you need Windows with Visual Studio 2022 and the .NET
Framework 4.8 Developer Pack, then MSBuild against `KhaiLongNoteSync.sln` at the repository root
for the x64 or x86 configuration. The CI workflow in `.github/workflows/` is
the authoritative recipe — if this paragraph and the workflow ever disagree,
believe the workflow. The framework's CopyBin step, which copied the built DLL straight into
Program Files after each build, was removed when the framework was vendored;
building here has no side effects outside `bin/`.

There are no secrets in this repository. A release build takes its Google
client ID and secret from its environment — GitHub Actions secrets named
`GOOGLE_OAUTH_CLIENT_ID` and `GOOGLE_OAUTH_CLIENT_SECRET` — and MSBuild
generates a git-ignored file from them; a build without them writes an empty
stub over that file, so an ordinary build never inherits a release's identity
through an incremental compile. For a desktop app Google itself notes that the
client can't truly keep a secret, since it ships inside the DLL, but not
scattering it around is still the right habit. The workflow snippet a release
needs is in [`docs/google-application-id.md`](docs/google-application-id.md);
the CI workflow that builds every push deliberately doesn't get those secrets.

The tests run on Linux as well as in Windows CI, and they cover the Google
layer against a simulated Google as well as the sync core. See
[`tests/README.md`](tests/README.md).

## License and credit

Apache License 2.0. Use it, fork it, modify it, ship your own version — that's
the point of putting it here in the open from the start.

The C# plugin framework is
[NppCSharpPluginPack](https://github.com/molsonkiko/NppCSharpPluginPack),
also Apache 2.0. Notepad++ itself is the work of its own authors and
contributors; this plugin is an independent project and isn't affiliated with
or endorsed by them, or by Google.

## Contributing

Right now the most useful contribution isn't code. It's a diagnostic log from a
real Windows machine, especially if your setup is unusual: portable install,
a custom `-settingsDir`, cloud settings turned on, a second Notepad++ window,
dark mode, tabs with names that didn't come from a file. Tell me your Notepad++
version, whether it's x64 or x86, and which step of the test guide behaved
differently than described. Redact the log first if you're attaching it to a
public issue — the plugin has a command for exactly that.

Beyond that, issues and pull requests are welcome. Two ground rules I'd ask you
to respect, because they're the reason this plugin exists at all: no change
that can silently lose or overwrite a note, and no change that widens the
Google permission beyond `drive.appdata` without a very good, very public
reason. When the code isn't sure whether two things are the same note, it
should ask or keep both. A visible duplicate is a nuisance; a silent wrong
merge is data loss.
