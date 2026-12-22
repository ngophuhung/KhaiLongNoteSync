using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Editor;
using KhaiLongNoteSync.Spike;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// About: which version is running, on which architecture, signed in as
    /// whom, on a machine that calls itself what — then the introduction,
    /// the diagnostic log in plain terms, and buttons to the home page and
    /// the releases. The version comes from the assembly, never a string
    /// somebody remembered to update.
    /// </summary>
    internal static class AboutDialog
    {
        public static void Show()
        {
            SyncSnapshot snapshot = TabSyncController.GetSnapshot();
            string version = Assembly.GetExecutingAssembly().GetName().Version == null
                ? null
                : Assembly.GetExecutingAssembly().GetName().Version.ToString();
            string architecture = IntPtr.Size == 8 ? "x64" : "x86";
            bool vietnamese = Strings.CurrentLanguage == UiLanguage.Vietnamese;
            string body = AboutText.Build(vietnamese, version, architecture,
                snapshot.SignedIn, snapshot.AccountEmail, snapshot.MachineName);

            using (Form form = UiLayout.Dialog(Strings.MenuAbout, 560, 460))
            {
                var text = new TextBox
                {
                    Text = body.Replace("\n", "\r\n"),
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.None,
                    BackColor = System.Drawing.SystemColors.Control,
                };
                Button home = UiLayout.Button(vietnamese ? "Trang chủ" : "Home page");
                Button releases = UiLayout.Button(vietnamese ? "Bản phát hành" : "Releases");
                Button close = UiLayout.Button(Strings.CloseButton);
                home.Click += delegate { Open(AboutText.HomePage); };
                releases.Click += delegate { Open(AboutText.ReleasesPage); };
                close.Click += delegate { form.Close(); };

                var root = UiLayout.Stack();
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(text, 0, 0);
                root.Controls.Add(UiLayout.Row(false, home, releases, close), 0, 1);
                form.Controls.Add(root);
                form.AcceptButton = close;
                form.ShowDialog();
            }
        }

        private static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { /* the address is in the text either way */ }
        }
    }
}
