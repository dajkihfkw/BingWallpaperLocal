using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BingWallpaperLocal
{
    /// <summary>
    /// Minimal, dependency-free JSON reader/writer.
    /// Only what this program needs: objects, arrays, strings, numbers, true/false/null.
    /// The parser is strict (no trailing commas, no comments) and has a nesting limit.
    /// </summary>
    internal static class Json
    {
        public const int MaxDepth = 16;

        public static object Parse(string text)
        {
            if (text == null) throw new JsonException("JSON 文本为空");

            var parser = new Parser(text);
            parser.SkipWhitespace();
            object value = parser.ReadValue(0);
            parser.SkipWhitespace();
            if (!parser.AtEnd)
                throw new JsonException("JSON 结尾有多余内容，位置 " + parser.Position);

            return value;
        }

        /// <summary>Parses and returns the root object, or throws if the root is not an object.</summary>
        public static Dictionary<string, object> ParseObject(string text)
        {
            if (!(Parse(text) is Dictionary<string, object> dict))
                throw new JsonException("JSON 根节点不是对象");
            return dict;
        }

        public static string GetString(Dictionary<string, object> obj, string key)
        {
            if (obj == null || !obj.TryGetValue(key, out object v) || v == null) return null;
            return v as string;
        }

        public static int? GetInt(Dictionary<string, object> obj, string key)
        {
            if (obj == null || !obj.TryGetValue(key, out object v) || v == null) return null;
            if (v is double d) return (int)d;
            if (v is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                return parsed;
            return null;
        }

        public static List<object> GetArray(Dictionary<string, object> obj, string key)
        {
            if (obj == null || !obj.TryGetValue(key, out object v)) return null;
            return v as List<object>;
        }

        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, 0);
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object value, int indent)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            if (value is string s)
            {
                WriteString(sb, s);
                return;
            }

            if (value is bool b)
            {
                sb.Append(b ? "true" : "false");
                return;
            }

            if (value is int || value is long)
            {
                sb.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                return;
            }

            if (value is double d)
            {
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is Dictionary<string, object> dict)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('\n').Append(new string(' ', (indent + 1) * 2));
                    WriteString(sb, kv.Key);
                    sb.Append(": ");
                    WriteValue(sb, kv.Value, indent + 1);
                }
                if (!first) sb.Append('\n').Append(new string(' ', indent * 2));
                sb.Append('}');
                return;
            }

            if (value is IEnumerable<object> list)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in list)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('\n').Append(new string(' ', (indent + 1) * 2));
                    WriteValue(sb, item, indent + 1);
                }
                if (!first) sb.Append('\n').Append(new string(' ', indent * 2));
                sb.Append(']');
                return;
            }

            WriteString(sb, value.ToString());
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
                _pos = 0;
            }

            public int Position => _pos;
            public bool AtEnd => _pos >= _text.Length;

            public void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                        _pos++;
                    else
                        break;
                }
            }

            public object ReadValue(int depth)
            {
                if (depth > MaxDepth)
                    throw new JsonException("JSON 嵌套过深");

                if (AtEnd)
                    throw new JsonException("JSON 意外结束");

                char c = _text[_pos];
                switch (c)
                {
                    case '{': return ReadObject(depth);
                    case '[': return ReadArray(depth);
                    case '"': return ReadString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw new JsonException("JSON 非法字符 '" + c + "'，位置 " + _pos);
                }
            }

            private Dictionary<string, object> ReadObject(int depth)
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // '{'
                SkipWhitespace();

                if (!AtEnd && _text[_pos] == '}')
                {
                    _pos++;
                    return result;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || _text[_pos] != '"')
                        throw new JsonException("JSON 对象键必须是字符串，位置 " + _pos);

                    string key = ReadString();
                    SkipWhitespace();

                    if (AtEnd || _text[_pos] != ':')
                        throw new JsonException("JSON 缺少 ':'，位置 " + _pos);
                    _pos++;

                    SkipWhitespace();
                    result[key] = ReadValue(depth + 1);
                    SkipWhitespace();

                    if (AtEnd)
                        throw new JsonException("JSON 对象未闭合");

                    char c = _text[_pos];
                    if (c == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (c == '}')
                    {
                        _pos++;
                        return result;
                    }
                    throw new JsonException("JSON 对象出现意外字符 '" + c + "'，位置 " + _pos);
                }
            }

            private List<object> ReadArray(int depth)
            {
                var result = new List<object>();
                _pos++; // '['
                SkipWhitespace();

                if (!AtEnd && _text[_pos] == ']')
                {
                    _pos++;
                    return result;
                }

                while (true)
                {
                    SkipWhitespace();
                    result.Add(ReadValue(depth + 1));
                    SkipWhitespace();

                    if (AtEnd)
                        throw new JsonException("JSON 数组未闭合");

                    char c = _text[_pos];
                    if (c == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (c == ']')
                    {
                        _pos++;
                        return result;
                    }
                    throw new JsonException("JSON 数组出现意外字符 '" + c + "'，位置 " + _pos);
                }
            }

            private string ReadString()
            {
                _pos++; // opening quote
                var sb = new StringBuilder();

                while (true)
                {
                    if (AtEnd)
                        throw new JsonException("JSON 字符串未闭合");

                    char c = _text[_pos++];
                    if (c == '"')
                        return sb.ToString();

                    if (c == '\\')
                    {
                        if (AtEnd) throw new JsonException("JSON 转义序列不完整");
                        char esc = _text[_pos++];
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
                                if (_pos + 4 > _text.Length) throw new JsonException("JSON \\u 转义不完整");
                                string hex = _text.Substring(_pos, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                    throw new JsonException("JSON \\u 转义非法: " + hex);
                                sb.Append((char)code);
                                _pos += 4;
                                break;
                            default:
                                throw new JsonException("JSON 非法转义 '\\" + esc + "'");
                        }
                        continue;
                    }

                    if (c < 0x20)
                        throw new JsonException("JSON 字符串中出现未转义控制字符");

                    sb.Append(c);
                }
            }

            private double ReadNumber()
            {
                int start = _pos;
                if (!AtEnd && _text[_pos] == '-') _pos++;
                while (!AtEnd && char.IsDigit(_text[_pos])) _pos++;

                if (!AtEnd && _text[_pos] == '.')
                {
                    _pos++;
                    while (!AtEnd && char.IsDigit(_text[_pos])) _pos++;
                }

                if (!AtEnd && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    _pos++;
                    if (!AtEnd && (_text[_pos] == '+' || _text[_pos] == '-')) _pos++;
                    while (!AtEnd && char.IsDigit(_text[_pos])) _pos++;
                }

                string raw = _text.Substring(start, _pos - start);
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    throw new JsonException("JSON 数字非法: " + raw);

                return value;
            }

            private void Expect(string literal)
            {
                if (_pos + literal.Length > _text.Length ||
                    string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
                {
                    throw new JsonException("JSON 期望 '" + literal + "'，位置 " + _pos);
                }
                _pos += literal.Length;
            }
        }
    }

    internal sealed class JsonException : Exception
    {
        public JsonException(string message) : base(message)
        {
        }
    }
}
