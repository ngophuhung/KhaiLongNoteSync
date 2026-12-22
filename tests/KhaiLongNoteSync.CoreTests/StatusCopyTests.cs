using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The copied status text, for the two rows somebody actually copies:
    /// one synced, one held back by the secret guard. The blocked case is
    /// the one that matters — the reason names the pattern, and no note
    /// content rides along.
    /// </summary>
    public static class StatusCopyTests
    {
        public static void Register()
        {
            T.Test("copy: a synced row copies title, state, machine and time", delegate
            {
                string text = StatusCopy.Row(true, "Họp thứ hai", "Đã đồng bộ",
                    "OFFICE-PC", "22/12/2026 14:24 (vừa xong)", null);
                T.Equal("Ghi chú: Họp thứ hai\n" +
                        "Trạng thái: Đã đồng bộ\n" +
                        "Máy sửa cuối: OFFICE-PC\n" +
                        "Thời gian sửa cuối: 22/12/2026 14:24 (vừa xong)",
                    text, "vi synced row");

                string en = StatusCopy.Row(false, "Monday meeting", "Synced",
                    "OFFICE-PC", "2026-12-22 14:24 (just now)", null);
                T.True(en.StartsWith("Note: Monday meeting\nStatus: Synced"),
                    "en synced row");
            });

            T.Test("copy: a held-back row copies the reason, never the content", delegate
            {
                string text = StatusCopy.Row(true, "Ghi chú chưa có tiêu đề",
                    "Bị chốt chặn bí mật giữ lại (khóa riêng)",
                    "OFFICE-PC", "22/12/2026 14:20",
                    "Bị chốt chặn bí mật giữ lại (khóa riêng)");
                T.True(text.IndexOf("Lý do: Bị chốt chặn bí mật giữ lại (khóa riêng)") >= 0,
                    "reason line present");
                T.True(text.IndexOf("BEGIN") < 0, "no note content in the copy");
            });

            T.Test("copy: the panel summary carries account, machine and counts", delegate
            {
                string text = StatusCopy.Summary(true, "someone@example.com",
                    "OFFICE-PC", 40, 1, "22/12/2026 14:24 (vừa xong)", 39, 39);
                T.Equal("KhaiLongNoteSync\n" +
                        "Tài khoản: someone@example.com\n" +
                        "Máy này: OFFICE-PC\n" +
                        "Số ghi chú: 40\n" +
                        "Bị chốt chặn bí mật giữ lại: 1\n" +
                        "Đồng bộ lần cuối: 22/12/2026 14:24 (vừa xong)\n" +
                        "Drive liệt kê 39 phiên bản; máy này nhớ 39.",
                    text, "vi summary");

                string signedOut = StatusCopy.Summary(false, null, "OFFICE-PC",
                    3, 0, null, 0, 0);
                T.True(signedOut.IndexOf("Account: not signed in") >= 0, "signed-out account");
                T.True(signedOut.IndexOf("Last sync: unknown") >= 0, "unknown last sync said plainly");
            });
        }
    }
}
