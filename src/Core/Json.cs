using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace InkboundAccess
{
    /// <summary>
    /// Minimal JSON reader for the mod's own data files. The game's Newtonsoft.Json fails to load its types against
    /// the unstripped BCL (JObject vtable errors, System.Data pulled in by JsonConvert), so it can't be used.
    /// Objects become <c>Dictionary&lt;string, object&gt;</c>, arrays <c>List&lt;object&gt;</c>, numbers
    /// <c>double</c>, plus <c>string</c>, <c>bool</c> and <c>null</c>.
    /// </summary>
#if INKBOUND_HOST
    internal
#else
    public
#endif
    static class Json
    {
        /// <summary>Parses a whole document. Throws <see cref="FormatException"/> on malformed input.</summary>
        public static object Parse(string text)
        {
            var reader = new Reader(text);
            var value = reader.ReadValue();
            reader.SkipWhitespace();
            if (!reader.AtEnd) throw reader.Error("trailing characters");
            return value;
        }

        private sealed class Reader
        {
            private readonly string _text;
            private int _pos;

            public Reader(string text) { _text = text ?? ""; }

            public bool AtEnd => _pos >= _text.Length;

            public FormatException Error(string message) => new FormatException($"JSON {message} at offset {_pos}");

            public void SkipWhitespace()
            {
                while (!AtEnd && char.IsWhiteSpace(_text[_pos])) _pos++;
            }

            private char Peek()
            {
                SkipWhitespace();
                if (AtEnd) throw Error("unexpected end");
                return _text[_pos];
            }

            private void Expect(char c)
            {
                if (Peek() != c) throw Error($"expected '{c}'");
                _pos++;
            }

            public object ReadValue()
            {
                switch (Peek())
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': ReadLiteral("true"); return true;
                    case 'f': ReadLiteral("false"); return false;
                    case 'n': ReadLiteral("null"); return null;
                    default: return ReadNumber();
                }
            }

            private Dictionary<string, object> ReadObject()
            {
                var result = new Dictionary<string, object>();
                Expect('{');
                if (Peek() == '}') { _pos++; return result; }
                while (true)
                {
                    if (Peek() != '"') throw Error("expected property name");
                    var name = ReadString();
                    Expect(':');
                    result[name] = ReadValue();
                    if (Peek() == ',') { _pos++; continue; }
                    Expect('}');
                    return result;
                }
            }

            private List<object> ReadArray()
            {
                var result = new List<object>();
                Expect('[');
                if (Peek() == ']') { _pos++; return result; }
                while (true)
                {
                    result.Add(ReadValue());
                    if (Peek() == ',') { _pos++; continue; }
                    Expect(']');
                    return result;
                }
            }

            private string ReadString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw Error("unterminated string");
                    char c = _text[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (AtEnd) throw Error("unterminated escape");
                    char e = _text[_pos++];
                    switch (e)
                    {
                        case '"': case '\\': case '/': sb.Append(e); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > _text.Length ||
                                !int.TryParse(_text.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                throw Error("bad unicode escape");
                            sb.Append((char)code);
                            _pos += 4;
                            break;
                        default: throw Error($"bad escape '\\{e}'");
                    }
                }
            }

            private double ReadNumber()
            {
                int start = _pos;
                while (!AtEnd && "+-0123456789.eE".IndexOf(_text[_pos]) >= 0) _pos++;
                if (start == _pos ||
                    !double.TryParse(_text.Substring(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    throw Error("unexpected character");
                return value;
            }

            private void ReadLiteral(string literal)
            {
                if (string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0) throw Error($"expected {literal}");
                _pos += literal.Length;
            }
        }
    }
}
