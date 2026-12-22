using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Spike;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// Every word the Google commands say, in both languages.
    ///
    /// Error codes from the Google layer never reach the user raw. They arrive
    /// here and leave as a sentence about what happened and what to do next,
    /// with the code kept at the end in brackets for whoever ends up reading a
    /// bug report. The distinction that matters most is the one between "this
    /// build has no Google identity", "Google rejected your sign-in" and
    /// "Google is throttling the shared quota" — three very different
    /// afternoons, and a plugin that calls all of them "an error occurred" has
    /// wasted the careful classification underneath it.
    /// </summary>
    internal static class GoogleStrings
    {
        private static bool Vi { get { return Strings.CurrentLanguage == UiLanguage.Vietnamese; } }
        private static string Pick(string english, string vietnamese) { return Vi ? vietnamese : english; }

        public static string Caption
        {
            get { return Pick("KhaiLongNoteSync — Google", "KhaiLongNoteSync — Google"); }
        }

        // Menu labels stay short: Notepad++ truncates a FuncItem name at 63
        // UTF-16 characters.
        // The account items' starting labels. After READY, and after every
        // sign-in or sign-out, GoogleCommands.RefreshAccountMenu repaints
        // them from AccountMenu so the menu names the account and greys
        // whichever action does not apply.
        public static string MenuSignIn
        {
            get { return AccountMenu.Compute(false, null, false, Vi).SignInLabel; }
        }
        public static string MenuStatus
        {
            get { return AccountMenu.Compute(false, null, false, Vi).AccountLabel; }
        }
        public static string MenuDiagnostic
        {
            get { return Pick("Check the hidden Drive folder (read only)...",
                              "Kiểm tra vùng ẩn trên Drive (chỉ đọc)..."); }
        }
        public static string MenuClientId
        {
            get { return Pick("Google application ID (advanced)...",
                              "Mã định danh ứng dụng Google (nâng cao)..."); }
        }
        public static string MenuSignOut
        {
            get { return AccountMenu.Compute(false, null, false, Vi).SignOutLabel; }
        }

        public static string NoClientId
        {
            get
            {
                return Pick(
                    "This build has no Google application ID, so it can't sign in yet.\n\n" +
                    "That is normal for a build from source or from ordinary CI: the ID only goes " +
                    "into official release builds, and it never lives in the repository. You have " +
                    "two ways forward, and both are fine:\n\n" +
                    "• Download an official release build, which carries the shared ID.\n" +
                    "• Or paste an ID from your own Google Cloud project under \"Google application " +
                    "ID (advanced)\" in this menu. It takes a few minutes to create, it costs " +
                    "nothing, and the Drive quota is then yours alone.\n\n" +
                    "Nothing is broken, and no note has been touched.",
                    "Bản này chưa có mã định danh Google, nên nó chưa đăng nhập được.\n\n" +
                    "Chuyện đó là bình thường với bản dựng từ mã nguồn hoặc từ CI thường: mã định " +
                    "danh chỉ đi vào bản phát hành chính thức, và nó không bao giờ nằm trong repo. " +
                    "Bạn có hai đường đi tiếp, đường nào cũng được:\n\n" +
                    "• Tải bản phát hành chính thức, bản đó mang sẵn mã dùng chung.\n" +
                    "• Hoặc dán mã từ dự án Google Cloud của riêng bạn ở mục \"Mã định danh ứng dụng " +
                    "Google (nâng cao)\" trong menu này. Tạo dự án chỉ mất vài phút, không tốn tiền, " +
                    "và hạn mức Drive khi đó là của riêng bạn.\n\n" +
                    "Không có gì hỏng cả, và chưa ghi chú nào bị đụng tới.");
            }
        }

        public static string ClientUnreadable
        {
            get
            {
                return Pick(
                    "The Google application ID you pasted on this machine can't be read.\n\n" +
                    "That usually means the configuration folder was copied from another machine or " +
                    "another Windows account, because the secret is protected for one user on one " +
                    "machine. The plugin won't quietly fall back to the built-in ID: that would open " +
                    "a different, empty hidden folder and make it look as though your notes had gone.\n\n" +
                    "Paste the ID again under \"Google application ID (advanced)\", or remove it there " +
                    "if you meant to go back to the built-in one.",
                    "Mã định danh Google bạn dán trên máy này không đọc được.\n\n" +
                    "Thường là vì thư mục cấu hình được chép từ máy khác hoặc tài khoản Windows khác, " +
                    "do phần bí mật được khóa cho một người dùng trên một máy. Plugin sẽ không lặng lẽ " +
                    "quay về mã dựng sẵn: làm vậy là mở một vùng ẩn khác, trống trơn, và trông như thể " +
                    "ghi chú của bạn đã biến mất.\n\n" +
                    "Bạn dán lại mã ở mục \"Mã định danh ứng dụng Google (nâng cao)\" nhé, hoặc gỡ nó ở " +
                    "đó nếu bạn thật sự muốn quay về mã dựng sẵn.");
            }
        }

        public static string SignInTitle
        {
            get { return Pick("Signing in with Google", "Đang đăng nhập bằng Google"); }
        }
        public static string SignInWaiting
        {
            get
            {
                return Pick(
                    "Your browser is opening Google's own sign-in page. Choose the account your notes " +
                    "should live in and allow the hidden application folder — that permission doesn't " +
                    "let the plugin see anything else in your Drive.\n\n" +
                    "This window closes by itself when Google comes back. The plugin never sees your password.",
                    "Trình duyệt của bạn đang mở trang đăng nhập của chính Google. Bạn chọn tài khoản sẽ " +
                    "giữ ghi chú, rồi cho phép vùng ẩn của ứng dụng nhé — quyền đó không cho plugin thấy " +
                    "bất cứ thứ gì khác trong Drive của bạn.\n\n" +
                    "Cửa sổ này tự đóng khi Google quay về. Plugin không bao giờ thấy mật khẩu của bạn.");
            }
        }
        public static string SignInTickReminder
        {
            get
            {
                return Pick(
                    "Google's next page has a tick box for \"See, create, and delete its own " +
                    "configuration data in your Google Drive\". Please tick it: without that box " +
                    "the sign-in finishes but syncing cannot work. It only covers the plugin's own " +
                    "hidden folder, nothing else in your Drive.\n\nContinue to Google?",
                    "Trang tiếp theo của Google có một ô tích ghi \"See, create, and delete its own " +
                    "configuration data in your Google Drive\". Bạn tích ô đó nhé: không tích thì " +
                    "đăng nhập vẫn xong nhưng đồng bộ không chạy được. Ô đó chỉ phủ vùng ẩn của chính " +
                    "plugin, không đụng gì khác trong Drive của bạn.\n\nTiếp tục sang Google chứ?");
            }
        }
        public static string SignInAgainNow
        {
            get { return Pick("Sign in again now, and tick that box this time?",
                              "Bạn đăng nhập lại ngay bây giờ, lần này tích ô đó nhé?"); }
        }
        public static string DiagnosticTitle
        {
            get { return Pick("Checking the hidden folder", "Đang kiểm tra vùng ẩn"); }
        }
        public static string DiagnosticWaiting
        {
            get
            {
                return Pick("Listing the hidden application folder in your Drive. This only reads: " +
                            "nothing is uploaded, changed or deleted.",
                            "Đang liệt kê vùng ẩn của ứng dụng trong Drive của bạn. Việc này chỉ đọc thôi: " +
                            "không có gì được tải lên, sửa hay xóa.");
            }
        }
        public static string SignOutWaiting
        {
            get
            {
                return Pick("Asking Google to withdraw the permission, then removing the token from " +
                            "this machine either way.",
                            "Đang nhờ Google rút quyền, rồi gỡ token khỏi máy này dù Google trả lời sao đi nữa.");
            }
        }
        public static string Cancel { get { return Pick("Cancel", "Hủy"); } }
        public static string Cancelling { get { return Pick("Cancelling...", "Đang hủy..."); } }
        public static string Close { get { return Pick("Close", "Đóng"); } }

        public static string AlreadySignedIn(string email)
        {
            return Pick(
                "This machine is already signed in as " + email + ".\n\n" +
                "Sign in again anyway? You can pick a different account in the browser, which is " +
                "how you switch accounts here. Notes in the account you leave stay exactly where they are.",
                "Máy này đang đăng nhập bằng " + email + " rồi.\n\n" +
                "Bạn vẫn muốn đăng nhập lại chứ? Trong trình duyệt bạn chọn được tài khoản khác, đó là " +
                "cách đổi tài khoản ở đây. Ghi chú trong tài khoản bạn rời đi vẫn nằm nguyên chỗ cũ.");
        }

        public static string SignedInAs(string email)
        {
            return Pick(
                "Signed in as " + email + ".\n\n" +
                "The plugin can reach one hidden application folder in that account's Drive and " +
                "nothing else there. Tab syncing is on: a new note tab with text becomes a synced " +
                "note, while tabs that were already open wait for the adoption dialog and are never " +
                "adopted quietly. The sync panel shows every note and anything that needs you.",
                "Đã đăng nhập bằng " + email + ".\n\n" +
                "Plugin chỉ với tới được một vùng ẩn của ứng dụng trong Drive của tài khoản đó, ngoài ra " +
                "không thấy gì khác. Đồng bộ tab đã bật: tab ghi chú mới có chữ sẽ thành ghi chú đồng bộ, " +
                "còn tab đã mở sẵn thì chờ hộp thoại nhận nuôi và không bao giờ bị nhận nuôi âm thầm. " +
                "Panel đồng bộ hiện mọi ghi chú và mọi việc cần bạn quyết.");
        }

        public static string SignedInShort(string email)
        {
            return Pick("Signed in as " + email + ". The first sync has just run:",
                        "Đã đăng nhập bằng " + email + ". Lượt đồng bộ đầu tiên vừa chạy xong:");
        }

        public static string NotSignedInYet
        {
            get
            {
                return Pick("Nobody is signed in on this machine yet. Sign in with Google now?",
                            "Máy này chưa có ai đăng nhập. Bạn đăng nhập bằng Google ngay bây giờ chứ?");
            }
        }

        // ---- status ---------------------------------------------------------

        public static string StatusClientUser(string fingerprint)
        {
            return Pick("Application ID: your own Google Cloud project (" + fingerprint + "). " +
                        "The Drive quota is yours alone.",
                        "Mã định danh ứng dụng: dự án Google Cloud của riêng bạn (" + fingerprint + "). " +
                        "Hạn mức Drive là của mình bạn.");
        }
        public static string StatusClientEmbedded(string fingerprint)
        {
            return Pick("Application ID: the one built into this release (" + fingerprint + "), " +
                        "shared by everyone using it. If the plugin ever gets popular, Google may " +
                        "throttle calls at busy moments and syncing will slow down for everyone; " +
                        "your own ID in the advanced settings is the way out of that.",
                        "Mã định danh ứng dụng: mã dựng sẵn trong bản phát hành này (" + fingerprint + "), " +
                        "dùng chung cho mọi người cài nó. Nếu plugin đông người dùng, Google có thể làm " +
                        "chậm lượt gọi lúc bận và đồng bộ sẽ chậm theo cho tất cả; mã riêng của bạn ở " +
                        "phần nâng cao là lối ra khỏi cảnh đó.");
        }
        public static string StatusSignedIn(string email)
        {
            return Pick("Signed in as " + email + ".", "Đang đăng nhập bằng " + email + ".");
        }
        public static string StatusSignedOut
        {
            get { return Pick("Nobody is signed in on this machine.", "Máy này chưa có ai đăng nhập."); }
        }
        public static string StatusRejected
        {
            get
            {
                return Pick("Google has rejected this sign-in, so it needs doing again. Your notes " +
                            "are where you left them; a rejected token never means they were deleted.",
                            "Google đã từ chối lần đăng nhập này, nên bạn cần đăng nhập lại. Ghi chú vẫn " +
                            "nằm nguyên chỗ cũ; token bị từ chối không bao giờ có nghĩa là chúng đã bị xóa.");
            }
        }
        public static string StatusChangesKnown
        {
            get
            {
                return Pick("The plugin knows where it stands in Drive's changes feed, so it can ask " +
                            "whether anything moved before listing the folder in full.",
                            "Plugin đang biết mình đứng ở đâu trong luồng thay đổi của Drive, nên nó hỏi " +
                            "được \"có gì đổi không\" trước khi liệt kê cả vùng ẩn.");
            }
        }
        public static string StatusChangesUnknown
        {
            get
            {
                return Pick("There's no changes-feed position yet. The first full listing takes one.",
                            "Chưa có mốc trong luồng thay đổi. Lần liệt kê đầy đủ đầu tiên sẽ lấy một mốc.");
            }
        }

        // ---- the diagnostic --------------------------------------------------

        public static string DiagnosticReport(string email, int notes, int revisions, int tombstones,
            int damaged, int unknown, long bytes, string changes, string storage)
        {
            string size = FormatBytes(bytes);
            return Pick(
                "The hidden folder in " + email + "'s Drive answered properly.\n\n" +
                "• Notes it knows about: " + notes + "\n" +
                "• Revisions stored: " + revisions + " (" + tombstones + " of them deletion markers)\n" +
                "• Revisions whose index looks damaged: " + damaged + "\n" +
                "• Files the plugin can't attribute to a note: " + unknown + "\n" +
                "• Size of those revisions: " + size + "\n" +
                "• Changes feed: " + changes + "\n" +
                (storage == null ? "" : "• Drive storage: " + storage + "\n") +
                "\nAn empty folder is exactly what a first sign-in should show. This check only read: " +
                "it uploaded nothing, changed nothing and deleted nothing.",
                "Vùng ẩn trong Drive của " + email + " đã trả lời tử tế.\n\n" +
                "• Số ghi chú nó biết: " + notes + "\n" +
                "• Số phiên bản đang giữ: " + revisions + " (trong đó " + tombstones + " dấu xóa)\n" +
                "• Phiên bản có chỉ mục trông hỏng: " + damaged + "\n" +
                "• File plugin không gán được cho ghi chú nào: " + unknown + "\n" +
                "• Dung lượng các phiên bản đó: " + size + "\n" +
                "• Luồng thay đổi: " + changes + "\n" +
                (storage == null ? "" : "• Dung lượng Drive: " + storage + "\n") +
                "\nVùng ẩn trống là đúng những gì lần đăng nhập đầu tiên nên thấy. Lượt kiểm tra này chỉ " +
                "đọc thôi: nó không tải lên, không sửa và không xóa gì cả.");
        }

        public static string ChangesUnchanged
        {
            get
            {
                return Pick("working, and quiet since the listing",
                            "chạy được, và yên ắng kể từ lượt liệt kê");
            }
        }
        public static string ChangesChanged
        {
            get
            {
                return Pick("working, and something moved during the check",
                            "chạy được, và có gì đó đổi trong lúc kiểm tra");
            }
        }
        public static string ChangesNeedListing
        {
            get
            {
                return Pick("no position could be kept, so the next run lists in full",
                            "không giữ được mốc, nên lần sau plugin liệt kê đầy đủ");
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.#") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
        }

        // ---- the advanced application ID --------------------------------------

        public static string ClientDialogTitle
        {
            get { return Pick("Google application ID (advanced)", "Mã định danh ứng dụng Google (nâng cao)"); }
        }
        public static string ClientDialogExplanation
        {
            get
            {
                return Pick(
                    "Release builds share one Google application ID, so they share one Drive quota. " +
                    "If that ever makes syncing slow for you — or if this build has no ID at all — " +
                    "paste an ID from your own Google Cloud project here and the quota becomes yours " +
                    "alone.\n\n" +
                    "Two things worth knowing before you do. The hidden folder belongs to the ID, so a " +
                    "new ID opens an empty folder; moving notes between folders is a deliberate, " +
                    "confirmed step that isn't in this build yet, and this dialog won't pretend " +
                    "otherwise. And if your Google account already has a billing account, the Cloud " +
                    "Console may attach it to a new project without asking — remove billing right after " +
                    "creating the project and check with your own eyes that it's gone. You don't need " +
                    "billing for any of this, and only the Drive API should be switched on.",
                    "Bản phát hành dùng chung một mã định danh Google, nên chúng dùng chung một hạn mức " +
                    "Drive. Nếu điều đó làm đồng bộ của bạn chậm — hoặc bản này chưa có mã nào cả — bạn " +
                    "dán vào đây mã từ dự án Google Cloud của riêng mình, hạn mức khi đó là của mình bạn.\n\n" +
                    "Có hai điều đáng biết trước. Vùng ẩn thuộc về mã định danh, nên mã mới là một vùng " +
                    "ẩn trống; chuyển ghi chú giữa hai vùng là một bước có chủ ý, có xác nhận, mà bản " +
                    "này chưa có, và hộp thoại này sẽ không giả vờ là có. Điều thứ hai: nếu tài khoản " +
                    "Google của bạn đã có tài khoản billing, Cloud Console có thể tự gắn nó vào dự án mới " +
                    "mà không hỏi — bạn gỡ billing ngay sau khi tạo dự án rồi nhìn tận mắt xem nó đã mất " +
                    "chưa nhé. Việc này không cần billing chút nào, và chỉ nên bật đúng Drive API thôi.");
            }
        }
        public static string ClientIdLabel { get { return Pick("Client ID", "Client ID"); } }
        public static string ClientIdHint
        {
            get
            {
                return Pick("From a Desktop app client. It ends with .apps.googleusercontent.com",
                            "Lấy từ client loại Desktop app. Nó kết thúc bằng .apps.googleusercontent.com");
            }
        }
        public static string ClientSecretLabel { get { return Pick("Client secret", "Client secret"); } }
        public static string ClientSecretHint
        {
            get
            {
                return Pick("Shown once when you create the client. It's protected for your Windows " +
                            "account on this machine, and it never goes in a log.",
                            "Google chỉ hiện nó một lần lúc tạo client. Nó được khóa cho tài khoản Windows " +
                            "của bạn trên máy này, và không bao giờ vào nhật ký.");
            }
        }
        public static string ClientSave { get { return Pick("Save my ID", "Lưu mã của tôi"); } }
        public static string ClientRemove { get { return Pick("Remove my ID", "Gỡ mã của tôi"); } }
        public static string ClientCurrentUser(string fingerprint)
        {
            return Pick("In use now: your own project (" + fingerprint + ").",
                        "Đang dùng: dự án của riêng bạn (" + fingerprint + ").");
        }
        public static string ClientCurrentEmbedded(string fingerprint)
        {
            return Pick("In use now: the ID built into this release (" + fingerprint + ").",
                        "Đang dùng: mã dựng sẵn trong bản phát hành này (" + fingerprint + ").");
        }
        public static string ClientCurrentNone
        {
            get { return Pick("In use now: nothing. This build carries no ID.",
                              "Đang dùng: chưa có gì. Bản này không mang mã nào cả."); }
        }
        public static string ClientSaved
        {
            get
            {
                return Pick("Saved. This machine is signed out now, because a sign-in belongs to the ID " +
                            "it was made under — sign in again and the plugin will be looking at your own " +
                            "hidden folder. Nothing in the old folder was touched.",
                            "Đã lưu. Máy này giờ đang đăng xuất, vì một lần đăng nhập thuộc về mã nó được tạo " +
                            "dưới đó — bạn đăng nhập lại nhé, plugin sẽ nhìn vào vùng ẩn của riêng bạn. Vùng " +
                            "ẩn cũ không bị đụng tới chút nào.");
            }
        }
        public static string ClientRemoved(bool hasEmbedded)
        {
            return hasEmbedded
                ? Pick("Removed. This machine is signed out and back on the ID built into the release. " +
                       "Sign in again when you're ready; your own folder is still in your Drive, untouched.",
                       "Đã gỡ. Máy này đang đăng xuất và quay về mã dựng sẵn trong bản phát hành. Khi nào " +
                       "sẵn sàng bạn đăng nhập lại nhé; vùng ẩn riêng của bạn vẫn còn trong Drive, nguyên vẹn.")
                : Pick("Removed, and this machine is signed out. This build carries no ID of its own, so " +
                       "signing in needs an ID pasted here again or an official release build.",
                       "Đã gỡ, và máy này đang đăng xuất. Bản này không mang mã riêng nào, nên muốn đăng " +
                       "nhập thì bạn dán lại mã ở đây, hoặc dùng bản phát hành chính thức.");
        }
        public static string ClientInvalid(string code)
        {
            string what;
            switch (code)
            {
                case "client-id-empty":
                    what = Pick("The client ID box is empty.", "Ô client ID đang trống."); break;
                case "client-id-has-spaces":
                    what = Pick("The client ID has spaces or quotes in it, which usually means it came " +
                                "out of the JSON file with its punctuation. Paste just the ID itself.",
                                "Client ID có khoảng trắng hoặc dấu ngoặc kép, thường là vì nó được chép từ " +
                                "file JSON kèm cả dấu câu. Bạn dán đúng phần mã thôi nhé."); break;
                case "client-id-unexpected-shape":
                    what = Pick("That doesn't look like a whole client ID: one ends with " +
                                ".apps.googleusercontent.com",
                                "Chuỗi đó chưa giống một client ID trọn vẹn: client ID kết thúc bằng " +
                                ".apps.googleusercontent.com"); break;
                case "client-secret-empty":
                    what = Pick("The client secret box is empty. Google shows the secret once, when the " +
                                "client is created; if it's gone, make a new secret for that client.",
                                "Ô client secret đang trống. Google chỉ hiện secret một lần lúc tạo client; " +
                                "nếu nó mất rồi, bạn tạo secret mới cho client đó nhé."); break;
                default:
                    what = Pick("The client secret has spaces in it, so something extra came along with the paste.",
                                "Client secret có khoảng trắng, tức là lần dán vừa rồi mang theo thứ gì thừa."); break;
            }
            return what + "\n\n(" + code + ")";
        }

        // ---- signing out -------------------------------------------------------

        public static string SignOutTitle { get { return Pick("Sign out of Google", "Đăng xuất khỏi Google"); } }
        public static string SignOutQuestion(string email)
        {
            return Pick(
                "This machine is signed in as " + email + ". How far should signing out go?\n\n" +
                "Signing out here removes the token from this machine and leaves every other machine " +
                "working. Revoking asks Google to withdraw the permission altogether, which signs " +
                "every machine out and means consenting again next time.\n\n" +
                "Neither one deletes anything. The hidden folder and the notes in it stay in your Drive.",
                "Máy này đang đăng nhập bằng " + email + ". Bạn muốn đăng xuất tới mức nào?\n\n" +
                "Đăng xuất ở máy này thì token bị gỡ khỏi máy này thôi, các máy khác vẫn chạy bình thường. " +
                "Thu hồi quyền là nhờ Google rút hẳn quyền đã cấp, việc đó đăng xuất mọi máy và lần sau bạn " +
                "phải đồng ý lại từ đầu.\n\n" +
                "Cả hai đường đều không xóa gì cả. Vùng ẩn và ghi chú trong đó vẫn nằm trong Drive của bạn.");
        }
        public static string SignOutHere { get { return Pick("Sign out here", "Đăng xuất ở máy này"); } }
        public static string SignOutEverywhere
        {
            get { return Pick("Revoke at Google", "Thu hồi quyền ở Google"); }
        }
        public static string SignedOutHere
        {
            get
            {
                return Pick("Signed out on this machine. The token is gone from here, and your other " +
                            "machines are unaffected.",
                            "Đã đăng xuất trên máy này. Token ở đây không còn nữa, các máy khác của bạn " +
                            "không bị ảnh hưởng gì.");
            }
        }
        public static string SignedOutEverywhere
        {
            get
            {
                return Pick("Google has withdrawn the permission, so every machine is signed out. The " +
                            "hidden folder is still in your Drive; signing in again and consenting will " +
                            "reach the same notes.",
                            "Google đã rút quyền, nên mọi máy đều đăng xuất. Vùng ẩn vẫn còn trong Drive của " +
                            "bạn; đăng nhập lại và đồng ý lại là bạn với tới đúng những ghi chú đó.");
            }
        }
        public static string RevokeFailed(string code)
        {
            return Pick(
                "The token is gone from this machine, but Google couldn't be reached to withdraw the " +
                "permission, so the app may still be listed in your Google account. You can remove it " +
                "yourself under Third-party access in your Google account settings.\n\n(" + code + ")",
                "Token ở máy này không còn nữa, nhưng plugin không với tới được Google để nhờ rút quyền, " +
                "nên ứng dụng có thể vẫn còn trong danh sách của tài khoản Google. Bạn tự gỡ nó ở phần " +
                "quyền truy cập của bên thứ ba trong cài đặt tài khoản Google nhé.\n\n(" + code + ")");
        }
        public static string NothingToSignOut
        {
            get
            {
                return Pick("Nobody is signed in on this machine, so there's nothing to sign out.",
                            "Máy này chưa có ai đăng nhập, nên không có gì để đăng xuất cả.");
            }
        }

        // ---- errors -------------------------------------------------------------

        /// <summary>One code, one honest paragraph. Unknown codes still get a sentence and their code.</summary>
        public static string DescribeError(string code, int? retryAfterSeconds)
        {
            string text;
            switch (code)
            {
                case "client-id-missing": return NoClientId;
                case "client-file-unreadable":
                case "client-file-incomplete": return ClientUnreadable;
                case "auth-not-signed-in":
                    text = Pick("Nobody is signed in on this machine yet.",
                                "Máy này chưa có ai đăng nhập."); break;
                case "auth-client-changed":
                    text = Pick("The application ID changed since this machine signed in, so that sign-in " +
                                "no longer applies. Sign in again under the ID in use now.",
                                "Mã định danh ứng dụng đã đổi kể từ lúc máy này đăng nhập, nên lần đăng nhập " +
                                "đó không còn dùng được. Bạn đăng nhập lại dưới mã đang dùng nhé."); break;
                case "account-file-unreadable":
                    text = Pick("The stored sign-in can't be opened on this machine. That happens when the " +
                                "configuration folder comes from another machine or Windows account, because " +
                                "the token is protected for one user on one machine. Signing in again fixes it, " +
                                "and your notes aren't involved.",
                                "Lần đăng nhập đã lưu không mở được trên máy này. Chuyện đó xảy ra khi thư mục " +
                                "cấu hình đến từ máy khác hoặc tài khoản Windows khác, vì token được khóa cho " +
                                "một người dùng trên một máy. Đăng nhập lại là xong, ghi chú của bạn không liên " +
                                "quan gì cả."); break;
                case "auth-invalid-grant":
                case "auth-token-rejected":
                    text = Pick("Google has rejected this sign-in. That happens when the permission is " +
                                "withdrawn, the password changes, the account sits unused for months, or a " +
                                "Workspace administrator steps in. Sign in again when you're ready — nothing " +
                                "has been deleted, here or in Drive.",
                                "Google đã từ chối lần đăng nhập này. Chuyện đó xảy ra khi quyền bị rút, mật " +
                                "khẩu đổi, tài khoản để yên nhiều tháng, hoặc quản trị viên Workspace can thiệp. " +
                                "Khi nào sẵn sàng bạn đăng nhập lại nhé — không có gì bị xóa cả, ở đây hay trong Drive."); break;
                case "auth-invalid-client":
                    text = Pick("Google doesn't recognise this application ID, or the secret doesn't belong " +
                                "to it. If it's your own project, check that the client is a Desktop app " +
                                "client, that the Drive API is switched on, and that the ID and secret came " +
                                "from the same client.",
                                "Google không nhận ra mã định danh này, hoặc secret không thuộc về nó. Nếu đó là " +
                                "dự án của bạn, bạn kiểm tra lại giúp: client phải là loại Desktop app, Drive API " +
                                "phải đang bật, và mã cùng secret phải lấy từ cùng một client."); break;
                case "auth-access-denied":
                    text = Pick("You closed Google's consent page or said no there, so nothing was stored. " +
                                "That's a perfectly good answer; the menu item will be here when you want it.",
                                "Bạn đã đóng trang đồng ý của Google hoặc chọn không ở đó, nên plugin chưa lưu gì " +
                                "cả. Đó là một câu trả lời hoàn toàn tử tế; khi nào muốn thì mục menu vẫn ở đây."); break;
                case "auth-drive-permission-not-granted":
                    text = Pick("You signed in, but the tick box for \"See, create, and delete its own " +
                                "configuration data in your Google Drive\" wasn't ticked, so this machine is " +
                                "not signed in for syncing and nothing was stored as ready. Sign in again and " +
                                "tick that box — it only covers the plugin's own hidden folder, nothing else " +
                                "in your Drive. Your notes are untouched.",
                                "Bạn đã đăng nhập, nhưng ô tích \"See, create, and delete its own configuration " +
                                "data in your Google Drive\" chưa được tích, nên máy này chưa được coi là đã " +
                                "đăng nhập để đồng bộ và plugin không lưu nó như thể đã sẵn sàng. Bạn đăng nhập " +
                                "lại và tích ô đó nhé — ô đó chỉ phủ vùng ẩn của chính plugin, không đụng gì " +
                                "khác trong Drive. Ghi chú của bạn không bị đụng tới."); break;
                case "auth-sign-in-cancelled":
                    text = Pick("Cancelled. Nothing was stored.", "Đã hủy. Plugin chưa lưu gì cả."); break;
                case "auth-sign-in-timed-out":
                    text = Pick("Google didn't come back within five minutes, so the plugin stopped listening. " +
                                "If the browser is still sitting on a sign-in page, finish there first and then " +
                                "start the sign-in again here.",
                                "Google không quay về trong năm phút, nên plugin thôi nghe nữa. Nếu trình duyệt vẫn " +
                                "đang ở trang đăng nhập, bạn làm xong ở đó trước rồi bắt đầu lại ở đây nhé."); break;
                case "auth-state-mismatch":
                    text = Pick("Something answered the sign-in that wasn't the attempt the plugin started, so " +
                                "it refused the answer. Try again; if this keeps happening, another program on " +
                                "this machine is poking at loopback ports and that's worth a look.",
                                "Có thứ gì đó trả lời lần đăng nhập này mà không phải lượt plugin đã bắt đầu, nên " +
                                "plugin từ chối câu trả lời đó. Bạn thử lại nhé; nếu chuyện này lặp lại, có chương " +
                                "trình khác trên máy đang chọc vào các cổng loopback và việc đó đáng xem lại."); break;
                case "auth-no-refresh-token":
                    text = Pick("Google signed you in for an hour but didn't return the token that keeps a " +
                                "machine signed in, so the plugin didn't store it. Removing the app under " +
                                "Third-party access in your Google account and signing in again usually settles it.",
                                "Google cho bạn đăng nhập một giờ nhưng không trả token giữ máy ở trạng thái đăng " +
                                "nhập, nên plugin không lưu nó. Thường thì gỡ ứng dụng ở phần quyền truy cập của bên " +
                                "thứ ba trong tài khoản Google rồi đăng nhập lại là xong."); break;
                case "auth-insufficient-permission":
                    text = Pick("Google refused because this sign-in doesn't carry the hidden-folder " +
                                "permission — the tick box for \"See, create, and delete its own configuration " +
                                "data in your Google Drive\" was left unticked, or the permission was withdrawn. " +
                                "Syncing is stopped until you sign in again and tick that box; it only covers " +
                                "the plugin's own hidden folder. Nothing has been deleted.",
                                "Google từ chối vì lần đăng nhập này không mang quyền vùng ẩn — ô tích \"See, " +
                                "create, and delete its own configuration data in your Google Drive\" đã bị để " +
                                "trống, hoặc quyền đã bị rút. Đồng bộ đang dừng cho tới khi bạn đăng nhập lại và " +
                                "tích ô đó; ô đó chỉ phủ vùng ẩn của chính plugin. Chưa có gì bị xóa cả."); break;
                case "network-unreachable":
                    text = Pick("Google couldn't be reached at all. If this is a work machine, the two addresses " +
                                "that need to get through the proxy are accounts.google.com and www.googleapis.com — " +
                                "the plugin uses the Windows system proxy, so if your browser reaches them, this " +
                                "usually does too.",
                                "Plugin không với tới được Google chút nào. Nếu đây là máy cơ quan, hai địa chỉ cần qua " +
                                "được proxy là accounts.google.com và www.googleapis.com — plugin dùng proxy hệ thống " +
                                "của Windows, nên trình duyệt tới được chúng thì thường plugin cũng tới được."); break;
                case "network-timeout":
                case "network-failed":
                    text = Pick("The connection to Google broke partway through. Anything that was in flight " +
                                "stays queued, and the next listing settles whether it landed, so trying again " +
                                "is safe.",
                                "Kết nối tới Google đứt giữa chừng. Thứ gì đang đi dở thì vẫn nằm trong hàng đợi, và " +
                                "lượt liệt kê sau sẽ phân định nó đã tới nơi chưa, nên bạn thử lại thoải mái."); break;
                case "network-tls-failed":
                    text = Pick("The secure connection to Google couldn't be established. A proxy that inspects " +
                                "TLS without its certificate installed for this user looks exactly like this.",
                                "Plugin không dựng được kết nối an toàn tới Google. Một proxy kiểm tra TLS mà chứng " +
                                "chỉ của nó chưa được cài cho người dùng này sẽ trông đúng như vậy."); break;
                case "quota-rate-limit":
                case "quota-user-rate-limit":
                case "quota-too-many-requests":
                case "quota-daily-limit":
                    text = Pick("Google is throttling calls because the application quota is shared by everyone " +
                                "using this build. This isn't something you did, and I can't make it faster from " +
                                "here: there's no server of mine in the middle to upgrade. Waiting works, and your " +
                                "own application ID in the advanced settings takes you out of the shared quota " +
                                "altogether.",
                                "Google đang làm chậm lượt gọi vì hạn mức của ứng dụng là hạn mức dùng chung của mọi " +
                                "người cài bản này. Đây không phải lỗi của bạn, và mình cũng không làm nó nhanh hơn " +
                                "được từ phía này: không có máy chủ nào của mình ở giữa để nâng cấp cả. Chờ một lúc " +
                                "thì được, còn mã định danh riêng ở phần nâng cao sẽ đưa bạn ra hẳn khỏi hạn mức dùng chung."); break;
                case "drive-storage-full":
                    text = Pick("This account's Drive is full, so Google won't store anything more in it. The " +
                                "hidden folder counts toward that quota like everything else. Freeing space in " +
                                "Drive is what fixes it; waiting won't.",
                                "Drive của tài khoản này đầy rồi, nên Google không cất thêm gì vào đó nữa. Vùng ẩn " +
                                "cũng tính vào hạn mức đó như mọi thứ khác. Dọn bớt chỗ trong Drive mới là cách sửa, " +
                                "chờ thì không."); break;
                default:
                    text = Pick("Google answered with something the plugin couldn't use, so it stopped rather " +
                                "than guess. Nothing was deleted or overwritten.",
                                "Google trả lời một thứ plugin không dùng được, nên nó dừng lại thay vì đoán. Không " +
                                "có gì bị xóa hay ghi đè cả."); break;
            }
            if (retryAfterSeconds.HasValue && retryAfterSeconds.Value > 0)
                text += Pick("\n\nGoogle asked for about " + retryAfterSeconds.Value + " seconds before the next try.",
                             "\n\nGoogle xin khoảng " + retryAfterSeconds.Value + " giây trước lượt thử sau.");
            return text + "\n\n(" + code + ")";
        }
    }
}
