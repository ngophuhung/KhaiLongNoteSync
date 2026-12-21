namespace KhaiLongNoteSync.Spike
{
    /// <summary>
    /// Every user-facing string of the spike lives here, so an English set can
    /// be added later without hunting through the logic. Log event names and
    /// keys are deliberately NOT here: they are a machine-readable format and
    /// must stay stable across languages.
    /// </summary>
    internal static class Strings
    {
        public const string PluginName = "KhaiLongNoteSync";

        // Menu items, in menu order. Notepad++ truncates a FuncItem name at
        // 63 UTF-16 characters, so keep these short.
        public const string MenuMarker = "Đánh dấu mốc test...";
        public const string MenuSnapshot = "Chụp trạng thái tab và session ngay";
        public const string MenuToggleLogging = "Bật/tắt ghi nhật ký";
        public const string MenuNewTestTab = "Tạo tab thử trống, đặt UTF-8 không BOM";
        public const string MenuCreateTestFile = "Tạo và mở file thử của spike";
        public const string MenuSaveTestFile = "Lưu file thử bằng NPPM_SAVEFILE";
        public const string MenuOpenLogFolder = "Mở thư mục nhật ký";
        public const string MenuExportRedacted = "Xuất nhật ký đã che đường dẫn";
        public const string MenuAbout = "Về bản spike này";
        public const string MenuSeparator = "---";

        public const string MarkerTitle = "Đánh dấu mốc test";
        public const string MarkerPrompt = "Nhãn mốc (sẽ ghi vào nhật ký):";
        public const string MarkerOk = "Ghi mốc";
        public const string MarkerCancel = "Hủy";
        public const string MarkerDefaultPrefix = "mốc ";

        public const string Caption = "KhaiLongNoteSync (spike ghi nhật ký)";
        public const string LoggingOn = "Đã bật ghi nhật ký.";
        public const string LoggingOff = "Đã tắt ghi nhật ký. Plugin không ghi gì thêm cho tới khi bạn bật lại.";
        public const string SnapshotDone = "Đã chụp trạng thái tab và session vào nhật ký.";
        public const string MarkerDonePrefix = "Đã ghi mốc: ";
        public const string TestFileNotCreated =
            "Chưa có file thử trong phiên này.\n\n" +
            "Hãy bấm \"Tạo và mở file thử của spike\" trước, rồi mới dùng lệnh lưu này. " +
            "Lệnh lưu chỉ đụng đúng file thử đó, không bao giờ lưu tab của bạn.";
        public const string TestFileSavedPrefix = "Đã gọi NPPM_SAVEFILE cho file thử:\n";
        public const string TestFileOpenedPrefix = "Đã mở file thử của spike:\n";
        public const string TestTabCreated =
            "Đã tạo một tab thử trống và yêu cầu đặt UTF-8 không BOM cho riêng tab đó.\n" +
            "Encoding trước và sau đã ghi vào nhật ký.";
        public const string ExportDonePrefix = "Đã xuất nhật ký đã che đường dẫn:\n";
        public const string ExportNote =
            "\n\nMọi đường dẫn thành mã băm ngắn kèm đuôi file; tên tab \"new\" được giữ nguyên. " +
            "Hãy mở xem lại trước khi gửi đi đâu.";
        public const string ErrorPrefix = "Spike gặp lỗi (đã ghi vào nhật ký, Notepad++ không sao):\n";

        public const string AboutText =
            "KhaiLongNoteSync — bản spike chỉ ghi nhật ký.\n\n" +
            "Bản này không đồng bộ gì cả, không đăng nhập Google, không đọc nội dung tab, " +
            "không đọc session.xml hay file backup. Nó chỉ ghi metadata: thứ tự thông báo, " +
            "mã buffer, đường dẫn tab, encoding, và nhịp đổi của session.xml/backup.\n\n" +
            "Nó không tự sửa, lưu, đóng hay mở tab của bạn. Các lệnh thử trong menu chỉ đụng " +
            "tab thử và file thử của chính spike, và chỉ khi bạn tự bấm.\n\n" +
            "Nhật ký nằm trong thư mục cấu hình plugin, mục KhaiLongNoteSync\\spike-logs. " +
            "Trước khi chia sẻ, hãy dùng \"Xuất nhật ký đã che đường dẫn\".";

        public const string TestFileContent =
            "File thử của spike KhaiLongNoteSync.\n" +
            "Bạn sửa thoải mái để test; spike không đọc nội dung file này.\n" +
            "Tiếng Việt có dấu: đồng bộ ghi chú, đường dẫn, mốc test.\n";
    }
}
