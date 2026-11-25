using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace InkboundAccess.Localization
{
    /// <summary>
    /// A composable speech value carrying raw or localized text, resolved through localization lookup, then
    /// {variable} substitution, then rich-text stripping. Template variables are stored as Messages, so a
    /// Message passed in resolves lazily when the parent resolves. Compose with + or <see cref="Join"/>.
    /// </summary>
    public class Message
    {
        /// <summary>table, key -> localized string or null. Set by <see cref="LocalizationManager.Initialize"/>.</summary>
        public static Func<string, string, string> LocalizationResolver { get; set; }

        private static readonly Regex VariablePattern = new Regex(@"\{(\w+)\}", RegexOptions.Compiled);

        private readonly string _rawText;
        private readonly string _table;
        private readonly string _key;
        private readonly Dictionary<string, Message> _vars;
        private readonly List<Message> _parts;
        private readonly string _separator;

        private Message(string rawText, string table, string key, Dictionary<string, Message> vars)
        {
            _rawText = rawText; _table = table; _key = key; _vars = vars;
        }

        private Message(List<Message> parts, string separator)
        {
            _parts = parts; _separator = separator;
        }

        public static Message Raw(string text) => new Message(text, null, null, null);
        public static Message Raw(string text, object vars) => new Message(text, null, null, ObjectToDict(vars));
        public static Message MaybeRaw(string text) => text == null ? null : new Message(text, null, null, null);

        public static Message Localized(string table, string key) => new Message(null, table, key, null);
        public static Message Localized(string table, string key, object vars) => new Message(null, table, key, ObjectToDict(vars));
        public static Message Localized(string table, string key, Dictionary<string, Message> vars) => new Message(null, table, key, vars);

        public static readonly Message Empty = new Message(string.Empty, null, null, null);

        /// <summary>Join messages with a separator; null and empty parts are skipped.</summary>
        public static Message Join(string separator, params Message[] parts)
        {
            var list = new List<Message>();
            if (parts != null)
                foreach (var p in parts)
                    if (p != null && !p.IsEmpty) list.Add(p);
            return list.Count == 0 ? Empty : new Message(list, separator);
        }

        /// <summary>Compose two messages, space-joined.</summary>
        public static Message operator +(Message left, Message right)
        {
            var parts = new List<Message>();
            Flatten(left, parts);
            Flatten(right, parts);
            return new Message(parts, " ");
        }

        public bool IsEmpty
        {
            get
            {
                if (_parts != null) return _parts.Count == 0;
                if (_rawText != null) return string.IsNullOrEmpty(_rawText);
                return false; // localized: unknown without resolving
            }
        }

        public string Resolve() => Resolve(strip: true);

        /// <summary>Resolve localization and variables but keep rich-text markup intact.</summary>
        public string ResolveRaw() => Resolve(strip: false);

        private string Resolve(bool strip)
        {
            if (_parts != null) return ResolveComposite(strip);

            string text = _rawText
                ?? (_key != null && LocalizationResolver != null ? LocalizationResolver(_table, _key) : null)
                ?? _key ?? "";

            if (_vars != null && _vars.Count > 0)
                text = SubstituteVars(text, _vars);

            return strip ? TextUtil.StripRichText(text) : text;
        }

        public override string ToString() => Resolve();

        private string ResolveComposite(bool strip)
        {
            var sb = new StringBuilder();
            foreach (var part in _parts)
            {
                var r = part.Resolve(strip);
                if (string.IsNullOrEmpty(r)) continue;
                if (sb.Length > 0) sb.Append(_separator);
                sb.Append(r);
            }
            return sb.ToString();
        }

        private static void Flatten(Message msg, List<Message> into)
        {
            if (msg._parts != null) { foreach (var p in msg._parts) Flatten(p, into); }
            else into.Add(msg);
        }

        private static string SubstituteVars(string text, Dictionary<string, Message> vars)
        {
            return VariablePattern.Replace(text, m =>
                vars.TryGetValue(m.Groups[1].Value, out var v) ? v.Resolve() : m.Value);
        }

        private static Dictionary<string, Message> ObjectToDict(object obj)
        {
            var dict = new Dictionary<string, Message>();
            if (obj == null) return dict;
            foreach (var prop in obj.GetType().GetProperties())
                dict[prop.Name] = WrapValue(prop.GetValue(obj));
            return dict;
        }

        private static Message WrapValue(object val)
        {
            if (val == null) return Empty;
            if (val is Message m) return m;
            return Raw(val.ToString());
        }
    }
}
