using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KhaiLongNoteSync.Core
{
    /// <summary>
    /// The smallest JSON reader and writer the sync core actually needs.
    ///
    /// Why hand-written instead of a NuGet package: this code compiles straight
    /// into the plugin DLL, which Notepad++ loads into its own process. Every
    /// extra dependency there is a binding-redirect problem waiting to happen,
    /// and the core must also build on Linux under net8.0 for the tests. The
    /// JSON we handle is our own envelope headers and state files, so the
    /// surface is small: objects, arrays, strings, numbers, booleans, null.
    ///
    /// Strings are written with non-ASCII characters left as they are (the
    /// bytes are UTF-8), so a Vietnamese title stays readable in a state file
    /// instead of turning into a row of \u escapes. The reader accepts both
    /// forms, including surrogate pairs, because files may one day come from a
    /// different writer than this one.
    ///
    /// Values map to Dictionary&lt;string, object&gt;, List&lt;object&gt;, string,
    /// long (integers), double (anything else numeric), bool and null.
    /// </summary>
    public static class Json
    {
        public sealed class JsonException : Exception
        {
            public JsonException(string message) : base(message) { }
        }

        // ------------------------------------------------------------------
        // Reading
        // ------------------------------------------------------------------

        public static object Parse(string text)
        {
            if (text == null) throw new JsonException("json-null-input");
            var reader = new Reader(text);
            reader.SkipWhitespace();
            object value = reader.ReadValue();
            reader.SkipWhitespace();
            if (!reader.AtEnd) throw new JsonException("json-trailing-content");
            return value;
        }

        public static Dictionary<string, object> ParseObject(string text)
        {
            var obj = Parse(text) as Dictionary<string, object>;
            if (obj == null) throw new JsonException("json-not-an-object");
            return obj;
        }

        private sealed class Reader
        {
            private readonly string _text;
            private int _pos;

            public Reader(string text) { _text = text; }
            public bool AtEnd { get { return _pos >= _text.Length; } }

            public void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _pos++;
                    else break;
                }
            }

            private char Peek()
            {
                if (_pos >= _text.Length) throw new JsonException("json-unexpected-end");
                return _text[_pos];
            }

            private char Next()
            {
                char c = Peek();
                _pos++;
                return c;
            }

            private void Expect(char expected)
            {
                if (Next() != expected) throw new JsonException("json-unexpected-character");
            }

            public object ReadValue()
            {
                char c = Peek();
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == '"') return ReadString();
                if (c == 't') { ReadLiteral("true"); return true; }
                if (c == 'f') { ReadLiteral("false"); return false; }
                if (c == 'n') { ReadLiteral("null"); return null; }
                return ReadNumber();
            }

            private void ReadLiteral(string literal)
            {
                if (_pos + literal.Length > _text.Length ||
                    string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
                    throw new JsonException("json-bad-literal");
                _pos += literal.Length;
            }

            private Dictionary<string, object> ReadObject()
            {
                Expect('{');
                var result = new Dictionary<string, object>();
                SkipWhitespace();
                if (Peek() == '}') { _pos++; return result; }
                while (true)
                {
                    SkipWhitespace();
                    if (Peek() != '"') throw new JsonException("json-key-not-a-string");
                    string key = ReadString();
                    SkipWhitespace();
                    Expect(':');
                    SkipWhitespace();
                    // A duplicated key keeps the last value, which is what every
                    // mainstream parser does. Our own writer never emits one.
                    result[key] = ReadValue();
                    SkipWhitespace();
                    char c = Next();
                    if (c == '}') return result;
                    if (c != ',') throw new JsonException("json-expected-comma");
                }
            }

            private List<object> ReadArray()
            {
                Expect('[');
                var result = new List<object>();
                SkipWhitespace();
                if (Peek() == ']') { _pos++; return result; }
                while (true)
                {
                    SkipWhitespace();
                    result.Add(ReadValue());
                    SkipWhitespace();
                    char c = Next();
                    if (c == ']') return result;
                    if (c != ',') throw new JsonException("json-expected-comma");
                }
            }

            private string ReadString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (true)
                {
                    if (_pos >= _text.Length) throw new JsonException("json-unterminated-string");
                    char c = _text[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c < 0x20) throw new JsonException("json-control-character-in-string");
                    if (c != '\\') { sb.Append(c); continue; }
                    char esc = Next();
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            int code = ReadHex4();
                            // A high surrogate followed by \uXXXX low surrogate is
                            // one character (an emoji in a title, say). Append both
                            // halves and the string is correct; a lone surrogate is
                            // kept as-is rather than throwing away the whole file.
                            if (code >= 0xD800 && code <= 0xDBFF &&
                                _pos + 1 < _text.Length && _text[_pos] == '\\' && _text[_pos + 1] == 'u')
                            {
                                int save = _pos;
                                _pos += 2;
                                int low = ReadHex4();
                                if (low >= 0xDC00 && low <= 0xDFFF)
                                {
                                    sb.Append((char)code);
                                    sb.Append((char)low);
                                }
                                else
                                {
                                    _pos = save;
                                    sb.Append((char)code);
                                }
                            }
                            else sb.Append((char)code);
                            break;
                        default: throw new JsonException("json-bad-escape");
                    }
                }
            }

            private int ReadHex4()
            {
                if (_pos + 4 > _text.Length) throw new JsonException("json-bad-unicode-escape");
                int value = 0;
                for (int i = 0; i < 4; i++)
                {
                    char c = _text[_pos++];
                    value <<= 4;
                    if (c >= '0' && c <= '9') value |= c - '0';
                    else if (c >= 'a' && c <= 'f') value |= c - 'a' + 10;
                    else if (c >= 'A' && c <= 'F') value |= c - 'A' + 10;
                    else throw new JsonException("json-bad-unicode-escape");
                }
                return value;
            }

            private object ReadNumber()
            {
                int start = _pos;
                if (Peek() == '-') _pos++;
                bool isDouble = false;
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c >= '0' && c <= '9') _pos++;
                    else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { isDouble = true; _pos++; }
                    else break;
                }
                string raw = _text.Substring(start, _pos - start);
                if (raw.Length == 0 || raw == "-") throw new JsonException("json-bad-number");
                long asLong;
                if (!isDouble && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out asLong))
                    return asLong;
                double asDouble;
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out asDouble))
                    return asDouble;
                throw new JsonException("json-bad-number");
            }
        }

        // ------------------------------------------------------------------
        // Writing
        // ------------------------------------------------------------------

        public static string Stringify(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value, 0, false);
            return sb.ToString();
        }

        /// <summary>Indented form, for state files and exports a human may open.</summary>
        public static string StringifyPretty(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value, 0, true);
            sb.Append('\n');
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object value, int depth, bool pretty)
        {
            if (value == null) { sb.Append("null"); return; }
            if (value is bool) { sb.Append((bool)value ? "true" : "false"); return; }
            if (value is string) { WriteString(sb, (string)value); return; }
            if (value is long) { sb.Append(((long)value).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is int) { sb.Append(((int)value).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is double)
            {
                double d = (double)value;
                if (double.IsNaN(d) || double.IsInfinity(d)) throw new JsonException("json-non-finite-number");
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            var dict = value as Dictionary<string, object>;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{');
                bool first = true;
                // Sorted keys: the same state always serialises to the same
                // bytes, which makes state files diffable and tests honest.
                var keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string key in keys)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (pretty) { sb.Append('\n'); Indent(sb, depth + 1); }
                    WriteString(sb, key);
                    sb.Append(pretty ? ": " : ":");
                    Write(sb, dict[key], depth + 1, pretty);
                }
                if (pretty) { sb.Append('\n'); Indent(sb, depth); }
                sb.Append('}');
                return;
            }
            var list = value as IEnumerable<object>;
            if (list != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in list)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (pretty) sb.Append(' ');
                    Write(sb, item, depth + 1, pretty);
                }
                if (pretty && !first) sb.Append(' ');
                sb.Append(']');
                return;
            }
            throw new JsonException("json-unsupported-type-" + value.GetType().Name);
        }

        private static void Indent(StringBuilder sb, int depth)
        {
            for (int i = 0; i < depth; i++) sb.Append("  ");
        }

        private static void WriteString(StringBuilder sb, string value)
        {
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ------------------------------------------------------------------
        // Typed accessors. Missing or wrong-typed fields return the default;
        // the caller decides whether that field was allowed to be missing.
        // ------------------------------------------------------------------

        public static string GetString(Dictionary<string, object> obj, string key)
        {
            object v;
            return obj != null && obj.TryGetValue(key, out v) ? v as string : null;
        }

        public static long GetLong(Dictionary<string, object> obj, string key, long fallback)
        {
            object v;
            if (obj == null || !obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is long) return (long)v;
            if (v is double) return (long)(double)v;
            return fallback;
        }

        public static bool GetBool(Dictionary<string, object> obj, string key, bool fallback)
        {
            object v;
            return obj != null && obj.TryGetValue(key, out v) && v is bool ? (bool)v : fallback;
        }

        public static List<string> GetStringList(Dictionary<string, object> obj, string key)
        {
            var result = new List<string>();
            object v;
            var list = obj != null && obj.TryGetValue(key, out v) ? v as List<object> : null;
            if (list == null) return result;
            foreach (object item in list)
            {
                var s = item as string;
                if (s != null) result.Add(s);
            }
            return result;
        }

        public static List<object> ToObjectList(IEnumerable<string> values)
        {
            var result = new List<object>();
            if (values != null)
                foreach (string v in values) result.Add(v);
            return result;
        }
    }
}
