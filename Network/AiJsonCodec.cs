using System;
using System.Collections.Generic;
using System.Text;

namespace AIReviewMod.Network
{
    /// <summary>Pure managed RFC 8259 codec; no Unity, network, or credential dependencies.</summary>
    public static class AiJsonCodec
    {
        // Preserve all valid JSON numbers without rounding or overflowing .NET numeric types.
        public sealed class JsonNumber
        {
            public readonly string Text;
            internal JsonNumber(string text) { Text = text; }
            public override string ToString() { return Text; }
        }

        public static object Decode(string json)
        {
            if (json == null) throw new ArgumentNullException("json");
            return new Parser(json).Parse();
        }

        public static string EncodeChatRequest(string model, string[] roles, string[] contents)
        {
            if (model == null || roles == null || contents == null || roles.Length != contents.Length)
                throw new ArgumentException("Invalid chat request.");
            StringBuilder b = new StringBuilder();
            b.Append("{\"model\":"); Quote(b, model);
            b.Append(",\"messages\":[");
            for (int i = 0; i < roles.Length; i++)
            {
                if (roles[i] == null || contents[i] == null) throw new ArgumentException("Null chat message.");
                if (i != 0) b.Append(',');
                b.Append("{\"role\":"); Quote(b, roles[i]);
                b.Append(",\"content\":"); Quote(b, contents[i]); b.Append('}');
            }
            b.Append("],\"stream\":false}");
            return b.ToString();
        }

        public static string EncodeString(string value)
        {
            if (value == null) throw new ArgumentNullException("value");
            StringBuilder b = new StringBuilder(); Quote(b, value); return b.ToString();
        }

        private static void Quote(StringBuilder b, string value)
        {
            b.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (Char.IsHighSurrogate(c))
                {
                    if (i + 1 >= value.Length || !Char.IsLowSurrogate(value[i + 1])) throw new ArgumentException("Unpaired Unicode surrogate.");
                }
                else if (Char.IsLowSurrogate(c) && (i == 0 || !Char.IsHighSurrogate(value[i - 1])))
                    throw new ArgumentException("Unpaired Unicode surrogate.");
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\b': b.Append("\\b"); break;
                    case '\f': b.Append("\\f"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default:
                        // ASCII-only wire JSON, including paired UTF-16 escapes for astral code points.
                        if (c < 32 || c > 126) { b.Append("\\u"); b.Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)); }
                        else b.Append(c);
                        break;
                }
            }
            b.Append('"');
        }

        private sealed class Parser
        {
            private readonly string text;
            private int pos;
            internal Parser(string text) { this.text = text; }
            private FormatException Invalid() { return new FormatException("Invalid JSON at character " + pos + "."); }
            private void Space() { while (pos < text.Length && (text[pos] == ' ' || text[pos] == '\t' || text[pos] == '\r' || text[pos] == '\n')) pos++; }
            internal object Parse() { Space(); object value = Value(0); Space(); if (pos != text.Length) throw Invalid(); return value; }
            private bool Take(char c) { if (pos < text.Length && text[pos] == c) { pos++; return true; } return false; }
            private object Value(int depth)
            {
                if (depth > 128 || pos >= text.Length) throw Invalid();
                char c = text[pos];
                if (c == '"') return String();
                if (c == '{')
                {
                    pos++; Space(); var result = new Dictionary<string, object>(StringComparer.Ordinal);
                    if (Take('}')) return result;
                    while (true)
                    {
                        if (pos >= text.Length || text[pos] != '"') throw Invalid();
                        string key = String(); Space(); if (!Take(':')) throw Invalid(); Space();
                        object value = Value(depth + 1);
                        // Ambiguous duplicate fields are rejected rather than silently overwritten.
                        if (result.ContainsKey(key)) throw Invalid(); result.Add(key, value); Space();
                        if (Take('}')) return result;
                        if (!Take(',')) throw Invalid(); Space();
                    }
                }
                if (c == '[')
                {
                    pos++; Space(); var result = new List<object>(); if (Take(']')) return result;
                    while (true) { result.Add(Value(depth + 1)); Space(); if (Take(']')) return result; if (!Take(',')) throw Invalid(); Space(); }
                }
                if (c == 't') { Literal("true"); return true; }
                if (c == 'f') { Literal("false"); return false; }
                if (c == 'n') { Literal("null"); return null; }
                if (c == '-' || (c >= '0' && c <= '9')) return Number();
                throw Invalid();
            }
            private void Literal(string value)
            {
                for (int i = 0; i < value.Length; i++) if (pos >= text.Length || text[pos++] != value[i]) throw Invalid();
            }
            private bool Digit() { return pos < text.Length && text[pos] >= '0' && text[pos] <= '9'; }
            private object Number()
            {
                int start = pos; Take('-');
                if (!Take('0')) { if (!Digit() || text[pos] == '0') throw Invalid(); while (Digit()) pos++; }
                if (Take('.')) { if (!Digit()) throw Invalid(); while (Digit()) pos++; }
                if (Take('e') || Take('E')) { if (!Take('+')) Take('-'); if (!Digit()) throw Invalid(); while (Digit()) pos++; }
                return new JsonNumber(text.Substring(start, pos - start));
            }
            private string String()
            {
                if (!Take('"')) throw Invalid();
                StringBuilder b = new StringBuilder();
                while (pos < text.Length)
                {
                    char c = text[pos++];
                    if (c == '"')
                    {
                        string value = b.ToString();
                        for (int i = 0; i < value.Length; i++)
                        {
                            if (Char.IsHighSurrogate(value[i])) { if (++i >= value.Length || !Char.IsLowSurrogate(value[i])) throw Invalid(); }
                            else if (Char.IsLowSurrogate(value[i])) throw Invalid();
                        }
                        return value;
                    }
                    if (c < 32) throw Invalid();
                    if (c != '\\') { b.Append(c); continue; }
                    if (pos >= text.Length) throw Invalid();
                    c = text[pos++];
                    switch (c)
                    {
                        case '"': case '\\': case '/': b.Append(c); break;
                        case 'b': b.Append('\b'); break; case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break; case 'r': b.Append('\r'); break; case 't': b.Append('\t'); break;
                        case 'u':
                            int code = 0;
                            for (int i = 0; i < 4; i++)
                            {
                                if (pos >= text.Length) throw Invalid(); char h = text[pos++];
                                int n = h >= '0' && h <= '9' ? h - '0' : h >= 'a' && h <= 'f' ? h - 'a' + 10 : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                                if (n < 0) throw Invalid(); code = code * 16 + n;
                            }
                            b.Append((char)code); break;
                        default: throw Invalid();
                    }
                }
                throw Invalid();
            }
        }
    }
}
