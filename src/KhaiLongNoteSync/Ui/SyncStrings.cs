using System;
using System.Collections.Generic;
using System.Globalization;
using KhaiLongNoteSync.Core;
using KhaiLongNoteSync.Spike;

namespace KhaiLongNoteSync.Ui
{
    /// <summary>
    /// Every word step 3 says to the user, in both languages: the menu, the
    /// panel, the dialogs, and the translation of the core's codes.
    ///
    /// The core talks in codes like "halted-remote-shrink" and
    /// "local-file-missing" on purpose, so its logs line up across machines
    /// whatever language the interface is in. This file is the one place
    /// those codes become sentences, and the sentences have a job beyond
    /// being polite. A sync tool earns trust by saying exactly where a note
    /// is: only on this machine because nobody has signed in, queued because
    /// the network went away, stopped because it looks like it holds a
    /// private key. Wording that blurs those together — "sync pending" for
    /// all three — is how somebody closes a laptop believing a note is safe
    /// when it has never left the building.
    ///
    /// Two habits run through the file. Times are always 24-hour, with the
    /// relative form beside the absolute one rather than instead of it,
    /// because "12 minutes ago" is friendly and "2026-12-21 15:44" is what
    /// you need when two machines disagree. And nothing here is described by
    /// a colour. A state says what happened in words, so it survives a
    /// monochrome screen, a screen reader, and a screenshot somebody prints.
    /// </summary>
    internal static class SyncStrings
    {
        private static bool Vi { get { return Strings.CurrentLanguage == UiLanguage.Vietnamese; } }
        private static string Pick(string english, string vietnamese) { return Vi ? vietnamese : english; }

        public static string Caption
        {
            get { return Pick("KhaiLongNoteSync — synced notes", "KhaiLongNoteSync — ghi chú đồng bộ"); }
        }

        // ---- the menu -------------------------------------------------------
        //
        // Labels stay short: Notepad++ truncates a FuncItem name at 63 UTF-16
        // characters, and a truncated menu item is worse than a plain one.

        public static string MenuPanel
        {
            get { return Pick("Synced notes panel", "Panel ghi chú đồng bộ"); }
        }
        /// <summary>
        /// Where the panel lives, spelled out. A dialog that says "the panel
        /// lists them" without saying where the panel is sends a new user
        /// hunting through menus, which is exactly what a real adoption
        /// dialog did on 2026-12-22. Every message outside the panel that
        /// points at it carries this line, with the menu item's real name
        /// in the interface language.
        /// </summary>
        public static string PanelWhere
        {
            get
            {
                return Pick("The panel is under Plugins → KhaiLongNoteSync → \"" + MenuPanel + "\".",
                            "Panel nằm ở menu Plugins → KhaiLongNoteSync → \"" + MenuPanel + "\".");
            }
        }
        public static string MenuSyncNow
        {
            get { return Pick("Sync now", "Đồng bộ ngay"); }
        }
        public static string MenuNewNote
        {
            get { return Pick("New synced note", "Ghi chú đồng bộ mới"); }
        }
        public static string MenuSyncThisTab
        {
            get { return Pick("Sync this tab", "Đồng bộ tab này"); }
        }
        public static string MenuDontSyncThisTab
        {
            get { return Pick("Don't sync this tab", "Không đồng bộ tab này"); }
        }
        public static string MenuAdopt
        {
            get { return Pick("Adopt old unsaved tabs...", "Nhận nuôi tab chưa lưu cũ..."); }
        }
        public static string MenuDeleteEverywhere
        {
            get { return Pick("Delete this note from every machine...", "Xóa ghi chú này khỏi mọi máy..."); }
        }
        public static string MenuExportAll
        {
            get { return Pick("Export every note...", "Xuất toàn bộ ghi chú..."); }
        }
        /// <summary>A ticked item, so the label names the behaviour rather than the action.</summary>
        public static string MenuAutoNewTabs
        {
            get { return Pick("Adopt new tabs that have text", "Tự nhận tab mới có nội dung"); }
        }
        public static string MenuCheckUpdates
        {
            get { return Pick("Check for a new version...", "Kiểm tra bản mới..."); }
        }
        /// <summary>A ticked item, like the one above it.</summary>
        public static string MenuAutoUpdateCheck
        {
            get { return Pick("Check for a new version daily", "Tự kiểm tra bản mới mỗi ngày"); }
        }

        // ---- the update notice ------------------------------------------------
        //
        // "Update now" exists because the author asked for it on
        // 2026-12-28, replacing the notice-only design of 2026-12-22. The
        // wording still says exactly what will happen: download this
        // repository's zip, verify its SHA-256 against the published
        // digest and release notes, stage it, and swap the DLL only after
        // Notepad++ closes, with the old DLL backed up first. Nothing
        // downloads or installs without the button.

        public static string UpdateTitle
        {
            get { return Pick("A new version is out", "Đã có bản mới"); }
        }

        public static string UpdateBody(string currentVersion, ReleaseInfo release)
        {
            string published = release.PublishedUtc.HasValue
                ? FormatTimeUtc(release.PublishedUtc) : NoTime;
            return Pick(
                "KhaiLongNoteSync " + release.Version + " was published on " + published +
                ". This machine is running " + currentVersion + ".\n\n" +
                "\"Update now\" downloads the zip for this machine from this project's " +
                "GitHub release, checks its SHA-256 against the hash GitHub publishes " +
                "for the file and the hash in the release notes, and stops without " +
                "installing anything if they differ. The new DLL is staged beside your " +
                "settings, the current DLL is backed up, and the swap happens only " +
                "after Notepad++ closes, because the loaded DLL cannot be replaced " +
                "while it runs. You choose whether to close and reopen Notepad++ " +
                "straight away or let the update apply the next time you close it. " +
                "Unsaved tabs are restored by Notepad++ as usual, and your synced " +
                "notes are not touched.\n\n" +
                "Opening the release page instead lets you check the SHA-256 and the " +
                "VirusTotal link yourself and install by hand. Skipping this version " +
                "silences this notice until a newer one appears. Turning the daily " +
                "check off silences it for good; the menu can still check by hand " +
                "whenever you like.",
                "KhaiLongNoteSync " + release.Version + " đã phát hành ngày " + published +
                ". Máy này đang chạy bản " + currentVersion + ".\n\n" +
                "Nút \"Cập nhật ngay\" sẽ tải file zip đúng máy này từ bản phát hành " +
                "GitHub của chính dự án này, đối chiếu SHA-256 với mã GitHub công bố " +
                "cho file và mã trong ghi chú phát hành, lệch mã là dừng, không cài " +
                "gì cả. DLL mới được để chờ cạnh cài đặt của bạn, DLL hiện tại được " +
                "sao lưu trước, và việc thay chỉ diễn ra sau khi Notepad++ đóng hẳn, " +
                "vì DLL đang nạp không thay tại chỗ được. Bạn chọn đóng và mở lại " +
                "Notepad++ ngay, hoặc để lần đóng sau mới áp dụng. Tab chưa lưu được " +
                "Notepad++ khôi phục như thường, và ghi chú đồng bộ của bạn không bị " +
                "đụng tới.\n\n" +
                "Mở trang phát hành thì bạn tự đối chiếu SHA-256, link VirusTotal và " +
                "cài tay như trước. Bỏ qua phiên bản này thì thông báo im lặng tới khi " +
                "có bản mới hơn. Tắt kiểm tra mỗi ngày thì nó im lặng hẳn; menu vẫn " +
                "kiểm tra tay được bất cứ lúc nào bạn muốn.");
        }

        public static string ButtonUpdateNow
        {
            get { return Pick("Update now", "Cập nhật ngay"); }
        }
        public static string ButtonOpenRelease
        {
            get { return Pick("Open the release page", "Mở trang phát hành"); }
        }
        public static string ButtonSkipVersion
        {
            get { return Pick("Skip this version", "Bỏ qua phiên bản này"); }
        }
        public static string ButtonTurnOffUpdateCheck
        {
            get { return Pick("Stop checking daily", "Thôi kiểm tra mỗi ngày"); }
        }

        public static string PanelUpdateAvailable(string currentVersion, ReleaseInfo release)
        {
            string published = release.PublishedUtc.HasValue
                ? FormatTimeUtc(release.PublishedUtc) : NoTime;
            return Pick(
                "A new version is out: " + release.Version + ", published " + published +
                ". This machine runs " + currentVersion + ". \"Update now\" downloads " +
                "this project's zip, verifies its SHA-256, and swaps the DLL after " +
                "Notepad++ closes; the release page shows the hash and VirusTotal " +
                "link if you would rather check and install by hand.",
                "Đã có bản mới: " + release.Version + ", phát hành " + published +
                ". Máy này đang chạy bản " + currentVersion + ". Nút \"Cập nhật ngay\" " +
                "tải zip của chính dự án này, kiểm tra SHA-256, rồi thay DLL sau khi " +
                "Notepad++ đóng; trang phát hành có mã băm và link VirusTotal nếu " +
                "bạn muốn tự kiểm tra và cài tay.");
        }

        public static string PanelUpdatePending(string version)
        {
            return Pick(
                "Version " + version + " is downloaded, verified and staged. It will " +
                "be installed when Notepad++ closes; your notes are not touched.",
                "Phiên bản " + version + " đã tải xong, đã kiểm tra mã băm và đang " +
                "chờ. Nó sẽ được cài khi Notepad++ đóng; ghi chú của bạn không bị " +
                "đụng tới.");
        }

        public static string UpdateDownloadingTitle
        {
            get { return Pick("Downloading the update", "Đang tải bản cập nhật"); }
        }
        public static string UpdateDownloadingBody(string version, string architecture)
        {
            return Pick(
                "Downloading KhaiLongNoteSync " + version + " (" + architecture +
                ") from this project's GitHub release. The SHA-256 is checked " +
                "before anything is staged.",
                "Đang tải KhaiLongNoteSync " + version + " (" + architecture +
                ") từ bản phát hành GitHub của chính dự án này. SHA-256 sẽ được " +
                "kiểm tra trước khi bất cứ thứ gì được để chờ cài.");
        }
        public static string UpdateStagedTitle
        {
            get { return Pick("Update ready to install", "Bản cập nhật đã sẵn sàng"); }
        }
        public static string UpdateStagedBody(string version, bool needsAdmin)
        {
            string admin = needsAdmin ? Pick(
                "\n\nThe plugin folder is not writable by this account, so Windows " +
                "will ask for administrator permission for the small helper that " +
                "swaps the DLL after Notepad++ closes. Declining it leaves the " +
                "current version untouched.",
                "\n\nThư mục plugin không ghi được bằng tài khoản này, nên Windows " +
                "sẽ xin quyền quản trị cho tiến trình phụ nhỏ thay DLL sau khi " +
                "Notepad++ đóng. Từ chối thì bản hiện tại giữ nguyên.") : "";
            return Pick(
                "Version " + version + " is downloaded and its SHA-256 matches the " +
                "published hash. The current DLL will be backed up before it is " +
                "replaced, and the replacement happens only after Notepad++ closes, " +
                "because the loaded DLL cannot be swapped while it runs.\n\n" +
                "Close Notepad++ now and reopen it with the new version, or apply " +
                "the update the next time you close Notepad++ yourself? Unsaved " +
                "tabs are restored by Notepad++ as usual either way, and your " +
                "synced notes are not touched." + admin,
                "Phiên bản " + version + " đã tải xong và SHA-256 khớp mã đã công " +
                "bố. DLL hiện tại sẽ được sao lưu trước khi thay, và việc thay chỉ " +
                "diễn ra sau khi Notepad++ đóng hẳn, vì DLL đang nạp không thay tại " +
                "chỗ được.\n\n" +
                "Đóng Notepad++ ngay và mở lại với bản mới, hay để lần sau bạn tự " +
                "đóng Notepad++ mới áp dụng? Cách nào thì tab chưa lưu cũng được " +
                "Notepad++ khôi phục như thường, và ghi chú đồng bộ của bạn không " +
                "bị đụng tới." + admin);
        }
        public static string ButtonCloseAndReopen
        {
            get { return Pick("Close and reopen now", "Đóng và mở lại ngay"); }
        }
        public static string ButtonApplyOnNextClose
        {
            get { return Pick("Apply when I close it", "Để lần đóng sau mới áp dụng"); }
        }

        public static string UpdateFailedTitle
        {
            get { return Pick("The update was not installed", "Bản cập nhật chưa được cài"); }
        }
        public static string UpdateFailedBody(string code)
        {
            string reason;
            switch (code)
            {
                case "hash-mismatch":
                    reason = Pick(
                        "The downloaded zip's SHA-256 does not match the published " +
                        "hash, so it was discarded and nothing was installed. The " +
                        "current version is untouched.",
                        "SHA-256 của file zip tải về không khớp mã đã công bố, nên " +
                        "nó đã bị bỏ đi và không có gì được cài cả. Bản hiện tại " +
                        "giữ nguyên.");
                    break;
                case "no-asset":
                    reason = Pick(
                        "The release carries no zip for this machine's architecture " +
                        "from this project's own release area, so there was nothing " +
                        "safe to download. The release page is the way in.",
                        "Bản phát hành không có file zip cho kiến trúc máy này từ " +
                        "đúng khu vực phát hành của dự án, nên không có gì an toàn " +
                        "để tải. Bạn mở trang phát hành giúp nhé.");
                    break;
                case "no-hash":
                    reason = Pick(
                        "No SHA-256 is published for that file, or the two published " +
                        "hashes disagree, so the download cannot be verified and " +
                        "nothing was installed.",
                        "Không có SHA-256 nào được công bố cho file đó, hoặc hai mã " +
                        "đã công bố không khớp nhau, nên không kiểm chứng được bản " +
                        "tải và không có gì được cài cả.");
                    break;
                case "cancelled":
                    reason = Pick(
                        "The download was cancelled. Nothing was installed.",
                        "Lượt tải đã bị hủy. Không có gì được cài cả.");
                    break;
                case "admin-declined":
                    reason = Pick(
                        "Administrator permission was declined, so the helper that " +
                        "swaps the DLL in the protected plugin folder did not run. " +
                        "The update stays staged; updating by hand from the release " +
                        "page also works, copying the new folder over the old one " +
                        "with Notepad++ closed.",
                        "Quyền quản trị đã bị từ chối, nên tiến trình phụ thay DLL " +
                        "trong thư mục plugin được bảo vệ không chạy. Bản cập nhật " +
                        "vẫn để chờ; bạn cũng có thể cập nhật tay từ trang phát " +
                        "hành, đóng Notepad++ rồi chép thư mục mới đè thư mục cũ.");
                    break;
                default:
                    reason = Pick(
                        "Something went wrong before the update was staged, so " +
                        "nothing was installed and the current version is " +
                        "untouched. The release page remains the manual way in.",
                        "Có trục trặc trước khi bản cập nhật được để chờ cài, nên " +
                        "không có gì được cài và bản hiện tại giữ nguyên. Trang " +
                        "phát hành vẫn là đường cài tay.");
                    break;
            }
            return reason + "\n\n" + PanelWhere;
        }

        public static string UpdateUpToDate(string currentVersion)
        {
            return Pick(
                "This machine is running " + currentVersion + ", and GitHub has nothing " +
                "newer published. Nothing to do.",
                "Máy này đang chạy bản " + currentVersion + ", và GitHub chưa phát hành " +
                "bản nào mới hơn cả. Không có gì phải làm đâu ạ.");
        }

