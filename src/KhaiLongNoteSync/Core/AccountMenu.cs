using System;

namespace KhaiLongNoteSync.Core
{
    /// <summary>Which of the three account situations the menu is describing.</summary>
    public enum AccountMenuKind
    {
        SignedOut,
        SignedIn,
        MissingPermission
    }

    /// <summary>
    /// What the three Google account menu items should say and whether each
    /// one can be clicked, for one account situation.
    ///
    /// Notepad++ builds a plugin's menu once, from a fixed list of items, and
    /// there is no supported way to add or remove an item while it runs. What
    /// can change in place is an item's label and whether it is greyed out.
    /// So the menu keeps its three account items and this decides how they
    /// read: signed out, the sign-in item is the live one and sign-out is
    /// grey; signed in, the account item names the account and sign-in is
    /// grey; missing the hidden-folder permission, the account item says so
    /// and the sign-in item becomes "sign in again to grant it". Showing
    /// "Sign in" and "Sign out" both live at once, with no account named,
    /// was the confusion this replaces.
    ///
    /// Pure and language-parameterised so the three situations are testable
    /// without Notepad++; the editor side only applies the result to the
    /// real menu.
    /// </summary>
    public sealed class AccountMenuState
    {
        public AccountMenuKind Kind;
        public string SignInLabel;
        public bool SignInEnabled;
        public string AccountLabel;
        public bool AccountEnabled;
        public string SignOutLabel;
        public bool SignOutEnabled;
    }

    public static class AccountMenu
    {
        // Notepad++ truncates a FuncItem name at 63 UTF-16 characters, and a
        // renamed item is no place to discover that.
        private const int MaxLabelLength = 63;

        public static AccountMenuState Compute(bool signedIn, string email,
            bool missingPermission, bool vietnamese)
        {
            string signOut = vietnamese ? "Đăng xuất khỏi Google..." : "Sign out of Google...";
            if (missingPermission)
            {
                return new AccountMenuState
                {
                    Kind = AccountMenuKind.MissingPermission,
                    SignInLabel = vietnamese
                        ? "Đăng nhập lại để cấp quyền vùng ẩn..."
                        : "Sign in again to grant the hidden-folder permission...",
                    SignInEnabled = true,
                    AccountLabel = Truncate(email == null
                        ? (vietnamese ? "Thiếu quyền vùng ẩn" : "Hidden-folder permission missing")
                        : (vietnamese ? "Thiếu quyền vùng ẩn: " : "Permission missing: ") + email),
                    AccountEnabled = true,
                    SignOutLabel = signOut,
                    SignOutEnabled = signedIn
                };
            }
            if (signedIn)
            {
                return new AccountMenuState
                {
                    Kind = AccountMenuKind.SignedIn,
                    SignInLabel = vietnamese ? "Đăng nhập bằng Google..." : "Sign in with Google...",
                    SignInEnabled = false,
                    AccountLabel = Truncate(email == null
                        ? (vietnamese ? "Trạng thái tài khoản Google" : "Google account status")
                        : (vietnamese ? "Đã đăng nhập: " : "Signed in: ") + email),
                    AccountEnabled = true,
                    SignOutLabel = signOut,
                    SignOutEnabled = true
                };
            }
            return new AccountMenuState
            {
                Kind = AccountMenuKind.SignedOut,
                SignInLabel = vietnamese ? "Đăng nhập bằng Google..." : "Sign in with Google...",
                SignInEnabled = true,
                AccountLabel = vietnamese ? "Trạng thái tài khoản Google" : "Google account status",
                AccountEnabled = false,
                SignOutLabel = signOut,
                SignOutEnabled = false
            };
        }

        private static string Truncate(string label)
        {
            if (label == null || label.Length <= MaxLabelLength) return label;
            return label.Substring(0, MaxLabelLength - 1) + "…";
        }
    }
}
