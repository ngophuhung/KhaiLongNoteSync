namespace KhaiLongNoteSync.Spike
{
    /// <summary>The two interface languages the spike ships.</summary>
    internal enum UiLanguage
    {
        English,
        Vietnamese
    }

    /// <summary>What the user picked in the menu. Automatic is the default.</summary>
    internal enum LanguagePreference
    {
        Automatic,
        English,
        Vietnamese
    }

    /// <summary>
    /// One complete set of user-facing strings.
    ///
    /// Log event names and keys are deliberately NOT here: they are a
    /// machine-readable format and stay in stable English whatever language
    /// the menu is in, so logs from two machines still line up.
    /// </summary>
    internal sealed class StringSet
    {
        public string MenuMarker;
        public string MenuSnapshot;
        public string MenuToggleLogging;
        public string MenuNewTestTab;
        public string MenuCreateTestFile;
        public string MenuSaveTestFile;
        public string MenuOpenLogFolder;
        public string MenuExportRedacted;
        public string MenuAbout;

        public string MarkerTitle;
        public string MarkerPrompt;
        public string MarkerOk;
        public string MarkerCancel;
        public string MarkerDefaultPrefix;

        public string Caption;
        public string LoggingOn;
        public string LoggingOff;
        public string SnapshotDone;
        public string TestFileNotCreated;
        public string TestFileSavedPrefix;
        public string TestFileOpenedPrefix;
        public string TestTabCreated;
        public string ExportDonePrefix;
        public string ExportNote;
        public string ErrorPrefix;
        public string AboutText;
        public string TestFileContent;

        /// <summary>Shown in the language the user just picked, never the old one.</summary>
        public string LanguageChanged;
        public string LanguageAutomaticChosen;
        public string ExportDialogTitle;
        public string ExportFilter;
        public string ExportOpenFolder;
        public string ExportOpenFile;
        public string CloseButton;
    }

    /// <summary>
    /// The string set in force, plus the two sets themselves.
    ///
    /// English is the fallback everywhere. Vietnamese appears only when the
    /// user picks it, or when Notepad++ itself reports a Vietnamese interface
    /// through NPPM_GETNATIVELANGFILENAME. A public plugin must never greet a
    /// stranger in a language they may not read, with the way out written in
    /// that same language.
    /// </summary>
    internal static class Strings
    {
        public const string PluginName = "KhaiLongNoteSync";
        public const string MenuSeparator = "---";

        // The language items are bilingual on purpose and identical in both
        // sets. Someone who cannot read the current menu still has to be able
        // to find their way out of it, so each language names itself.
        public const string MenuLanguageAutomatic = "Language / Ngôn ngữ: Automatic";
        public const string MenuLanguageEnglish = "Language / Ngôn ngữ: English";
        public const string MenuLanguageVietnamese = "Language / Ngôn ngữ: Tiếng Việt";

        private static StringSet _current = English;

        public static UiLanguage CurrentLanguage { get; private set; }

        public static void Use(UiLanguage language)
        {
            CurrentLanguage = language;
            _current = language == UiLanguage.Vietnamese ? Vietnamese : English;
        }

        public static StringSet For(UiLanguage language)
        {
            return language == UiLanguage.Vietnamese ? Vietnamese : English;
        }

        public static string MenuMarker { get { return _current.MenuMarker; } }
        public static string MenuSnapshot { get { return _current.MenuSnapshot; } }
        public static string MenuToggleLogging { get { return _current.MenuToggleLogging; } }
        public static string MenuNewTestTab { get { return _current.MenuNewTestTab; } }
        public static string MenuCreateTestFile { get { return _current.MenuCreateTestFile; } }
        public static string MenuSaveTestFile { get { return _current.MenuSaveTestFile; } }
        public static string MenuOpenLogFolder { get { return _current.MenuOpenLogFolder; } }
        public static string MenuExportRedacted { get { return _current.MenuExportRedacted; } }
        public static string MenuAbout { get { return _current.MenuAbout; } }

        public static string MarkerTitle { get { return _current.MarkerTitle; } }
        public static string MarkerPrompt { get { return _current.MarkerPrompt; } }
        public static string MarkerOk { get { return _current.MarkerOk; } }
        public static string MarkerCancel { get { return _current.MarkerCancel; } }
        public static string MarkerDefaultPrefix { get { return _current.MarkerDefaultPrefix; } }

        public static string Caption { get { return _current.Caption; } }
        public static string LoggingOn { get { return _current.LoggingOn; } }
        public static string LoggingOff { get { return _current.LoggingOff; } }
        public static string SnapshotDone { get { return _current.SnapshotDone; } }
        public static string TestFileNotCreated { get { return _current.TestFileNotCreated; } }
        public static string TestFileSavedPrefix { get { return _current.TestFileSavedPrefix; } }
        public static string TestFileOpenedPrefix { get { return _current.TestFileOpenedPrefix; } }
        public static string TestTabCreated { get { return _current.TestTabCreated; } }
        public static string ExportDonePrefix { get { return _current.ExportDonePrefix; } }
        public static string ExportNote { get { return _current.ExportNote; } }
        public static string ErrorPrefix { get { return _current.ErrorPrefix; } }
        public static string AboutText { get { return _current.AboutText; } }
        public static string TestFileContent { get { return _current.TestFileContent; } }
        public static string ExportDialogTitle { get { return _current.ExportDialogTitle; } }
        public static string ExportFilter { get { return _current.ExportFilter; } }
        public static string ExportOpenFolder { get { return _current.ExportOpenFolder; } }
        public static string ExportOpenFile { get { return _current.ExportOpenFile; } }
        public static string CloseButton { get { return _current.CloseButton; } }

        // Notepad++ truncates a FuncItem name at 63 UTF-16 characters, so the
        // menu labels stay short in both languages.
        private static readonly StringSet English = new StringSet
        {
            MenuMarker = "Add a test marker...",
            MenuSnapshot = "Log tab and session state now",
            MenuToggleLogging = "Turn logging on or off",
            MenuNewTestTab = "New empty test tab, set UTF-8 without BOM",
            MenuCreateTestFile = "Create and open the spike test file",
            MenuSaveTestFile = "Save the test file with NPPM_SAVEFILE",
            MenuOpenLogFolder = "Open the log folder",
            MenuExportRedacted = "Export the log with paths hidden",
            MenuAbout = "About this spike",

            MarkerTitle = "Add a test marker",
            MarkerPrompt = "Marker label (written to the log):",
            MarkerOk = "Add marker",
            MarkerCancel = "Cancel",
            MarkerDefaultPrefix = "marker ",

            Caption = "KhaiLongNoteSync (logging spike)",
            LoggingOn = "Logging is on.",
            LoggingOff = "Logging is off. The plugin won't write anything else until you turn it back on.",
            SnapshotDone = "Tab and session state written to the log.",
            TestFileNotCreated =
                "There is no test file in this session yet.\n\n" +
                "Choose \"Create and open the spike test file\" first, then use this save command. " +
                "The save command only ever touches that test file; it never saves one of your tabs.",
            TestFileSavedPrefix = "Called NPPM_SAVEFILE for the test file:\n",
            TestFileOpenedPrefix = "Opened the spike test file:\n",
            TestTabCreated =
                "Created an empty test tab and asked for UTF-8 without BOM on that tab alone.\n" +
                "The encoding before and after is in the log.",
            ExportDonePrefix = "Exported the log with paths hidden:\n",
            ExportNote =
                "\n\nEvery path became a short hash plus its file extension; \"new\" tab names stay as they are. " +
                "Open it and have a look before you send it anywhere.",
            ErrorPrefix = "The spike hit an error (it's in the log, and Notepad++ is fine):\n",

            AboutText =
                "KhaiLongNoteSync — a logging-only spike.\n\n" +
                "This build doesn't sync anything yet, doesn't read tab text, " +
                "and doesn't read session.xml or any backup file. The Google commands in the menu can " +
                "sign you in and list the plugin's hidden Drive folder to count what's in it; that check " +
                "only reads, and no note is uploaded. The logging side records metadata only: the order of " +
                "notifications, buffer ids, tab paths, encodings, and how often session.xml and the backup folder change.\n\n" +
                "It never edits, saves, closes or opens one of your tabs. The test commands in the menu touch " +
                "only the spike's own test tab and test file, and only when you click them.\n\n" +
                "Logs live in the plugin config folder, under KhaiLongNoteSync\\spike-logs. " +
                "Before sharing one, use \"Export the log with paths hidden\".",

            TestFileContent =
                "KhaiLongNoteSync spike test file.\n" +
                "Edit it freely while testing; the spike never reads this file's contents.\n" +
                "Some accented text to work with: đồng bộ ghi chú, đường dẫn, mốc test.\n",

            LanguageChanged =
                "The plugin will use English.\n\n" +
                "Dialogs switch straight away. The menu itself was built when Notepad++ loaded the plugin, " +
                "so its labels change the next time you start Notepad++.",
            LanguageAutomaticChosen =
                "The plugin will follow the Notepad++ interface language: Vietnamese when Notepad++ is in " +
                "Vietnamese, English in every other case.\n\n" +
                "Dialogs switch straight away. The menu itself was built when Notepad++ loaded the plugin, " +
                "so its labels change the next time you start Notepad++.",
            ExportDialogTitle = "Save the log with paths hidden",
            ExportFilter = "Log files (*.log)|*.log|Text files (*.txt)|*.txt|All files (*.*)|*.*",
            ExportOpenFolder = "Open folder",
            ExportOpenFile = "Open file",
            CloseButton = "Close"
        };

        private static readonly StringSet Vietnamese = new StringSet
        {
            MenuMarker = "Đánh dấu mốc test...",
            MenuSnapshot = "Chụp trạng thái tab và session ngay",
            MenuToggleLogging = "Bật/tắt ghi nhật ký",
            MenuNewTestTab = "Tạo tab thử trống, đặt UTF-8 không BOM",
            MenuCreateTestFile = "Tạo và mở file thử của spike",
            MenuSaveTestFile = "Lưu file thử bằng NPPM_SAVEFILE",
            MenuOpenLogFolder = "Mở thư mục nhật ký",
            MenuExportRedacted = "Xuất nhật ký đã che đường dẫn",
            MenuAbout = "Về bản spike này",

            MarkerTitle = "Đánh dấu mốc test",
            MarkerPrompt = "Nhãn mốc (sẽ ghi vào nhật ký):",
            MarkerOk = "Ghi mốc",
            MarkerCancel = "Hủy",
            MarkerDefaultPrefix = "mốc ",

            Caption = "KhaiLongNoteSync (spike ghi nhật ký)",
            LoggingOn = "Đã bật ghi nhật ký.",
            LoggingOff = "Đã tắt ghi nhật ký. Plugin không ghi gì thêm cho tới khi bạn bật lại.",
            SnapshotDone = "Đã chụp trạng thái tab và session vào nhật ký.",
            TestFileNotCreated =
                "Chưa có file thử trong phiên này.\n\n" +
                "Hãy bấm \"Tạo và mở file thử của spike\" trước, rồi mới dùng lệnh lưu này. " +
                "Lệnh lưu chỉ đụng đúng file thử đó, không bao giờ lưu tab của bạn.",
            TestFileSavedPrefix = "Đã gọi NPPM_SAVEFILE cho file thử:\n",
            TestFileOpenedPrefix = "Đã mở file thử của spike:\n",
            TestTabCreated =
                "Đã tạo một tab thử trống và yêu cầu đặt UTF-8 không BOM cho riêng tab đó.\n" +
                "Encoding trước và sau đã ghi vào nhật ký.",
            ExportDonePrefix = "Đã xuất nhật ký đã che đường dẫn:\n",
            ExportNote =
                "\n\nMọi đường dẫn thành mã băm ngắn kèm đuôi file; tên tab \"new\" được giữ nguyên. " +
                "Hãy mở xem lại trước khi gửi đi đâu.",
            ErrorPrefix = "Spike gặp lỗi (đã ghi vào nhật ký, Notepad++ không sao):\n",

            AboutText =
                "KhaiLongNoteSync — bản spike chỉ ghi nhật ký.\n\n" +
                "Bản này chưa đồng bộ gì cả, không đọc nội dung tab, " +
                "không đọc session.xml hay file backup. Các lệnh Google trong menu đăng nhập được và " +
                "liệt kê được vùng ẩn của plugin trên Drive để đếm xem trong đó có gì; lượt kiểm tra đó " +
                "chỉ đọc, không ghi chú nào được tải lên. Phần nhật ký chỉ ghi metadata: thứ tự thông báo, " +
                "mã buffer, đường dẫn tab, encoding, và nhịp đổi của session.xml/backup.\n\n" +
                "Nó không tự sửa, lưu, đóng hay mở tab của bạn. Các lệnh thử trong menu chỉ đụng " +
                "tab thử và file thử của chính spike, và chỉ khi bạn tự bấm.\n\n" +
                "Nhật ký nằm trong thư mục cấu hình plugin, mục KhaiLongNoteSync\\spike-logs. " +
                "Trước khi chia sẻ, hãy dùng \"Xuất nhật ký đã che đường dẫn\".",

            TestFileContent =
                "File thử của spike KhaiLongNoteSync.\n" +
                "Bạn sửa thoải mái để test; spike không đọc nội dung file này.\n" +
                "Tiếng Việt có dấu: đồng bộ ghi chú, đường dẫn, mốc test.\n",

            LanguageChanged =
                "Plugin sẽ dùng tiếng Việt.\n\n" +
                "Các hộp thoại đổi ngay. Riêng menu được dựng lúc Notepad++ nạp plugin, " +
                "nên nhãn menu sẽ đổi ở lần khởi động Notepad++ kế tiếp.",
            LanguageAutomaticChosen =
                "Plugin sẽ theo ngôn ngữ giao diện của Notepad++: Notepad++ tiếng Việt thì plugin tiếng Việt, " +
                "mọi trường hợp còn lại là tiếng Anh.\n\n" +
                "Các hộp thoại đổi ngay. Riêng menu được dựng lúc Notepad++ nạp plugin, " +
                "nên nhãn menu sẽ đổi ở lần khởi động Notepad++ kế tiếp.",
            ExportDialogTitle = "Lưu nhật ký đã che đường dẫn",
            ExportFilter = "File nhật ký (*.log)|*.log|File văn bản (*.txt)|*.txt|Mọi file (*.*)|*.*",
            ExportOpenFolder = "Mở thư mục",
            ExportOpenFile = "Mở file",
            CloseButton = "Đóng"
        };
    }
}