        public static string UpdateNoRelease(string currentVersion)
        {
            return Pick(
                "This machine is running " + currentVersion + ". No version has been " +
                "published on GitHub yet, so there is nothing newer to install. The " +
                "daily check stays quiet until the first release appears.",
                "Máy này đang chạy bản " + currentVersion + ". Chưa có phiên bản nào " +
                "được phát hành trên GitHub cả, nên chưa có bản mới hơn để cài. Kiểm " +
                "tra mỗi ngày sẽ im lặng tới khi bản phát hành đầu tiên xuất hiện.");
        }

        public static string UpdateCheckFailed
        {
            get
            {
                return Pick(
                    "The check couldn't reach GitHub just now, or GitHub asked it to slow " +
                    "down. Nothing is wrong with your notes; the plugin will try again " +
                    "tomorrow, and this menu item can retry whenever you like.",
                    "Lượt kiểm tra vừa rồi chưa tới được GitHub, hoặc GitHub bảo nó chậm " +
                    "lại. Ghi chú của bạn không sao cả; plugin sẽ thử lại vào ngày mai, " +
                    "và mục menu này thử lại được bất cứ lúc nào bạn muốn.");
            }
        }

        public static string UpdateCheckOff
        {
            get
            {
                return Pick(
                    "Daily update checks are off, so the plugin won't ask GitHub about new " +
                    "versions on its own. This menu item still checks by hand, and the " +
                    "ticked menu item below it turns the daily check back on.",
                    "Kiểm tra bản mới mỗi ngày đang tắt, nên plugin sẽ không tự hỏi GitHub " +
                    "về bản mới nữa. Mục menu này vẫn kiểm tra tay được, và mục menu có " +
                    "dấu tích ngay dưới nó bật kiểm tra mỗi ngày trở lại.");
            }
        }

        public static string UpdateSkippedDone(string version)
        {
            return Pick(
                "Version " + version + " won't be announced again. A newer one still will.",
                "Phiên bản " + version + " sẽ không được thông báo lại nữa. Bản mới hơn " +
                "thì vẫn được thông báo ạ.");
        }

        // ---- the coordinator's plain messages --------------------------------

        public static string NotSignedInTitle
        {
            get { return Pick("Nobody is signed in yet", "Chưa có ai đăng nhập"); }
        }
        public static string NotSignedInBody
        {
            get
            {
                return Pick(
                    "Nobody is signed in on this machine, so your notes live here and nowhere else. " +
                    "The plugin still keeps them, still backs up their history, and still lists them " +
                    "in the panel — but nothing has reached Drive, and no other machine can see any " +
                    "of it.\n\n" +
                    "Sign in with Google and the notes you already have will go up on the next sync. " +
                    "You don't have to recreate anything, and signing in later loses nothing.\n\n" +
                    PanelWhere + "\n\n" +
                    "Sign in now?",
                    "Máy này chưa có ai đăng nhập, nên ghi chú của bạn chỉ nằm ở đây, không ở đâu khác " +
                    "cả. Plugin vẫn giữ chúng, vẫn sao lưu lịch sử, vẫn liệt kê trong panel — nhưng " +
                    "chưa có gì tới Drive, và máy khác không thấy được chút nào.\n\n" +
                    "Bạn đăng nhập bằng Google nhé, những ghi chú đang có sẽ đi lên ở lượt đồng bộ kế " +
                    "tiếp. Bạn không phải tạo lại gì cả, và đăng nhập muộn cũng không mất gì.\n\n" +
                    PanelWhere + "\n\n" +
                    "Bạn đăng nhập ngay bây giờ chứ?");
            }
        }

        public static string ReadOnlyInstanceBody
        {
            get
            {
                return Pick(
                    "Another Notepad++ window on this machine is already looking after syncing, so " +
                    "this window is read-only for notes.\n\n" +
                    "That's deliberate rather than a fault. Two windows writing the same note files " +
                    "and the same state would race each other, and the loser of that race is usually " +
                    "whatever you typed most recently. You can still open and read every note here; " +
                    "edits, syncing and deletions belong to the first window until you close it.",
                    "Một cửa sổ Notepad++ khác trên máy này đang phụ trách đồng bộ rồi, nên cửa sổ này " +
                    "chỉ đọc đối với ghi chú.\n\n" +
                    "Đó là chủ ý chứ không phải lỗi. Hai cửa sổ cùng ghi một bộ file ghi chú và một " +
                    "trạng thái thì sẽ giành nhau, và bên thua thường là thứ bạn vừa gõ gần nhất. Ở đây " +
                    "bạn vẫn mở và đọc được mọi ghi chú; việc sửa, đồng bộ và xóa thuộc về cửa sổ đầu " +
                    "tiên cho tới khi bạn đóng nó lại.");
            }
        }

        public static string SyncAlreadyRunning
        {
            get
            {
                return Pick(
                    "A sync is already running, so this click didn't start a second one. The panel " +
                    "shows the result when it finishes. " + PanelWhere,
                    "Một lượt đồng bộ đang chạy rồi, nên lần bấm này không khởi động thêm lượt nữa. " +
                    "Panel sẽ hiện kết quả khi nó xong. " + PanelWhere);
            }
        }

        public static string TabIsRealFile
        {
            get
            {
                return Pick(
                    "This tab is a real file on disk, so the plugin won't adopt it.\n\n" +
                    "KhaiLongNoteSync is for the unsaved tabs Notepad++ keeps in its backup folder — " +
                    "the ones that exist on one machine and vanish with it. A file you saved yourself " +
                    "already has a home and probably a backup of its own, and quietly copying it into " +
                    "a hidden Drive folder is not something a plugin should decide for you. If you want " +
                    "this text synced, paste it into a new synced note.",
                    "Tab này là một file thật trên đĩa, nên plugin sẽ không nhận nuôi nó.\n\n" +
                    "KhaiLongNoteSync dành cho những tab chưa lưu mà Notepad++ giữ trong thư mục backup — " +
                    "những tab chỉ tồn tại trên một máy và biến mất cùng máy đó. Một file bạn tự lưu đã có " +
                    "chỗ ở của nó, thường có cả bản sao lưu riêng, và lặng lẽ chép nó vào một vùng ẩn trên " +
                    "Drive không phải điều plugin nên tự quyết thay bạn. Nếu bạn muốn đồng bộ đoạn chữ này, " +
                    "bạn dán nó vào một ghi chú đồng bộ mới nhé.");
            }
        }

        public static string TabEmpty
        {
            get
            {
                return Pick(
                    "This tab is empty, so there's nothing to sync yet. Type something and the plugin " +
                    "will pick it up, or use \"Sync this tab\" again once there's text in it.",
                    "Tab này đang trống, nên chưa có gì để đồng bộ cả. Bạn cứ gõ gì đó rồi plugin sẽ " +
                    "nhận, hoặc bấm \"Đồng bộ tab này\" lần nữa khi trong tab đã có chữ.");
            }
        }

        public static string TabAlreadyNote
        {
            get
            {
                return Pick("This tab is already a synced note. The panel shows where it stands. " +
                            PanelWhere,
                            "Tab này đã là ghi chú đồng bộ rồi. Panel cho thấy nó đang ở trạng thái nào. " +
                            PanelWhere);
            }
        }

        public static string TabNotNote
        {
            get
            {
                return Pick(
                    "This tab isn't a synced note, so there's nothing to do to it here. \"Sync this tab\" " +
                    "adopts it if you want it kept.",
                    "Tab này không phải ghi chú đồng bộ, nên ở đây không có gì để làm với nó cả. Mục " +
                    "\"Đồng bộ tab này\" sẽ nhận nuôi nó nếu bạn muốn giữ.");
            }
        }

        public static string TabExcludedDone
        {
            get
            {
                return Pick(
                    "This tab won't be synced. The plugin remembers the decision for this tab, so it " +
                    "won't ask again or adopt it later when the text grows.",
                    "Tab này sẽ không được đồng bộ. Plugin nhớ quyết định đó cho riêng tab này, nên nó " +
                    "sẽ không hỏi lại, cũng không tự nhận nuôi về sau khi đoạn chữ dài ra.");
            }
        }

        public static string TabExcludedNoteDone
        {
            get
            {
                return Pick(
                    "This note won't sync any more, and it stays on this machine as it is.\n\n" +
                    "Excluding isn't deleting. Whatever version already reached Drive is still there, " +
                    "and your other machines still have it; they just stop hearing about changes you " +
                    "make here, and this machine stops taking theirs. If you meant to remove it " +
                    "everywhere, that's \"Delete this note from every machine\", and even that can be undone.",
                    "Ghi chú này sẽ không đồng bộ nữa, và nó nằm nguyên trên máy này.\n\n" +
                    "Loại trừ không phải là xóa. Phiên bản nào đã tới Drive thì vẫn còn ở đó, các máy " +
                    "khác của bạn vẫn có nó; chúng chỉ thôi nghe về những thay đổi bạn làm ở đây, và máy " +
                    "này thôi nhận thay đổi của chúng. Nếu ý bạn là gỡ nó khỏi mọi nơi, đó là mục \"Xóa ghi " +
                    "chú này khỏi mọi máy\", và ngay cả việc đó cũng quay lui được.");
            }
        }

        public static string AutoNewTabsOn
        {
            get
            {
                return Pick(
                    "New unsaved tabs with text in them will become synced notes by themselves.\n\n" +
                    "Empty tabs are left alone, real files are always left alone, and a tab you excluded " +
                    "stays excluded. The secret guard still checks every note before anything leaves " +
                    "this machine.",
                    "Tab chưa lưu mới mà có chữ trong đó sẽ tự thành ghi chú đồng bộ.\n\n" +
                    "Tab trống được để yên, file thật luôn được để yên, và tab bạn đã loại trừ thì vẫn bị " +
                    "loại trừ. Chốt chặn bí mật vẫn kiểm tra mọi ghi chú trước khi bất cứ thứ gì rời máy này.");
            }
        }

        public static string AutoNewTabsOff
        {
            get
            {
                return Pick(
                    "New tabs won't become notes on their own any more. Notes you already have keep " +
                    "syncing exactly as before; this only stops the plugin adopting tabs you haven't " +
                    "asked about. \"Sync this tab\" still works whenever you want one kept.",
                    "Tab mới sẽ không còn tự thành ghi chú nữa. Những ghi chú bạn đang có vẫn đồng bộ y " +
                    "như trước; việc này chỉ ngăn plugin nhận nuôi những tab bạn chưa hề nhắc tới. Mục " +
                    "\"Đồng bộ tab này\" vẫn dùng được bất cứ lúc nào bạn muốn giữ một tab.");
            }
        }

        public static string AdoptNone
        {
            get
            {
                return Pick(
                    "There are no old unsaved tabs left to adopt. Everything Notepad++ is holding in its " +
                    "backup folder either belongs to a note already, is empty, or is a real file.",
                    "Không còn tab chưa lưu cũ nào để nhận nuôi cả. Mọi thứ Notepad++ đang giữ trong thư " +
                    "mục backup hoặc đã thuộc về một ghi chú, hoặc đang trống, hoặc là file thật.");
            }
        }

        public static string AdoptBackupFailed
        {
            get
            {
                return Pick(
                    "The plugin couldn't make its safety copy of Notepad++'s backup folder, so it stopped " +
                    "before adopting anything.\n\n" +
                    "That copy comes first on purpose: adoption is the one moment where a mistake could " +
                    "cost you text that exists nowhere else, and doing it without a way back isn't worth " +
                    "the convenience. Nothing was changed. The usual causes are a full disk or a folder " +
                    "the plugin can't write to, and the log has the exact error.",
                    "Plugin không tạo được bản sao an toàn của thư mục backup của Notepad++, nên nó dừng lại " +
                    "trước khi nhận nuôi bất cứ thứ gì.\n\n" +
                    "Bản sao đó đi trước là có chủ ý: nhận nuôi là khoảnh khắc duy nhất mà một sai lầm có " +
                    "thể làm bạn mất đoạn chữ không tồn tại ở đâu khác, và làm việc đó mà không có đường " +
                    "quay lui thì không đáng. Chưa có gì bị thay đổi cả. Nguyên nhân thường gặp là đĩa đầy " +
                    "hoặc một thư mục plugin không ghi được, và nhật ký có lỗi chính xác.");
            }
        }

        public static string SignInFirstForAdopt
        {
            get
            {
                return Pick(
                    "Adoption waits until you're signed in, and nothing has been touched meanwhile.\n\n" +
                    "That order is deliberate. Adoption moves the tabs you were most afraid of losing into " +
                    "the plugin's care, and doing it with nowhere for them to go would leave you believing " +
                    "they're safe on another machine when they're still only on this one. Sign in first, " +
                    "then run adoption: the backup, the list and the first upload all happen in one sitting, " +
                    "and you get to see the result rather than assume it.",
                    "Việc nhận nuôi chờ tới khi bạn đăng nhập, và trong lúc chờ chưa có gì bị đụng tới cả.\n\n" +
                    "Thứ tự đó là có chủ ý. Nhận nuôi là chuyển những tab bạn sợ mất nhất vào tay plugin, và làm " +
                    "việc đó trong khi chúng chưa có nơi nào để đi sẽ khiến bạn tin là chúng đã an toàn trên máy " +
                    "khác, trong khi chúng vẫn chỉ nằm trên máy này. Bạn đăng nhập trước rồi mới chạy nhận nuôi " +
                    "nhé: bản sao lưu, danh sách và lượt tải lên đầu tiên đều xong trong một lần ngồi, và bạn " +
                    "được tận mắt thấy kết quả thay vì tự giả định.");
            }
        }

        public static string NoConflict
        {
            get
            {
                return Pick("This note isn't in conflict any more, so there's nothing to settle. " +
                            "The panel has been refreshed.",
                            "Ghi chú này không còn xung đột nữa, nên không có gì phải phân định cả. " +
                            "Panel đã được làm mới.");
            }
        }

        public static string ConflictResolved
        {
            get
            {
                return Pick(
                    "Settled. The version you chose is the note now, and the other one went into the " +
                    "note's history before anything changed, so this isn't a door that locks behind you.",
                    "Đã phân định xong. Bản bạn chọn giờ là ghi chú, còn bản kia đã vào lịch sử của ghi " +
                    "chú trước khi bất cứ thứ gì thay đổi, nên đây không phải cánh cửa khóa sập sau lưng bạn.");
            }
        }

        public static string ConflictKeptBoth
        {
            get
            {
                return Pick(
                    "Both versions are notes of their own now. Nothing was merged and nothing was thrown " +
                    "away, which is usually the right answer when two machines were writing about " +
                    "different things under one title. Delete whichever one turns out to be the spare.",
                    "Giờ cả hai bản đều là ghi chú riêng. Không có gì bị trộn vào nhau, cũng không có gì bị " +
                    "vứt đi, và đó thường là câu trả lời đúng khi hai máy viết về hai chuyện khác nhau dưới " +
                    "cùng một tiêu đề. Bản nào hóa ra là bản thừa thì bạn xóa nó sau nhé.");
            }
        }

        public static string ConflictBlockedSecret
        {
            get
            {
                return Pick(
                    "The version you chose looks like it holds a secret, so the plugin settled the " +
                    "conflict here but won't send that note up yet.\n\n" +
                    "Your text is safe on this machine and the conflict is over. The panel names the " +
                    "pattern that matched; if it's a false alarm you can let the note through from there, " +
                    "and if it isn't, editing the secret out is the better fix.",
                    "Bản bạn chọn trông như có chứa bí mật, nên plugin đã phân định xung đột ở đây nhưng " +
                    "chưa gửi ghi chú đó lên.\n\n" +
                    "Chữ của bạn an toàn trên máy này và xung đột đã xong. Panel gọi tên mẫu đã khớp; nếu " +
                    "đó là báo động nhầm, bạn cho ghi chú qua từ panel được, còn nếu không phải nhầm thì sửa " +
                    "bỏ phần bí mật là cách hay hơn.");
            }
        }

