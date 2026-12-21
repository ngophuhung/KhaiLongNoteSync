using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// A small window that says what the plugin is waiting for, while the
    /// waiting happens on another thread.
    ///
    /// Notepad++'s own thread must never sit in a network call. A sign-in can
    /// take minutes because a person is finding their security key, and an
    /// editor that stops repainting for that long looks crashed, which is how
    /// people end up killing the process that holds their unsaved tabs.
    /// </summary>
    internal static class WorkingDialog
    {
        public sealed class Outcome
        {
            public object Value;
            public Exception Error;
        }

        /// <param name="work">Receives a "has the user cancelled" check it may poll.</param>
        public static Outcome Run(string title, string message, bool cancellable, Func<Func<bool>, object> work)
        {
            var outcome = new Outcome();
            int cancelled = 0;
            using (var form = new Form())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.AutoScaleMode = AutoScaleMode.Font;
                form.Font = SystemFonts.MessageBoxFont;
                form.ClientSize = new Size(470, 176);
                // The work decides when this closes. A close box that only hid
                // the window while a listener stayed open would be a lie.
                form.ControlBox = false;

                var text = new Label
                {
                    Text = message,
                    Location = new Point(14, 14),
                    Size = new Size(442, 96),
                };
                var bar = new ProgressBar
                {
                    Style = ProgressBarStyle.Marquee,
                    MarqueeAnimationSpeed = 30,
                    Location = new Point(14, 118),
                    Size = new Size(442, 18),
                };
                form.Controls.Add(text);
                form.Controls.Add(bar);

                Button cancel = null;
                if (cancellable)
                {
                    cancel = new Button
                    {
                        Text = GoogleStrings.Cancel,
                        Location = new Point(368, 144),
                        Size = new Size(88, 26),
                        Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                    };
                    cancel.Click += delegate
                    {
                        Volatile.Write(ref cancelled, 1);
                        cancel.Enabled = false;
                        cancel.Text = GoogleStrings.Cancelling;
                    };
                    form.Controls.Add(cancel);
                    form.CancelButton = cancel;
                }

                form.Shown += delegate
                {
                    var thread = new Thread(delegate()
                    {
                        try { outcome.Value = work(delegate { return Volatile.Read(ref cancelled) != 0; }); }
                        catch (Exception ex) { outcome.Error = ex; }
                        try
                        {
                            if (!form.IsDisposed)
                                form.BeginInvoke((MethodInvoker)delegate { form.Close(); });
                        }
                        catch (Exception) { /* the window went away first */ }
                    });
                    thread.IsBackground = true;
                    thread.Name = "KhaiLongNoteSync Google";
                    thread.Start();
                };
                form.ShowDialog();
            }
            return outcome;
        }
    }

    /// <summary>
    /// The advanced application ID, with the explanation above the boxes rather
    /// than in documentation nobody opens at the moment they need it.
    /// </summary>
    internal static class ClientIdDialog
    {
        public enum Choice { Cancelled, Save, Remove }

        public sealed class Result
        {
            public Choice Choice;
            public string ClientId;
            public string ClientSecret;
        }

        public static Result Ask(string currentLine, bool hasUserClient, string existingClientId,
            Func<string, string, string> validate)
        {
            using (var form = new Form())
            {
                form.Text = GoogleStrings.ClientDialogTitle;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.AutoScaleMode = AutoScaleMode.Font;
                form.Font = SystemFonts.MessageBoxFont;
                form.ClientSize = new Size(560, 420);

                var explanation = new Label
                {
                    Text = GoogleStrings.ClientDialogExplanation,
                    Location = new Point(14, 12),
                    Size = new Size(532, 168),
                };
                var current = new Label
                {
                    Text = currentLine,
                    Location = new Point(14, 186),
                    Size = new Size(532, 20),
                    Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold),
                };

                var idLabel = new Label
                {
                    Text = GoogleStrings.ClientIdLabel,
                    Location = new Point(14, 216),
                    Size = new Size(532, 18),
                };
                var idBox = new TextBox
                {
                    Text = existingClientId ?? "",
                    Location = new Point(14, 236),
                    Size = new Size(532, 24),
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
                };
                var idHint = Hint(GoogleStrings.ClientIdHint, 262);

                var secretLabel = new Label
                {
                    Text = GoogleStrings.ClientSecretLabel,
                    Location = new Point(14, 290),
                    Size = new Size(532, 18),
                };
                var secretBox = new TextBox
                {
                    // Never prefilled. A secret the plugin can show back is a
                    // secret a shoulder can read, and there is no reason to
                    // display one to the person who pasted it.
                    Text = "",
                    UseSystemPasswordChar = true,
                    Location = new Point(14, 310),
                    Size = new Size(532, 24),
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
                };
                var secretHint = Hint(GoogleStrings.ClientSecretHint, 336);

                var remove = new Button
                {
                    Text = GoogleStrings.ClientRemove,
                    Location = new Point(14, 378),
                    Size = new Size(150, 30),
                    Enabled = hasUserClient,
                };
                var save = new Button
                {
                    Text = GoogleStrings.ClientSave,
                    Location = new Point(322, 378),
                    Size = new Size(130, 30),
                };
                var cancel = new Button
                {
                    Text = GoogleStrings.Cancel,
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(458, 378),
                    Size = new Size(88, 30),
                };

                var result = new Result { Choice = Choice.Cancelled };
                save.Click += delegate
                {
                    string problem = validate(idBox.Text, secretBox.Text);
                    if (problem != null)
                    {
                        // Say it here, with the boxes still on screen, rather
                        // than closing and reporting a failure somewhere else.
                        MessageBox.Show(form, GoogleStrings.ClientInvalid(problem),
                            GoogleStrings.ClientDialogTitle, MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }
                    result.Choice = Choice.Save;
                    result.ClientId = idBox.Text.Trim();
                    result.ClientSecret = secretBox.Text.Trim();
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };
                remove.Click += delegate
                {
                    result.Choice = Choice.Remove;
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };

                form.Controls.Add(explanation);
                form.Controls.Add(current);
                form.Controls.Add(idLabel);
                form.Controls.Add(idBox);
                form.Controls.Add(idHint);
                form.Controls.Add(secretLabel);
                form.Controls.Add(secretBox);
                form.Controls.Add(secretHint);
                form.Controls.Add(remove);
                form.Controls.Add(save);
                form.Controls.Add(cancel);
                form.AcceptButton = save;
                form.CancelButton = cancel;
                form.Shown += delegate { idBox.Focus(); idBox.SelectAll(); };
                form.ShowDialog();
                return result;
            }
        }

        private static Label Hint(string text, int top)
        {
            return new Label
            {
                Text = text,
                Location = new Point(14, top),
                Size = new Size(532, 26),
                ForeColor = SystemColors.GrayText,
            };
        }
    }

    /// <summary>Signing out here and revoking at Google are different things, so they are different buttons.</summary>
    internal static class SignOutDialog
    {
        /// <summary>Null for cancel, false for this machine, true for revoking at Google.</summary>
        public static bool? Ask(string email)
        {
            using (var form = new Form())
            {
                form.Text = GoogleStrings.SignOutTitle;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = false;
                form.AutoScaleMode = AutoScaleMode.Font;
                form.Font = SystemFonts.MessageBoxFont;
                form.ClientSize = new Size(500, 206);

                var text = new Label
                {
                    Text = GoogleStrings.SignOutQuestion(email),
                    Location = new Point(14, 14),
                    Size = new Size(472, 132),
                };
                var here = new Button
                {
                    Text = GoogleStrings.SignOutHere,
                    Location = new Point(14, 160),
                    Size = new Size(170, 32),
                };
                var everywhere = new Button
                {
                    Text = GoogleStrings.SignOutEverywhere,
                    Location = new Point(190, 160),
                    Size = new Size(180, 32),
                };
                var cancel = new Button
                {
                    Text = GoogleStrings.Cancel,
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(398, 160),
                    Size = new Size(88, 32),
                };
                bool? choice = null;
                here.Click += delegate { choice = false; form.DialogResult = DialogResult.OK; form.Close(); };
                everywhere.Click += delegate { choice = true; form.DialogResult = DialogResult.OK; form.Close(); };

                form.Controls.Add(text);
                form.Controls.Add(here);
                form.Controls.Add(everywhere);
                form.Controls.Add(cancel);
                form.CancelButton = cancel;
                form.ShowDialog();
                return choice;
            }
        }
    }
}
