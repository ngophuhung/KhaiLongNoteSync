using System.Collections.Generic;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The text behind "copy this row's status" and "copy the panel
    /// summary": what a person pastes into a bug report or a question.
    ///
    /// Status only, never note content. A row held back by the secret guard
    /// is exactly the row somebody copies to ask about, and the copy must
    /// not carry the secret out with it; the reason names the pattern that
    /// matched, not the text that matched it. The title is included because
    /// a status with no name attached helps nobody, and the title is what
    /// the panel already shows.
    ///
    /// Pure assembly from primitives the panel supplies, so the format is
    /// testable without Notepad++ and the wording stays in one place.
    /// </summary>
    public static class StatusCopy
    {
        public static string Row(bool vietnamese, string title, string state,
            string lastMachine, string lastTime, string reason)
        {
            var lines = new List<string>();
            lines.Add((vietnamese ? "Ghi chú: " : "Note: ") + Or(title, vietnamese));
            lines.Add((vietnamese ? "Trạng thái: " : "Status: ") + Or(state, vietnamese));
            lines.Add((vietnamese ? "Máy sửa cuối: " : "Last edited on: ") + Or(lastMachine, vietnamese));
            lines.Add((vietnamese ? "Thời gian sửa cuối: " : "Last edited: ") + Or(lastTime, vietnamese));
            if (!string.IsNullOrWhiteSpace(reason))
                lines.Add((vietnamese ? "Lý do: " : "Reason: ") + reason.Trim());
            return string.Join("\n", lines.ToArray());
        }

        public static string Summary(bool vietnamese, string account, string machine,
            int notes, int synced, int waiting, int heldBack, string lastSync,
            int driveRevisions)
        {
            var lines = new List<string>();
            lines.Add("KhaiLongNoteSync");
            lines.Add((vietnamese ? "Tài khoản: " : "Account: ") +
                      (string.IsNullOrWhiteSpace(account)
                          ? (vietnamese ? "chưa đăng nhập" : "not signed in")
                          : account.Trim()));
            lines.Add((vietnamese ? "Máy này: " : "This machine: ") + Or(machine, vietnamese));
            lines.Add(vietnamese
                ? "Ghi chú trên máy này: " + notes + ", trong đó " + synced +
                  " đã đồng bộ, " + waiting + " chờ đồng bộ, " + heldBack +
                  " bị chốt chặn bí mật giữ lại."
                : "Notes on this machine: " + notes + ", of which " + synced +
                  " synced, " + waiting + " waiting to sync, " + heldBack +
                  " held back by the secret guard.");
            lines.Add((vietnamese ? "Đồng bộ lần cuối: " : "Last sync: ") + Or(lastSync, vietnamese));
            lines.Add(vietnamese
                ? "Trên Drive: " + driveRevisions +
                  " phiên bản (một ghi chú sửa nhiều lần có nhiều phiên bản, nên số này khác số ghi chú)."
                : "On Drive: " + driveRevisions +
                  " revisions (a note edited many times has many revisions, so this differs from the note count).");
            if (heldBack > 0)
                lines.Add(vietnamese
                    ? "Chênh lệch giữa hai máy bằng đúng " + heldBack +
                      " ghi chú bị chốt chặn giữ lại ở máy này là đúng thiết kế: chúng ở lại máy này."
                    : "A gap between machines equal to the " + heldBack +
                      " held back here is by design: those notes stay on this machine.");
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
