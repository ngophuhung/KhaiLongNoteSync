using System;
using System.Collections.Generic;
using System.Text;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// One revision as bytes: a magic line, the header length, a JSON header,
    /// then the note itself exactly as it sat on disk.
    ///
    /// The content is never decoded and re-encoded here. CRLF stays CRLF, a
    /// byte order mark stays, bytes that are not valid UTF-8 at all stay,
    /// because the moment one machine normalises line endings the content hash
    /// changes on every round trip and the engine sees ghost conflicts forever.
    /// The local file is the truth and this class copies bytes.
    ///
    /// Layout:
    ///   8 bytes   "KLNREV1\n"
    ///   4 bytes   header length, little-endian, unsigned
    ///   N bytes   header JSON, UTF-8
    ///   rest      note content, untouched
    ///
    /// Decoding refuses anything it cannot vouch for: wrong magic, a header
    /// that runs past the end, a schema newer than this build, encryption it
    /// does not understand, a content length or hash that disagrees with the
    /// header. Refusal is a review item for a human, never a guess.
    /// </summary>
    public static class Envelope
    {
        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("KLNREV1\n");
        private const int MaxHeaderBytes = 1024 * 1024;

        public sealed class EnvelopeException : Exception
        {
            public string Code { get; private set; }
            public EnvelopeException(string code) : base(code) { Code = code; }
        }

        public sealed class Decoded
        {
            public RevisionHeader Header;
            public byte[] Content;
        }

        public static byte[] Encode(RevisionHeader header, byte[] content)
        {
            if (header == null) throw new ArgumentNullException("header");
            content = content ?? new byte[0];
            // The encoder, not the caller, fills these in, so a header can
            // never describe different bytes than the ones that follow it.
            header.ContentHash = CoreUtil.ContentHash(content);
            header.ContentBytes = content.Length;
            byte[] headerBytes = new UTF8Encoding(false).GetBytes(Json.Stringify(header.ToJson()));
            if (headerBytes.Length > MaxHeaderBytes) throw new EnvelopeException("envelope-header-too-large");

            var result = new byte[Magic.Length + 4 + headerBytes.Length + content.Length];
            Buffer.BlockCopy(Magic, 0, result, 0, Magic.Length);
            int at = Magic.Length;
            result[at++] = (byte)(headerBytes.Length & 0xFF);
            result[at++] = (byte)((headerBytes.Length >> 8) & 0xFF);
            result[at++] = (byte)((headerBytes.Length >> 16) & 0xFF);
            result[at++] = (byte)((headerBytes.Length >> 24) & 0xFF);
            Buffer.BlockCopy(headerBytes, 0, result, at, headerBytes.Length);
            at += headerBytes.Length;
            Buffer.BlockCopy(content, 0, result, at, content.Length);
            return result;
        }

        public static Decoded Decode(byte[] data)
        {
            if (data == null || data.Length < Magic.Length + 4)
                throw new EnvelopeException("envelope-too-short");
            for (int i = 0; i < Magic.Length; i++)
                if (data[i] != Magic[i]) throw new EnvelopeException("envelope-bad-magic");

            int at = Magic.Length;
            long headerLength = data[at] | ((long)data[at + 1] << 8) | ((long)data[at + 2] << 16) | ((long)data[at + 3] << 24);
            at += 4;
            if (headerLength <= 0 || headerLength > MaxHeaderBytes || at + headerLength > data.Length)
                throw new EnvelopeException("envelope-truncated-header");

            string headerText;
            try
            {
                // Strict UTF-8 for the header: a title that cannot be read
                // exactly is a corrupt revision, not a title full of diamonds.
                headerText = new UTF8Encoding(false, true).GetString(data, at, (int)headerLength);
            }
            catch (DecoderFallbackException)
            {
                throw new EnvelopeException("envelope-header-not-utf8");
            }
            at += (int)headerLength;

            Dictionary<string, object> obj;
            try { obj = Json.ParseObject(headerText); }
            catch (Json.JsonException) { throw new EnvelopeException("envelope-header-not-json"); }

            RevisionHeader header = RevisionHeader.FromJson(obj);
            if (header.Schema > Codes.CurrentSchema)
                throw new EnvelopeException("envelope-schema-too-new");
            if (header.Schema < 1)
                throw new EnvelopeException("envelope-schema-missing");
            if (header.Encryption != null)
                throw new EnvelopeException("envelope-encrypted-unsupported");
            if (header.Kind != Codes.KindNote && header.Kind != Codes.KindDelete)
                throw new EnvelopeException("envelope-unknown-kind");
            if (!CoreUtil.IsId(header.NoteId) || !CoreUtil.IsId(header.RevisionId))
                throw new EnvelopeException("envelope-bad-id");
            foreach (string parent in header.ParentRevisionIds)
                if (!CoreUtil.IsId(parent)) throw new EnvelopeException("envelope-bad-parent-id");
            if (string.IsNullOrEmpty(header.ContentHash))
                throw new EnvelopeException("envelope-missing-hash");

            var content = new byte[data.Length - at];
            Buffer.BlockCopy(data, at, content, 0, content.Length);
            if (header.ContentBytes != content.Length)
                throw new EnvelopeException("envelope-length-mismatch");
            if (!string.Equals(CoreUtil.ContentHash(content), header.ContentHash, StringComparison.Ordinal))
                throw new EnvelopeException("envelope-hash-mismatch");
            if (header.Kind == Codes.KindDelete && content.Length != 0)
                throw new EnvelopeException("envelope-delete-carries-content");

            return new Decoded { Header = header, Content = content };
        }
    }
}
