using System.Collections.Generic;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The About box, assembled from what is actually running: version from
    /// the assembly, the architecture of the loaded DLL, the account this
    /// machine is signed in as, and the name this machine calls itself.
    /// The version is the first thing in it, because "which version are
    /// you on" is the first question every bug report gets asked, and an
    /// About box that cannot answer it is decoration.
    ///
    /// Pure assembly so the format is testable; the dialog only shows it
    /// and carries the two links.
    /// </summary>
    public static class AboutText
    {
        public const string HomePage = "https://notesync.khailongapp.com/";
        public const string ReleasesPage =
            "https://github.com/ngophuhung/KhaiLongNoteSync/releases";

        public static string Build(bool vietnamese, string version, string architecture,
            bool signedIn, string email, string machine)
        {
            var lines = new List<string>();
            lines.Add(vietnamese
                ? "KhaiLongNoteSync — tab ghi chú chưa lưu đi theo bạn giữa các máy."
                : "KhaiLongNoteSync — unsaved note tabs that follow you between machines.");
            lines.Add("");
            lines.Add((vietnamese ? "Phiên bản: " : "Version: ") + Or(version, vietnamese) +
                      (string.IsNullOrWhiteSpace(architecture) ? "" : " (" + architecture.Trim() + ")"));
            lines.Add(signedIn
                ? (vietnamese ? "Đang đăng nhập bằng " : "Signed in as ") +
                  Or(email, vietnamese) + "."
                : (vietnamese ? "Chưa có ai đăng nhập trên máy này."
                              : "Nobody is signed in on this machine."));
            lines.Add((vietnamese ? "Máy này tự xưng là " : "This machine calls itself ") +
                      Or(machine, vietnamese) + ".");
            lines.Add("");
            lines.Add(vietnamese
                ? "Khi đã đăng nhập, tab ghi chú mới có chữ sẽ thành ghi chú đồng bộ trong vùng ẩn của " +
                  "plugin trên Drive; tab đã mở sẵn lúc khởi động không bao giờ bị nhận nuôi âm thầm và " +
                  "chờ hộp thoại nhận nuôi. Xung đột giữ cả hai bản, đóng tab không xóa gì cả, và panel " +
                  "đồng bộ hiện mọi ghi chú cùng mọi việc cần một con người quyết."
                : "Signed in, a new note tab with text becomes a synced note in the plugin's hidden " +
                  "Drive folder; tabs already open at startup are never adopted quietly and wait for " +
                  "the adoption dialog. Conflicts keep both versions, closing a tab deletes nothing, " +
                  "and the sync panel shows every note and everything that needs a person.");
            lines.Add("");
            lines.Add(vietnamese
                ? "Nhật ký chẩn đoán chi tiết tắt mặc định. Khi bạn bật, nó ghi metadata và kết quả đồng " +
                  "bộ, không bao giờ ghi nội dung ghi chú. Nhật ký nằm trong thư mục cấu hình plugin, mục " +
                  "KhaiLongNoteSync\\logs. Trước khi chia sẻ, hãy dùng \"Xuất nhật ký đã che đường dẫn\"."
                : "The detailed diagnostic log is off by default. When you turn it on it records " +
                  "metadata and sync outcomes, never note text. Logs live in the plugin config folder, " +
                  "under KhaiLongNoteSync\\logs. Before sharing one, use \"Export the log with " +
                  "paths hidden\".");
            lines.Add("");
            lines.Add((vietnamese ? "Trang chủ: " : "Home page: ") + HomePage);
            lines.Add((vietnamese ? "Bản phát hành: " : "Releases: ") + ReleasesPage);
            return string.Join("\n", lines.ToArray());
        }

        private static string Or(string value, bool vietnamese)
        {
            return string.IsNullOrWhiteSpace(value)
                ? (vietnamese ? "không rõ" : "unknown")
                : value.Trim();
        }
    }
}
