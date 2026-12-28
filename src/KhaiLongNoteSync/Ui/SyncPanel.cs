using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Kbg.NppPluginNET.PluginInfrastructure;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Editor;
using KhaiLongNoteSync.Spike;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// The panel: every note, where it stands, and everything the plugin
    /// refused to guess about.
    ///
    /// This is the surface that makes the rest trustworthy. A sync tool can be
    /// careful underneath and still feel like a black box, and a black box is
    /// something people stop believing the first time a note isn't where they
    /// expected. So the panel lists all of it — synced, queued, conflicted,
    /// held back, deleted but recoverable — with a filter for each state and
    /// the count beside the filter, because "Conflicts (2)" answers a question
    /// before anybody has to click. The review list gets a tab of its own for
    /// the same reason. A damaged revision that only exists as a line in a log
    /// file is a damaged revision nobody will ever see.
    ///
    /// There's no paging. Notes are tabs somebody kept, which is hundreds at
    /// the outside, and a list you can sort and search whole is worth more than
    /// page three of five.
    ///
    /// The panel asks Notepad++ to dock it and falls back to an ordinary
    /// modeless window when that doesn't take. Either way it must never be the
    /// reason Notepad++ dies: every entry point here swallows its own
    /// exceptions, because a panel that crashes the editor holding somebody's
    /// unsaved tabs has done more damage than any sync bug it was showing.
    /// </summary>
    internal static class SyncPanel
    {
        /// <summary>
        /// The menu index of the command that shows this panel, set by Main
        /// before the panel first opens.
        ///
        /// This is an index into the plugin's FuncItem array, not a command ID,
        /// and the difference matters. Notepad++ records dlgID with the docked
        /// panel in its session, and at the next start it brings the panel back
        /// by running FuncItem[dlgID] — it literally calls our menu command. A
        /// wrong number here doesn't break docking today; it runs some other
        /// command at every startup, which is a much stranger bug to be handed.
        /// </summary>
        public static int CommandId;

        /// <summary>True when Notepad++ accepted the panel as a dockable dialog.</summary>
        public static bool Docked { get; private set; }

        private static PanelForm _form;
        private static IntPtr _tbData = IntPtr.Zero;
        private static bool _modelessRegistered;
        private static bool _shuttingDown;

        public static void ShowPanel()
        {
            try
            {
                if (_shuttingDown) return;
                if (_form != null && !_form.IsDisposed)
                {
                    if (_form.InvokeRequired)
                    {
                        _form.BeginInvoke((MethodInvoker)ShowPanel);
                        return;
                    }
                    Reveal();
                    RefreshNow();
                    return;
                }

                _form = new PanelForm();
                // The handle has to exist before Notepad++ can be told about
                // it, and touching Handle is what creates it.
                IntPtr handle = _form.Handle;
                Docked = TryDock(handle);
                if (!Docked) RegisterModeless(handle);
                Reveal();
                RefreshNow();
            }
            catch (Exception)
            {
                // A panel that won't open is an annoyance. An exception
                // escaping into Notepad++'s window procedure is a crash, with
                // the user's unsaved tabs inside it.
            }
        }

        private static void Reveal()
        {
            if (Docked)
            {
                Win32.SendMessage(PluginBase.nppData._nppHandle,
                    (uint)NppMsg.NPPM_DMMSHOW, 0, _form.Handle);
            }
            else
            {
                if (!_form.Visible) _form.Show();
                if (_form.WindowState == FormWindowState.Minimized)
                    _form.WindowState = FormWindowState.Normal;
                _form.BringToFront();
                _form.Activate();
            }
        }

        /// <summary>
        /// Register with the docking manager, then check that it took.
        ///
        /// The message is documented as returning void in the vendored header,
        /// while Notepad++ in practice answers 1, so neither the return value
        /// alone nor its absence proves anything. Asking the docking manager
        /// for our window by name does: if it hands back the handle we gave it,
        /// the panel is docked whatever the first call returned. Anything else
        /// — a zero, a stranger's handle, an exception — means the modeless
        /// fallback, because a panel the user can see beats a panel Notepad++
        /// thinks it owns and never shows.
        /// </summary>
        private static bool TryDock(IntPtr handle)
        {
            try
            {
                if (PluginBase.nppData._nppHandle == IntPtr.Zero || handle == IntPtr.Zero) return false;
                var data = new NppTbData
                {
                    hClient = handle,
                    // The plugin's own name, not a translated title.
                    // Notepad++ identifies a docked panel by module and name
                    // when it restores the layout, so a name that changes with
                    // the interface language would lose the panel's place every
                    // time somebody switches languages.
                    pszName = Strings.PluginName,
                    dlgID = CommandId,
                    uMask = NppTbMsg.DWS_DF_CONT_RIGHT,
                    hIconTab = 0,
                    pszAddInfo = null,
                    pszModuleName = Strings.PluginName,
                };
                // Deliberately never freed. Notepad++ keeps the pointer and
                // writes back into it — the floating rectangle, the previous
                // container — for as long as the process lives. Freeing it on
                // shutdown would be tidy right up until the docking manager
                // saved its layout afterwards.
                _tbData = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NppTbData)));
                Marshal.StructureToPtr(data, _tbData, false);
                IntPtr answer = Win32.SendMessage(PluginBase.nppData._nppHandle,
                    (uint)NppMsg.NPPM_DMMREGASDCKDLG, 0, _tbData);

                // The vendored Win32 helpers have no two-string SendMessage,
                // and this message takes a window name in wParam and a module
                // name in lParam, so both strings are marshalled by hand.
                IntPtr found = IntPtr.Zero;
                IntPtr windowName = Marshal.StringToHGlobalUni(Strings.PluginName);
                IntPtr moduleName = Marshal.StringToHGlobalUni(Strings.PluginName);
                try
                {
                    found = Win32.SendMessage(PluginBase.nppData._nppHandle,
                        (uint)NppMsg.NPPM_DMMGETPLUGINHWNDBYNAME, windowName, moduleName);
                }
                finally
                {
                    Marshal.FreeHGlobal(windowName);
                    Marshal.FreeHGlobal(moduleName);
                }
                if (found == handle) return true;
                // An older Notepad++ may not answer the lookup. A non-zero
                // registration answer is then the best evidence there is, and
                // treating a docked panel as modeless would be worse: we'd
                // show a window Notepad++ has already reparented.
                return found == IntPtr.Zero && answer != IntPtr.Zero;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void RegisterModeless(IntPtr handle)
        {
            try
            {
                // Without this, Notepad++ eats keystrokes meant for the search
                // box, and Tab and the arrow keys go to the editor instead.
                Win32.SendMessage(PluginBase.nppData._nppHandle,
                    (uint)NppMsg.NPPM_MODELESSDIALOG, (int)NppMsg.MODELESSDIALOGADD, handle);
                _modelessRegistered = true;
            }
            catch (Exception) { _modelessRegistered = false; }
        }

        /// <summary>
        /// Refresh from any thread, open or not. The controller calls this after
        /// background syncs and from timers, so it must cost nothing when the
        /// panel has never been opened and must not touch a control from the
        /// wrong thread when it has.
        /// </summary>
        public static void RefreshPanel()
        {
            try
            {
                PanelForm form = _form;
                if (form == null || form.IsDisposed || _shuttingDown) return;
                if (!form.IsHandleCreated) return;
                if (form.InvokeRequired)
                {
                    form.BeginInvoke((MethodInvoker)delegate { RefreshNow(); });
                    return;
                }
                RefreshNow();
            }
            catch (Exception) { /* the panel went away mid-refresh; the notes didn't */ }
        }

        private static void RefreshNow()
        {
            try
            {
                if (_form == null || _form.IsDisposed) return;
                _form.Apply(TabSyncController.GetSnapshot());
            }
            catch (Exception) { }
        }

        public static void ShutdownPanel()
        {
            _shuttingDown = true;
            try
            {
                PanelForm form = _form;
                _form = null;
                if (form == null || form.IsDisposed) return;
                if (form.InvokeRequired)
                {
                    // Shutdown runs on Notepad++'s thread in practice. If it
                    // ever doesn't, leaving the window to the process exit is
                    // safer than disposing controls from the wrong thread.
                    return;
                }
                if (_modelessRegistered && form.IsHandleCreated)
                {
                    try
                    {
                        Win32.SendMessage(PluginBase.nppData._nppHandle,
                            (uint)NppMsg.NPPM_MODELESSDIALOG, (int)NppMsg.MODELESSDIALOGREMOVE, form.Handle);
                    }
                    catch (Exception) { }
                    _modelessRegistered = false;
                }
                form.AllowClose();
                form.Close();
                form.Dispose();
            }
            catch (Exception) { }
        }

        internal static bool ShuttingDown { get { return _shuttingDown; } }

        // ------------------------------------------------------------------

        private sealed class PanelForm : Form
        {
            private readonly Label _account = UiLayout.Wrapped("", true);
            private readonly Label _counts = UiLayout.Wrapped("");
            private readonly Label _status = UiLayout.Wrapped("");
            private readonly Label _copied = UiLayout.Wrapped("");
            private readonly Label _halt = UiLayout.Wrapped("");
            private readonly Panel _haltPanel = new Panel();
            private readonly Label _update = UiLayout.Wrapped("");
            private readonly Panel _updatePanel = new Panel();
            private readonly Button _updateNow = UiLayout.Button(SyncStrings.ButtonUpdateNow);
            private readonly Button _openRelease = UiLayout.Button(SyncStrings.ButtonOpenRelease);
            private readonly Button _skipVersion = UiLayout.Button(SyncStrings.ButtonSkipVersion);
            private readonly Button _syncNow = UiLayout.Button(SyncStrings.ButtonSyncNow);
            private readonly Button _signIn = UiLayout.Button(SyncStrings.ButtonSignIn);
            private readonly Button _adopt = UiLayout.Button(SyncStrings.ButtonAdopt);
            private readonly Button _export = UiLayout.Button(SyncStrings.ButtonExport);
            private readonly Button _refresh = UiLayout.Button(SyncStrings.ButtonRefresh);
            private readonly Button _handleHalt = UiLayout.Button(SyncStrings.ButtonHandleHalt);
            private readonly TextBox _search = new TextBox();
            private readonly ComboBox _filter = new ComboBox();
            private readonly TabControl _tabs = new TabControl();
            private readonly TabPage _notesPage = new TabPage();
            private readonly TabPage _reviewPage = new TabPage();
            private readonly ListView _notes = new ListView();
            private readonly ListView _reviews = new ListView();
            private readonly Label _notesEmpty = UiLayout.Wrapped("");
            private readonly Label _reviewsEmpty = UiLayout.Wrapped("");
            private readonly ContextMenuStrip _menu = new ContextMenuStrip();

            private SyncSnapshot _snapshot;
            private string _filterKey = "all";
            private int _sortColumn;
            private bool _sortDescending;
            private int _reviewSortColumn;
            private bool _reviewSortDescending;
            private bool _rebuildingFilters;
            private bool _allowClose;

            private static readonly string[] FilterKeys =
                { "all", "synced", "waiting", "conflict", "blocked", "review", "deleted", "open" };

            public PanelForm()
            {
                Text = SyncStrings.PanelTitle;
                Font = SystemFonts.MessageBoxFont;
                AutoScaleMode = AutoScaleMode.Font;
                FormBorderStyle = FormBorderStyle.Sizable;
                StartPosition = FormStartPosition.CenterScreen;
                ShowInTaskbar = false;
                MinimizeBox = true;
                ClientSize = new Size(760, 560);
                MinimumSize = new Size(380, 320);

                _search.Dock = DockStyle.Fill;
                _filter.DropDownStyle = ComboBoxStyle.DropDownList;
                _filter.Dock = DockStyle.Fill;
                _filter.MinimumSize = new Size(220, 0);

                BuildNotes();
                BuildReviews();

                _tabs.Dock = DockStyle.Fill;
                _tabs.TabPages.Add(_notesPage);
                _tabs.TabPages.Add(_reviewPage);

                // The halt banner is a panel of its own so it can disappear
                // entirely. A permanent empty strip where a warning sometimes
                // lives teaches people to stop looking at that part of the window.
                _haltPanel.Dock = DockStyle.Fill;
                _haltPanel.AutoSize = true;
                _haltPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                _haltPanel.BorderStyle = BorderStyle.FixedSingle;
                _haltPanel.BackColor = SystemColors.Info;
                _haltPanel.Padding = new Padding(10, 8, 10, 8);
                _haltPanel.Margin = new Padding(0, 0, 0, 8);
                var haltStack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true };
                haltStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                haltStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                haltStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _halt.ForeColor = SystemColors.InfoText;
                haltStack.Controls.Add(_halt, 0, 0);
                haltStack.Controls.Add(UiLayout.Row(false, _handleHalt), 0, 1);
                _haltPanel.Controls.Add(haltStack);
                _haltPanel.Visible = false;

                // The update banner, same shape as the halt one: present
                // only while a newer release is known and not skipped, so
                // an empty strip never teaches people to ignore the area.
                _updatePanel.Dock = DockStyle.Fill;
                _updatePanel.AutoSize = true;
                _updatePanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                _updatePanel.BorderStyle = BorderStyle.FixedSingle;
                _updatePanel.BackColor = SystemColors.Info;
                _updatePanel.Padding = new Padding(10, 8, 10, 8);
                _updatePanel.Margin = new Padding(0, 0, 0, 8);
                var updateStack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true };
                updateStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                updateStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                updateStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _update.ForeColor = SystemColors.InfoText;
                updateStack.Controls.Add(_update, 0, 0);
                updateStack.Controls.Add(UiLayout.Row(false, _updateNow, _openRelease, _skipVersion), 0, 1);
                _updatePanel.Controls.Add(updateStack);
                _updatePanel.Visible = false;

                var searchRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
                searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
                searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
                Label searchLabel = UiLayout.Wrapped(SyncStrings.SearchLabel);
                Label filterLabel = UiLayout.Wrapped(SyncStrings.FilterLabel);
                searchLabel.Margin = new Padding(0, 5, 6, 0);
                filterLabel.Margin = new Padding(12, 5, 6, 0);
                searchRow.Controls.Add(searchLabel, 0, 0);
                searchRow.Controls.Add(_search, 1, 0);
                searchRow.Controls.Add(filterLabel, 2, 0);
                searchRow.Controls.Add(_filter, 3, 0);
                var tip = new ToolTip();
                tip.SetToolTip(_search, SyncStrings.SearchHint);

                var root = UiLayout.Stack();
                for (int i = 0; i < 8; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.Controls.Add(_account, 0, 0);
                root.Controls.Add(_counts, 0, 1);
                root.Controls.Add(_status, 0, 2);
                root.Controls.Add(_haltPanel, 0, 3);
                root.Controls.Add(_updatePanel, 0, 4);
                root.Controls.Add(UiLayout.Row(false, _syncNow, _signIn, _adopt, _export, _refresh), 0, 5);
                _copied.Visible = false;
                root.Controls.Add(_copied, 0, 6);
                root.Controls.Add(searchRow, 0, 7);
                root.Controls.Add(_tabs, 0, 8);
                Controls.Add(root);

                _syncNow.Click += delegate { Act(delegate { TabSyncController.SyncNowInteractive(); }); };
                _signIn.Click += delegate { Act(delegate { TabSyncController.SignInInteractive(); }); };
                _adopt.Click += delegate { Act(delegate { TabSyncController.AdoptInteractive(); }); };
                _export.Click += delegate { Act(delegate { TabSyncController.ExportAllInteractive(); }); };
                _handleHalt.Click += delegate { Act(delegate { TabSyncController.ConfirmHaltInteractive(); }); };
                _updateNow.Click += delegate { Act(delegate { TabSyncController.UpdateNowInteractive(); }); };
                _openRelease.Click += delegate { Act(delegate { TabSyncController.OpenKnownUpdatePage(); }); };
                _skipVersion.Click += delegate { Act(delegate { TabSyncController.SkipKnownUpdate(); }); };
                _refresh.Click += delegate { RefreshNow(); };
                _search.TextChanged += delegate { RenderNotes(); };
                _filter.SelectedIndexChanged += delegate
                {
                    if (_rebuildingFilters || _filter.SelectedIndex < 0) return;
                    _filterKey = FilterKeys[Math.Min(_filter.SelectedIndex, FilterKeys.Length - 1)];
                    RenderNotes();
                };
                _menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
                {
                    if (!BuildMenu()) e.Cancel = true;
                };
            }

            public void AllowClose() { _allowClose = true; }

            protected override void OnFormClosing(FormClosingEventArgs e)
            {
                // Closing hides. The panel holds the search, the filter and the
                // sort somebody set up, and Notepad++ holds a docking
                // registration for this handle; destroying either because
                // somebody clicked an X would be a small betrayal with a long tail.
                if (!_allowClose && !ShuttingDown &&
                    e.CloseReason != CloseReason.WindowsShutDown &&
                    e.CloseReason != CloseReason.TaskManagerClosing)
                {
                    e.Cancel = true;
                    try
                    {
                        if (Docked)
                            Win32.SendMessage(PluginBase.nppData._nppHandle,
                                (uint)NppMsg.NPPM_DMMHIDE, 0, Handle);
                        else Hide();
                    }
                    catch (Exception) { Hide(); }
                    return;
                }
                base.OnFormClosing(e);
            }

            /// <summary>
            /// Run a controller command, then refresh. The command owns its own
            /// confirmations and reports; the panel's only job afterwards is to
            /// show the state the user will look for next, because a write that
            /// leaves the old row on screen reads as a write that didn't happen.
            /// </summary>
            private void Act(Action command)
            {
                try { command(); }
                catch (Exception) { }
                RefreshNow();
            }

            private void BuildNotes()
            {
                _notes.View = View.Details;
                _notes.FullRowSelect = true;
                _notes.HideSelection = false;
                _notes.MultiSelect = false;
                _notes.Dock = DockStyle.Fill;
                _notes.ShowItemToolTips = true;
                _notes.ContextMenuStrip = _menu;
                _notes.Columns.Add(SyncStrings.ColTitle, 220);
                _notes.Columns.Add(SyncStrings.ColState, 230);
                _notes.Columns.Add(SyncStrings.ColLastMachine, 130);
                _notes.Columns.Add(SyncStrings.ColLastTime, 200);
                _notes.Columns.Add(SyncStrings.ColSize, 80, HorizontalAlignment.Right);
                _notes.Columns.Add(SyncStrings.ColOpen, 80);
                _notes.ColumnClick += delegate(object sender, ColumnClickEventArgs e)
                {
                    if (e.Column == _sortColumn) _sortDescending = !_sortDescending;
                    else { _sortColumn = e.Column; _sortDescending = false; }
                    RenderNotes();
                };
                _notes.DoubleClick += delegate
                {
                    NoteRow row = Selected();
                    if (row == null || row.State == null) return;
                    if (IsDeleted(row)) return;
                    Act(delegate { TabSyncController.OpenNote(row.State.NoteId); });
                };
                _notes.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode != Keys.Enter) return;
                    NoteRow row = Selected();
                    if (row == null || row.State == null || IsDeleted(row)) return;
                    e.Handled = true;
                    Act(delegate { TabSyncController.OpenNote(row.State.NoteId); });
                };

                var stack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
                stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                stack.Controls.Add(_notes, 0, 0);
                stack.Controls.Add(_notesEmpty, 0, 1);
                _notesPage.Controls.Add(stack);
            }

            private void BuildReviews()
            {
                _reviews.View = View.Details;
                _reviews.FullRowSelect = true;
                _reviews.HideSelection = false;
                _reviews.MultiSelect = false;
                _reviews.Dock = DockStyle.Fill;
                _reviews.ShowItemToolTips = true;
                _reviews.Columns.Add(SyncStrings.ColReason, 420);
                _reviews.Columns.Add(SyncStrings.ColNote, 180);
                _reviews.Columns.Add(SyncStrings.ColFile, 200);
                _reviews.ColumnClick += delegate(object sender, ColumnClickEventArgs e)
                {
                    if (e.Column == _reviewSortColumn) _reviewSortDescending = !_reviewSortDescending;
                    else { _reviewSortColumn = e.Column; _reviewSortDescending = false; }
                    RenderReviews();
                };
                _reviews.DoubleClick += delegate
                {
                    if (_reviews.SelectedItems.Count == 0) return;
                    var item = _reviews.SelectedItems[0].Tag as ReviewItem;
                    if (item == null || string.IsNullOrEmpty(item.NoteId)) return;
                    Act(delegate { TabSyncController.OpenNote(item.NoteId); });
                };

                var stack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
                stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
                stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                stack.Controls.Add(UiLayout.Wrapped(SyncStrings.ReviewIntro), 0, 0);
                stack.Controls.Add(_reviews, 0, 1);
                stack.Controls.Add(_reviewsEmpty, 0, 2);
                _reviewPage.Controls.Add(stack);
            }

            // ---- what the snapshot means ------------------------------------

            public void Apply(SyncSnapshot snapshot)
            {
                _snapshot = snapshot ?? new SyncSnapshot();
                if (_snapshot.Rows == null) _snapshot.Rows = new List<NoteRow>();
                if (_snapshot.Reviews == null) _snapshot.Reviews = new List<ReviewItem>();
                _snapshot.Rows.RemoveAll(delegate(NoteRow r) { return r == null || r.State == null; });
                _snapshot.Reviews.RemoveAll(delegate(ReviewItem r) { return r == null; });

                int conflicts = 0, blocked = 0, deleted = 0, synced = 0, waiting = 0;
                foreach (NoteRow row in _snapshot.Rows)
                {
                    if (Matches(row, "conflict")) conflicts++;
                    if (Matches(row, "blocked")) blocked++;
                    if (Matches(row, "deleted")) deleted++;
                    if (Matches(row, "synced")) synced++;
                    if (Matches(row, "waiting")) waiting++;
                }

                _account.Text = _snapshot.SignedIn
                    ? SyncStrings.PanelSignedIn(_snapshot.AccountEmail, _snapshot.MachineName)
                    : SyncStrings.PanelSignedOut(_snapshot.MachineName);
                _counts.Text = SyncStrings.PanelCounts(_snapshot.Rows.Count, synced, waiting,
                    conflicts, blocked, _snapshot.Reviews.Count, deleted);

                var status = new List<string>();
                if (!_snapshot.HasClient) status.Add(SyncStrings.PanelNoClient);
                status.Add(_snapshot.Syncing
                    ? SyncStrings.PanelProgress(_snapshot.ProgressPhase,
                        _snapshot.ProgressDone, _snapshot.ProgressTotal)
                    : SyncStrings.DescribeRunStatus(_snapshot.RunStatus, _snapshot.ErrorCode));
                status.Add(SyncStrings.PanelLastSync(_snapshot.LastSyncUtc));
                if (_snapshot.RemoteRevisionCount > 0)
                    status.Add(SyncStrings.PanelRemoteCounts(_snapshot.RemoteRevisionCount,
                        blocked));
                if (_snapshot.AdoptionWaiting > 0)
                    status.Add(SyncStrings.PanelAdoptionWaiting(_snapshot.AdoptionWaiting));
                if (_snapshot.ReadOnlyInstance) status.Add(SyncStrings.PanelReadOnly);
                _status.Text = string.Join(" ", status.ToArray());

                bool halted = SyncStrings.IsHalted(_snapshot.RunStatus) ||
                              !string.IsNullOrEmpty(_snapshot.HaltDetail);
                _haltPanel.Visible = halted;
                if (halted)
                    _halt.Text = SyncStrings.HaltedBanner +
                        (string.IsNullOrEmpty(_snapshot.HaltDetail) ? "" : "\n\n" + _snapshot.HaltDetail);

                _updatePanel.Visible = _snapshot.UpdateRelease != null ||
                                       _snapshot.PendingUpdateVersion != null;
                _updateNow.Visible = _snapshot.UpdateRelease != null;
                _openRelease.Visible = _snapshot.UpdateRelease != null;
                _skipVersion.Visible = _snapshot.UpdateRelease != null;
                if (_snapshot.PendingUpdateVersion != null)
                    _update.Text = SyncStrings.PanelUpdatePending(
                        _snapshot.PendingUpdateVersion);
                else if (_snapshot.UpdateRelease != null)
                    _update.Text = SyncStrings.PanelUpdateAvailable(
                        _snapshot.CurrentVersion ?? "?", _snapshot.UpdateRelease);

                bool writable = !_snapshot.ReadOnlyInstance;
                _skipVersion.Enabled = writable;
                _syncNow.Enabled = writable && !_snapshot.Syncing;
                _syncNow.Text = _snapshot.Syncing ? SyncStrings.ButtonSyncing : SyncStrings.ButtonSyncNow;
                _adopt.Enabled = writable;
                _adopt.Text = _snapshot.AdoptionWaiting > 0
                    ? SyncStrings.ButtonAdopt + " (" + _snapshot.AdoptionWaiting + ")"
                    : SyncStrings.ButtonAdopt;
                _handleHalt.Enabled = writable;
                // Exporting and signing in stay available in a read-only
                // window. One only reads, and the other is how somebody gets
                // out of the state the panel is describing.
                _export.Enabled = true;
                bool permissionProblem =
                    Google.GoogleOAuth.IsDrivePermissionProblem(_snapshot.ErrorCode);
                _signIn.Visible = !_snapshot.SignedIn || permissionProblem;
                _signIn.Text = _snapshot.SignedIn
                    ? SyncStrings.ButtonSignInAgain : SyncStrings.ButtonSignIn;
                _signIn.Enabled = true;

                _notesPage.Text = SyncStrings.WithCount(SyncStrings.TabNotes, _snapshot.Rows.Count);
                _reviewPage.Text = SyncStrings.WithCount(SyncStrings.TabReview, _snapshot.Reviews.Count);

                RebuildFilters();
                RenderNotes();
                RenderReviews();
            }

            private void RebuildFilters()
            {
                string[] labels =
                {
                    SyncStrings.FilterAll, SyncStrings.FilterSynced, SyncStrings.FilterWaiting,
                    SyncStrings.FilterConflict, SyncStrings.FilterBlocked, SyncStrings.FilterReview,
                    SyncStrings.FilterDeleted, SyncStrings.FilterOpen
                };
                _rebuildingFilters = true;
                try
                {
                    _filter.BeginUpdate();
                    _filter.Items.Clear();
                    for (int i = 0; i < FilterKeys.Length; i++)
                    {
                        int count = 0;
                        foreach (NoteRow row in _snapshot.Rows) if (Matches(row, FilterKeys[i])) count++;
                        _filter.Items.Add(SyncStrings.WithCount(labels[i], count));
                    }
                    int index = Array.IndexOf(FilterKeys, _filterKey);
                    _filter.SelectedIndex = index < 0 ? 0 : index;
                    _filter.EndUpdate();
                }
                finally { _rebuildingFilters = false; }
            }

            internal static bool IsDeleted(NoteRow row)
            {
                return row.State.InTrash || row.State.DeletedLocally ||
                       row.State.SyncState == Codes.StateDeleted;
            }

            /// <summary>
            /// Which filter a note belongs to. A note can be in several — open
            /// and conflicted is the common one — and the counts say so rather
            /// than pretending the filters partition the list. Deleted notes
            /// stay out of the state filters, because a deleted note that also
            /// counts as "waiting" makes both numbers harder to believe.
            /// </summary>
            private static bool Matches(NoteRow row, string key)
            {
                NoteState state = row.State;
                bool deleted = IsDeleted(row);
                switch (key)
                {
                    case "all": return true;
                    case "open": return row.IsOpen && !deleted;
                    case "deleted": return deleted;
                    case "synced":
                        return !deleted && !row.FileMissing && state.SyncState == Codes.StateSynced;
                    case "waiting":
                        return !deleted && !row.FileMissing && !state.ExcludedByUser &&
                               (state.SyncState == Codes.StatePendingPush ||
                                state.SyncState == Codes.StatePendingApply ||
                                state.SyncState == Codes.StateLocalOnly);
                    case "conflict":
                        return !deleted && state.SyncState == Codes.StateConflict;
                    case "blocked":
                        return !deleted && state.SyncState == Codes.StateBlocked;
                    case "review":
                        return row.FileMissing || state.SyncState == Codes.StateReview ||
                               state.SyncState == Codes.StateError ||
                               !string.IsNullOrEmpty(state.ReviewReason) &&
                               state.SyncState != Codes.StateConflict;
                    default: return true;
                }
            }

            private NoteRow Selected()
            {
                return _notes.SelectedItems.Count == 0 ? null : _notes.SelectedItems[0].Tag as NoteRow;
            }

            private void RenderNotes()
            {
                if (_snapshot == null) return;
                // What the user was looking at, so a background sync can put it
                // back. A panel that jumps to the top every twenty seconds is a
                // panel people learn to close.
                string selectedId = Selected() == null ? null : Selected().State.NoteId;
                string topId = null;
                try
                {
                    if (_notes.TopItem != null && _notes.TopItem.Tag is NoteRow)
                        topId = ((NoteRow)_notes.TopItem.Tag).State.NoteId;
                }
                catch (Exception) { }

                string needle = EditorLogic.FoldForSearch(_search.Text ?? "").Trim();
                var rows = new List<NoteRow>();
                foreach (NoteRow row in _snapshot.Rows)
                {
                    if (!Matches(row, _filterKey)) continue;
                    if (needle.Length > 0)
                    {
                        string title = EditorLogic.FoldForSearch(row.State.Title ?? "");
                        if (title.IndexOf(needle, StringComparison.Ordinal) < 0) continue;
                    }
                    rows.Add(row);
                }
                rows.Sort(CompareRows);

                _notes.BeginUpdate();
                try
                {
                    _notes.Items.Clear();
                    ListViewItem reselect = null, top = null;
                    foreach (NoteRow row in rows)
                    {
                        NoteState state = row.State;
                        var item = new ListViewItem(SyncStrings.NoteTitle(state.Title));
                        item.SubItems.Add(SyncStrings.DescribeState(state.SyncState, state.BlockedReason,
                            row.FileMissing, state.ExcludedByUser));
                        item.SubItems.Add(string.IsNullOrWhiteSpace(row.LastMachine)
                            ? "—" : row.LastMachine.Trim());
                        item.SubItems.Add(string.IsNullOrEmpty(row.LastTimeUtc)
                            ? SyncStrings.NoTime : SyncStrings.FormatTimeUtc(row.LastTimeUtc));
                        item.SubItems.Add(row.FileMissing ? "—" : SyncStrings.FormatBytes(row.Bytes));
                        item.SubItems.Add(row.IsOpen ? SyncStrings.OpenYes : SyncStrings.OpenNo);
                        item.Tag = row;
                        string warning = SyncStrings.DescribeWarnings(state.WarningCodes);
                        item.ToolTipText = SyncStrings.DescribeStateLong(state.SyncState, state.BlockedReason,
                            row.FileMissing, state.ExcludedByUser) +
                            (warning == null ? "" : "\n\n" + warning);
                        _notes.Items.Add(item);
                        if (state.NoteId == selectedId) reselect = item;
                        if (state.NoteId == topId) top = item;
                    }
                    if (reselect != null) reselect.Selected = true;
                    if (top != null)
                    {
                        try { _notes.TopItem = top; }
                        catch (Exception) { /* the list is shorter than it was */ }
                    }
                }
                finally { _notes.EndUpdate(); }

                MarkSortedColumn(_notes, _sortColumn, _sortDescending,
                    new[] { SyncStrings.ColTitle, SyncStrings.ColState, SyncStrings.ColLastMachine,
                            SyncStrings.ColLastTime, SyncStrings.ColSize, SyncStrings.ColOpen });

                _notesEmpty.Text = rows.Count > 0 ? ""
                    : _snapshot.Rows.Count == 0 ? SyncStrings.NotesEmpty
                    : SyncStrings.NotesNoneMatch(_search.Text,
                        _filter.SelectedItem == null ? SyncStrings.FilterAll : StripCount(_filter.SelectedItem.ToString()));
                _notesEmpty.Visible = rows.Count == 0;
            }

            private static string StripCount(string label)
            {
                int open = label.LastIndexOf(" (", StringComparison.Ordinal);
                return open > 0 && label.EndsWith(")", StringComparison.Ordinal)
                    ? label.Substring(0, open) : label;
            }

            private int CompareRows(NoteRow a, NoteRow b)
            {
                int result;
                switch (_sortColumn)
                {
                    case 1:
                        result = string.Compare(
                            SyncStrings.DescribeState(a.State.SyncState, a.State.BlockedReason, a.FileMissing, a.State.ExcludedByUser),
                            SyncStrings.DescribeState(b.State.SyncState, b.State.BlockedReason, b.FileMissing, b.State.ExcludedByUser),
                            StringComparison.CurrentCultureIgnoreCase);
                        break;
                    case 2:
                        result = string.Compare(a.LastMachine ?? "", b.LastMachine ?? "",
                            StringComparison.CurrentCultureIgnoreCase);
                        break;
                    case 3:
                        result = TimeOf(a).CompareTo(TimeOf(b));
                        break;
                    case 4:
                        result = a.Bytes.CompareTo(b.Bytes);
                        break;
                    case 5:
                        result = a.IsOpen.CompareTo(b.IsOpen);
                        break;
                    default:
                        result = 0;
                        break;
                }
                if (result == 0)
                    result = string.Compare(a.State.Title ?? "", b.State.Title ?? "",
                        StringComparison.CurrentCultureIgnoreCase);
                if (result == 0)
                    result = string.Compare(a.State.NoteId ?? "", b.State.NoteId ?? "",
                        StringComparison.Ordinal);
                return _sortDescending ? -result : result;
            }

            private static DateTime TimeOf(NoteRow row)
            {
                DateTime utc;
                return CoreUtil.TryParseUtc(row.LastTimeUtc, out utc) ? utc : DateTime.MinValue;
            }

            private static void MarkSortedColumn(ListView list, int column, bool descending, string[] names)
            {
                for (int i = 0; i < list.Columns.Count && i < names.Length; i++)
                    list.Columns[i].Text = i == column
                        ? names[i] + (descending ? "  ▼" : "  ▲") : names[i];
            }

            private void RenderReviews()
            {
                if (_snapshot == null) return;
                var titles = new Dictionary<string, string>();
                foreach (NoteRow row in _snapshot.Rows)
                    if (!string.IsNullOrEmpty(row.State.NoteId))
                        titles[row.State.NoteId] = SyncStrings.NoteTitle(row.State.Title);

                var items = new List<ReviewItem>(_snapshot.Reviews);
                Func<ReviewItem, string> noteOf = delegate(ReviewItem item)
                {
                    string title;
                    if (!string.IsNullOrEmpty(item.NoteId) && titles.TryGetValue(item.NoteId, out title))
                        return title;
                    return string.IsNullOrEmpty(item.NoteId)
                        ? SyncStrings.ReviewNoNote : SyncStrings.ShortId(item.NoteId);
                };
                Func<ReviewItem, string> fileOf = delegate(ReviewItem item)
                {
                    var parts = new List<string>();
                    if (!string.IsNullOrEmpty(item.LocalFile)) parts.Add(item.LocalFile);
                    if (!string.IsNullOrEmpty(item.RevisionId)) parts.Add(SyncStrings.ReviewRevision(item.RevisionId));
                    if (!string.IsNullOrEmpty(item.RemoteFileId)) parts.Add(SyncStrings.ReviewRemoteFile(item.RemoteFileId));
                    return parts.Count == 0 ? "—" : string.Join(" · ", parts.ToArray());
                };

                items.Sort(delegate(ReviewItem a, ReviewItem b)
                {
                    string left = _reviewSortColumn == 1 ? noteOf(a)
                        : _reviewSortColumn == 2 ? fileOf(a) : SyncStrings.DescribeReviewCode(a.Code);
                    string right = _reviewSortColumn == 1 ? noteOf(b)
                        : _reviewSortColumn == 2 ? fileOf(b) : SyncStrings.DescribeReviewCode(b.Code);
                    int result = string.Compare(left, right, StringComparison.CurrentCultureIgnoreCase);
                    if (result == 0) result = string.Compare(a.Code ?? "", b.Code ?? "", StringComparison.Ordinal);
                    return _reviewSortDescending ? -result : result;
                });

                string selectedKey = _reviews.SelectedItems.Count == 0 ? null
                    : ReviewKey(_reviews.SelectedItems[0].Tag as ReviewItem);
                _reviews.BeginUpdate();
                try
                {
                    _reviews.Items.Clear();
                    foreach (ReviewItem review in items)
                    {
                        var item = new ListViewItem(SyncStrings.DescribeReviewCode(review.Code));
                        item.SubItems.Add(noteOf(review));
                        item.SubItems.Add(fileOf(review));
                        item.Tag = review;
                        item.ToolTipText = SyncStrings.DescribeReviewCode(review.Code);
                        _reviews.Items.Add(item);
                        if (selectedKey != null && ReviewKey(review) == selectedKey) item.Selected = true;
                    }
                }
                finally { _reviews.EndUpdate(); }

                MarkSortedColumn(_reviews, _reviewSortColumn, _reviewSortDescending,
                    new[] { SyncStrings.ColReason, SyncStrings.ColNote, SyncStrings.ColFile });
                _reviewsEmpty.Text = items.Count == 0 ? SyncStrings.ReviewEmpty : "";
                _reviewsEmpty.Visible = items.Count == 0;
            }

            private static string ReviewKey(ReviewItem item)
            {
                if (item == null) return null;
                return (item.Code ?? "") + "|" + (item.NoteId ?? "") + "|" +
                       (item.LocalFile ?? "") + "|" + (item.RemoteFileId ?? "") + "|" +
                       (item.RevisionId ?? "");
            }

            /// <summary>
            /// The actions that make sense for this note, and only those. A menu
            /// that offers "restore" for a note that isn't deleted teaches
            /// people that the menu doesn't know what it's looking at.
            /// </summary>
            private bool BuildMenu()
            {
                _menu.Items.Clear();
                NoteRow row = Selected();
                if (_snapshot == null) return false;
                if (row == null)
                {
                    // No row under the cursor: the summary is still worth
                    // copying, it is the panel's own account of itself.
                    ToolStripItem summaryOnly = _menu.Items.Add(SyncStrings.ActionCopySummary);
                    summaryOnly.Click += delegate { CopySummary(); };
                    return true;
                }
                string noteId = row.State.NoteId;
                bool writable = !_snapshot.ReadOnlyInstance;
                bool deleted = IsDeleted(row);

                Action<string, Action, bool> add = delegate(string label, Action command, bool enabled)
                {
                    ToolStripItem entry = _menu.Items.Add(label);
                    entry.Enabled = enabled;
                    entry.Click += delegate { Act(command); };
                };

                if (!deleted)
                    add(SyncStrings.ActionOpen, delegate { TabSyncController.OpenNote(noteId); }, !row.FileMissing);
                if (!deleted && row.State.SyncState == Codes.StateConflict)
                    add(SyncStrings.ActionResolveConflict,
                        delegate { TabSyncController.ResolveConflictInteractive(noteId); }, writable);
                if (!deleted && row.State.SyncState == Codes.StateBlocked)
                    add(SyncStrings.ActionAllowBlocked,
                        delegate { TabSyncController.AllowBlockedInteractive(noteId); }, writable);
                if (deleted)
                    add(SyncStrings.ActionRestore,
                        delegate { TabSyncController.RestoreNoteInteractive(noteId); }, writable);
                else
                {
                    if (!row.State.ExcludedByUser)
                        add(SyncStrings.ActionExclude,
                            delegate { TabSyncController.ExcludeNoteInteractive(noteId); }, writable);
                    else
                        add(SyncStrings.ActionInclude,
                            delegate { TabSyncController.IncludeNoteInteractive(noteId); }, writable);
                    _menu.Items.Add(new ToolStripSeparator());
                    add(SyncStrings.ActionDeleteEverywhere,
                        delegate { TabSyncController.DeleteNoteInteractive(noteId); }, writable);
                }
                _menu.Items.Add(new ToolStripSeparator());
                ToolStripItem copyRow = _menu.Items.Add(SyncStrings.ActionCopyRow);
                NoteRow captured = row;
                copyRow.Click += delegate { CopyRow(captured); };
                ToolStripItem copySummary = _menu.Items.Add(SyncStrings.ActionCopySummary);
                copySummary.Click += delegate { CopySummary(); };
                return _menu.Items.Count > 0;
            }

            /// <summary>
            /// Copy one row's status for a bug report or a question. Status
            /// only: title, state, last machine and time, and the reason
            /// when the note is held back, conflicted or in error. Never the
            /// note's content — a held-back row is exactly the one whose
            /// content must not travel.
            /// </summary>
            private void CopyRow(NoteRow row)
            {
                if (row == null || row.State == null) return;
                NoteState state = row.State;
                string stateText = SyncStrings.DescribeState(state.SyncState,
                    state.BlockedReason, row.FileMissing, state.ExcludedByUser);
                bool needsReason = row.FileMissing || state.ExcludedByUser ||
                    state.SyncState == Codes.StateBlocked ||
                    state.SyncState == Codes.StateConflict ||
                    state.SyncState == Codes.StateError ||
                    state.SyncState == Codes.StateReview;
                string text = StatusCopy.Row(
                    Strings.CurrentLanguage == UiLanguage.Vietnamese,
                    SyncStrings.NoteTitle(state.Title), stateText,
                    string.IsNullOrWhiteSpace(row.LastMachine) ? null : row.LastMachine.Trim(),
                    string.IsNullOrEmpty(row.LastTimeUtc) ? null
                        : SyncStrings.FormatTimeUtc(row.LastTimeUtc),
                    needsReason ? SyncStrings.DescribeStateLong(state.SyncState,
                        state.BlockedReason, row.FileMissing, state.ExcludedByUser) : null);
                CopyText(text, SyncStrings.CopiedRow);
            }

            /// <summary>The panel header as text: account, machine, counts, last sync.</summary>
            private void CopySummary()
            {
                if (_snapshot == null) return;
                int heldBack = 0, synced = 0, waiting = 0;
                foreach (NoteRow row in _snapshot.Rows)
                {
                    if (Matches(row, "blocked")) heldBack++;
                    if (Matches(row, "synced")) synced++;
                    if (Matches(row, "waiting")) waiting++;
                }
                string text = StatusCopy.Summary(
                    Strings.CurrentLanguage == UiLanguage.Vietnamese,
                    _snapshot.SignedIn ? _snapshot.AccountEmail : null,
                    _snapshot.MachineName, _snapshot.Rows.Count, synced, waiting, heldBack,
                    _snapshot.LastSyncUtc.HasValue
                        ? SyncStrings.FormatTimeUtc(_snapshot.LastSyncUtc) : null,
                    _snapshot.RemoteRevisionCount);
                CopyText(text, SyncStrings.CopiedSummary);
            }

            private void CopyText(string text, string feedback)
            {
                try
                {
                    Clipboard.SetText(text);
                    _copied.Text = feedback;
                }
                catch (Exception)
                {
                    _copied.Text = SyncStrings.CopyFailed;
                }
                _copied.Visible = true;
            }
        }
    }
}
