namespace InkboundAccess.Localization
{
    /// <summary>
    /// Shorthand for the mod's spoken strings in the "ui" table. Every string the mod speaks comes from the
    /// locale tables; never hardcode English in a Say call or a widget label. Debug-only logging is exempt.
    /// </summary>
    public static class Loc
    {
        public const string Table = "ui";

        public static string T(string key) => Message.Localized(Table, key).Resolve();
        public static string T(string key, object args) => Message.Localized(Table, key, args).Resolve();
        public static bool Has(string key) => LocalizationManager.Has(Table, key);
    }
}