        public static string RestoreFailed
        {
            get
            {
                return Pick(
                    "That note couldn't be restored, and nothing was changed. The panel's review list " +
                    "says what's wrong with it, and the log has the exact error.",
                    "Ghi chú đó không khôi phục được, và chưa có gì bị thay đổi cả. Danh sách cần rà trong " +
                    "panel nói nó đang hỏng ở đâu, còn nhật ký có lỗi chính xác.");
            }
        }

        public static string ExportNothing
        {
            get
            {
                return Pick("There are no notes on this machine to export yet.",
                            "Máy này chưa có ghi chú nào để xuất cả.");
            }
        }

        /// <summary>Shown only when nobody is signed in, so it must not claim the tab syncs.</summary>
        public static string NewNoteHint
        {
            get
            {
                return Pick(
                    "Here's a fresh tab, and it's marked as one you want kept. Nobody is signed in on this " +
                    "machine yet, though, so for now it lives here and nowhere else — Notepad++'s own backup " +
                    "is what's holding it.\n\n" +
                    "Type whatever you like. Once you sign in with Google, the plugin takes tabs like this one " +
                    "in and sends them to your other machines.",
                    "Đây là một tab mới, và nó đã được đánh dấu là tab bạn muốn giữ. Nhưng máy này chưa có ai đăng " +
                    "nhập, nên lúc này nó chỉ nằm ở đây, không ở đâu khác cả — chính bản backup của Notepad++ " +
                    "đang giữ nó.\n\n" +
                    "Bạn cứ gõ thoải mái. Khi bạn đăng nhập bằng Google, plugin sẽ nhận những tab như thế này " +
                    "rồi gửi chúng sang các máy khác của bạn.");
            }
        }

        public static string HaltedBanner
        {
            get
            {
                return Pick(
                    "Syncing has stopped in both directions because Drive doesn't look the way this " +
                    "machine remembers it. Nothing has been deleted here or there, and nothing will be " +
                    "until you decide what happened.",
                    "Đồng bộ đã dừng cả hai chiều, vì Drive không còn trông như máy này vẫn nhớ. Chưa có gì " +
                    "bị xóa ở đây hay ở đó cả, và sẽ không có gì bị xóa cho tới khi bạn quyết định chuyện " +
                    "gì đã xảy ra.");
            }
        }

        public static string PendingLocalChanged
        {
            get
            {
                return Pick(
                    "Another machine's version of this note was waiting to be applied, but you edited the " +
                    "tab before it landed. Rather than write over what you just typed, the plugin kept " +
                    "both and marked the note as a conflict for you to settle in the panel.",
                    "Bản của máy khác cho ghi chú này đang chờ được áp vào, nhưng bạn đã sửa tab trước khi nó " +
                    "tới nơi. Thay vì ghi đè lên thứ bạn vừa gõ, plugin giữ cả hai và đánh dấu ghi chú là xung " +
                    "đột để bạn phân định trong panel.");
            }
        }

        public static string NoteFileMissing
        {
            get
            {
                return Pick(
                    "The file for this note isn't where the plugin left it, so it can't open it.\n\n" +
                    "A file that vanishes isn't treated as a deletion — antivirus, a cleanup tool and a " +
                    "half-finished folder move all look the same from here, and none of them means you " +
                    "wanted the note gone from every machine. The note is on the panel's review list with " +
                    "what the plugin knows, and the version in Drive hasn't been touched.",
                    "File của ghi chú này không còn ở chỗ plugin đã để nó, nên plugin không mở được.\n\n" +
                    "Một file biến mất không bị coi là một lần xóa — phần mềm diệt virus, công cụ dọn dẹp và " +
                    "một lần chuyển thư mục dở dang, nhìn từ đây đều giống hệt nhau, và không cái nào có nghĩa " +
                    "là bạn muốn ghi chú biến mất khỏi mọi máy. Ghi chú đang nằm trong danh sách cần rà của panel " +
                    "kèm những gì plugin biết, còn bản trên Drive chưa bị đụng tới.");
            }
        }

        public static string WorkingSyncTitle
        {
            get { return Pick("Syncing notes", "Đang đồng bộ ghi chú"); }
        }
        public static string WorkingSyncBody
        {
            get
            {
                return Pick(
                    "Listing the hidden folder in your Drive in full, then reconciling it with what's on " +
                    "this machine. A full listing every time is slower than trusting a changes feed, and " +
                    "it's also why a missed event can't quietly become a missing note.",
                    "Đang liệt kê đầy đủ vùng ẩn trong Drive của bạn, rồi đối chiếu nó với những gì đang có " +
                    "trên máy này. Liệt kê đầy đủ mỗi lần thì chậm hơn tin vào luồng thay đổi, và đó cũng là lý " +
                    "do một sự kiện bị lỡ không thể lặng lẽ thành một ghi chú bị mất.");
            }
        }

        public static string UnknownMachine
        {
            get { return Pick("a machine that didn't name itself", "một máy không tự xưng tên"); }
        }

        public static string DeleteDone(string title)
        {
            return Pick(
                "\"" + Safe(title) + "\" is deleted, and the deletion will reach your other machines on " +
                "their next sync.\n\n" +
                "The text isn't gone. The note stays in the panel under \"Deleted, still recoverable\", " +
                "and restoring it brings it back everywhere. Nothing here has a deadline you have to beat.",
                "\"" + Safe(title) + "\" đã bị xóa, và lần xóa này sẽ tới các máy khác của bạn ở lượt đồng " +
                "bộ kế tiếp của chúng.\n\n" +
                "Đoạn chữ chưa mất đâu. Ghi chú vẫn nằm trong panel ở mục \"Đã xóa, còn khôi phục được\", và " +
                "khôi phục nó sẽ đưa nó về mọi nơi. Ở đây không có hạn chót nào bạn phải chạy đua cả.");
        }

        public static string RestoreDone(string title)
        {
            return Pick(
                "\"" + Safe(title) + "\" is back. It will reach your other machines on their next sync, " +
                "with the text it had when it was deleted.",
                "\"" + Safe(title) + "\" đã về rồi. Nó sẽ tới các máy khác của bạn ở lượt đồng bộ kế tiếp " +
                "của chúng, với đúng đoạn chữ nó có lúc bị xóa.");
        }

        public static string NoteNowSyncing(string title)
        {
            return Pick(
                "\"" + Safe(title) + "\" is a synced note now. It goes up on the next sync, and the panel " +
                "shows it from here on. " + PanelWhere,
                "\"" + Safe(title) + "\" giờ là ghi chú đồng bộ rồi. Nó sẽ đi lên ở lượt đồng bộ kế tiếp, " +
                "và từ đây panel sẽ hiện nó. " + PanelWhere);
        }

        public static string BlockedAllowed(string title)
        {
            return Pick(
                "\"" + Safe(title) + "\" will sync despite the secret guard, starting with the next sync.\n\n" +
                "The exception belongs to this note alone. Every other note still gets checked, and the " +
                "guard hasn't been switched off for anything else.",
                "\"" + Safe(title) + "\" sẽ đồng bộ bất chấp chốt chặn bí mật, bắt đầu từ lượt đồng bộ kế " +
                "tiếp.\n\n" +
                "Ngoại lệ đó chỉ thuộc về riêng ghi chú này. Mọi ghi chú khác vẫn được kiểm tra, và chốt chặn " +
                "chưa bị tắt cho bất cứ thứ gì khác.");
        }

        // ---- formatting -------------------------------------------------------
        //
        // Times arrive as UTC and are shown in this machine's own time, in 24
        // hours, absolute first and relative beside it. A note edited on a
        // machine whose clock is an hour fast will honestly say "in 58
        // minutes" rather than being rounded down to something reassuring,
        // because that oddity is the clue that the other clock is wrong.

        public static string FormatTimeUtc(string utcText)
        {
            DateTime utc;
            if (!CoreUtil.TryParseUtc(utcText, out utc))
                return string.IsNullOrEmpty(utcText) ? NeverTime : utcText;
            return FormatTimeUtc(utc);
        }

        public static string FormatTimeUtc(DateTime? utc)
        {
            if (!utc.HasValue) return NeverTime;
            DateTime value = utc.Value.Kind == DateTimeKind.Utc
                ? utc.Value : DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc);
            DateTime local = value.ToLocalTime();
            string absolute = Vi
                ? local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
                : local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return absolute + " (" + Relative(value) + ")";
        }

        public static string NeverTime { get { return Pick("never", "chưa bao giờ"); } }
        public static string NoTime { get { return "—"; } }

        private static string Relative(DateTime utc)
        {
            TimeSpan span = DateTime.UtcNow - utc;
            bool future = span.TotalSeconds < 0;
            double seconds = Math.Abs(span.TotalSeconds);
            string amount;
            if (seconds < 45) return Pick("just now", "vừa xong");
            if (seconds < 90) amount = Pick("1 minute", "1 phút");
            else if (seconds < 3600) amount = Count((int)Math.Round(seconds / 60), "minute", "minutes", "phút");
            else if (seconds < 86400) amount = Count((int)Math.Round(seconds / 3600), "hour", "hours", "giờ");
            else if (seconds < 86400 * 30) amount = Count((int)Math.Round(seconds / 86400), "day", "days", "ngày");
            else if (seconds < 86400 * 365) amount = Count((int)Math.Round(seconds / (86400 * 30.44)), "month", "months", "tháng");
            else amount = Count((int)Math.Round(seconds / (86400 * 365.25)), "year", "years", "năm");
            if (future) return Pick("in " + amount, "còn " + amount + " nữa");
            return Pick(amount + " ago", amount + " trước");
        }

        private static string Count(int number, string one, string many, string vietnamese)
        {
            if (number < 1) number = 1;
            return Vi ? number + " " + vietnamese : number + " " + (number == 1 ? one : many);
        }

        /// <summary>"1 note" / "3 notes"; Vietnamese doesn't inflect, which is a mercy.</summary>
        public static string Notes(int number)
        {
            return Count(number, "note", "notes", "ghi chú");
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "—";
            CultureInfo culture = Vi ? CultureInfo.GetCultureInfo("vi-VN") : CultureInfo.InvariantCulture;
            if (bytes < 1024) return bytes.ToString(culture) + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#", culture) + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.#", culture) + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##", culture) + " GB";
        }

        /// <summary>Characters and lines, for a conflict version where bytes mean little.</summary>
        public static string TextSize(string text)
        {
            if (string.IsNullOrEmpty(text)) return Pick("empty", "trống");
            int lines = 1;
            foreach (char c in text) if (c == '\n') lines++;
            CultureInfo culture = Vi ? CultureInfo.GetCultureInfo("vi-VN") : CultureInfo.InvariantCulture;
            return Pick(text.Length.ToString("N0", culture) + " characters, " +
                        lines.ToString("N0", culture) + (lines == 1 ? " line" : " lines"),
                        text.Length.ToString("N0", culture) + " ký tự, " +
                        lines.ToString("N0", culture) + " dòng");
        }

        private static string Safe(string title)
        {
            return string.IsNullOrWhiteSpace(title)
                ? Pick("Untitled note", "Ghi chú chưa có tiêu đề") : title.Trim();
        }

        public static string NoteTitle(string title) { return Safe(title); }

        // ---- one note's state -------------------------------------------------

        /// <summary>
        /// The sentence for a note's row. Order matters here: a missing file
        /// outranks whatever the state file last said, because "synced" next
        /// to a note nobody can open is a lie the user discovers at the worst
        /// moment. Exclusion comes next, since the engine skips excluded notes
        /// without touching their stored state, which would otherwise leave a
        /// note the user switched off still claiming to be pending.
        /// </summary>
        public static string DescribeState(string syncState, string blockedReason, bool fileMissing, bool excluded)
        {
            if (fileMissing)
                return Pick("The local file has gone missing — see the review list",
                            "File cục bộ đã biến mất — xem danh sách cần rà");
            if (excluded)
                return Pick("Not syncing, because you excluded it",
                            "Không đồng bộ, vì bạn đã loại trừ nó");
            switch (syncState)
            {
                case Codes.StateSynced:
                    return Pick("Synced", "Đã đồng bộ");
                case Codes.StatePendingPush:
                    return Pick("Waiting to go up to Drive", "Đang chờ đi lên Drive");
                case Codes.StatePendingApply:
                    return Pick("A newer version is waiting to be applied",
                                "Có bản mới hơn đang chờ được áp vào");
                case Codes.StateConflict:
                    return Pick("Conflict — two machines changed it, you decide",
                                "Xung đột — hai máy cùng sửa, bạn quyết định");
                case Codes.StateBlocked:
                    return Pick("Held back by the secret guard", "Bị chốt chặn bí mật giữ lại") +
                           PatternSuffix(blockedReason);
                case Codes.StateReview:
                    return Pick("Needs a look — see the review list",
                                "Cần bạn xem lại — xem danh sách cần rà");
                case Codes.StateDeleted:
                    return Pick("Deleted everywhere, still recoverable",
                                "Đã xóa khỏi mọi máy, còn khôi phục được");
                case Codes.StateError:
                    return Pick("Something went wrong with this note — see the review list",
                                "Ghi chú này gặp lỗi — xem danh sách cần rà");
                case Codes.StateLocalOnly:
                    return Pick("Only on this machine", "Chỉ nằm trên máy này");
                default:
                    return string.IsNullOrEmpty(syncState)
                        ? Pick("State unknown", "Chưa rõ trạng thái")
                        : Pick("State: " + syncState, "Trạng thái: " + syncState);
            }
        }

        /// <summary>
        /// The longer form, for a tooltip or a dialog, where there's room to
        /// say what the state means rather than only naming it.
        /// </summary>
        public static string DescribeStateLong(string syncState, string blockedReason, bool fileMissing, bool excluded)
        {
            if (fileMissing) return NoteFileMissing;
            if (excluded) return TabExcludedNoteDone;
            switch (syncState)
            {
                case Codes.StateSynced:
                    return Pick("This machine and Drive agree about this note.",
                                "Máy này và Drive đang thống nhất về ghi chú này.");
                case Codes.StatePendingPush:
                    return Pick("The change is written down and queued on this machine. It goes up on the " +
                                "next sync that reaches Google, and closing Notepad++ meanwhile loses nothing.",
                                "Thay đổi đã được ghi lại và xếp hàng trên máy này. Nó sẽ đi lên ở lượt đồng bộ kế " +
                                "tiếp với tới được Google, và đóng Notepad++ trong lúc chờ cũng không mất gì.");
                case Codes.StatePendingApply:
                    return Pick("Another machine's version has arrived but hasn't been written into the tab " +
                                "yet, because the tab is open in the background. The plugin would rather wait " +
                                "than change a document behind the editor's back.",
                                "Bản của máy khác đã tới nhưng chưa được ghi vào tab, vì tab đang mở ở nền. Plugin " +
                                "thà chờ còn hơn sửa một tài liệu sau lưng trình soạn thảo.");
                case Codes.StateConflict:
                    return Pick("Two machines changed this note from the same starting point, and neither " +
                                "version contains the other. Both are kept whole. The plugin won't pick a winner " +
                                "by comparing clocks, because a wrong clock would then decide whose text survives.",
                                "Hai máy đã sửa ghi chú này từ cùng một điểm xuất phát, và không bản nào chứa bản kia " +
                                "cả. Cả hai đều được giữ nguyên vẹn. Plugin sẽ không chọn bên thắng bằng cách so đồng " +
                                "hồ, vì khi đó một chiếc đồng hồ sai sẽ quyết định chữ của ai còn sống.");
                case Codes.StateBlocked:
                    return SecretGuardExplanation(blockedReason);
                case Codes.StateDeleted:
                    return Pick("Deleted on every machine, with the text kept so you can bring it back.",
                                "Đã xóa khỏi mọi máy, còn đoạn chữ vẫn được giữ để bạn đưa nó về được.");
                case Codes.StateLocalOnly:
                    return Pick("This note has never left this machine. Signing in is what changes that.",
                                "Ghi chú này chưa từng rời máy này. Đăng nhập là thứ làm nó khác đi.");
                default:
                    return DescribeState(syncState, blockedReason, false, false);
            }
        }

