using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// The questions step 3 has to ask a person, and the answers it reports.
    ///
    /// Every dialog here is built from layout panels rather than coordinates.
    /// The Google dialogs could afford fixed positions because they hold one
    /// paragraph and two boxes; these hold two languages, note titles of any
    /// length, lists of any size and text the user wrote themselves, on
    /// machines running at 100% and at 200%. A label placed at (14, 186) is a
    /// label that overlaps its neighbour in Vietnamese at 150%, and the
    /// person who finds that out is the person being asked whether to delete
    /// something.
    ///
    /// The other rule is about defaults. Escape always means the safe answer,
    /// and so does Enter, and so does closing the window. Deleting everywhere,
    /// uploading past the secret guard and rebuilding Drive from this machine
    /// all take a deliberate click on a button that names what it does. Nobody
    /// should be able to lose a note by pressing Enter at a dialog they hadn't
    /// finished reading, which is exactly when people press Enter.
    /// </summary>
    internal static class SyncDialogs
    {
        // ------------------------------------------------------------------
        // Adopting old tabs
        // ------------------------------------------------------------------

        /// <summary>
        /// The tabs Notepad++ is holding, in three groups with their counts,
        /// ticked where the core could match with confidence.
        ///
        /// The groups aren't decoration. A tab that's open with a backup
        /// behind it and an orphan backup file nobody has open are different
        /// kinds of evidence, and flattening them into one list of checkboxes
        /// asks the user to make one decision where there are really three.
        /// Anything whose group this build doesn't recognise gets a fourth
        /// group of its own rather than disappearing: a candidate the core
        /// found and the interface dropped would look exactly like a tab that
        /// was never there.
        /// </summary>
        /// <returns>The ticked candidates, or null when the user cancelled.</returns>
        public static List<AdoptionCandidate> AskAdoption(List<AdoptionCandidate> candidates, string backupFolder)
        {
            candidates = candidates ?? new List<AdoptionCandidate>();
            var groups = new List<KeyValuePair<string, List<AdoptionCandidate>>>();
            var liveWith = new List<AdoptionCandidate>();
            var orphans = new List<AdoptionCandidate>();
            var liveWithout = new List<AdoptionCandidate>();
            var other = new List<AdoptionCandidate>();
            foreach (AdoptionCandidate candidate in candidates)
            {
                if (candidate == null) continue;
                if (candidate.Group == EditorLogic.GroupLiveWithBackup) liveWith.Add(candidate);
                else if (candidate.Group == EditorLogic.GroupOrphanBackup) orphans.Add(candidate);
                else if (candidate.Group == EditorLogic.GroupLiveWithoutBackup) liveWithout.Add(candidate);
                else other.Add(candidate);
            }
            groups.Add(new KeyValuePair<string, List<AdoptionCandidate>>(SyncStrings.AdoptGroupLiveWithBackup, liveWith));
            groups.Add(new KeyValuePair<string, List<AdoptionCandidate>>(SyncStrings.AdoptGroupOrphanBackup, orphans));
            groups.Add(new KeyValuePair<string, List<AdoptionCandidate>>(SyncStrings.AdoptGroupLiveWithoutBackup, liveWithout));
            if (other.Count > 0)
                groups.Add(new KeyValuePair<string, List<AdoptionCandidate>>(SyncStrings.AdoptGroupOther, other));

            string[] notes =
            {
                SyncStrings.AdoptGroupLiveWithBackupNote,
                SyncStrings.AdoptGroupOrphanNote,
                SyncStrings.AdoptGroupLiveWithoutBackupNote,
                ""
            };
            var summary = new List<string>();
            for (int i = 0; i < groups.Count; i++)
            {
                string line = "• " + SyncStrings.WithCount(groups[i].Key, groups[i].Value.Count);
                if (i < notes.Length && notes[i].Length > 0) line += " — " + notes[i];
                summary.Add(line);
            }

            using (var form = UiLayout.Dialog(SyncStrings.AdoptTitle, 920, 660))
            {
                var list = new ListView
                {
                    View = View.Details,
                    CheckBoxes = true,
                    FullRowSelect = true,
                    ShowGroups = true,
                    HideSelection = false,
                    Dock = DockStyle.Fill,
                    MultiSelect = false,
                };
                list.Columns.Add(SyncStrings.ColTab, 170);
                list.Columns.Add(SyncStrings.ColFirstLine, 340);
                list.Columns.Add(SyncStrings.ColSize, 90, HorizontalAlignment.Right);
                list.Columns.Add(SyncStrings.ColBackupTime, 210);
                list.Columns.Add(SyncStrings.ColView, 110);

                foreach (KeyValuePair<string, List<AdoptionCandidate>> group in groups)
                {
                    var viewGroup = new ListViewGroup(SyncStrings.WithCount(group.Key, group.Value.Count));
                    list.Groups.Add(viewGroup);
                    foreach (AdoptionCandidate candidate in group.Value)
                    {
                        var item = new ListViewItem(string.IsNullOrWhiteSpace(candidate.TabName)
                            ? SyncStrings.NoteTitle(null) : candidate.TabName.Trim());
                        item.SubItems.Add(string.IsNullOrWhiteSpace(candidate.Preview)
                            ? SyncStrings.EmptyPreview : OneLine(candidate.Preview));
                        item.SubItems.Add(SyncStrings.FormatBytes(candidate.Bytes));
                        item.SubItems.Add(candidate.BackupModifiedUtc.HasValue
                            ? SyncStrings.FormatTimeUtc(candidate.BackupModifiedUtc)
                            : SyncStrings.NoBackupYet);
                        item.SubItems.Add(SyncStrings.ViewName(candidate.View));
                        item.Group = viewGroup;
                        item.Tag = candidate;
                        item.Checked = candidate.DefaultSelected;
                        if (!string.IsNullOrEmpty(candidate.BackupPath))
                            item.ToolTipText = candidate.BackupPath;
                        list.Items.Add(item);
                    }
                }
                list.ShowItemToolTips = true;

                var chosenLabel = UiLayout.Wrapped("");
                Button adopt = UiLayout.Button("");
                Button cancel = UiLayout.Button(SyncStrings.ButtonLater);
                Button all = UiLayout.Button(SyncStrings.ButtonSelectAll);
                Button none = UiLayout.Button(SyncStrings.ButtonSelectNone);
                Button suggested = UiLayout.Button(SyncStrings.ButtonSelectSuggested);

                bool bulk = false;
                Action recount = delegate
                {
                    int chosen = 0;
                    foreach (ListViewItem item in list.Items) if (item.Checked) chosen++;
                    chosenLabel.Text = SyncStrings.AdoptChosen(chosen, list.Items.Count);
                    adopt.Text = SyncStrings.AdoptConfirmButton(chosen);
                };
                list.ItemChecked += delegate { if (!bulk) recount(); };

                Action<bool> setAll = delegate(bool value)
                {
                    bulk = true;
                    list.BeginUpdate();
                    try { foreach (ListViewItem item in list.Items) item.Checked = value; }
                    finally { list.EndUpdate(); bulk = false; }
                    recount();
                };
                all.Click += delegate { setAll(true); };
                none.Click += delegate { setAll(false); };
                suggested.Click += delegate
                {
                    bulk = true;
                    list.BeginUpdate();
                    try
                    {
                        foreach (ListViewItem item in list.Items)
                            item.Checked = ((AdoptionCandidate)item.Tag).DefaultSelected;
                    }
                    finally { list.EndUpdate(); bulk = false; }
                    recount();
                };

                List<AdoptionCandidate> result = null;
                adopt.Click += delegate
                {
                    result = new List<AdoptionCandidate>();
                    foreach (ListViewItem item in list.Items)
                        if (item.Checked) result.Add((AdoptionCandidate)item.Tag);
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };
                cancel.Click += delegate { result = null; form.DialogResult = DialogResult.Cancel; form.Close(); };

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(UiLayout.Wrapped(candidates.Count == 0
                    ? SyncStrings.AdoptEmptyList
                    : SyncStrings.AdoptExplanation(backupFolder)), 0, 0);
                root.Controls.Add(UiLayout.Wrapped(string.Join("\n", summary.ToArray())), 0, 1);
                root.Controls.Add(list, 0, 2);
                root.Controls.Add(UiLayout.Row(false, all, none, suggested, chosenLabel), 0, 3);
                root.Controls.Add(UiLayout.Row(true, adopt, cancel), 0, 4);
                form.Controls.Add(root);

                recount();
                // Adopting is what the user came here to do, and the ticks are
                // theirs to change first. Escape still cancels outright.
                form.AcceptButton = adopt;
                form.CancelButton = cancel;
                form.Shown += delegate { list.Focus(); };
                form.ShowDialog();
                return result;
            }
        }

        private static string OneLine(string text)
        {
            string flat = text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            while (flat.IndexOf("  ", StringComparison.Ordinal) >= 0) flat = flat.Replace("  ", " ");
            return flat.Length <= 200 ? flat : flat.Substring(0, 200) + "…";
        }

        // ------------------------------------------------------------------
        // A conflict
        // ------------------------------------------------------------------

        /// <summary>Action is "mine", "theirs", "both" or "later". RevisionId names the remote head chosen.</summary>
        public sealed class ConflictChoice
        {
            public string Action;
            public string RevisionId;
        }

        public sealed class ConflictVersion
        {
            public string RevisionId;
            public string Text;
            public string Machine;
            public string TimeUtc;
            public bool IsDelete;
        }

        /// <summary>
        /// Both versions whole and side by side, because the choice is between
        /// documents and not between descriptions of documents. A dialog that
        /// offered "keep newer (2.1 KB) or older (1.8 KB)" would be asking
        /// somebody to gamble on metadata the plugin already knows it can't
        /// trust — the clocks are why this dialog exists at all.
        ///
        /// More than one remote head gets a chooser above the right-hand box,
        /// and the answer carries the revision that was on screen, so "keep
        /// the other one" can't quietly mean a different other one. A deletion
        /// says it's a deletion in the box itself: an empty box reads as "the
        /// other machine emptied my note", which invites exactly the wrong
        /// decision.
        /// </summary>
        public static ConflictChoice AskConflict(string title, string mineText, string mineMachine,
            string mineTimeUtc, List<ConflictVersion> theirs)
        {
            theirs = theirs ?? new List<ConflictVersion>();
            theirs.RemoveAll(delegate(ConflictVersion v) { return v == null; });
            if (theirs.Count == 0)
                return new ConflictChoice { Action = "later", RevisionId = null };

            using (var form = UiLayout.Dialog(SyncStrings.ConflictTitle(title), 980, 680))
            {
                var mineHeader = UiLayout.Wrapped(SyncStrings.ConflictMine(mineMachine, mineTimeUtc, mineText), true);
                var theirsHeader = UiLayout.Wrapped("", true);
                var mineBox = UiLayout.ReadOnlyText(string.IsNullOrEmpty(mineText)
                    ? SyncStrings.ConflictMineEmpty : mineText);
                var theirsBox = UiLayout.ReadOnlyText("");

                var chooser = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Dock = DockStyle.Fill,
                };
                for (int i = 0; i < theirs.Count; i++)
                    chooser.Items.Add(SyncStrings.ConflictVersionLabel(i, theirs.Count,
                        theirs[i].Machine, theirs[i].TimeUtc, theirs[i].IsDelete));

                Button keepMine = UiLayout.Button(SyncStrings.ButtonKeepMine);
                Button keepTheirs = UiLayout.Button(SyncStrings.ButtonKeepTheirs);
                Button keepBoth = UiLayout.Button(SyncStrings.ButtonKeepBoth);
                Button later = UiLayout.Button(SyncStrings.ButtonConflictLater);

                int showing = 0;
                Action show = delegate
                {
                    ConflictVersion version = theirs[showing];
                    theirsHeader.Text = SyncStrings.ConflictTheirs(version.Machine, version.TimeUtc,
                        version.Text, version.IsDelete);
                    theirsBox.Text = version.IsDelete
                        ? SyncStrings.ConflictDeleteBody(version.Machine, version.TimeUtc)
                        : (string.IsNullOrEmpty(version.Text) ? SyncStrings.ConflictMineEmpty : version.Text);
                    theirsBox.SelectionStart = 0;
                    theirsBox.SelectionLength = 0;
                    keepTheirs.Text = version.IsDelete
                        ? SyncStrings.ButtonKeepTheirsDelete : SyncStrings.ButtonKeepTheirs;
                    // Keeping both makes no sense when one side is a deletion:
                    // there is no second document to give a note to.
                    keepBoth.Enabled = !version.IsDelete;
                };
                chooser.SelectedIndexChanged += delegate
                {
                    if (chooser.SelectedIndex >= 0) { showing = chooser.SelectedIndex; show(); }
                };

                var result = new ConflictChoice { Action = "later", RevisionId = theirs[0].RevisionId };
                Action<string> answer = delegate(string action)
                {
                    result.Action = action;
                    result.RevisionId = theirs[showing].RevisionId;
                    form.DialogResult = action == "later" ? DialogResult.Cancel : DialogResult.OK;
                    form.Close();
                };
                keepMine.Click += delegate { answer("mine"); };
                keepTheirs.Click += delegate { answer("theirs"); };
                keepBoth.Click += delegate { answer("both"); };
                later.Click += delegate { answer("later"); };

                var split = new SplitContainer
                {
                    Dock = DockStyle.Fill,
                    Orientation = Orientation.Vertical,
                    SplitterWidth = 8,
                };
                split.Panel1.Controls.Add(UiLayout.HeaderAndFill(mineHeader, mineBox));
                split.Panel2.Controls.Add(UiLayout.HeaderAndFill(theirsHeader, theirsBox));

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                int row = 0;
                root.Controls.Add(UiLayout.Wrapped(SyncStrings.ConflictExplanation), 0, row++);
                if (theirs.Count > 1)
                {
                    root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    root.Controls.Add(UiLayout.Wrapped(SyncStrings.ConflictChooseVersion), 0, row++);
                    root.Controls.Add(chooser, 0, row++);
                }
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.Controls.Add(split, 0, row++);
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(UiLayout.Wrapped(SyncStrings.ConflictLaterNote), 0, row++);
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(UiLayout.Row(true, keepMine, keepTheirs, keepBoth, later), 0, row);
                form.Controls.Add(root);

                chooser.SelectedIndex = 0;
                show();
                // Enter and Escape both mean "decide later". Choosing a version
                // of somebody's text is never what a stray keypress should do.
                form.AcceptButton = later;
                form.CancelButton = later;
                form.Shown += delegate
                {
                    try { split.SplitterDistance = split.Width / 2; }
                    catch (Exception) { /* a very narrow window; the splitter stays where it can */ }
                    later.Focus();
                };
                form.ShowDialog();
                return result;
            }
        }

        // ------------------------------------------------------------------
        // The dangerous questions
        // ------------------------------------------------------------------

        public static bool ConfirmDeleteEverywhere(string title)
        {
            return UiLayout.Confirm(SyncStrings.DeleteTitle, SyncStrings.DeleteQuestion(title),
                SyncStrings.ButtonDeleteEverywhere, SyncStrings.ButtonKeepNote);
        }

        public static bool ConfirmAllowBlocked(string title, string reasonCode)
        {
            return UiLayout.Confirm(SyncStrings.AllowBlockedTitle,
                SyncStrings.AllowBlockedQuestion(title, reasonCode),
                SyncStrings.ButtonAllowBlocked, SyncStrings.ButtonKeepBlocked);
        }

        public static bool ConfirmExclude(string title)
        {
            return UiLayout.Confirm(SyncStrings.ExcludeTitle, SyncStrings.ExcludeQuestion(title),
                SyncStrings.ButtonExclude, SyncStrings.ButtonKeepSyncing);
        }

        /// <summary>
        /// The halt, with the numbers that caused it on screen.
        ///
        /// "Drive looks wrong" isn't something a person can decide about, so
        /// the dialog shows notes here, revisions there, revisions remembered
        /// and when the last sync completed. Each way forward carries a
        /// sentence about when it's right and what it costs when it isn't,
        /// because the difference between signing in again and rebuilding
        /// Drive from this machine is the whole ballgame and both fit on a
        /// button.
        ///
        /// An account mismatch deliberately doesn't offer "send everything up
        /// again". That button, in that situation, means copying one account's
        /// notes into another account's Drive, and a plugin that offers it as
        /// one of three equal choices has done the user's thinking badly for
        /// them. Exporting first is the honest route, and the text says so.
        /// </summary>
        /// <returns>"signin", "push-all", "accept-listing" or "later".</returns>
        public static string AskHalt(string statusCode, string accountEmail, int localNotes,
            int remoteRevisions, int knownRevisions, string lastSyncText)
        {
            bool account = statusCode == Codes.RunHaltedAccount;
            using (var form = UiLayout.Dialog(SyncStrings.HaltTitle, 720, 620))
            {
                string result = "later";
                var root = UiLayout.Stack();
                int row = 0;
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(UiLayout.Wrapped(account
                    ? SyncStrings.HaltAccountExplanation(accountEmail, localNotes, lastSyncText)
                    : SyncStrings.HaltShrinkExplanation(accountEmail, localNotes, remoteRevisions,
                        knownRevisions, lastSyncText)), 0, row++);

                Button later = null;
                Action<string, string, string> choice = delegate(string code, string label, string note)
                {
                    Button button = UiLayout.Button(label);
                    button.Dock = DockStyle.Fill;
                    button.TextAlign = ContentAlignment.MiddleLeft;
                    button.Click += delegate
                    {
                        result = code;
                        form.DialogResult = code == "later" ? DialogResult.Cancel : DialogResult.OK;
                        form.Close();
                    };
                    root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    root.Controls.Add(button, 0, row++);
                    root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    Label explanation = UiLayout.Wrapped(note);
                    explanation.Padding = new Padding(12, 0, 0, 8);
                    root.Controls.Add(explanation, 0, row++);
                    if (code == "later") later = button;
                };

                choice("signin", SyncStrings.HaltSignInButton, SyncStrings.HaltSignInNote);
                if (!account && remoteRevisions > 0)
                    choice("accept-listing", SyncStrings.HaltAcceptButton, SyncStrings.HaltAcceptNote);
                if (!account)
                    choice("push-all", SyncStrings.HaltPushAllButton, SyncStrings.HaltPushAllNote);
                choice("later", SyncStrings.ButtonLater, SyncStrings.HaltLaterNote);

                // The choices sit at the top and the window can grow; nothing
                // stretches into a button the size of a paragraph.
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, row);
                form.Controls.Add(root);

                form.AcceptButton = later;
                form.CancelButton = later;
                form.Shown += delegate { if (later != null) later.Focus(); };
                form.ShowDialog();
                return result;
            }
        }

        // ------------------------------------------------------------------
        // Reports and exporting
        // ------------------------------------------------------------------

        /// <summary>
        /// A report somebody can actually read and copy. MessageBox truncates,
        /// can't be resized and gives up its text only through Ctrl+C folklore,
        /// which is a poor way to hand over a sync summary with counts in it.
        /// </summary>
        public static void ShowReport(string title, string body, bool warning, bool offerPanel = false)
        {
            using (var form = UiLayout.Dialog(string.IsNullOrEmpty(title) ? SyncStrings.Caption : title, 620, 440))
            {
                var text = UiLayout.ReadOnlyText(body ?? "");
                text.BorderStyle = BorderStyle.None;
                text.BackColor = SystemColors.Window;
                Button close = UiLayout.Button(SyncStrings.ButtonClose);
                close.Click += delegate { form.DialogResult = DialogResult.OK; form.Close(); };
                Button openPanel = UiLayout.Button(SyncStrings.ButtonOpenPanel);
                openPanel.Click += delegate
                {
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                    SyncPanel.ShowPanel();
                };

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                if (warning)
                {
                    var withIcon = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
                    withIcon.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                    withIcon.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                    withIcon.Controls.Add(UiLayout.Icon(SystemIcons.Warning), 0, 0);
                    withIcon.Controls.Add(text, 1, 0);
                    root.Controls.Add(withIcon, 0, 0);
                }
                else root.Controls.Add(text, 0, 0);
                root.Controls.Add(offerPanel ? UiLayout.Row(true, openPanel, close)
                                             : UiLayout.Row(true, close), 0, 1);
                form.Controls.Add(root);
                form.AcceptButton = close;
                form.CancelButton = close;
                form.Shown += delegate { close.Focus(); };
                form.ShowDialog();
            }
        }

        /// <summary>
        /// The update notice. Five buttons, each naming its whole effect:
        /// update now, open the release page in the browser, skip this
        /// version, stop the daily check, or just close. Enter and Escape
        /// close, because the safe answer to "a new version exists" is
        /// always "noted"; installing takes a deliberate click.
        /// </summary>
        /// <returns>"update", "open", "skip", "off" or "close".</returns>
        public static string ShowUpdateAvailable(string currentVersion, ReleaseInfo release)
        {
            using (var form = UiLayout.Dialog(SyncStrings.UpdateTitle, 860, 520))
            {
                var text = UiLayout.ReadOnlyText(SyncStrings.UpdateBody(currentVersion, release));
                text.BorderStyle = BorderStyle.None;
                text.BackColor = SystemColors.Window;
                string choice = "close";
                Button update = UiLayout.Button(SyncStrings.ButtonUpdateNow);
                Button open = UiLayout.Button(SyncStrings.ButtonOpenRelease);
                Button skip = UiLayout.Button(SyncStrings.ButtonSkipVersion);
                Button off = UiLayout.Button(SyncStrings.ButtonTurnOffUpdateCheck);
                Button close = UiLayout.Button(SyncStrings.ButtonClose);
                update.Click += delegate { choice = "update"; form.Close(); };
                open.Click += delegate { choice = "open"; form.Close(); };
                skip.Click += delegate { choice = "skip"; form.Close(); };
                off.Click += delegate { choice = "off"; form.Close(); };
                close.Click += delegate { choice = "close"; form.Close(); };

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(text, 0, 0);
                root.Controls.Add(UiLayout.Row(true, update, open, skip, off, close), 0, 1);
                form.Controls.Add(root);
                form.AcceptButton = close;
                form.CancelButton = close;
                form.Shown += delegate { close.Focus(); };
                form.ShowDialog();
                return choice;
            }
        }

        /// <summary>
        /// Download progress with a working cancel. The download itself runs
        /// on a background thread; this dialog only reports bytes and hands
        /// back the cancellation the user asked for.
        /// </summary>
        public sealed class UpdateProgressDialog : IDisposable
        {
            private readonly Form _form;
            private readonly ProgressBar _bar;
            private readonly Label _label;
            public volatile bool Cancelled;

            public UpdateProgressDialog(string version, string architecture)
            {
                _form = UiLayout.Dialog(SyncStrings.UpdateDownloadingTitle, 560, 240);
                _label = UiLayout.Wrapped(
                    SyncStrings.UpdateDownloadingBody(version, architecture));
                _bar = new ProgressBar
                {
                    Dock = DockStyle.Fill,
                    Minimum = 0,
                    Maximum = 100,
                    Style = ProgressBarStyle.Continuous,
                };
                Button cancel = UiLayout.Button(SyncStrings.ButtonCancel);
                cancel.Click += delegate { Cancelled = true; cancel.Enabled = false; };
                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(_label, 0, 0);
                root.Controls.Add(_bar, 0, 1);
                root.Controls.Add(UiLayout.Row(true, cancel), 0, 2);
                _form.Controls.Add(root);
                _form.CancelButton = cancel;
                _form.FormClosing += delegate(object sender, FormClosingEventArgs e)
                {
                    if (!Cancelled && e.CloseReason == CloseReason.UserClosing)
                    {
                        Cancelled = true;
                        e.Cancel = true;
                    }
                };
            }

            public void Show() { _form.Show(); }
            public void Report(long done, long total)
            {
                if (_form.IsDisposed) return;
                try
                {
                    _form.BeginInvoke(new Action(delegate
                    {
                        if (total > 0)
                        {
                            _bar.Style = ProgressBarStyle.Continuous;
                            _bar.Value = (int)Math.Min(100, done * 100 / total);
                        }
                        else _bar.Style = ProgressBarStyle.Marquee;
                    }));
                }
                catch (Exception) { }
            }
            public void Dispose()
            {
                try { _form.Close(); } catch (Exception) { }
                _form.Dispose();
            }
        }

        /// <summary>
        /// The staged update is verified; the only question left is when
        /// Notepad++ closes. Escape means "when I close it", the answer
        /// that changes nothing about the current session.
        /// </summary>
        /// <returns>"now" or "later".</returns>
        public static string AskApplyStagedUpdate(string version, bool needsAdmin)
        {
            using (var form = UiLayout.Dialog(SyncStrings.UpdateStagedTitle, 680, 440))
            {
                var text = UiLayout.ReadOnlyText(
                    SyncStrings.UpdateStagedBody(version, needsAdmin));
                text.BorderStyle = BorderStyle.None;
                text.BackColor = SystemColors.Window;
                string choice = "later";
                Button now = UiLayout.Button(SyncStrings.ButtonCloseAndReopen);
                Button later = UiLayout.Button(SyncStrings.ButtonApplyOnNextClose);
                now.Click += delegate { choice = "now"; form.Close(); };
                later.Click += delegate { choice = "later"; form.Close(); };
                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(text, 0, 0);
                root.Controls.Add(UiLayout.Row(true, now, later), 0, 1);
                form.Controls.Add(root);
                form.AcceptButton = later;
                form.CancelButton = later;
                form.Shown += delegate { later.Focus(); };
                form.ShowDialog();
                return choice;
            }
        }

        public static void ShowUpdateFailed(string code)
        {
            ShowReport(SyncStrings.UpdateFailedTitle,
                SyncStrings.UpdateFailedBody(code), true, false);
        }

        public static void ShowAdoptionResult(int adopted, int skipped, List<string> problems, string backupFolder)
        {
            ShowReport(SyncStrings.AdoptionResultTitle,
                SyncStrings.AdoptionResult(adopted, skipped, problems, backupFolder),
                problems != null && problems.Count > 0, true);
        }

        /// <summary>
        /// Where the export folder goes.
        ///
        /// An export is a folder of files, so neither stock dialog fits on its
        /// own. SaveFileDialog would ask for a file name and then create
        /// something that isn't a file, which teaches the user a lie about
        /// what they just did. FolderBrowserDialog alone can only pick a folder
        /// that already exists, so the dated name the plugin wants to suggest
        /// would have to be typed into its little "new folder" box by hand.
        ///
        /// So this is a small dialog of our own: one editable path, prefilled
        /// with Documents and the suggested name, and a button that opens the
        /// standard folder picker to choose the place it goes inside. Both
        /// halves stay editable, the full destination is on screen before
        /// anything is written, and a folder that already holds files gets a
        /// question rather than a surprise.
        /// </summary>
        /// <returns>The full path of the folder to create, or null when cancelled.</returns>
        public static string AskExportFolder(string defaultName)
        {
            string documents;
            try { documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); }
            catch (Exception) { documents = null; }
            if (string.IsNullOrEmpty(documents))
            {
                try { documents = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
                catch (Exception) { documents = ""; }
            }
            string name = string.IsNullOrWhiteSpace(defaultName)
                ? "KhaiLongNoteSync-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm")
                : defaultName.Trim();

            using (var form = UiLayout.Dialog(SyncStrings.ExportTitle, 640, 340))
            {
                var path = new TextBox
                {
                    Text = documents.Length == 0 ? name : Path.Combine(documents, name),
                    Dock = DockStyle.Fill,
                };
                Button browse = UiLayout.Button(SyncStrings.ExportBrowse);
                Button export = UiLayout.Button(SyncStrings.ButtonExportNow);
                Button cancel = UiLayout.Button(SyncStrings.ButtonCancel);
                var problem = UiLayout.Wrapped("");

                browse.Click += delegate
                {
                    using (var picker = new FolderBrowserDialog())
                    {
                        picker.Description = SyncStrings.ExportBrowseDescription;
                        picker.ShowNewFolderButton = true;
                        string current = path.Text.Trim();
                        try
                        {
                            string parent = current.Length == 0 ? documents : Path.GetDirectoryName(current);
                            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                                picker.SelectedPath = parent;
                            else if (documents.Length > 0) picker.SelectedPath = documents;
                        }
                        catch (Exception) { /* the picker opens where it likes; the path box is still ours */ }
                        if (picker.ShowDialog(form) != DialogResult.OK) return;
                        string leaf = name;
                        try
                        {
                            string typed = Path.GetFileName(current.TrimEnd('\\', '/'));
                            if (!string.IsNullOrWhiteSpace(typed)) leaf = typed;
                        }
                        catch (Exception) { }
                        path.Text = Path.Combine(picker.SelectedPath, leaf);
                        problem.Text = "";
                    }
                };

                string result = null;
                export.Click += delegate
                {
                    string chosen = path.Text.Trim().Trim('"');
                    if (chosen.Length == 0) { problem.Text = SyncStrings.ExportPathEmpty; path.Focus(); return; }
                    string full;
                    try
                    {
                        if (chosen.IndexOfAny(Path.GetInvalidPathChars()) >= 0) throw new ArgumentException();
                        full = Path.GetFullPath(chosen);
                    }
                    catch (Exception)
                    {
                        problem.Text = SyncStrings.ExportPathInvalid(chosen);
                        path.Focus();
                        path.SelectAll();
                        return;
                    }
                    try
                    {
                        if (File.Exists(full))
                        {
                            problem.Text = SyncStrings.ExportPathInvalid(full);
                            return;
                        }
                        if (Directory.Exists(full))
                        {
                            int entries = Directory.GetFileSystemEntries(full).Length;
                            if (entries > 0 &&
                                !UiLayout.Confirm(SyncStrings.ExportTitle,
                                    SyncStrings.ExportFolderExists(full, entries),
                                    SyncStrings.ButtonExportAnyway, SyncStrings.ButtonPickAnother))
                                return;   // back to this dialog, with the path still in it
                        }
                    }
                    catch (Exception)
                    {
                        // A folder we can't inspect is one the export itself
                        // will report on properly, with the real error.
                    }
                    result = full;
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };
                cancel.Click += delegate { result = null; form.DialogResult = DialogResult.Cancel; form.Close(); };

                var pathRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
                pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                pathRow.Controls.Add(path, 0, 0);
                pathRow.Controls.Add(browse, 1, 0);

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(UiLayout.Wrapped(SyncStrings.ExportExplanation), 0, 0);
                root.Controls.Add(UiLayout.Wrapped(SyncStrings.ExportFolderLabel, true), 0, 1);
                root.Controls.Add(pathRow, 0, 2);
                root.Controls.Add(problem, 0, 3);
                root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 4);
                root.Controls.Add(UiLayout.Row(true, export, cancel), 0, 5);
                form.Controls.Add(root);

                form.AcceptButton = export;
                form.CancelButton = cancel;
                form.Shown += delegate { path.Focus(); path.SelectionStart = path.Text.Length; };
                form.ShowDialog();
                return result;
            }
        }

        public static void ShowExportDone(string folder, int notes)
        {
            using (var form = UiLayout.Dialog(SyncStrings.ExportDoneTitle, 600, 340))
            {
                Button open = UiLayout.Button(SyncStrings.ButtonOpenFolder);
                Button close = UiLayout.Button(SyncStrings.ButtonClose);
                open.Enabled = !string.IsNullOrEmpty(folder);
                open.Click += delegate
                {
                    try { Process.Start("explorer.exe", "\"" + folder + "\""); }
                    catch (Exception)
                    {
                        MessageBox.Show(form, SyncStrings.OpenFolderFailed(folder),
                            SyncStrings.ExportDoneTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                };
                close.Click += delegate { form.DialogResult = DialogResult.OK; form.Close(); };

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var text = UiLayout.ReadOnlyText(SyncStrings.ExportDone(folder, notes));
                text.BorderStyle = BorderStyle.None;
                text.BackColor = SystemColors.Window;
                root.Controls.Add(text, 0, 0);
                root.Controls.Add(UiLayout.Row(true, open, close), 0, 1);
                form.Controls.Add(root);
                form.AcceptButton = close;
                form.CancelButton = close;
                form.Shown += delegate { close.Focus(); };
                form.ShowDialog();
            }
        }
    }

    /// <summary>
    /// Layout that survives two languages and any scaling, shared by the
    /// dialogs and the panel so the two look like one plugin.
    /// </summary>
    internal static class UiLayout
    {
        public static Form Dialog(string title, int width, int height)
        {
            var form = new Form
            {
                Text = title,
                // Resizable, unlike the Google dialogs. These hold lists and
                // other people's text, and a fixed window is a window that
                // hides the part you needed.
                FormBorderStyle = FormBorderStyle.Sizable,
                StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false,
                MaximizeBox = true,
                ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.Font,
                Font = SystemFonts.MessageBoxFont,
                ClientSize = new Size(width, height),
                MinimumSize = new Size(Math.Min(width, 480), Math.Min(height, 300)),
            };
            // Never larger than the screen it's about to appear on, which on a
            // small laptop at 200% is a real possibility rather than a theory.
            try
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                if (form.Width > area.Width) form.Width = area.Width;
                if (form.Height > area.Height) form.Height = area.Height;
            }
            catch (Exception) { }
            return form;
        }

        /// <summary>One column, rows the caller declares. The backbone of every dialog here.</summary>
        public static TableLayoutPanel Stack()
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                Padding = new Padding(12, 10, 12, 10),
                AutoSize = false,
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            return panel;
        }

        /// <summary>
        /// A paragraph that wraps to the width it's given and asks for the
        /// height it needs. AutoSize with Dock=Fill is the combination that
        /// makes a TableLayoutPanel measure it properly; either one alone
        /// gives a single line running off the edge.
        /// </summary>
        public static Label Wrapped(string text)
        {
            return Wrapped(text, false);
        }

        public static Label Wrapped(string text, bool bold)
        {
            var label = new Label
            {
                Text = text ?? "",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
            };
            if (bold) label.Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold);
            return label;
        }

        public static Button Button(string text)
        {
            return new Button
            {
                Text = text ?? "",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 4, 10, 4),
                Margin = new Padding(4, 4, 0, 0),
                MinimumSize = new Size(88, 30),
                UseVisualStyleBackColor = true,
            };
        }

        /// <summary>A row of controls that wraps instead of clipping when the window gets narrow.</summary>
        public static FlowLayoutPanel Row(bool rightAligned, params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = rightAligned ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                Margin = new Padding(0, 6, 0, 0),
            };
            // RightToLeft lays the first control rightmost, so the caller's
            // reading order has to go in backwards to come out forwards.
            if (rightAligned) Array.Reverse(controls);
            foreach (Control control in controls)
            {
                if (control is Label) { control.Dock = DockStyle.None; control.Margin = new Padding(8, 10, 0, 0); }
                row.Controls.Add(control);
            }
            return row;
        }

        public static TextBox ReadOnlyText(string text)
        {
            var box = new TextBox
            {
                // A multiline TextBox only breaks lines on "\r\n" and
                // swallows a lone "\n" whole, gluing the words either side
                // together. The strings are written with "\n", so they are
                // respelled here, at the one door every report goes through.
                Text = EditorLogic.NormalizeNewlinesForTextBox(text),
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                AcceptsReturn = true,
                AcceptsTab = false,
                BackColor = SystemColors.Window,
                HideSelection = false,
            };
            box.SelectionStart = 0;
            box.SelectionLength = 0;
            return box;
        }

        public static Control HeaderAndFill(Control header, Control body)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            panel.Controls.Add(header, 0, 0);
            panel.Controls.Add(body, 0, 1);
            return panel;
        }

        public static PictureBox Icon(Icon icon)
        {
            return new PictureBox
            {
                Image = icon.ToBitmap(),
                SizeMode = PictureBoxSizeMode.AutoSize,
                Margin = new Padding(0, 2, 10, 0),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
            };
        }

        /// <summary>
        /// A yes/no question where no is the default, Escape is no, and closing
        /// the window is no. The buttons say what they'll do rather than "Yes"
        /// and "No", because "Yes" to a question somebody skimmed is how notes
        /// get deleted from every machine at once.
        /// </summary>
        public static bool Confirm(string title, string body, string dangerous, string safe)
        {
            using (var form = Dialog(title, 600, 360))
            {
                Button yes = Button(dangerous);
                Button no = Button(safe);
                bool answer = false;
                yes.Click += delegate { answer = true; form.DialogResult = DialogResult.OK; form.Close(); };
                no.Click += delegate { answer = false; form.DialogResult = DialogResult.Cancel; form.Close(); };

                var withIcon = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
                withIcon.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                withIcon.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                withIcon.Controls.Add(Icon(SystemIcons.Warning), 0, 0);
                var text = ReadOnlyText(body);
                text.BorderStyle = BorderStyle.None;
                withIcon.Controls.Add(text, 1, 0);

                var root = Stack();
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(withIcon, 0, 0);
                root.Controls.Add(Row(true, yes, no), 0, 1);
                form.Controls.Add(root);

                form.AcceptButton = no;
                form.CancelButton = no;
                form.Shown += delegate { no.Focus(); };
                form.ShowDialog();
                return answer;
            }
        }
    }
}
