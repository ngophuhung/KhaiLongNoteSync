using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The About text. The complaint behind it: the box never said which
    /// version was running. The version handed in must be the version
    /// shown, with the architecture, account and machine beside it, and
    /// no "spike" left in what the user reads.
    /// </summary>
    public static class AboutTextTests
    {
        public static void Register()
        {
            T.Test("about: the running version, architecture, account and machine are shown", delegate
            {
                string vi = AboutText.Build(true, "0.1.7.0", "x64", true,
                    "someone@example.com", "OFFICE-PC");
                T.True(vi.IndexOf("Phiên bản: 0.1.7.0 (x64)") >= 0, "vi version line");
                T.True(vi.IndexOf("Đang đăng nhập bằng someone@example.com.") >= 0, "vi account");
                T.True(vi.IndexOf("Máy này tự xưng là OFFICE-PC.") >= 0, "vi machine");
                T.True(vi.IndexOf("https://notesync.khailongapp.com/") >= 0, "home page");
                T.True(vi.IndexOf("https://github.com/ngophuhung/KhaiLongNoteSync/releases") >= 0,
                    "releases page");
                T.True(vi.IndexOf("spike") < 0, "no spike in the vi text");
                T.True(vi.IndexOf("KhaiLongNoteSync\\logs") >= 0, "neutral log folder named");

                string en = AboutText.Build(false, "0.1.7.0", "x86", false, null, "OFFICE-PC");
                T.True(en.IndexOf("Version: 0.1.7.0 (x86)") >= 0, "en version line");
                T.True(en.IndexOf("Nobody is signed in on this machine.") >= 0, "en signed out");
                T.True(en.IndexOf("spike") < 0, "no spike in the en text");
            });
        }
    }
}
