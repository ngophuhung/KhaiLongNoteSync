using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The account menu in its three situations. The complaint behind these:
    /// signed in, the menu still offered "Sign in with Google..." next to
    /// "Sign out of Google...", and named no account anywhere. Each state
    /// must leave exactly the actions that make sense clickable, and the
    /// signed-in state must say whose account it is.
    /// </summary>
    public static class AccountMenuTests
    {
        public static void Register()
        {
            T.Test("menu: signed out offers sign-in and greys account and sign-out", delegate
            {
                AccountMenuState vi = AccountMenu.Compute(false, null, false, true);
                T.Equal(AccountMenuKind.SignedOut, vi.Kind, "kind");
                T.Equal("Đăng nhập bằng Google...", vi.SignInLabel, "vi sign-in label");
                T.True(vi.SignInEnabled, "sign-in clickable");
                T.False(vi.AccountEnabled, "account greyed");
                T.False(vi.SignOutEnabled, "sign-out greyed");

                AccountMenuState en = AccountMenu.Compute(false, null, false, false);
                T.Equal("Sign in with Google...", en.SignInLabel, "en sign-in label");
                T.True(en.SignInEnabled, "en sign-in clickable");
                T.False(en.SignOutEnabled, "en sign-out greyed");
            });

            T.Test("menu: signed in names the account, greys sign-in, offers sign-out", delegate
            {
                AccountMenuState vi = AccountMenu.Compute(true, "someone@example.com", false, true);
                T.Equal(AccountMenuKind.SignedIn, vi.Kind, "kind");
                T.Equal("Đã đăng nhập: someone@example.com", vi.AccountLabel, "vi account label");
                T.True(vi.AccountEnabled, "account clickable for status");
                T.False(vi.SignInEnabled, "sign-in greyed while signed in");
                T.True(vi.SignOutEnabled, "sign-out clickable");

                AccountMenuState en = AccountMenu.Compute(true, "someone@example.com", false, false);
                T.Equal("Signed in: someone@example.com", en.AccountLabel, "en account label");
                T.False(en.SignInEnabled, "en sign-in greyed");
                T.True(en.SignOutEnabled, "en sign-out clickable");
            });

            T.Test("menu: missing permission says so and offers sign-in again", delegate
            {
                // The tick-box case: sign-in finished but nothing usable was
                // stored, so there may be no session at all.
                AccountMenuState vi = AccountMenu.Compute(false, null, true, true);
                T.Equal(AccountMenuKind.MissingPermission, vi.Kind, "kind");
                T.Equal("Đăng nhập lại để cấp quyền vùng ẩn...", vi.SignInLabel, "vi sign-in-again label");
                T.True(vi.SignInEnabled, "sign-in again clickable");
                T.Equal("Thiếu quyền vùng ẩn", vi.AccountLabel, "vi account label");
                T.True(vi.AccountEnabled, "account clickable for the explanation");
                T.False(vi.SignOutEnabled, "nothing stored, nothing to sign out");

                // Permission withdrawn under a stored session: sign-out stays.
                AccountMenuState en = AccountMenu.Compute(true, "someone@example.com", true, false);
                T.Equal("Permission missing: someone@example.com", en.AccountLabel, "en account label");
                T.True(en.SignInEnabled, "en sign-in again clickable");
                T.True(en.SignOutEnabled, "stored session can still sign out");
            });

            T.Test("menu: a long account label is truncated to what Notepad++ shows", delegate
            {
                string email = new string('a', 60) + "@example.com";
                AccountMenuState state = AccountMenu.Compute(true, email, false, true);
                T.True(state.AccountLabel.Length <= 63, "label within 63 characters");
            });
        }
    }
}
