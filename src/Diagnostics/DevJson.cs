using System;
using System.Collections;
using System.Globalization;
using System.Text;

namespace InkboundAccess.Diagnostics
{
    internal static class DevJson
    {
        // Only bridge-owned dictionaries, arrays and scalars; no game JSON dependency or reflection.
        public static void Write(StringBuilder builder, object value, int depth = 0)
        {
            if (depth > 32 || builder.Length > 2097152)
                throw new ArgumentException("Debug JSON exceeds depth 32 or 2 MiB. Return a bounded snapshot.");
            if (value == null) { builder.Append("null"); return; }
            if (value is string text)
            {
                if (text.Length > 2097152) throw new ArgumentException("Debug string exceeds 2 MiB.");
                builder.Append('"');
                foreach (var c in text)
                {
                    if (builder.Length > 2097144) throw new ArgumentException("Debug JSON exceeds 2 MiB.");
                    if (c == '"' || c == '\\') builder.Append('\\').Append(c);
                    else if (c < 32) builder.Append("\\u").Append(((int)c).ToString("x4"));
                    else builder.Append(c);
                }
                builder.Append('"');
            }
            else if (value is bool boolean) builder.Append(boolean ? "true" : "false");
            else if (value is IDictionary dictionary)
            {
                builder.Append('{');
                bool comma = false;
                int count = 0;
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (++count > 10000) throw new ArgumentException("Debug dictionary exceeds 10,000 entries.");
                    if (comma) builder.Append(',');
                    comma = true;
                    Write(builder, (string)entry.Key, depth + 1);
                    builder.Append(':');
                    Write(builder, entry.Value, depth + 1);
                }
                builder.Append('}');
            }
            else if (value is IEnumerable items)
            {
                builder.Append('[');
                bool comma = false;
                int count = 0;
                foreach (var item in items)
                {
                    if (++count > 10000) throw new ArgumentException("Debug collection exceeds 10,000 entries.");
                    if (comma) builder.Append(',');
                    comma = true;
                    Write(builder, item, depth + 1);
                }
                builder.Append(']');
            }
            else if (value is byte || value is sbyte || value is short || value is ushort || value is int ||
                value is uint || value is long || value is ulong || value is float || value is double || value is decimal)
            {
                string number = ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture);
                if (number == "NaN" || number.Contains("Infinity")) throw new ArgumentException("Debug numbers must be finite.");
                builder.Append(number);
            }
            else throw new ArgumentException("Unsupported debug JSON value: " + value.GetType());
        }
    }
}
