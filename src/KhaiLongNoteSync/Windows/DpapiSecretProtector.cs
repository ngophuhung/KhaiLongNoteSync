using System.Security.Cryptography;
using System.Text;
using KhaiLongNoteSync.Google;

namespace KhaiLongNoteSync.Windows
{
    /// <summary>
    /// DPAPI, for this Windows user on this machine.
    ///
    /// CurrentUser rather than LocalMachine, because a refresh token is one
    /// person's grant to their own Drive and another account on a shared work
    /// machine has no business reading it. The consequence is worth stating:
    /// copy the plugin's configuration folder to another machine, or reset the
    /// Windows password from outside the account, and the token will not open.
    /// That is the protection working, and the plugin treats it as "sign in
    /// again" rather than as damage to the notes, which are ordinary files and
    /// are not involved at all.
    ///
    /// The entropy is not a secret and is not meant to be. It only ties these
    /// blobs to this plugin, so another program running as the same user cannot
    /// unprotect them by accident — a program that means to can read this
    /// source, which is true of every DPAPI application and is why the real
    /// boundary here is the Windows account.
    /// </summary>
    public sealed class DpapiSecretProtector : ISecretProtector
    {
        private static readonly byte[] Entropy =
            new UTF8Encoding(false).GetBytes("KhaiLongNoteSync.Google.v1");

        public byte[] Protect(byte[] plain)
        {
            return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        }

        public byte[] Unprotect(byte[] blob)
        {
            return ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);
        }
    }
}