        /// <summary>A warning that didn't stop the note, said plainly enough to act on.</summary>
        public static string DescribeWarnings(List<string> codes)
        {
            if (codes == null || codes.Count == 0) return null;
            return Pick("Worth knowing: this note contains " + JoinPatterns(codes) +
                        ". It synced anyway, because notes about software are full of the word password " +
                        "and most of them hold no secret.",
                        "Đáng biết: ghi chú này có " + JoinPatterns(codes) +
                        ". Nó vẫn được đồng bộ, vì ghi chú về phần mềm đầy chữ mật khẩu mà phần lớn chẳng " +
                        "chứa bí mật nào.");
        }

        private static string PatternSuffix(string blockedReason)
        {
            List<string> codes = SplitCodes(blockedReason);
            if (codes.Count == 0) return "";
            return Pick(" (" + JoinPatterns(codes) + ")", " (" + JoinPatterns(codes) + ")");
        }

        /// <summary>The core joins block reasons with commas; each one deserves its own name.</summary>
        public static List<string> SplitCodes(string joined)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(joined)) return result;
            foreach (string part in joined.Split(','))
            {
                string code = part.Trim();
                if (code.Length > 0 && !result.Contains(code)) result.Add(code);
            }
            return result;
        }

        public static string JoinPatterns(List<string> codes)
        {
            var names = new List<string>();
            foreach (string code in codes) names.Add(DescribeSecretPattern(code));
            if (names.Count == 0) return Pick("something that looks like a secret",
                                              "một thứ trông như bí mật");
            if (names.Count == 1) return names[0];
            string last = names[names.Count - 1];
            names.RemoveAt(names.Count - 1);
            return string.Join(", ", names.ToArray()) + Pick(" and ", " và ") + last;
        }

        /// <summary>
        /// The guard's rule codes, named the way a person would name the thing
        /// they pasted. The matched text itself never travels this far: a
        /// finding that carried the secret would put it in the log, the state
        /// file and eventually a bug report, which is the opposite of the job.
        /// </summary>
        public static string DescribeSecretPattern(string code)
        {
            switch (code)
            {
                case "private-key":
                    return Pick("a private key", "một khóa riêng (private key)");
                case "github-token":
                    return Pick("a GitHub token", "một token GitHub");
                case "aws-access-key":
                    return Pick("an AWS access key", "một khóa truy cập AWS");
                case "slack-token":
                    return Pick("a Slack token", "một token Slack");
                case "google-api-key":
                    return Pick("a Google API key", "một khóa API Google");
                case "live-secret-key":
                    return Pick("a live secret key", "một khóa bí mật thật (live key)");
                case "jwt":
                    return Pick("a long signed token (JWT)", "một token đã ký dài (JWT)");
                case "connection-string":
                    return Pick("a connection string with a password in it",
                                "một chuỗi kết nối có mật khẩu trong đó");
                case "env-block":
                    return Pick("a pasted .env block with a real secret in it",
                                "một khối .env dán vào, có bí mật thật trong đó");
                case "credential-assignment":
                    return Pick("a password or secret written out as a value",
                                "một mật khẩu hoặc bí mật viết thẳng thành giá trị");
                case "national-id":
                    return Pick("a number shaped like a national ID",
                                "một dãy số có dạng số căn cước");
                case "tax-id":
                    return Pick("a number shaped like a tax ID",
                                "một dãy số có dạng mã số thuế");
                case "bank-account":
                    return Pick("a bank account number", "một số tài khoản ngân hàng");
                case "blocked-secret":
                    return Pick("something that looks like a secret", "một thứ trông như bí mật");
                default:
                    return string.IsNullOrEmpty(code)
                        ? Pick("something that looks like a secret", "một thứ trông như bí mật")
                        : code;
            }
        }

        public static string SecretGuardExplanation(string blockedReason)
        {
            return Pick(
                "This note contains " + JoinPatterns(SplitCodes(blockedReason)) + ", so it hasn't left " +
                "this machine.\n\n" +
                "The guard recognises shapes, not secrets. It knows what a private key or a GitHub token " +
                "looks like, and it will walk straight past a password somebody invented and typed alone " +
                "on a line. Treat it as a net with wide mesh: worth having, never a reason to stop " +
                "thinking about what's in a note.",
                "Ghi chú này có " + JoinPatterns(SplitCodes(blockedReason)) + ", nên nó chưa rời máy này.\n\n" +
                "Chốt chặn nhận diện hình dáng, chứ không nhận diện bí mật. Nó biết một khóa riêng hay một " +
                "token GitHub trông ra sao, và nó sẽ đi thẳng qua một mật khẩu ai đó tự nghĩ ra rồi gõ một " +
                "mình trên một dòng. Bạn cứ coi nó là tấm lưới mắt thưa: đáng có, nhưng không bao giờ là lý " +
                "do để thôi nghĩ về những gì nằm trong một ghi chú.");
        }

        // ---- a whole run -------------------------------------------------------

        /// <summary>
        /// One line for the panel's header. A halt and a rejected sign-in must
        /// not read like a quiet success, and a quota throttle must not read
        /// like the user's fault: the application quota is shared by everyone
        /// running this build, so a busy afternoon for strangers is a slow
        /// afternoon here, and the sentence says whose limit it is.
        /// </summary>
        public static string DescribeRunStatus(string statusCode, string errorCode)
        {
            switch (statusCode)
            {
                case Codes.RunCompleted:
                    return Pick("Drive answered properly and the notes are reconciled.",
                                "Drive đã trả lời tử tế và ghi chú đã được đối chiếu xong.");
                case Codes.RunOffline:
                    return Pick("Offline — Google couldn't be reached, so changes are queued on this machine.",
                                "Ngoại tuyến — không với tới được Google, nên thay đổi đang xếp hàng trên máy này.");
                case Codes.RunTransient:
                    return Pick("The connection to Google broke partway through. Anything in flight stays " +
                                "queued, and the next listing settles whether it landed.",
                                "Kết nối tới Google đứt giữa chừng. Thứ gì đang đi dở thì vẫn nằm trong hàng đợi, " +
                                "và lượt liệt kê sau sẽ phân định nó đã tới nơi chưa.");
                case Codes.RunAuthRequired:
                    if (Google.GoogleOAuth.IsDrivePermissionProblem(errorCode))
                        return Pick("Syncing is stopped: the Google tick box for the plugin's own hidden " +
                                    "folder wasn't ticked. Press \"Sign in again\" and tick " +
                                    "\"See, create, and delete its own configuration data in your Google " +
                                    "Drive\". Nothing has been deleted.",
                                    "Đồng bộ đang dừng: ô tích của Google cho vùng ẩn của chính plugin chưa " +
                                    "được tích. Bạn bấm \"Đăng nhập lại\" và tích ô \"See, create, and delete " +
                                    "its own configuration data in your Google Drive\" nhé. Chưa có gì bị xóa cả.");
                    return Pick("Google wants you to sign in again. Nothing has been deleted, here or in Drive.",
                                "Google muốn bạn đăng nhập lại. Chưa có gì bị xóa cả, ở đây hay trong Drive.");
                case Codes.RunQuota:
                    return Pick("Google is throttling calls, because this build's Drive quota is shared by " +
                                "everyone using it. That isn't something you did; waiting works, and your own " +
                                "application ID takes you out of the shared quota altogether.",
                                "Google đang làm chậm lượt gọi, vì hạn mức Drive của bản này là hạn mức dùng chung " +
                                "của mọi người cài nó. Đây không phải lỗi của bạn; chờ một lúc thì được, còn mã " +
                                "định danh riêng sẽ đưa bạn ra hẳn khỏi hạn mức dùng chung.");
                case Codes.RunHaltedShrink:
                    return errorCode == "remote-empty"
                        ? Pick("Stopped in both directions: the hidden folder in Drive is empty, and this " +
                               "machine remembers notes that should be in it. Nothing will move until you " +
                               "decide what happened.",
                               "Đã dừng cả hai chiều: vùng ẩn trên Drive đang trống, trong khi máy này nhớ " +
                               "những ghi chú lẽ ra phải nằm trong đó. Không có gì nhúc nhích cho tới khi bạn " +
                               "quyết định chuyện gì đã xảy ra.")
                        : Pick("Stopped in both directions: the hidden folder in Drive has shrunk far more " +
                               "than ordinary use explains. Nothing will move until you decide what happened.",
                               "Đã dừng cả hai chiều: vùng ẩn trên Drive đã tụt đi nhiều hơn hẳn những gì việc " +
                               "dùng bình thường giải thích được. Không có gì nhúc nhích cho tới khi bạn quyết " +
                               "định chuyện gì đã xảy ra.");
                case Codes.RunHaltedAccount:
                    return Pick("Stopped: this machine is signed in to a different Google account from the " +
                                "one its notes belong to. The plugin won't mix two accounts' notes together " +
                                "to find out what happens.",
                                "Đã dừng: máy này đang đăng nhập một tài khoản Google khác với tài khoản mà ghi " +
                                "chú của nó thuộc về. Plugin sẽ không trộn ghi chú của hai tài khoản vào nhau để " +
                                "xem chuyện gì xảy ra.");
                case "not-signed-in":
                    return Pick("Nobody is signed in, so notes live on this machine only.",
                                "Chưa có ai đăng nhập, nên ghi chú chỉ nằm trên máy này.");
                case "no-client":
                case "no-client-id":
                    return Pick("This build has no Google application ID, so it can't sign in or sync yet.",
                                "Bản này chưa có mã định danh Google, nên nó chưa đăng nhập hay đồng bộ được.");
                case "read-only":
                case "read-only-instance":
                    return Pick("Another Notepad++ window is looking after syncing; this one is read-only.",
                                "Một cửa sổ Notepad++ khác đang phụ trách đồng bộ; cửa sổ này chỉ đọc.");
                case "syncing":
                case "running":
                    return Pick("Syncing now...", "Đang đồng bộ...");
                case null:
                case "":
                case "idle":
                case "never":
                    return Pick("No sync has run yet in this session.",
                                "Phiên này chưa có lượt đồng bộ nào chạy cả.");
                default:
                    return Pick("Sync status: " + statusCode, "Trạng thái đồng bộ: " + statusCode);
            }
        }

        public static bool IsHalted(string statusCode)
        {
            return statusCode == Codes.RunHaltedShrink || statusCode == Codes.RunHaltedAccount;
        }

        /// <summary>
        /// The report after a sync somebody asked for. The opening sentence
        /// carries the verdict and never borrows success's clothes: offline,
        /// a rejected sign-in, a throttle and a halt each say so in the first
        /// line, because the first line is often the only one read. Counts
        /// follow, and anything that needs a person — a conflict, a blocked
        /// note, a review item — points at the panel by name, since a count
        /// in a dialog that closes is a count nobody can act on.
        /// </summary>
        public static string SyncSummary(string statusCode, string errorCode, int pushed, int pulled,
            int conflicts, int blocked, int queued, int reviews, int deletedApplied)
        {
            var lines = new List<string>();
            bool halted = IsHalted(statusCode);

            switch (statusCode)
            {
                case Codes.RunCompleted:
                    lines.Add(pushed == 0 && pulled == 0 && deletedApplied == 0 && queued == 0
                        ? Pick("Everything already agreed. This machine and Drive hold the same notes, " +
                               "so the sync moved nothing.",
                               "Mọi thứ đã thống nhất sẵn rồi. Máy này và Drive giữ cùng một bộ ghi chú, nên " +
                               "lượt đồng bộ này không phải chuyển gì cả.")
                        : Pick("The sync finished properly.", "Lượt đồng bộ đã xong tử tế."));
                    break;
                case Codes.RunOffline:
                    lines.Add(Pick("The sync didn't happen: Google couldn't be reached at all. Your notes " +
                                   "are exactly where they were, and everything waiting is still queued here.",
                                   "Lượt đồng bộ đã không xảy ra: plugin không với tới được Google chút nào. Ghi " +
                                   "chú của bạn vẫn nằm nguyên chỗ cũ, và mọi thứ đang chờ vẫn xếp hàng ở đây."));
                    break;
                case Codes.RunAuthRequired:
                    lines.Add(Pick("The sync didn't happen, because Google wants you to sign in again. A " +
                                   "rejected token never means notes were deleted; they're where you left them, " +
                                   "on both sides.",
                                   "Lượt đồng bộ đã không xảy ra, vì Google muốn bạn đăng nhập lại. Token bị từ " +
                                   "chối không bao giờ có nghĩa là ghi chú đã bị xóa; chúng vẫn nằm nguyên chỗ cũ, " +
                                   "ở cả hai phía."));
                    break;
                case Codes.RunQuota:
                    lines.Add(Pick("Google throttled the plugin partway through, because this build's Drive " +
                                   "quota is shared by everyone using it. Whatever landed is safe and whatever " +
                                   "didn't is still queued, so there's nothing to repair — only to wait for.",
                                   "Google đã làm chậm plugin giữa chừng, vì hạn mức Drive của bản này là hạn mức " +
                                   "dùng chung của mọi người cài nó. Thứ gì đã tới nơi thì an toàn, thứ gì chưa thì " +
                                   "vẫn xếp hàng, nên không có gì phải sửa cả — chỉ có chờ thôi."));
                    break;
                case Codes.RunTransient:
                    lines.Add(Pick("The connection broke partway through, so this sync is unfinished rather " +
                                   "than failed. The next full listing settles what landed, which is why trying " +
                                   "again is always safe.",
                                   "Kết nối đứt giữa chừng, nên lượt đồng bộ này là chưa xong chứ không phải hỏng. " +
                                   "Lượt liệt kê đầy đủ kế tiếp sẽ phân định thứ gì đã tới nơi, và đó là lý do thử " +
                                   "lại luôn an toàn."));
                    break;
                case Codes.RunHaltedShrink:
                case Codes.RunHaltedAccount:
                    lines.Add(DescribeRunStatus(statusCode, errorCode));
                    lines.Add(Pick("The panel has a button for this, with the exact numbers behind it. " +
                                   "Deciding later is a real option and the safe one: while syncing is stopped, " +
                                   "both copies simply stay as they are.",
                                   "Panel có một nút cho việc này, kèm đúng những con số đứng sau nó. Quyết định " +
                                   "sau là một lựa chọn thật, và là lựa chọn an toàn: trong lúc đồng bộ dừng, cả hai " +
                                   "bản cứ nằm nguyên như vậy."));
                    break;
                default:
                    lines.Add(DescribeRunStatus(statusCode, errorCode));
                    break;
            }

            var moved = new List<string>();
            if (pushed > 0) moved.Add(Pick("• Sent up to Drive: " + pushed, "• Đã gửi lên Drive: " + pushed));
            if (pulled > 0) moved.Add(Pick("• Brought down to this machine: " + pulled,
                                           "• Đã mang về máy này: " + pulled));
            if (deletedApplied > 0) moved.Add(Pick("• Deletions applied here: " + deletedApplied +
                                                    " (still recoverable from the panel)",
                                                    "• Lần xóa đã áp vào máy này: " + deletedApplied +
                                                    " (vẫn khôi phục được từ panel)"));
            if (queued > 0) moved.Add(Pick("• Still queued on this machine: " + queued,
                                           "• Vẫn xếp hàng trên máy này: " + queued));
            if (moved.Count > 0) lines.Add(string.Join("\n", moved.ToArray()));

            var needsYou = new List<string>();
            if (conflicts > 0)
                needsYou.Add(Pick("• Conflicts waiting for you: " + conflicts +
                                  ". Both versions of each one are kept whole, and the panel's Conflicts " +
                                  "filter opens them side by side.",
                                  "• Xung đột đang chờ bạn: " + conflicts +
                                  ". Cả hai bản của mỗi xung đột đều được giữ nguyên vẹn, và bộ lọc Xung đột " +
                                  "trong panel sẽ mở chúng cạnh nhau."));
            if (blocked > 0)
                needsYou.Add(Pick("• Held back by the secret guard: " + blocked +
                                  ". Those notes haven't left this machine. The panel's \"Held back by the secret guard\" filter names " +
                                  "the pattern that matched, and you can let a false alarm through from there.",
                                  "• Bị chốt chặn bí mật giữ lại: " + blocked +
                                  ". Những ghi chú đó chưa rời máy này. Bộ lọc \"Bị chốt chặn bí mật giữ lại\" trong panel gọi tên mẫu đã " +
                                  "khớp, và bạn cho một báo động nhầm đi qua từ đó được."));
            if (reviews > 0)
                needsYou.Add(Pick("• Items on the review list: " + reviews +
                                  ". The panel's \"Needs a look\" tab explains each one in words, with the note " +
                                  "or file it belongs to. None of them was skipped silently.",
                                  "• Mục trong danh sách cần rà: " + reviews +
                                  ". Thẻ \"Cần rà\" trong panel giải thích từng mục bằng chữ, kèm ghi chú hoặc file " +
                                  "nó thuộc về. Không mục nào bị bỏ qua lặng lẽ cả."));
            if (needsYou.Count > 0)
            {
                lines.Add(Pick("These need a person, and that person is you:",
                               "Những việc này cần một con người, và người đó là bạn:") +
                          "\n" + string.Join("\n", needsYou.ToArray()));
            }
            else if (statusCode == Codes.RunCompleted)
            {
                lines.Add(Pick("Nothing needs your attention: no conflicts, nothing held back, and an " +
                               "empty review list.",
                               "Không có gì cần bạn để mắt tới cả: không xung đột, không gì bị giữ lại, và danh " +
                               "sách cần rà đang trống."));
            }

            if (!halted && !string.IsNullOrEmpty(errorCode) &&
                (statusCode == Codes.RunOffline || statusCode == Codes.RunAuthRequired ||
                 statusCode == Codes.RunQuota || statusCode == Codes.RunTransient))
            {
                lines.Add(GoogleStrings.DescribeError(errorCode, null));
            }
            return string.Join("\n\n", lines.ToArray());
        }

        // ---- the review list ----------------------------------------------------
        //
        // Every code the core and the Drive layer actually emit gets a
        // sentence here, checked against SyncEngine, Envelope and
        // DriveAppDataStore rather than invented from the contract. An
        // unknown code still shows itself in brackets: a review item nobody
        // can search for is a review item nobody can report.

        public static string DescribeReviewCode(string code)
        {
            string text;
            switch (code)
            {
                case "local-file-missing":
                    text = Pick("The note's file isn't on this machine any more. The plugin won't treat a " +
                                "vanished file as a deletion, so Drive still holds the note untouched.",
                                "File của ghi chú không còn trên máy này nữa. Plugin sẽ không coi một file biến " +
                                "mất là một lần xóa, nên Drive vẫn giữ ghi chú nguyên vẹn."); break;
                case "local-file-without-state":
                    text = Pick("A file is sitting in the notes folder that no note claims. It's been left " +
                                "exactly as it is, because adopting a stranger's file by guessing is how notes " +
                                "get attached to the wrong history.",
                                "Có một file nằm trong thư mục ghi chú mà không ghi chú nào nhận là của mình. Nó " +
                                "được để nguyên, vì nhận nuôi một file lạ bằng cách đoán là cách ghi chú bị gắn vào " +
                                "sai lịch sử."); break;
                case "state-lost-local-file-present":
                    text = Pick("This machine has lost its record of a note but still has the file. Without a " +
                                "shared starting point the plugin won't guess which side is newer.",
                                "Máy này đã mất hồ sơ của một ghi chú nhưng vẫn còn file. Không có điểm xuất phát " +
                                "chung thì plugin sẽ không đoán phía nào mới hơn."); break;
                case "state-file-unreadable":
                    text = Pick("A note's state file couldn't be read, so that note was left alone this run " +
                                "rather than rebuilt from a guess.",
                                "File trạng thái của một ghi chú không đọc được, nên lượt này ghi chú đó được để " +
                                "yên thay vì dựng lại từ một phỏng đoán."); break;
                case "no-base-with-local-file":
                    text = Pick("There's text here and a note in Drive, but no version the two sides ever " +
                                "agreed on. That agreement is what makes a safe comparison possible at all.",
                                "Ở đây có chữ và trên Drive có một ghi chú, nhưng không có phiên bản nào hai phía " +
                                "từng thống nhất. Chính sự thống nhất đó mới làm cho việc so sánh an toàn thành khả thi."); break;
                case "remote-note-missing":
                    text = Pick("Drive no longer lists a note this machine synced before. One missing note " +
                                "isn't enough to halt everything, and it isn't a deletion either, so it's here " +
                                "for you to judge.",
                                "Drive không còn liệt kê một ghi chú máy này từng đồng bộ. Một ghi chú vắng mặt chưa " +
                                "đủ để dừng mọi thứ, mà nó cũng không phải một lần xóa, nên nó nằm ở đây để bạn xét."); break;
                case "remote-note-vanished":
                    text = Pick("A note disappeared from Drive between listings, without a deletion marker.",
                                "Một ghi chú biến mất khỏi Drive giữa hai lượt liệt kê, mà không có dấu xóa nào."); break;
                case "unknown-remote-file":
                    text = Pick("A file in the hidden folder can't be attributed to any note. It's listed, " +
                                "never deleted and never quietly skipped.",
                                "Một file trong vùng ẩn không gán được cho ghi chú nào. Nó được liệt kê ở đây, không " +
                                "bao giờ bị xóa và không bao giờ bị bỏ qua lặng lẽ."); break;
                case "duplicate-revision-id-different-content":
                    text = Pick("Two revisions share one ID but hold different text, which should be " +
                                "impossible with random IDs. The note is untouched until a person looks.",
                                "Hai phiên bản dùng chung một mã nhưng giữ hai đoạn chữ khác nhau, điều lẽ ra không " +
                                "thể xảy ra với mã ngẫu nhiên. Ghi chú được để nguyên cho tới khi có người xem."); break;
                case "revision-graph-cycle":
                    text = Pick("A note's history points back at itself in a circle, so there's no honest " +
                                "answer to which version came first.",
                                "Lịch sử của một ghi chú tự trỏ về chính nó thành một vòng tròn, nên không có câu trả " +
                                "lời thật thà nào cho câu hỏi bản nào đến trước."); break;
                case "queued-revision-without-state":
                    text = Pick("Something is queued to send for a note this machine has no record of. It " +
                                "stays queued rather than being sent under a guess.",
                                "Có thứ đang xếp hàng chờ gửi cho một ghi chú máy này không có hồ sơ. Nó cứ nằm trong " +
                                "hàng đợi thay vì được gửi đi dưới một phỏng đoán."); break;
                case "queued-envelope-unreadable":
                    text = Pick("A queued revision can't be read back, so it wasn't sent. Your note's text on " +
                                "this machine hasn't been touched.",
                                "Một phiên bản trong hàng đợi không đọc lại được, nên nó không được gửi đi. Chữ của " +
                                "ghi chú trên máy này chưa bị đụng tới."); break;
                case "queued-id-exists-with-different-content":
                    text = Pick("Drive already holds this revision's ID with different text in it. Sending " +
                                "anyway would create two truths under one name.",
                                "Drive đã giữ mã của phiên bản này với một đoạn chữ khác trong đó. Cứ gửi đi thì sẽ có " +
                                "hai sự thật dưới một cái tên."); break;
                case "upload-checksum-mismatch":
                    text = Pick("What Drive says it stored doesn't match what was sent, so the plugin doesn't " +
                                "count that note as synced.",
                                "Thứ Drive nói nó đã cất không khớp với thứ đã được gửi đi, nên plugin không tính ghi " +
                                "chú đó là đã đồng bộ."); break;
                case "index-envelope-mismatch":
                    text = Pick("Drive's index for a revision disagrees with the revision itself. The revision " +
                                "wins, and it wasn't applied.",
                                "Chỉ mục của Drive cho một phiên bản không khớp với chính phiên bản đó. Phiên bản " +
                                "thắng, và nó không được áp vào."); break;
                case "download-unreadable":
                    text = Pick("A revision came down from Drive but couldn't be read, so nothing was written " +
                                "over your note.",
                                "Một phiên bản đã về từ Drive nhưng không đọc được, nên không có gì bị ghi đè lên ghi " +
                                "chú của bạn."); break;
                case "local-changed-meanwhile":
                    text = Pick("You edited the note while another version was waiting, so both were kept.",
                                "Bạn đã sửa ghi chú trong lúc một bản khác đang chờ, nên cả hai đều được giữ lại."); break;
                case "tombstone-for-unknown-note":
                    text = Pick("Drive holds a deletion marker for a note this machine never knew. Harmless, " +
                                "and listed so it isn't a mystery.",
                                "Drive giữ một dấu xóa cho một ghi chú máy này chưa từng biết. Vô hại thôi, và nó được " +
                                "liệt kê để khỏi thành điều bí ẩn."); break;
                case "conflict-both-edited":
                    text = Pick("Two machines edited this note from the same starting point.",
                                "Hai máy đã sửa ghi chú này từ cùng một điểm xuất phát."); break;
                case "conflict-edit-vs-delete":
                    text = Pick("This machine edited the note while another machine deleted it.",
                                "Máy này sửa ghi chú trong khi một máy khác xóa nó."); break;
                case "conflict-delete-vs-edit":
                    text = Pick("This machine deleted the note while another machine was still editing it.",
                                "Máy này xóa ghi chú trong khi một máy khác vẫn đang sửa nó."); break;
                case "conflict-multiple-heads":
                    text = Pick("This note has more than two competing versions, which usually means three " +
                                "machines were offline at once.",
                                "Ghi chú này có hơn hai bản đang tranh nhau, thường là vì ba máy cùng ngoại tuyến một lúc."); break;
                case "envelope-encrypted-unsupported":
                    text = Pick("A revision says it's encrypted, and this build doesn't know how to read it. " +
                                "It was left alone; a newer build is the fix, not a retry.",
                                "Một phiên bản nói nó đã được mã hóa, và bản này chưa biết đọc nó. Nó được để yên; cách " +
                                "sửa là một bản mới hơn, chứ không phải thử lại."); break;
                case "envelope-schema-too-new":
                case "remote-schema-too-new":
                    text = Pick("A revision was written by a newer version of the plugin than this one. Update " +
                                "this machine and it will read fine.",
                                "Một phiên bản được viết bởi bản plugin mới hơn bản này. Bạn cập nhật máy này là nó đọc " +
                                "được ngay."); break;
                case "envelope-hash-mismatch":
                    text = Pick("A revision's text doesn't match the fingerprint in its own header, so it was " +
                                "damaged somewhere between machines. It wasn't applied.",
                                "Chữ của một phiên bản không khớp với vân tay trong chính phần đầu của nó, tức là nó đã " +
                                "hỏng ở đâu đó trên đường giữa hai máy. Nó không được áp vào."); break;
                case "envelope-delete-carries-content":
                    text = Pick("A deletion marker is carrying text, which a deletion never should. The plugin " +
                                "refused it rather than decide which half to believe.",
                                "Một dấu xóa đang mang theo chữ, điều một lần xóa không bao giờ nên làm. Plugin từ chối " +
                                "nó thay vì quyết định nên tin nửa nào."); break;
                case "remote-file-trashed":
                    text = Pick("A revision is sitting in Drive's trash. The hidden folder shouldn't have a " +
                                "trash at all, so something outside the plugin moved it there.",
                                "Một phiên bản đang nằm trong thùng rác của Drive. Vùng ẩn lẽ ra không có thùng rác nào " +
                                "cả, nên có thứ gì ngoài plugin đã chuyển nó vào đó."); break;
                default:
                    if (!string.IsNullOrEmpty(code) && code.StartsWith("remote-index-", StringComparison.Ordinal))
                        text = Pick("Drive's index entry for a revision is damaged or incomplete, so the whole " +
                                    "note was left untouched this run. The revision itself may be perfectly fine; " +
                                    "the plugin just can't prove it from the index.",
                                    "Mục chỉ mục của Drive cho một phiên bản bị hỏng hoặc thiếu, nên lượt này cả ghi " +
                                    "chú được để nguyên. Chính phiên bản đó có thể hoàn toàn lành lặn; plugin chỉ không " +
                                    "chứng minh được điều đó từ chỉ mục.");
                    else if (!string.IsNullOrEmpty(code) && code.StartsWith("envelope-", StringComparison.Ordinal))
                        text = Pick("A revision file isn't shaped the way the plugin writes them, so it wasn't " +
                                    "applied and wasn't deleted either.",
                                    "Một file phiên bản không có hình dáng như cách plugin vẫn viết chúng, nên nó không " +
                                    "được áp vào, mà cũng không bị xóa.");
                    else
                        text = Pick("Something the plugin wouldn't guess about. The note or file beside this line " +
                                    "is where it belongs, and the log has the details.",
                                    "Một việc plugin không chịu đoán. Ghi chú hoặc file bên cạnh dòng này là nơi nó thuộc " +
                                    "về, còn nhật ký có chi tiết.");
                    break;
            }
            return string.IsNullOrEmpty(code) ? text : text + "  (" + code + ")";
        }

        // ---- the panel -----------------------------------------------------------

        public static string PanelTitle
        {
            get { return Pick("Synced notes", "Ghi chú đồng bộ"); }
        }
        public static string TabNotes { get { return Pick("Notes", "Ghi chú"); } }
        public static string TabReview { get { return Pick("Needs a look", "Cần rà"); } }

        public static string WithCount(string label, int count)
        {
            return label + " (" + count + ")";
        }

        public static string FilterAll { get { return Pick("All notes", "Tất cả ghi chú"); } }
        public static string FilterSynced { get { return Pick("Synced", "Đã đồng bộ"); } }
        public static string FilterWaiting { get { return Pick("Waiting", "Đang chờ"); } }
        public static string FilterConflict { get { return Pick("Conflicts", "Xung đột"); } }
        public static string FilterBlocked { get { return Pick("Held back by the secret guard", "Bị chốt chặn bí mật giữ lại"); } }
        public static string FilterReview { get { return Pick("Needs a look", "Cần rà"); } }
        public static string FilterDeleted { get { return Pick("Deleted, still recoverable", "Đã xóa, còn khôi phục được"); } }
        public static string FilterOpen { get { return Pick("Open in a tab", "Đang mở trong tab"); } }

        public static string SearchLabel { get { return Pick("Search titles", "Tìm theo tiêu đề"); } }
        public static string SearchHint
        {
            get
            {
                return Pick("Accents are optional: \"ghi chu\" finds \"ghi chú\".",
                            "Không cần gõ dấu: \"ghi chu\" vẫn tìm ra \"ghi chú\".");
            }
        }
        public static string FilterLabel { get { return Pick("Show", "Hiện"); } }

        public static string ColTitle { get { return Pick("Title", "Tiêu đề"); } }
        public static string ColState { get { return Pick("State", "Trạng thái"); } }
        public static string ColLastMachine { get { return Pick("Last edited on", "Máy sửa cuối"); } }
        public static string ColLastTime { get { return Pick("Last edited", "Thời gian sửa cuối"); } }
        public static string ColSize { get { return Pick("Size", "Kích thước"); } }
        public static string ColOpen { get { return Pick("Open", "Đang mở"); } }
        public static string ColReason { get { return Pick("What happened", "Chuyện gì đã xảy ra"); } }
        public static string ColNote { get { return Pick("Note", "Ghi chú"); } }
        public static string ColFile { get { return Pick("File or revision", "File hoặc phiên bản"); } }

        public static string OpenYes { get { return Pick("Open", "Đang mở"); } }
        public static string OpenNo { get { return "—"; } }

        public static string ButtonSyncNow { get { return Pick("Sync now", "Đồng bộ ngay"); } }
        public static string ButtonSyncing { get { return Pick("Syncing...", "Đang đồng bộ..."); } }
        public static string ButtonSignIn { get { return Pick("Sign in with Google...", "Đăng nhập bằng Google..."); } }
        public static string ButtonSignInAgain { get { return Pick("Sign in again...", "Đăng nhập lại..."); } }
        public static string ButtonOpenPanel { get { return Pick("Open the sync panel", "Mở panel đồng bộ"); } }
        public static string ButtonAdopt { get { return Pick("Adopt old tabs...", "Nhận nuôi tab cũ..."); } }
        public static string ButtonExport { get { return Pick("Export everything...", "Xuất toàn bộ..."); } }
        public static string ButtonRefresh { get { return Pick("Refresh", "Làm mới"); } }
        public static string ButtonHandleHalt { get { return Pick("Decide what happened...", "Quyết định chuyện gì đã xảy ra..."); } }
        public static string ButtonClose { get { return Pick("Close", "Đóng"); } }
        public static string ButtonCancel { get { return Pick("Cancel", "Hủy"); } }
        public static string ButtonLater { get { return Pick("Leave it for now", "Để nguyên, quyết sau"); } }

        public static string ActionOpen { get { return Pick("Open this note", "Mở ghi chú này"); } }
        public static string ActionResolveConflict { get { return Pick("Settle this conflict...", "Phân định xung đột này..."); } }
        public static string ActionAllowBlocked { get { return Pick("Let it past the secret guard...", "Cho qua chốt chặn bí mật..."); } }
        public static string ActionExclude { get { return Pick("Stop syncing this note...", "Thôi đồng bộ ghi chú này..."); } }
        public static string ActionInclude { get { return Pick("Sync this note again", "Đồng bộ ghi chú này trở lại"); } }
        public static string ActionDeleteEverywhere { get { return Pick("Delete from every machine...", "Xóa khỏi mọi máy..."); } }
        public static string ActionRestore { get { return Pick("Restore this note", "Khôi phục ghi chú này"); } }
        public static string ActionCopyRow { get { return Pick("Copy this row's status", "Sao chép trạng thái dòng này"); } }
        public static string ActionCopySummary { get { return Pick("Copy the panel summary", "Sao chép tóm tắt panel"); } }
        public static string CopiedRow
        {
            get { return Pick("Copied this row's status. Paste it wherever you're asking.",
                              "Đã sao chép trạng thái dòng này. Bạn dán vào nơi đang hỏi nhé."); }
        }
        public static string CopiedSummary
        {
            get { return Pick("Copied the panel summary. Paste it wherever you're asking.",
                              "Đã sao chép tóm tắt panel. Bạn dán vào nơi đang hỏi nhé."); }
        }
        public static string CopyFailed
        {
            get { return Pick("The clipboard wouldn't take it just now. Try once more.",
                              "Clipboard chưa nhận được lúc này. Bạn thử lại một lần nữa nhé."); }
        }

        public static string PanelSignedIn(string email, string machine)
        {
            return Pick("Signed in as " + (string.IsNullOrEmpty(email) ? "?" : email) +
                        ". This machine calls itself " + Machine(machine) + ".",
                        "Đang đăng nhập bằng " + (string.IsNullOrEmpty(email) ? "?" : email) +
                        ". Máy này tự xưng là " + Machine(machine) + ".");
        }

        public static string PanelSignedOut(string machine)
        {
            return Pick("Nobody is signed in, so these notes live on " + Machine(machine) +
                        " and nowhere else. Signing in sends them up; it doesn't recreate or lose anything.",
                        "Chưa có ai đăng nhập, nên những ghi chú này chỉ nằm trên " + Machine(machine) +
                        ", không ở đâu khác cả. Đăng nhập sẽ gửi chúng lên; nó không tạo lại hay làm mất gì.");
        }

        public static string PanelNoClient
        {
            get
            {
                return Pick("This build has no Google application ID, so it can't sign in yet. Notes still " +
                            "work on this machine, and the Google menu explains the two ways forward.",
                            "Bản này chưa có mã định danh Google, nên nó chưa đăng nhập được. Ghi chú vẫn chạy " +
                            "trên máy này, và menu Google giải thích hai đường đi tiếp.");
            }
        }

        public static string Machine(string machine)
        {
            return string.IsNullOrWhiteSpace(machine) ? UnknownMachine : machine.Trim();
        }

        /// <summary>
        /// The three counts that used to sit side by side and mislead: notes
        /// on this machine, how many of them have actually synced, and how
        /// many are still waiting or held back. On 2026-12-22 one machine
        /// showed 149 notes and the other 40, and nothing on either panel
        /// said the difference was the held-back and not-yet-pushed notes
        /// on the first machine. So the sentence now names whose notes
        /// these are and splits them by their real per-row state.
        /// </summary>
        public static string PanelCounts(int notes, int synced, int waiting,
            int conflicts, int blocked, int reviews, int deleted)
        {
            string head = Pick(
                "This machine: " + notes + (notes == 1 ? " note" : " notes") +
                ", of which " + synced + " synced, " + waiting + " waiting to sync, " +
                blocked + " held back by the secret guard.",
                "Máy này: " + notes + " ghi chú, trong đó " + synced + " đã đồng bộ, " +
                waiting + " chờ đồng bộ, " + blocked + " bị chốt chặn bí mật giữ lại.");
            var parts = new List<string> { head };
            if (conflicts > 0) parts.Add(Pick(conflicts + (conflicts == 1 ? " conflict" : " conflicts"),
                                              conflicts + " xung đột"));
            if (reviews > 0) parts.Add(Pick(reviews + " on the review list",
                                            reviews + " mục cần rà"));
            if (deleted > 0) parts.Add(Pick(deleted + " deleted but recoverable",
                                            deleted + " đã xóa nhưng còn khôi phục được"));
            if (parts.Count == 1 && notes > 0 && waiting == 0 && blocked == 0)
                parts.Add(Pick("nothing needs your attention", "không có gì cần bạn để mắt tới"));
            return string.Join(" · ", parts.ToArray());
        }

        public static string PanelLastSync(DateTime? lastSyncUtc)
        {
            return lastSyncUtc.HasValue
                ? Pick("Last sync: " + FormatTimeUtc(lastSyncUtc) + ".",
                       "Đồng bộ lần cuối: " + FormatTimeUtc(lastSyncUtc) + ".")
                : Pick("This machine hasn't completed a sync yet.",
                       "Máy này chưa hoàn thành lượt đồng bộ nào cả.");
        }

        /// <summary>
        /// Revisions on Drive are not notes: one note edited ten times is
        /// ten revisions. The old wording put this number beside the note
        /// count with a "this machine remembers N" that read like a second
        /// note count, updated at the start of a run, so two machines
        /// disagreed on screen while agreeing in fact. Now the sentence
        /// says whose number it is, why it differs from the note count,
        /// and that a gap between machines equal to the held-back count
        /// is the design working, not notes going missing.
        /// </summary>
        public static string PanelRemoteCounts(int remoteRevisions, int blocked)
        {
            string text = Pick(
                "On Drive: " + remoteRevisions + (remoteRevisions == 1 ? " revision" : " revisions") +
                " (a note edited many times has many revisions, so this differs from the note count).",
                "Trên Drive: " + remoteRevisions + " phiên bản" +
                " (một ghi chú sửa nhiều lần có nhiều phiên bản, nên số này khác số ghi chú).");
            if (blocked > 0)
                text += Pick(
                    " A gap between machines equal to the " + blocked +
                    " held back here is by design: those notes stay on this machine.",
                    " Chênh lệch giữa hai máy bằng đúng " + blocked +
                    " ghi chú bị chốt chặn giữ lại ở máy này là đúng thiết kế: chúng ở lại máy này.");
            return text;
        }

        /// <summary>
        /// Real progress while a run is moving, step and count. A first
        /// bulk push used to show a bare "syncing…" for minutes and then
        /// jump, which reads as running, stopping, and running again.
        /// </summary>
        public static string PanelProgress(string phase, int done, int total)
        {
            switch (phase)
            {
                case "listing":
                    return Pick("Syncing: asking Drive what it holds…",
                                "Đang đồng bộ: đang hỏi Drive xem trên đó có gì…");
                case "checking":
                    return Pick("Syncing: checking notes, " + done + " of " + total + "…",
                                "Đang đồng bộ: đang đối chiếu ghi chú, " + done + " trên " + total + "…");
                case "pushing":
                    return Pick("Syncing: uploaded " + done + " of " + total + " waiting notes…",
                                "Đang đồng bộ: đã đẩy " + done + " trên " + total + " ghi chú chờ…");
                default:
                    return DescribeRunStatus("syncing", null);
            }
        }

        public static string NotesEmpty
        {
            get
            {
                return Pick("No synced notes yet. \"New synced note\" starts one, and \"Adopt old tabs\" " +
                            "brings in the unsaved tabs Notepad++ is already holding for you.",
                            "Chưa có ghi chú đồng bộ nào cả. Mục \"Ghi chú đồng bộ mới\" bắt đầu một ghi chú, còn " +
                            "\"Nhận nuôi tab cũ\" đưa vào những tab chưa lưu Notepad++ đang giữ hộ bạn.");
            }
        }

        public static string NotesNoneMatch(string search, string filter)
        {
            if (!string.IsNullOrWhiteSpace(search))
                return Pick("No note title matches \"" + search.Trim() + "\" under \"" + filter + "\". " +
                            "The notes haven't gone anywhere; the filter is just narrower than you meant.",
                            "Không tiêu đề ghi chú nào khớp \"" + search.Trim() + "\" trong mục \"" + filter +
                            "\". Ghi chú không đi đâu cả; bộ lọc chỉ hẹp hơn bạn tưởng thôi.");
            return Pick("Nothing is in \"" + filter + "\" right now, which is usually good news.",
                        "Lúc này không có gì trong mục \"" + filter + "\" cả, mà thường thì đó là tin tốt.");
        }

        public static string ReviewEmpty
        {
            get
            {
                return Pick("The review list is empty. Anything the plugin wouldn't guess about lands here " +
                            "with a reason in words, rather than in a log you'd have to go looking for.",
                            "Danh sách cần rà đang trống. Bất cứ việc gì plugin không chịu đoán sẽ nằm ở đây kèm lý " +
                            "do bằng chữ, thay vì nằm trong một nhật ký bạn phải đi tìm.");
            }
        }

        public static string ReviewIntro
        {
            get
            {
                return Pick("Things the plugin refused to guess about. Nothing here was deleted, overwritten " +
                            "or skipped in silence; each line names the note or file it belongs to.",
                            "Những việc plugin từ chối đoán mò. Không có gì ở đây bị xóa, bị ghi đè hay bị bỏ qua " +
                            "lặng lẽ cả; mỗi dòng đều gọi tên ghi chú hoặc file nó thuộc về.");
            }
        }

        public static string ReviewNoNote { get { return Pick("(no note claims it)", "(không ghi chú nào nhận)"); } }
        public static string ReviewRevision(string revisionId)
        {
            return Pick("revision " + ShortId(revisionId), "phiên bản " + ShortId(revisionId));
        }
        public static string ReviewRemoteFile(string remoteFileId)
        {
            return Pick("Drive file " + ShortId(remoteFileId), "file Drive " + ShortId(remoteFileId));
        }

        /// <summary>Enough of an ID to match it against a log line, not so much that it becomes the column.</summary>
        public static string ShortId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "—";
            return id.Length <= 12 ? id : id.Substring(0, 12) + "…";
        }

        public static string PanelReadOnly
        {
            get
            {
                return Pick("Read-only here: another Notepad++ window is looking after syncing, so the " +
                            "buttons that change things are switched off in this one.",
                            "Ở đây chỉ đọc thôi: một cửa sổ Notepad++ khác đang phụ trách đồng bộ, nên những nút " +
                            "làm thay đổi mọi thứ bị tắt trong cửa sổ này.");
            }
        }

        // ---- adopting old tabs ----------------------------------------------------

        public static string AdoptTitle
        {
            get { return Pick("Adopt old unsaved tabs", "Nhận nuôi tab chưa lưu cũ"); }
        }

        public static string AdoptExplanation(string backupFolder)
        {
            return Pick(
                "These are the unsaved tabs Notepad++ is holding on this machine. Tick the ones you want " +
                "kept as synced notes; the plugin has ticked the ones it can match with confidence, and " +
                "left the doubtful ones for you.\n\n" +
                "Before this dialog opened, the plugin copied Notepad++'s whole backup folder to:\n" +
                (string.IsNullOrEmpty(backupFolder) ? "—" : backupFolder) + "\n\n" +
                "Adoption never deletes or edits Notepad++'s original backup files. If a match turns out " +
                "to be wrong, the originals and that copy are both still there, and nothing you typed " +
                "exists only in the plugin's opinion of it.",
                "Đây là những tab chưa lưu Notepad++ đang giữ trên máy này. Bạn tích những tab muốn giữ thành " +
                "ghi chú đồng bộ nhé; plugin đã tích sẵn những tab nó khớp được một cách chắc chắn, còn những " +
                "tab đáng ngờ thì nó để dành cho bạn.\n\n" +
                "Trước khi hộp thoại này mở ra, plugin đã chép toàn bộ thư mục backup của Notepad++ sang:\n" +
                (string.IsNullOrEmpty(backupFolder) ? "—" : backupFolder) + "\n\n" +
                "Việc nhận nuôi không bao giờ xóa hay sửa file backup gốc của Notepad++. Nếu một lần khớp hóa ra " +
                "là sai, bản gốc và bản sao kia vẫn còn cả, và không có chữ nào của bạn chỉ tồn tại trong ý kiến " +
                "của plugin về nó.");
        }

        public static string AdoptGroupLiveWithBackup
        {
            get { return Pick("Open now, and Notepad++ has a backup file for them",
                              "Đang mở, và Notepad++ có file backup cho chúng"); }
        }
        public static string AdoptGroupOrphanBackup
        {
            get { return Pick("Backup files with no tab open — leftovers from earlier sessions",
                              "File backup không có tab nào đang mở — phần còn lại của những phiên trước"); }
        }
        public static string AdoptGroupLiveWithoutBackup
        {
            get { return Pick("Open now, but no backup file yet",
                              "Đang mở, nhưng chưa có file backup"); }
        }
        public static string AdoptGroupOther
        {
            get { return Pick("Everything else the plugin found",
                              "Mọi thứ còn lại plugin tìm thấy"); }
        }

        public static string AdoptGroupLiveWithBackupNote
        {
            get
            {
                return Pick("The safest group: the tab you can see and the file behind it agree.",
                            "Nhóm an toàn nhất: tab bạn nhìn thấy và file đứng sau nó khớp nhau.");
            }
        }
        public static string AdoptGroupOrphanNote
        {
            get
            {
                return Pick("Nobody has these open, so the plugin can't ask the editor what they are. " +
                            "Read the first line before ticking one; some are treasures and some are " +
                            "yesterday's scratch work.",
                            "Không ai đang mở những file này, nên plugin không hỏi trình soạn thảo xem chúng là " +
                            "gì được. Bạn đọc dòng đầu trước khi tích nhé; có cái là của quý, có cái chỉ là giấy " +
                            "nháp hôm qua.");
            }
        }
        public static string AdoptGroupLiveWithoutBackupNote
        {
            get
            {
                return Pick("Notepad++ hasn't written these to its backup folder yet, so the text lives " +
                            "only in the editor until the plugin takes it.",
                            "Notepad++ chưa ghi những tab này vào thư mục backup, nên đoạn chữ chỉ nằm trong trình " +
                            "soạn thảo cho tới khi plugin nhận nó.");
            }
        }

        public static string ColTab { get { return Pick("Tab", "Tab"); } }
        public static string ColFirstLine { get { return Pick("First line", "Dòng đầu"); } }
        public static string ColBackupTime { get { return Pick("Backup written", "Lúc ghi backup"); } }
        public static string ColView { get { return Pick("View", "Khung nhìn"); } }

        public static string ViewName(int view)
        {
            if (view == 0) return Pick("Main view", "Khung chính");
            if (view == 1) return Pick("Second view", "Khung thứ hai");
            return "—";
        }

        public static string NoBackupYet { get { return Pick("no backup yet", "chưa có backup"); } }
        public static string EmptyPreview { get { return Pick("(no readable first line)", "(không có dòng đầu đọc được)"); } }

        public static string PanelAdoptionWaiting(int count)
        {
            return Pick(count + (count == 1 ? " old unsaved tab is" : " old unsaved tabs are") +
                        " still waiting for your adoption decision.",
                        "Còn " + count + " tab chưa lưu cũ đang chờ bạn quyết định nhận nuôi.");
        }
        public static string ButtonSelectAll { get { return Pick("Tick everything", "Tích tất cả"); } }
        public static string ButtonSelectNone { get { return Pick("Untick everything", "Bỏ tích tất cả"); } }
        public static string ButtonSelectSuggested { get { return Pick("Back to the suggested ticks", "Về lại phần tích gợi ý"); } }

        public static string AdoptChosen(int chosen, int total)
        {
            return Pick(chosen + " of " + total + " ticked.", "Đã tích " + chosen + " trên " + total + ".");
        }

        public static string AdoptConfirmButton(int chosen)
        {
            return chosen == 0
                ? Pick("Adopt nothing", "Không nhận nuôi gì cả")
                : Pick("Adopt " + chosen + (chosen == 1 ? " tab" : " tabs"), "Nhận nuôi " + chosen + " tab");
        }

        public static string AdoptEmptyList
        {
            get { return AdoptNone; }
        }

        public static string AdoptionResult(int adopted, int skipped, List<string> problems, string backupFolder)
        {
            var lines = new List<string>();
            lines.Add(adopted == 0
                ? Pick("Nothing was adopted, and nothing was changed.",
                       "Không có gì được nhận nuôi, và không có gì bị thay đổi cả.")
                : Pick(adopted + (adopted == 1 ? " tab is" : " tabs are") +
                       " now synced notes. They'll go up on the next sync, and the panel lists them from here on.",
                       adopted + " tab giờ đã là ghi chú đồng bộ. Chúng sẽ đi lên ở lượt đồng bộ kế tiếp, và từ " +
                       "đây panel sẽ liệt kê chúng."));
            if (skipped > 0)
                lines.Add(Pick(skipped + " you left unticked, or the plugin couldn't take safely. Those tabs " +
                               "are exactly as Notepad++ had them, and you can run adoption again whenever you like.",
                               skipped + " tab bạn để trống ô tích, hoặc plugin không nhận được một cách an toàn. " +
                               "Những tab đó vẫn nguyên như Notepad++ vẫn giữ, và bạn chạy lại việc nhận nuôi lúc nào " +
                               "cũng được."));
            if (problems != null && problems.Count > 0)
            {
                var shown = new List<string>();
                foreach (string problem in problems)
                    if (!string.IsNullOrWhiteSpace(problem)) shown.Add("• " + problem.Trim());
                if (shown.Count > 0)
                    lines.Add(Pick("Worth knowing, one line each rather than a count you'd have to take on trust:",
                                   "Đáng biết, mỗi việc một dòng chứ không phải một con số bạn phải tin suông:") +
                              "\n" + string.Join("\n", shown.ToArray()));
            }
            if (!string.IsNullOrEmpty(backupFolder))
                lines.Add(Pick("The safety copy of Notepad++'s backup folder is still at:\n" + backupFolder +
                               "\n\nNotepad++'s originals weren't deleted or edited either. Keep the copy until " +
                               "you've seen these notes arrive on another machine; after that it's yours to remove.",
                               "Bản sao an toàn của thư mục backup của Notepad++ vẫn nằm ở:\n" + backupFolder +
                               "\n\nBản gốc của Notepad++ cũng không bị xóa hay sửa gì cả. Bạn cứ giữ bản sao cho tới " +
                               "khi tận mắt thấy những ghi chú này sang được máy khác; sau đó thì nó là của bạn, gỡ " +
                               "lúc nào tùy bạn."));
            lines.Add(PanelWhere + " " + Pick(
                "The button below opens it right away.",
                "Nút bên dưới mở panel ngay tại đây."));
            return string.Join("\n\n", lines.ToArray());
        }

        public static string AdoptionResultTitle
        {
            get { return Pick("Adoption finished", "Đã nhận nuôi xong"); }
        }

        // ---- a conflict -----------------------------------------------------------

        public static string ConflictTitle(string title)
        {
            return Pick("Two versions of \"" + Safe(title) + "\"",
                        "Hai bản của \"" + Safe(title) + "\"");
        }

        public static string ConflictExplanation
        {
            get
            {
                return Pick(
                    "Two machines changed this note from the same starting point, and neither version " +
                    "contains the other. The plugin kept both whole rather than picking a winner by clock, " +
                    "because a machine with a wrong clock shouldn't get to decide whose text survives.\n\n" +
                    "Whichever way you choose, both versions go into the note's history first. This decision " +
                    "can be revisited; it isn't a shredder.",
                    "Hai máy đã sửa ghi chú này từ cùng một điểm xuất phát, và không bản nào chứa bản kia cả. " +
                    "Plugin giữ cả hai nguyên vẹn thay vì chọn bên thắng theo đồng hồ, vì một chiếc máy sai giờ " +
                    "không nên được quyền quyết định chữ của ai còn sống.\n\n" +
                    "Bạn chọn đường nào đi nữa, cả hai bản cũng vào lịch sử của ghi chú trước. Quyết định này xem " +
                    "lại được; nó không phải máy hủy giấy.");
            }
        }

        public static string ConflictMine(string machine, string timeUtc, string text)
        {
            return Pick("On this machine — " + Machine(machine) + "\n" + FormatTimeUtc(timeUtc) + " · " + TextSize(text),
                        "Trên máy này — " + Machine(machine) + "\n" + FormatTimeUtc(timeUtc) + " · " + TextSize(text));
        }

        public static string ConflictTheirs(string machine, string timeUtc, string text, bool isDelete)
        {
            if (isDelete)
                return Pick("Deleted on " + Machine(machine) + "\n" + FormatTimeUtc(timeUtc),
                            "Đã bị xóa trên " + Machine(machine) + "\n" + FormatTimeUtc(timeUtc));
            return Pick("From " + Machine(machine) + "\n" + FormatTimeUtc(timeUtc) + " · " + TextSize(text),
                        "Từ " + Machine(machine) + "\n" + FormatTimeUtc(timeUtc) + " · " + TextSize(text));
        }

        public static string ConflictVersionLabel(int index, int total, string machine, string timeUtc, bool isDelete)
        {
            string head = Pick("Version " + (index + 1) + " of " + total + " — ",
                               "Bản " + (index + 1) + " trên " + total + " — ");
            return head + Machine(machine) + ", " + FormatTimeUtc(timeUtc) +
                   (isDelete ? Pick("  (a deletion)", "  (một lần xóa)") : "");
        }

        public static string ConflictChooseVersion
        {
            get
            {
                return Pick("More than one version arrived. Choose which one you're looking at:",
                            "Có hơn một bản đã tới. Bạn chọn bản mình đang xem nhé:");
            }
        }

        /// <summary>
        /// A deletion shown as an empty box reads as "the other machine
        /// emptied my note", which invites exactly the wrong choice. So the
        /// box says what it is.
        /// </summary>
        public static string ConflictDeleteBody(string machine, string timeUtc)
        {
            return Pick(
                "[This version is a deletion marker, not empty text.]\r\n\r\n" +
                "Somebody deleted this note on " + Machine(machine) + " at " + FormatTimeUtc(timeUtc) +
                ", while this machine was still editing it. There's no text to show because a deletion " +
                "carries none.\r\n\r\n" +
                "Keeping this side deletes the note everywhere, and even then the panel can bring it back. " +
                "Keeping this machine's side keeps the note alive, with the text on the left.",
                "[Bản này là một dấu xóa, không phải văn bản rỗng.]\r\n\r\n" +
                "Ai đó đã xóa ghi chú này trên " + Machine(machine) + " lúc " + FormatTimeUtc(timeUtc) +
                ", trong khi máy này vẫn đang sửa nó. Không có chữ nào để hiện, vì một lần xóa không mang " +
                "theo chữ.\r\n\r\n" +
                "Giữ phía này là xóa ghi chú khỏi mọi nơi, mà ngay cả khi đó panel vẫn đưa nó về được. Giữ phía " +
                "máy này là giữ ghi chú còn sống, với đoạn chữ bên trái.");
        }

        public static string ConflictMineEmpty
        {
            get
            {
                return Pick("[This machine's copy is empty.]", "[Bản trên máy này đang trống.]");
            }
        }

        public static string ButtonKeepMine { get { return Pick("Keep this machine's", "Giữ bản máy này"); } }
        public static string ButtonKeepTheirs { get { return Pick("Keep the other one", "Giữ bản kia"); } }
        public static string ButtonKeepTheirsDelete { get { return Pick("Accept the deletion", "Chấp nhận lần xóa"); } }
        public static string ButtonKeepBoth { get { return Pick("Keep both, as two notes", "Giữ cả hai thành hai ghi chú"); } }
        public static string ButtonConflictLater { get { return Pick("Decide later", "Để sau hãy quyết"); } }

        public static string ConflictLaterNote
        {
            get
            {
                return Pick("Deciding later costs nothing: both versions stay kept, and the note stays in " +
                            "the panel's Conflict filter until you come back to it.",
                            "Để sau chẳng tốn gì cả: cả hai bản vẫn được giữ, và ghi chú vẫn nằm trong bộ lọc Xung " +
                            "đột của panel cho tới khi bạn quay lại với nó.");
            }
        }

        // ---- the dangerous questions ------------------------------------------------

        public static string DeleteTitle
        {
            get { return Pick("Delete from every machine?", "Xóa khỏi mọi máy chứ?"); }
        }

        public static string DeleteQuestion(string title)
        {
            return Pick(
                "Delete \"" + Safe(title) + "\" from every machine that syncs this account?\n\n" +
                "The deletion travels like an edit does, so a machine that's switched off today will apply " +
                "it whenever it next syncs. The text itself isn't destroyed: the note stays in the panel " +
                "under \"Deleted, still recoverable\", and restoring it brings it back everywhere with the " +
                "words it has now.\n\n" +
                "If you only want this machine to stop syncing it, cancel and use \"Stop syncing this note\" " +
                "instead. That leaves everyone else alone.",
                "Xóa \"" + Safe(title) + "\" khỏi mọi máy đang đồng bộ tài khoản này chứ?\n\n" +
                "Lần xóa đi đường như một lần sửa, nên một máy hôm nay đang tắt sẽ áp nó vào bất cứ lúc nào nó " +
                "đồng bộ lần tới. Chính đoạn chữ thì không bị hủy: ghi chú vẫn nằm trong panel ở mục \"Đã xóa, " +
                "còn khôi phục được\", và khôi phục nó sẽ đưa nó về mọi nơi với đúng những chữ nó đang có.\n\n" +
                "Nếu bạn chỉ muốn máy này thôi đồng bộ nó, bạn hủy rồi dùng \"Thôi đồng bộ ghi chú này\" nhé. " +
                "Đường đó để yên mọi máy khác.");
        }

        public static string ButtonDeleteEverywhere { get { return Pick("Delete everywhere", "Xóa khỏi mọi máy"); } }
        public static string ButtonKeepNote { get { return Pick("Keep the note", "Giữ ghi chú lại"); } }

        public static string AllowBlockedTitle
        {
            get { return Pick("Let this note past the secret guard?", "Cho ghi chú này qua chốt chặn bí mật chứ?"); }
        }

        public static string AllowBlockedQuestion(string title, string reasonCode)
        {
            return Pick(
                "\"" + Safe(title) + "\" contains " + JoinPatterns(SplitCodes(reasonCode)) +
                ", which is why it hasn't left this machine.\n\n" +
                "Letting it through uploads the note, secret and all, into the hidden folder of your own " +
                "Google Drive, and from there onto every machine that syncs this account. The hidden folder " +
                "is private to your account and no other application can read it, but private isn't the same " +
                "as a password manager, and a note is a bad place for a live credential to retire.\n\n" +
                "The guard recognises shapes rather than secrets, so false alarms are real: example keys in " +
                "documentation and revoked tokens look exactly like live ones. It also misses things — a " +
                "password somebody invented and typed alone on a line matches nothing at all. If this one " +
                "is a false alarm, let it through. If it isn't, editing the secret out first is the better " +
                "afternoon.\n\n" +
                "The exception covers this note alone. Everything else still gets checked.",
                "\"" + Safe(title) + "\" có " + JoinPatterns(SplitCodes(reasonCode)) +
                ", và đó là lý do nó chưa rời máy này.\n\n" +
                "Cho nó qua là tải ghi chú lên, bí mật và tất cả, vào vùng ẩn trong Drive của chính bạn, rồi từ " +
                "đó sang mọi máy đang đồng bộ tài khoản này. Vùng ẩn là riêng của tài khoản bạn và không ứng dụng " +
                "nào khác đọc được nó, nhưng riêng tư không phải là trình quản lý mật khẩu, và một ghi chú là chỗ " +
                "nghỉ hưu tồi cho một thông tin đăng nhập còn sống.\n\n" +
                "Chốt chặn nhận diện hình dáng chứ không nhận diện bí mật, nên báo động nhầm là có thật: khóa ví " +
                "dụ trong tài liệu và token đã thu hồi trông giống hệt đồ thật. Nó cũng bỏ sót — một mật khẩu ai " +
                "đó tự nghĩ ra rồi gõ một mình trên một dòng thì chẳng khớp mẫu nào cả. Nếu lần này là báo động " +
                "nhầm, bạn cho nó qua nhé. Nếu không phải nhầm, sửa bỏ phần bí mật trước là một buổi chiều hay " +
                "hơn.\n\n" +
                "Ngoại lệ chỉ phủ riêng ghi chú này. Mọi thứ khác vẫn được kiểm tra.");
        }

        public static string ButtonAllowBlocked { get { return Pick("Upload it anyway", "Cứ tải nó lên"); } }
        public static string ButtonKeepBlocked { get { return Pick("Keep it on this machine", "Giữ nó trên máy này"); } }

        public static string ExcludeTitle
        {
            get { return Pick("Stop syncing this note?", "Thôi đồng bộ ghi chú này chứ?"); }
        }

        public static string ExcludeQuestion(string title)
        {
            return Pick(
                "Stop syncing \"" + Safe(title) + "\" on this machine?\n\n" +
                "The note stays here exactly as it is, and this machine stops sending its changes up and " +
                "stops taking anyone else's. Whatever version already reached Drive stays there, and your " +
                "other machines keep it — excluding isn't deleting, and it isn't a way to take a secret " +
                "back out of Drive.\n\n" +
                "You can undo this from the panel, or with Sync this tab. The note then rejoins through " +
                "the ordinary comparison, so a disagreement with another machine becomes a conflict to " +
                "choose from, never an overwrite.",
                "Thôi đồng bộ \"" + Safe(title) + "\" trên máy này chứ?\n\n" +
                "Ghi chú nằm nguyên ở đây, và máy này thôi gửi thay đổi của nó lên, cũng thôi nhận thay đổi của " +
                "bất kỳ ai khác. Phiên bản nào đã tới Drive thì vẫn ở đó, các máy khác của bạn vẫn giữ nó — loại " +
                "trừ không phải là xóa, và nó cũng không phải cách lấy một bí mật ra khỏi Drive.\n\n" +
                "Bạn gỡ được việc này từ panel, hoặc bằng lệnh Đồng bộ tab này. Ghi chú khi đó trở lại qua " +
                "đúng phép so sánh thường, nên nếu nó lệch với máy khác thì thành xung đột để bạn chọn, " +
                "không bao giờ thành một lần ghi đè.");
        }

        public static string ButtonExclude { get { return Pick("Stop syncing it", "Thôi đồng bộ nó"); } }
        public static string ButtonKeepSyncing { get { return Pick("Keep syncing", "Cứ đồng bộ tiếp"); } }

        // ---- the halt -----------------------------------------------------------------

        public static string HaltTitle
        {
            get { return Pick("Syncing has stopped, and it needs you", "Đồng bộ đã dừng, và nó cần bạn"); }
        }

        public static string HaltShrinkExplanation(string accountEmail, int localNotes, int remoteRevisions,
            int knownRevisions, string lastSyncText)
        {
            string account = string.IsNullOrEmpty(accountEmail)
                ? Pick("the account this machine is signed in to", "tài khoản máy này đang đăng nhập")
                : accountEmail;
            string opening = remoteRevisions == 0
                ? Pick("The hidden folder in " + account + "'s Drive is empty. Not quiet, not partly " +
                       "listed — empty, in a full listing that completed properly.",
                       "Vùng ẩn trong Drive của " + account + " đang trống. Không phải yên ắng, không phải liệt " +
                       "kê dở dang — trống trơn, trong một lượt liệt kê đầy đủ đã xong tử tế.")
                : Pick("The hidden folder in " + account + "'s Drive has shrunk far more than ordinary use " +
                       "explains, in a full listing that completed properly.",
                       "Vùng ẩn trong Drive của " + account + " đã tụt đi nhiều hơn hẳn những gì việc dùng bình " +
                       "thường giải thích được, trong một lượt liệt kê đầy đủ đã xong tử tế.");
            return opening + "\n\n" +
                Pick("• Notes on this machine: " + localNotes + "\n" +
                     "• Revisions Drive lists now: " + remoteRevisions + "\n" +
                     "• Revisions this machine knew from the last sync: " + knownRevisions + "\n" +
                     "• Last completed sync: " + (string.IsNullOrEmpty(lastSyncText) ? NeverTime : lastSyncText) + "\n\n" +
                     "Sync software that treats an empty folder as \"the user deleted everything\" is sync " +
                     "software that deletes everything, so this plugin stopped in both directions instead. " +
                     "Nothing has been deleted here, nothing has been uploaded there, and both copies will " +
                     "sit exactly as they are for as long as you need.\n\n" +
                     "The usual causes, in the order they actually happen: this machine signed in to a " +
                     "different Google account, the application ID changed and opened a different hidden " +
                     "folder, somebody cleared the app's data in Drive's settings, or an administrator did " +
                     "something to the account. Only the last two mean the folder really is empty.",
                     "• Ghi chú trên máy này: " + localNotes + "\n" +
                     "• Phiên bản Drive liệt kê lúc này: " + remoteRevisions + "\n" +
                     "• Phiên bản máy này đã biết từ lượt đồng bộ trước: " + knownRevisions + "\n" +
                     "• Lượt đồng bộ hoàn thành gần nhất: " +
                     (string.IsNullOrEmpty(lastSyncText) ? NeverTime : lastSyncText) + "\n\n" +
                     "Phần mềm đồng bộ nào coi một thư mục trống là \"người dùng đã xóa mọi thứ\" thì chính nó là " +
                     "phần mềm xóa mọi thứ, nên plugin này dừng cả hai chiều thay vì làm vậy. Chưa có gì bị xóa ở " +
                     "đây, chưa có gì được tải lên ở đó, và cả hai bản sẽ nằm nguyên như vậy bao lâu bạn cần.\n\n" +
                     "Những nguyên nhân thường gặp, theo đúng thứ tự chúng thật sự xảy ra: máy này đăng nhập " +
                     "một tài khoản Google khác, mã định danh ứng dụng đã đổi và mở ra một vùng ẩn khác, ai đó " +
                     "đã xóa dữ liệu của ứng dụng trong cài đặt Drive, hoặc một quản trị viên đã làm gì đó với " +
                     "tài khoản. Chỉ hai nguyên nhân cuối mới có nghĩa là thư mục thật sự trống.");
        }

        public static string HaltAccountExplanation(string accountEmail, int localNotes, string lastSyncText)
        {
            return Pick(
                "This machine is signed in as " + (string.IsNullOrEmpty(accountEmail) ? "?" : accountEmail) +
                ", and that isn't the account its " + localNotes + " notes belong to.\n\n" +
                "Last completed sync: " + (string.IsNullOrEmpty(lastSyncText) ? NeverTime : lastSyncText) + ".\n\n" +
                "The plugin stopped rather than merge two accounts' notes and find out afterwards which " +
                "ones shouldn't have crossed over. Nothing has moved in either direction. Signing back in " +
                "to the original account is almost always the answer; if you really do mean to move these " +
                "notes to a new account, export them first and keep that folder, because a move you can " +
                "undo from a folder of plain text is a very different afternoon from one you can't.",
                "Máy này đang đăng nhập bằng " + (string.IsNullOrEmpty(accountEmail) ? "?" : accountEmail) +
                ", và đó không phải tài khoản mà " + localNotes + " ghi chú của nó thuộc về.\n\n" +
                "Lượt đồng bộ hoàn thành gần nhất: " +
                (string.IsNullOrEmpty(lastSyncText) ? NeverTime : lastSyncText) + ".\n\n" +
                "Plugin dừng lại thay vì trộn ghi chú của hai tài khoản rồi sau đó mới phát hiện ghi chú nào lẽ " +
                "ra không nên sang bên kia. Chưa có gì nhúc nhích theo chiều nào cả. Đăng nhập lại đúng tài khoản " +
                "gốc gần như luôn là câu trả lời; nếu bạn thật sự muốn chuyển những ghi chú này sang tài khoản " +
                "mới, bạn xuất chúng ra trước và giữ thư mục đó nhé, vì một lần chuyển nhà quay lui được từ một " +
                "thư mục văn bản thuần là một buổi chiều rất khác với lần không quay lui được.");
        }

        public static string HaltSignInButton
        {
            get { return Pick("Sign in again, probably to another account", "Đăng nhập lại, nhiều khả năng vào tài khoản khác"); }
        }
        public static string HaltSignInNote
        {
            get
            {
                return Pick("The safest first move, and the right one most of the time. An empty folder is " +
                            "usually the wrong account or a changed application ID, not a disaster.",
                            "Nước đi đầu tiên an toàn nhất, và phần lớn thời gian là nước đi đúng. Một thư mục " +
                            "trống thường là sai tài khoản hoặc mã định danh đã đổi, chứ không phải thảm họa.");
            }
        }
        public static string HaltPushAllButton
        {
            get { return Pick("The folder really is empty — send everything up again", "Thư mục trống thật — gửi toàn bộ lên lại"); }
        }
        public static string HaltPushAllNote
        {
            get
            {
                return Pick("Treats this machine as the surviving copy and rebuilds Drive from it. Right when " +
                            "the app's data really was cleared. Wrong, and hard to unpick, if you're simply in " +
                            "the wrong account — your notes would then exist in two accounts and drift apart.",
                            "Coi máy này là bản còn sống sót và dựng lại Drive từ nó. Đúng khi dữ liệu của ứng dụng " +
                            "thật sự đã bị xóa. Sai, và khó gỡ, nếu bạn chỉ đơn giản đang ở nhầm tài khoản — ghi chú " +
                            "của bạn khi đó sẽ tồn tại trong hai tài khoản rồi trôi xa nhau.");
            }
        }
        public static string HaltAcceptButton
        {
            get { return Pick("Trust the listing Drive just gave", "Tin danh sách Drive vừa đưa"); }
        }
        public static string HaltAcceptNote
        {
            get
            {
                return Pick("Accepts what's in Drive now as the truth and reconciles against it. Notes this " +
                            "machine remembers but Drive no longer lists go to the review list rather than being " +
                            "deleted, but you should still know why the folder shrank before choosing this.",
                            "Chấp nhận những gì đang có trên Drive là sự thật rồi đối chiếu theo nó. Ghi chú máy này " +
                            "còn nhớ mà Drive không còn liệt kê sẽ vào danh sách cần rà thay vì bị xóa, nhưng bạn vẫn " +
                            "nên biết vì sao thư mục tụt đi trước khi chọn đường này.");
            }
        }
        public static string HaltLaterNote
        {
            get
            {
                return Pick("Syncing stays stopped and both copies stay exactly as they are. You can keep " +
                            "writing; changes queue up here and the panel keeps the button where you can find it.",
                            "Đồng bộ cứ dừng như vậy và cả hai bản nằm nguyên. Bạn cứ viết tiếp thoải mái; thay đổi " +
                            "xếp hàng ở đây, còn panel giữ nút bấm ở chỗ bạn tìm thấy được.");
            }
        }

        // ---- exporting -------------------------------------------------------------------

        public static string ExportTitle
        {
            get { return Pick("Export every note", "Xuất toàn bộ ghi chú"); }
        }

        public static string ExportExplanation
        {
            get
            {
                return Pick(
                    "The export is a folder of plain text files, one per note, with nothing in them that " +
                    "needs this plugin to read. That's the point: an exit you can only use while the software " +
                    "still works isn't much of an exit.\n\n" +
                    "Choose where the folder should go. The plugin suggests a dated name inside your " +
                    "Documents, and you can change either half of that.",
                    "Bản xuất là một thư mục gồm những file văn bản thuần, mỗi ghi chú một file, không có gì trong " +
                    "đó cần plugin này mới đọc được. Đó chính là ý nghĩa của nó: một lối ra chỉ dùng được trong " +
                    "lúc phần mềm còn chạy thì chẳng phải lối ra mấy.\n\n" +
                    "Bạn chọn nơi thư mục sẽ nằm nhé. Plugin gợi ý một cái tên có ngày tháng trong thư mục " +
                    "Documents của bạn, và bạn đổi nửa nào cũng được.");
            }
        }

        public static string ExportFolderLabel { get { return Pick("Folder to create", "Thư mục sẽ tạo"); } }
        public static string ExportBrowse { get { return Pick("Choose a place...", "Chọn một nơi..."); } }
        public static string ExportBrowseDescription
        {
            get
            {
                return Pick("Choose the folder the export should go inside. The export gets a folder of its " +
                            "own in there, so nothing lands loose among your other files.",
                            "Bạn chọn thư mục sẽ chứa bản xuất nhé. Bản xuất có một thư mục riêng trong đó, nên " +
                            "không có gì rơi lỏng lẻo giữa những file khác của bạn.");
            }
        }
        public static string ButtonExportNow { get { return Pick("Export", "Xuất"); } }

        public static string ExportPathEmpty
        {
            get { return Pick("The folder box is empty, so there's nowhere to export to yet.",
                              "Ô thư mục đang trống, nên chưa có nơi nào để xuất tới cả."); }
        }

        public static string ExportPathInvalid(string path)
        {
            return Pick("\"" + path + "\" isn't a path Windows will accept. Choose a place with the button " +
                        "and the plugin will fill this in for you.",
                        "\"" + path + "\" không phải đường dẫn Windows chịu nhận. Bạn chọn một nơi bằng nút bấm " +
                        "nhé, plugin sẽ điền ô này hộ bạn.");
        }

        public static string ExportFolderExists(string path, int entries)
        {
            return Pick(
                "\"" + path + "\" already exists and holds " + entries +
                (entries == 1 ? " item" : " items") + ".\n\n" +
                "Exporting into it will write note files alongside what's there, and a file with the same " +
                "name as a note could be replaced. A fresh folder is the calmer choice, and the suggested " +
                "name is dated for exactly this reason.",
                "\"" + path + "\" đã tồn tại và đang giữ " + entries + " mục.\n\n" +
                "Xuất vào đó là ghi file ghi chú cạnh những thứ đang có, và một file trùng tên với một ghi chú " +
                "có thể bị thay thế. Một thư mục mới là lựa chọn yên tâm hơn, và cái tên gợi ý có ngày tháng " +
                "chính là vì lý do này.");
        }

        public static string ButtonExportAnyway { get { return Pick("Export into it anyway", "Cứ xuất vào đó"); } }
        public static string ButtonPickAnother { get { return Pick("Pick another folder", "Chọn thư mục khác"); } }

        public static string ExportDoneTitle
        {
            get { return Pick("Export finished", "Đã xuất xong"); }
        }

        public static string ExportDone(string folder, int notes)
        {
            return Pick(
                notes + (notes == 1 ? " note is" : " notes are") + " in:\n" + folder + "\n\n" +
                "Plain text in notes/, one file per note, readable by anything that reads text. Deleted " +
                "notes are in trash/ and aren't in that count, each note's history and any unresolved " +
                "conflict copies came along too, and README.txt lists what is what — because an export " +
                "that quietly leaves things out is a backup that lies about its coverage. Notes the secret " +
                "guard held back are included as well, so treat the folder accordingly: if a note held a " +
                "secret, so does its file now.",
                notes + " ghi chú đang nằm trong:\n" + folder + "\n\n" +
                "Văn bản thuần trong notes/, mỗi ghi chú một file, thứ gì đọc được chữ thì đọc được chúng. Ghi " +
                "chú đã xóa nằm trong trash/ và không tính vào con số trên, lịch sử của từng ghi chú cùng những " +
                "bản xung đột chưa phân định cũng đi theo, còn README.txt liệt kê cái nào là cái nào — vì một bản " +
                "xuất lặng lẽ bỏ sót vài thứ là một bản sao lưu nói dối về phạm vi của nó. Ghi chú bị chốt chặn " +
                "bí mật giữ lại cũng có trong đó, nên bạn đối xử với thư mục cho tương xứng nhé: ghi chú nào có bí " +
                "mật thì giờ file của nó cũng có.");
        }

        public static string ButtonOpenFolder { get { return Pick("Open the folder", "Mở thư mục"); } }

        public static string OpenFolderFailed(string folder)
        {
            return Pick("Windows wouldn't open \"" + folder + "\" for the plugin. The export itself is fine; " +
                        "paste that path into Explorer and you'll be looking at it.",
                        "Windows không chịu mở \"" + folder + "\" hộ plugin. Chính bản xuất thì ổn; bạn dán " +
                        "đường dẫn đó vào Explorer là thấy nó ngay.");
        }
    }
}
