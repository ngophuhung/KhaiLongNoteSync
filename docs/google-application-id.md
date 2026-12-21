# The Google application ID

This page covers one setting from three sides: what the plugin does when a
build has no ID, how to give it an ID from your own Google Cloud project, and
what a release build needs so that it carries the shared one.

## Which ID is in use

The plugin looks in two places, in this order:

1. **An ID you pasted yourself**, under Plugins → KhaiLongNoteSync → "Google
   application ID (advanced)". It lives in the plugin configuration folder on
   that machine, with the secret protected for your Windows account. It is
   never synced anywhere, and it never appears in a log.
2. **The ID built into a release**, if the build was given one. Official
   releases are; builds from source and ordinary CI builds are not.

If neither exists, the Google commands say so in plain words and offer both
ways forward. They don't send you to a Google error page to find out.

One case is deliberately not smoothed over. If you pasted an ID and the plugin
can't read it — the configuration folder was copied from another machine or
another Windows account, say — the plugin stops and explains, rather than
falling back to the built-in ID. Falling back would open a different, empty
hidden folder, and an empty hidden folder looks exactly like a disaster.

## Why you might want your own

Google gives every application a Drive API quota, and a release build's ID is
shared by everyone who installed it. With a handful of users you'll never
notice. If the plugin gets popular, Google will throttle calls at busy
moments and syncing will slow down for everyone at once. I can't make it
faster when that happens: there's no server of mine in the middle to upgrade,
and the quota is Google's to set.

Your own ID takes you out of the shared quota altogether. That's the whole
reason the setting exists.

The trade-off is real, so here it is before the instructions rather than
after. The hidden folder belongs to the application ID, so a new ID opens an
empty folder. Your notes in the old folder aren't deleted — they're still in
your Drive, under the old identity — but the plugin won't be looking at them.
Moving notes between folders is a deliberate, confirmed step in the design,
and it isn't built yet. In the current build nothing syncs at all, so there's
nothing to move; when syncing arrives, don't switch IDs on a machine with
notes you care about until the migration step exists and you've read what it
promises.

## Creating your own project

It takes a few minutes and it costs nothing. The Drive API's standard tier
doesn't generate a bill — calls past the quota get throttled instead — and
being charged would mean deliberately registering for Google's Scaled Tier,
which you shouldn't do and this plugin never needs.

