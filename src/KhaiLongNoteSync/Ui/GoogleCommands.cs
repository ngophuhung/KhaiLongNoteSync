using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Google;
using KhaiLongNoteSync.Spike;
using KhaiLongNoteSync.Windows;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// The Google menu: sign in, see where things stand, look inside the hidden
    /// folder without touching it, paste your own application ID, sign out.
    ///
    /// Tab syncing lives in Editor/TabSyncController, which borrows the
    /// session and the Drive store from here so the process holds one of
    /// each. The diagnostic still lists and counts the hidden folder with
    /// nothing uploaded, which is the command to run on a new machine first.
    ///
    /// Every command says how it went. A write that reloads in silence leaves
    /// the user guessing, and a sign-in is exactly the place where guessing
    /// turns into "I think it worked, so my notes must be safe".
    /// </summary>
    internal static class GoogleCommands
    {
        private static string _pluginDir;
        // Set when a sign-in finished without the hidden-folder tick box.
        // Nothing usable is stored then, so the session alone cannot tell
        // the menu why sign-in is being offered again.
        private static bool _missingPermission;
        private static IHttpTransport _transport;

        public static void Init(string pluginDir)
        {
            _pluginDir = pluginDir;
        }

        /// <summary>One transport for the process, because one HttpClient is the right number.</summary>
        private static IHttpTransport Transport
        {
            get { return _transport ?? (_transport = new HttpClientTransport()); }
        }

        internal sealed class Context
        {
            public GoogleSettingsStore Settings;
            public ClientResolution Client;
            public GoogleAuthClient Auth;
            public GoogleSession Session;      // null when there is no application ID
            public DriveAppDataStore Drive;
        }

        internal static Context Build()
        {
            var settings = new GoogleSettingsStore(_pluginDir, new DpapiSecretProtector());
            var retry = new RetryPolicy();
            var auth = new GoogleAuthClient(Transport, retry);
            ClientResolution client = settings.ResolveClient();
            var context = new Context { Settings = settings, Client = client, Auth = auth };
            if (client.HasCredentials)
            {
                context.Session = new GoogleSession(client.Credentials, settings, auth, null);
                context.Drive = new DriveAppDataStore(context.Session, settings, Transport, retry, null);
            }
            return context;
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// Make the menu describe the account as it stands right now, in
        /// this session: signed in, the account item names the account,
        /// sign-in is greyed and sign-out is live; signed out, the reverse;
        /// missing the hidden-folder permission, the account item says so
        /// and sign-in becomes "sign in again to grant it". Notepad++ fixes
        /// the item list at load, so labels and greyed state are what can
        /// change in place — that is enough to stop the menu offering sign-in
        /// and sign-out at once with no account named.
        ///
        /// Called at READY, after sign-in, sign-out and application-ID
        /// changes, and after each sync, because a sync is where a withdrawn
        /// permission first shows. Never at setInfo: reading the stored
        /// session is disk and DPAPI work, and startup stays lean.
        /// </summary>
        public static void RefreshAccountMenu()
        {
            try
            {
                Context context = Build();
                bool signedIn = context.Session != null && context.Session.IsSignedIn;
                bool missing = _missingPermission ||
                    (context.Session != null &&
                     (GoogleOAuth.IsDrivePermissionProblem(context.Session.RejectedCode) ||
                      GoogleOAuth.IsDrivePermissionProblem(Editor.TabSyncController.LastErrorCode)));
                AccountMenuState state = AccountMenu.Compute(signedIn,
                    signedIn ? context.Session.Email : null, missing,
                    Strings.CurrentLanguage == UiLanguage.Vietnamese);
                IntPtr pluginsMenu = NppApi.PluginsMenuHandle();
                if (pluginsMenu == IntPtr.Zero) return;
                var names = Kbg.NppPluginNET.PluginInfrastructure.PluginBase
                    .GetUntranslatedFuncItemNames();
                if (names.Count <= Kbg.NppPluginNET.Main.MenuSignOutIndex) return;
                names[Kbg.NppPluginNET.Main.MenuSignInIndex] = state.SignInLabel;
                names[Kbg.NppPluginNET.Main.MenuAccountIndex] = state.AccountLabel;
                names[Kbg.NppPluginNET.Main.MenuSignOutIndex] = state.SignOutLabel;
                Kbg.NppPluginNET.PluginInfrastructure.PluginBase
                    .ChangePluginMenuItemNames(pluginsMenu, names);
                Kbg.NppPluginNET.PluginInfrastructure.PluginBase
                    .SetPluginMenuItemEnabled(pluginsMenu,
                        Kbg.NppPluginNET.Main.MenuSignInIndex, state.SignInEnabled);
                Kbg.NppPluginNET.PluginInfrastructure.PluginBase
                    .SetPluginMenuItemEnabled(pluginsMenu,
                        Kbg.NppPluginNET.Main.MenuAccountIndex, state.AccountEnabled);
                Kbg.NppPluginNET.PluginInfrastructure.PluginBase
                    .SetPluginMenuItemEnabled(pluginsMenu,
                        Kbg.NppPluginNET.Main.MenuSignOutIndex, state.SignOutEnabled);
                // The kind, never the address: the menu shows the email to
                // the person sitting there, a log travels further.
                SpikeLog.Write("account_menu", "kind", state.Kind.ToString());
            }
            catch (Exception ex)
            {
                // A menu that failed to repaint is a cosmetic fault; it must
                // never take a sign-in or a sync down with it.
                SpikeLog.WriteException("account_menu", ex);
            }
        }

        public static void CommandSignIn()
        {
            Guard("google_sign_in", delegate
            {
                Context context = Build();
                if (!RequireClient(context)) return;
                if (context.Session.IsSignedIn &&
                    MessageBox.Show(GoogleStrings.AlreadySignedIn(context.Session.Email),
                        GoogleStrings.Caption, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                SignIn(context);
            });
        }

        /// <summary>The sign-in itself, shared with the diagnostic. True when this machine ends up signed in.</summary>
        private static bool SignIn(Context context)
        {
            if (MessageBox.Show(GoogleStrings.SignInTickReminder, GoogleStrings.Caption,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                return false;
            var signIn = new GoogleSignIn(context.Auth);
            WorkingDialog.Outcome outcome = WorkingDialog.Run(
                GoogleStrings.SignInTitle, GoogleStrings.SignInWaiting, true,
                delegate(Func<bool> cancelled)
                {
                    return signIn.Run(context.Session, OpenBrowser, cancelled);
                });
            if (outcome.Error != null)
            {
                var remote = outcome.Error as RemoteStoreException;
                if (remote != null && GoogleOAuth.IsDrivePermissionProblem(remote.Code))
                {
                    _missingPermission = true;
                    RefreshAccountMenu();
                }
                if (remote != null && GoogleOAuth.IsDrivePermissionProblem(remote.Code) &&
                    MessageBox.Show(GoogleStrings.DescribeError(remote.Code, null) + "\n\n" +
                                    GoogleStrings.SignInAgainNow,
                        GoogleStrings.Caption, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning) == DialogResult.Yes)
                    return SignIn(context);
                Report("google_sign_in", outcome.Error);
                return false;
            }
            _missingPermission = false;
            var info = (GoogleAccountInfo)outcome.Value;
            // The source and the outcome, never the address or the token. A log
            // is something people attach to bug reports.
            SpikeLog.Write("google_sign_in", "result", "signed_in",
                "client_source", context.Client.Credentials.Source);
            // Signing in is not the goal; syncing is. Run it now and let the
            // sync summary say what moved, what waits and what needs a
            // person, with a button into the panel. The generic box is only
            // the fallback when no sync could start here.
            if (!Editor.TabSyncController.OnAccountChanged(true))
                MessageBox.Show(GoogleStrings.SignedInAs(info.Email ?? context.Session.Email),
                    GoogleStrings.Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }

        private static void OpenBrowser(string url)
        {
            // The system browser, always. An embedded one would be a browser
            // without the user's password manager, their security key or their
            // reason to trust the page.
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        /// <summary>Sign in from the panel or the sync menu, same path as the menu command.</summary>
        internal static bool SignInInteractive()
        {
            bool ok = false;
            Guard("google_sign_in", delegate
            {
                Context context = Build();
                if (!RequireClient(context)) return;
                if (context.Session.IsSignedIn &&
                    !GoogleOAuth.IsDrivePermissionProblem(Editor.TabSyncController.LastErrorCode) &&
                    !GoogleOAuth.IsDrivePermissionProblem(context.Session.RejectedCode))
                { ok = true; return; }
                ok = SignIn(context);
            });
            return ok;
        }

        public static void CommandStatus()
        {
            Guard("google_status", delegate
            {
                Context context = Build();
                var lines = new List<string>();
                if (!context.Client.HasCredentials)
                {
                    MessageBox.Show(GoogleStrings.DescribeError(context.Client.ProblemCode, null),
                        GoogleStrings.Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                GoogleClientCredentials client = context.Client.Credentials;
                lines.Add(client.Source == ClientSource.User
                    ? GoogleStrings.StatusClientUser(client.ShortFingerprint)
                    : GoogleStrings.StatusClientEmbedded(client.ShortFingerprint));
                lines.Add(context.Session.IsSignedIn
                    ? GoogleStrings.StatusSignedIn(context.Session.Email)
                    : GoogleStrings.StatusSignedOut);
                if (context.Session.ProblemCode != null && !context.Session.IsSignedIn)
                    lines.Add(GoogleStrings.DescribeError(context.Session.ProblemCode, null));
                if (GoogleOAuth.IsDrivePermissionProblem(context.Session.RejectedCode) ||
                    GoogleOAuth.IsDrivePermissionProblem(Editor.TabSyncController.LastErrorCode))
                    lines.Add(GoogleStrings.DescribeError(
                        GoogleOAuth.IsDrivePermissionProblem(context.Session.RejectedCode)
                            ? context.Session.RejectedCode
                            : Editor.TabSyncController.LastErrorCode, null));
                else if (context.Session.RejectedCode != null) lines.Add(GoogleStrings.StatusRejected);
                lines.Add(context.Settings.LoadChanges() != null
                    ? GoogleStrings.StatusChangesKnown : GoogleStrings.StatusChangesUnknown);
                lines.Add(SyncStrings.DescribeRunStatus(Editor.TabSyncController.LastRunStatus, Editor.TabSyncController.LastErrorCode));
                MessageBox.Show(string.Join("\n\n", lines.ToArray()), GoogleStrings.Caption,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }

        /// <summary>
        /// Sign in if needed, then list the hidden folder and count what's in
        /// it. Read only in the strict sense: no create, no delete, no note of
        /// anybody's goes anywhere. This is the command to run on a work
        /// machine first, because it proves the proxy lets both Google
        /// addresses through before anything depends on it.
        /// </summary>
        public static void CommandDiagnostic()
        {
            Guard("google_diagnostic", delegate
            {
                Context context = Build();
                if (!RequireClient(context)) return;
                if (!context.Session.IsSignedIn)
                {
                    if (MessageBox.Show(GoogleStrings.NotSignedInYet, GoogleStrings.Caption,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        return;
                    if (!SignIn(context)) return;
                }

                WorkingDialog.Outcome outcome = WorkingDialog.Run(
                    GoogleStrings.DiagnosticTitle, GoogleStrings.DiagnosticWaiting, false,
                    delegate(Func<bool> cancelled)
                    {
                        RemoteListing listed = context.Drive.ListAll();
                        DriveAbout account = null;
                        try { account = context.Drive.GetAbout(); }
                        catch (RemoteStoreException) { /* the listing is the answer; storage is a nicety */ }
                        DriveChangeState feed = context.Drive.CheckForChanges();
                        return new object[] { listed, account, feed };
                    });
                if (outcome.Error != null)
                {
                    Report("google_diagnostic", outcome.Error);
                    return;
                }

                var parts = (object[])outcome.Value;
                var listing = (RemoteListing)parts[0];
                var about = (DriveAbout)parts[1];
                var changes = (DriveChangeState)parts[2];

                var notes = new HashSet<string>();
                int tombstones = 0, damaged = 0;
                long bytes = 0;
                foreach (RemoteRevisionIndex entry in listing.Revisions)
                {
                    notes.Add(entry.NoteId);
                    if (entry.Kind == Codes.KindDelete) tombstones++;
                    if (entry.IndexProblemCode != null) damaged++;
                    if (entry.Size > 0) bytes += entry.Size;
                }
                SpikeLog.Write("google_diagnostic", "result", "listed",
                    "notes", notes.Count, "revisions", listing.Revisions.Count,
                    "tombstones", tombstones, "damaged_index", damaged,
                    "unknown_files", listing.UnknownFiles.Count, "bytes", bytes,
                    "changes", changes.ToString());

                string storage = about == null || !about.UsageBytes.HasValue ? null
                    : GoogleStrings.FormatBytes(about.UsageBytes.Value) +
                      (about.LimitBytes.HasValue
                          ? " / " + GoogleStrings.FormatBytes(about.LimitBytes.Value) : "");
                string changesText = changes == DriveChangeState.Unchanged ? GoogleStrings.ChangesUnchanged
                    : changes == DriveChangeState.Changed ? GoogleStrings.ChangesChanged
                    : GoogleStrings.ChangesNeedListing;
                MessageBox.Show(
                    GoogleStrings.DiagnosticReport(context.Session.Email, notes.Count,
                        listing.Revisions.Count, tombstones, damaged, listing.UnknownFiles.Count,
                        bytes, changesText, storage),
                    GoogleStrings.Caption, MessageBoxButtons.OK,
                    damaged > 0 || listing.UnknownFiles.Count > 0
                        ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        public static void CommandClientId()
        {
            Guard("google_client_id", delegate
            {
                Context context = Build();
                string problem;
                GoogleClientCredentials user = context.Settings.LoadUserClient(out problem);
                string current;
                if (context.Client.HasCredentials)
                    current = context.Client.Credentials.Source == ClientSource.User
                        ? GoogleStrings.ClientCurrentUser(context.Client.Credentials.ShortFingerprint)
                        : GoogleStrings.ClientCurrentEmbedded(context.Client.Credentials.ShortFingerprint);
                else
                    current = context.Client.ProblemCode == "client-id-missing"
                        ? GoogleStrings.ClientCurrentNone
                        : GoogleStrings.ClientUnreadable;

                ClientIdDialog.Result result = ClientIdDialog.Ask(current,
                    context.Settings.HasUserClient, user == null ? null : user.ClientId,
                    GoogleClientCredentials.Validate);
                if (result.Choice == ClientIdDialog.Choice.Save)
                {
                    context.Settings.SaveUserClient(result.ClientId, result.ClientSecret);
                    // The token belonged to the old ID. Dropping it here, and
                    // saying so, beats letting the next call fail at Google
                    // with nothing to explain itself.
                    context.Settings.ClearSession();
                    SpikeLog.Write("google_client_id", "result", "user_id_saved");
                    Editor.TabSyncController.OnAccountChanged();
                    MessageBox.Show(GoogleStrings.ClientSaved, GoogleStrings.Caption,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else if (result.Choice == ClientIdDialog.Choice.Remove)
                {
                    context.Settings.ClearUserClient();
                    context.Settings.ClearSession();
                    SpikeLog.Write("google_client_id", "result", "user_id_removed");
                    Editor.TabSyncController.OnAccountChanged();
                    MessageBox.Show(GoogleStrings.ClientRemoved(context.Settings.HasEmbeddedClient),
                        GoogleStrings.Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            });
        }

        public static void CommandSignOut()
        {
            Guard("google_sign_out", delegate
            {
                Context context = Build();
                if (!context.Client.HasCredentials || !context.Session.IsSignedIn)
                {
                    MessageBox.Show(GoogleStrings.NothingToSignOut, GoogleStrings.Caption,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                bool? revoke = SignOutDialog.Ask(context.Session.Email);
                if (!revoke.HasValue) return;

                string problem = null;
                if (revoke.Value)
                {
                    WorkingDialog.Outcome outcome = WorkingDialog.Run(
                        GoogleStrings.SignOutTitle, GoogleStrings.SignOutWaiting, false,
                        delegate(Func<bool> cancelled) { return context.Session.SignOut(true); });
                    if (outcome.Error != null) { Report("google_sign_out", outcome.Error); return; }
                    problem = (string)outcome.Value;
                }
                else
                {
                    context.Session.SignOut(false);
                }
                _missingPermission = false;
                Editor.TabSyncController.OnAccountChanged();
                SpikeLog.Write("google_sign_out", "revoked", revoke.Value,
                    "problem", problem ?? "none");
                MessageBox.Show(
                    problem != null ? GoogleStrings.RevokeFailed(problem)
                        : revoke.Value ? GoogleStrings.SignedOutEverywhere
                        : GoogleStrings.SignedOutHere,
                    GoogleStrings.Caption, MessageBoxButtons.OK,
                    problem != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        // ------------------------------------------------------------------

        private static bool RequireClient(Context context)
        {
            if (context.Client.HasCredentials) return true;
            SpikeLog.Write("google_no_client_id", "problem", context.Client.ProblemCode);
            MessageBox.Show(GoogleStrings.DescribeError(context.Client.ProblemCode, null),
                GoogleStrings.Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        /// <summary>
        /// A Google failure becomes a paragraph the user can act on. Anything
        /// else is a bug, and it says so rather than dressing up as a network
        /// problem.
        /// </summary>
        internal static void Report(string where, Exception error)
        {
            var remote = error as RemoteStoreException;
            if (remote != null)
            {
                SpikeLog.Write(where, "result", "failed", "code", remote.Code,
                    "kind", remote.Kind.ToString());
                MessageBox.Show(GoogleStrings.DescribeError(remote.Code, remote.RetryAfterSeconds),
                    GoogleStrings.Caption, MessageBoxButtons.OK,
                    remote.Code == "auth-sign-in-cancelled"
                        ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                return;
            }
            SpikeLog.WriteException(where, error);
            MessageBox.Show(Strings.ErrorPrefix + error.Message, GoogleStrings.Caption,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private static void Guard(string where, Action action)
        {
            try { action(); }
            catch (Exception ex) { Report(where, ex); }
        }
    }
}
