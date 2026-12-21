using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// One small input box for the test marker. Built in code rather than with
    /// the designer, so the spike carries no .resx and no icon, and the layout
    /// follows the system font and scaling instead of fixed pixels.
    /// </summary>
    internal static class MarkerDialog
    {
        public static string Ask(string defaultLabel)
        {
            using (var form = new Form())
            {
                form.Text = Strings.MarkerTitle;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.AutoScaleMode = AutoScaleMode.Font;
                form.Font = SystemFonts.MessageBoxFont;
                form.ClientSize = new Size(420, 118);

                var prompt = new Label
                {
                    Text = Strings.MarkerPrompt,
                    AutoSize = true,
                    Location = new Point(12, 12)
                };
                var input = new TextBox
                {
                    Text = defaultLabel,
                    Location = new Point(12, 38),
                    Width = 396,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
                };
                var ok = new Button
                {
                    Text = Strings.MarkerOk,
                    DialogResult = DialogResult.OK,
                    Location = new Point(228, 76),
                    Width = 88,
                    Height = 30
                };
                var cancel = new Button
                {
                    Text = Strings.MarkerCancel,
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(320, 76),
                    Width = 88,
                    Height = 30
                };
                form.Controls.Add(prompt);
                form.Controls.Add(input);
                form.Controls.Add(ok);
                form.Controls.Add(cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                form.Shown += delegate { input.Focus(); input.SelectAll(); };

                return form.ShowDialog() == DialogResult.OK ? input.Text.Trim() : null;
            }
        }
    }

    /// <summary>
    /// The "export saved" confirmation, with buttons that actually take you
    /// to the file. A standard message box can't carry buttons like these,
    /// and printing a long path for someone to copy by eye is the exact
    /// failure this dialog replaces.
    /// </summary>
    internal static class ExportDoneDialog
    {
        public static void Show(string message, string filePath)
        {
            using (var form = new Form())
            {
                form.Text = Strings.Caption;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.AutoScaleMode = AutoScaleMode.Font;
                form.Font = SystemFonts.MessageBoxFont;
                form.ClientSize = new Size(460, 170);

                var text = new Label
                {
                    Text = message,
                    Location = new Point(12, 12),
                    Size = new Size(436, 104)
                };
                var openFolder = new Button
                {
                    Text = Strings.ExportOpenFolder,
                    Location = new Point(12, 128),
                    Width = 130,
                    Height = 30
                };
                var openFile = new Button
                {
                    Text = Strings.ExportOpenFile,
                    Location = new Point(150, 128),
                    Width = 110,
                    Height = 30
                };
                var close = new Button
                {
                    Text = Strings.CloseButton,
                    DialogResult = DialogResult.OK,
                    Location = new Point(360, 128),
                    Width = 88,
                    Height = 30
                };
                openFolder.Click += delegate
                {
                    try { Process.Start("explorer.exe", "/select,\"" + filePath + "\""); }
                    catch { }
                };
                openFile.Click += delegate
                {
                    try { Process.Start(filePath); }
                    catch { }
                };
                form.Controls.Add(text);
                form.Controls.Add(openFolder);
                form.Controls.Add(openFile);
                form.Controls.Add(close);
                form.AcceptButton = close;
                form.CancelButton = close;
                form.ShowDialog();
            }
        }
    }
}