1. **Create a separate project** in the
   [Google Cloud Console](https://console.cloud.google.com/), and give it a
   name you'll still recognise in a year.
2. **Remove billing immediately, then check with your own eyes.** This is a
   real trap rather than extra caution: if your Google account has exactly one
   billing account, the Console may attach it to the new project without
   asking. Go to Billing → My Projects, find the new project's row, and if the
   billing column isn't empty, use its Actions menu to disable billing. Read
   the project name in the confirmation dialog before you confirm, because
   your other projects are in the same list. Reload the page afterwards and
   look at the row again. A project with no billing attached is a structural
   guard: nobody, including you on a tired evening, can switch on something
   that costs money in it.
3. **Enable only the Google Drive API**, under APIs & Services → Library. If
   the Console invites you to raise quotas, register for a paid tier or attach
   billing to unlock something, close the invitation.
4. **Configure the app** in the Google Auth Platform. Give it a name and a
   support address you actually read, choose **External** for the audience,
   and add exactly three scopes under Data Access:

   | Scope | Why |
   |---|---|
   | `https://www.googleapis.com/auth/drive.appdata` | The hidden application folder. Google classifies it as non-sensitive, and it doesn't let the plugin see anything else in your Drive |
   | `openid` | Knowing which account signed in |
   | `https://www.googleapis.com/auth/userinfo.email` | Showing you that account, so notes don't go into the wrong one |

   Don't add `profile`, and don't add any other Drive scope. If `drive`,
   `drive.readonly` or `drive.file` shows up in the selected list, remove it.
5. **Create a Desktop app client**, under Google Auth Platform → Clients. Not
   a Web application: the plugin opens your system browser and hears Google's
   answer on a loopback address, which is the desktop flow, so there's no
   redirect URI to register. Prepare somewhere to put the secret first,
   because Google shows it once, at creation, and it can't be viewed or
   downloaded again afterwards. Download the JSON and keep it in your password
   manager rather than your Downloads folder.
6. **Paste the client ID and secret into the plugin**, under "Google
   application ID (advanced)". The ID ends with
   `.apps.googleusercontent.com`.

While the app is in **Testing**, only the test users you list can sign in, and
refresh tokens expire after seven days, so you'll sign in again every week.
That's fine for a first try and annoying to live with. Publishing to
production removes both limits, and because `drive.appdata` is non-sensitive
it doesn't need a sensitive-scope verification — but Google's policy does ask
production apps for a public home page and privacy policy, so read the current
requirements in the Console rather than taking this paragraph as permission.

## For whoever cuts a release

There is no ID in the repository and there shouldn't be one. A release build
gets it from its environment:

- `GOOGLE_OAUTH_CLIENT_ID`
- `GOOGLE_OAUTH_CLIENT_SECRET`

MSBuild properties of the same meaning, `GoogleOAuthClientId` and
`GoogleOAuthClientSecret`, work too. When either route supplies an ID, the
`GenerateEmbeddedGoogleClient` target in the plugin project writes
`Google/EmbeddedClient.Generated.cs` — git-ignored by name and by shape — and
compiles it in. When a build has no ID, the same target writes an empty stub
over that file, so a machine that built a release an hour ago doesn't keep the
identity in the next ordinary build through an incremental compile. The
target checks both values against the characters Google actually uses and
stops the build if they don't match, without printing the value, because a
secret with a quote or a line break in it is a paste that went wrong.

Google says plainly that an installed application can't keep a secret, and the
one in a release DLL is readable by anyone who cares to look. It still doesn't
belong in a public repository: the real risk is somebody else spending the
project's quota or borrowing its name on a consent screen, and there's no
reason to make that easier than it already is.

### What the release workflow needs

The CI workflow that builds every push shouldn't get these secrets. It builds
pull requests, and a build with no ID is exactly what it should be testing,
since that's the state the interface has to handle gracefully. A separate
release workflow, triggered by hand or by a tag, is where they belong. The
only change it needs is the environment on the build step:

```yaml
    steps:
      # ... checkout and MSBuild setup, as in ci.yml ...

      - name: Build the release
        env:
          # Repository secrets, Settings > Secrets and variables > Actions.
          # They reach MSBuild as environment variables, which MSBuild imports
          # as properties; the GenerateEmbeddedGoogleClient target does the
          # rest and never logs a value.
          GOOGLE_OAUTH_CLIENT_ID: ${{ secrets.GOOGLE_OAUTH_CLIENT_ID }}
          GOOGLE_OAUTH_CLIENT_SECRET: ${{ secrets.GOOGLE_OAUTH_CLIENT_SECRET }}
        run: msbuild KhaiLongNoteSync.sln /p:Configuration=Release /p:Platform=${{ matrix.platform }} /m /verbosity:minimal

      - name: Refuse to publish a release with no application ID
        shell: pwsh
        env:
          GOOGLE_OAUTH_CLIENT_ID: ${{ secrets.GOOGLE_OAUTH_CLIENT_ID }}
        run: |
          # An empty secret builds perfectly well and produces a plugin that
          # can't sign in. That failure should happen here, not on somebody's
          # machine. Only the length is printed.
          if ([string]::IsNullOrWhiteSpace($env:GOOGLE_OAUTH_CLIENT_ID)) {
            throw "GOOGLE_OAUTH_CLIENT_ID is empty, so this would not be a release build."
          }
          Write-Host "Application ID present, $($env:GOOGLE_OAUTH_CLIENT_ID.Length) characters."
```

Put the check before the build if you'd rather fail in seconds. Either way,
keep it: a release that silently ships without an ID is a support thread
waiting to happen, even though the plugin explains itself when it happens.

Two habits worth keeping alongside it. Don't add the secrets to a workflow
that runs on pull requests from forks, and don't echo them into a log to debug
a build — GitHub masks known secret values, but a value that's been through a
transformation isn't known any more.
