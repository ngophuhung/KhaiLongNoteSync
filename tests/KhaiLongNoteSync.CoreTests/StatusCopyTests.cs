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

            T.Test("copy: the panel summary separates this machine's notes from Drive revisions", delegate
            {
                // The 2026-12-22 confusion: 149 notes on one machine, 40 on
                // the other, and a "this machine remembers N" that read like
                // a second note count. The summary now splits this machine's
                // notes by real state and explains the Drive number.
                string text = StatusCopy.Summary(true, "someone@example.com",
                    "OFFICE-PC", 149, 39, 109, 1, "22/12/2026 14:56 (vừa xong)", 40);
                T.Equal("KhaiLongNoteSync\n" +
                        "Tài khoản: someone@example.com\n" +
                        "Máy này: OFFICE-PC\n" +
                        "Ghi chú trên máy này: 149, trong đó 39 đã đồng bộ, 109 chờ đồng bộ, " +
                        "1 bị chốt chặn bí mật giữ lại.\n" +
                        "Đồng bộ lần cuối: 22/12/2026 14:56 (vừa xong)\n" +
                        "Trên Drive: 40 phiên bản (một ghi chú sửa nhiều lần có nhiều phiên bản, " +
                        "nên số này khác số ghi chú).\n" +
                        "Chênh lệch giữa hai máy bằng đúng 1 ghi chú bị chốt chặn giữ lại ở máy này " +
                        "là đúng thiết kế: chúng ở lại máy này.",
                    text, "vi summary");
                T.True(text.IndexOf("máy này nhớ") < 0, "no remembers count in the summary");

                string en = StatusCopy.Summary(false, "someone@example.com",
                    "OFFICE-PC", 40, 39, 0, 1, "2026-12-22 14:56 (just now)", 40);
                T.True(en.IndexOf("Notes on this machine: 40, of which 39 synced, " +
                    "0 waiting to sync, 1 held back by the secret guard.") >= 0, "en split counts");
                T.True(en.IndexOf("On Drive: 40 revisions") >= 0, "en drive revisions named");
                T.True(en.IndexOf("remembers") < 0, "no remembers count in english either");

                string signedOut = StatusCopy.Summary(false, null, "OFFICE-PC",
                    3, 0, 3, 0, null, 0);
                T.True(signedOut.IndexOf("Account: not signed in") >= 0, "signed-out account");
                T.True(signedOut.IndexOf("Last sync: unknown") >= 0, "unknown last sync said plainly");
                T.True(signedOut.IndexOf("gap between machines") < 0,
                    "no held-back gap line when nothing is held back");
            });
        }
    }
}
