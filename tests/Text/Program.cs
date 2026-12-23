using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;
using InkboundAccess;
using InkboundAccess.Localization;

namespace InkboundAccess.Localization
{
    // The formatter is pure managed code. No game process or speech backend is needed.
    public static class LocalizationManager
    {
        public static string Language { get; set; } = "en-US";
        public static bool Has(string table, string key) => true;
    }
}

internal static class Program
{
    private static int checks;
    private static Dictionary<string, object> native;
    private static readonly Regex Sprite = new Regex(@"<sprite\b[^>]*>", RegexOptions.IgnoreCase);
    private static readonly Regex Tags = new Regex("<[^>]+>");
    private static string Clean(string text) => Regex.Replace(Tags.Replace(Sprite.Replace(Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase), " "), "").Replace("\r\n", "\n").Replace('\r', '\n'), @"[^\S\n]+", " ").Trim();
    private static void Equal(string actual, string expected, string test)
    {
        checks++;
        if (actual != expected) throw new Exception(test + "\nExpected: " + expected + "\nActual: " + actual);
    }
    private static string Native(string key)
    {
        var locale = (Dictionary<string, object>)native[LocalizationManager.Language];
        if (locale.TryGetValue(key, out var value)) return (string)value;
        return ((Dictionary<string, object>)native["en-US"]).TryGetValue(key, out value) ? (string)value : null;
    }
    private static string Format(string value) => TextUtil.StripRichText(value);
    private static void Main(string[] args)
    {
        try { Run(args); }
        catch (Exception e) { Console.Error.WriteLine(e.Message); Environment.ExitCode = 1; }
    }
    private static void Run(string[] args)
    {
        string root = args.Length == 0 ? Directory.GetCurrentDirectory() : Path.GetFullPath(args[0]);
        var ui = new Dictionary<string, object>();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "assets/locale/en-US"), "*.json"))
            foreach (var pair in (Dictionary<string, object>)Json.Parse(File.ReadAllText(file)))
                ui.Add(pair.Key, pair.Value);
        Message.LocalizationResolver = (table, key) => ui.TryGetValue(key, out var value) ? (string)value : null;
        GameIcons.Initialize(Path.Combine(root, "assets/text-icons.json"));
        Equal(Format("Will<br><br>Collecting an Orb"), "Will\n\nCollecting an Orb", "TMP breaks separate trinket effects");
        Equal(Format("A<BR />B"), "A\nB", "TMP line break variants");
        native = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(root, "tools/local/icon-audit/results/native-text.json")));
        GameIcons.NativeText = Native;

        Equal(Format("Restore 4 <sprite name=\"Stat_Heal\">HP to yourself or an Ally."), "Restore 4 HP to yourself or an Ally.", "Restoration");
        Equal(Format("Restore 4 <sprite name=\"Stat_Heal\">to yourself."), "Restore 4 Health to yourself.", "Standalone health");
        Equal(Format(GameIcons.Keyword("hpicon") + "HP"), "HP", "Retain token until phrase is available");
        Equal(Format(GameIcons.Keyword("healicon") + "25"), "Health 25", "Pass amount");
        Equal(Format("10 <sprite name=\"Stat_Heal\">: 200"), "10 Health : 200", "Score row unit");
        Equal(Format("<sprite name=\"RunCurrency\">100"), "Kwillings 100", "Price unit");
        Equal(Format("<sprite name=\"RunCurrency\">1"), "Kwilling 1", "Singular Kwilling");
        Equal(Format("1 <sprite name=\"GoldCurrency\">"), "1 Glyph", "Singular Glyph");
        Equal(Format("2 <sprite name=\"GoldCurrency\">"), "2 Glyphs", "Plural Glyphs");
        var price = Loc.T("format.resource_cost", new { amount = 1, resource = GameIcons.CurrencyName("RunCurrency", 1) });
        Equal(Loc.T("scanner.cost", new { cost = price }), "Cost\n1 Kwilling", "Scanner uses the native singular currency name");
        Equal(Loc.T("buffers.effect_stacked", new { count = 3, name = "Poison" }), "3 Poison", "Scanner status stack readout");
        Equal(Loc.T("scanner.boss_phase", new { name = Native("HelperData_titleKey-hnterW7D-58d8c166e06889647b7db560df4e8be3"),
            percent = 50 }), "Phase Shift at 50% HP", "Scanner phase readout uses the native status name");
        Equal(Loc.T("zones.source_shape", new { name = "Figment 1", shape = Loc.T("zone.name.aura") }),
            "Figment 1 Aura", "Scanner zone label uses the cursor's short shape name");
        Equal(Loc.T("zone.size.radius", new { radius = 5 }), "Radius 5 meters", "Zone dimensions omit the shape label");
        Equal(Loc.T("scanner.turn_remaining", new { turns = 1 }), "1 turn remaining", "Orb expiration uses singular turn");
        Equal(Loc.T("spawns.description"), "Enemy spawn point", "Spawn marker description stays brief");
        Equal(Format("<sprite name=\"RunCurrency\">Kwilling"), "Kwilling", "Printed singular already labels icon");
        Equal(Format("Gain +100% <sprite name=\"DamageType_Piercing\">"), "Gain +100% Omni Damage", "Quest icon-only stat");
        Equal(Format("<sprite name=\"Stat_CritChance\">Crit Damage"), "Crit Damage", "Misnamed crit sprite");
        Equal(Format("<sprite name=\"Stat_CritDamage\">Crit Chance"), "Crit Chance", "Other crit sprite");
        Equal(Format("<sprite name=\"Stat_Shield\">Shieldedness"), "Shield Shieldedness", "Do not match a partial word");
        Equal(Format("HP<br><sprite name=\"Stat_Heal\">4"), "HP\n Health 4", "Heading does not label next row");
        Equal(Format("HP, then restore 4 <sprite name=\"Stat_Heal\">."), "HP, then restore 4 Health .", "Do not search earlier sentence");
        Equal(Format("<sprite name=\"Resource_Mana\">Cost Discount"), "Cost Discount", "Preserve full native concept");
        Equal(Format(GameIcons.Keyword("orbchanceicon")), "Orb Chance", "Preserve token's stat identity");
        Equal(Format(GameIcons.Keyword("manaperorbicon")), "Will Per Orb", "Same sprite, different token");
        Equal(Format("+100" + GameIcons.Keyword("critdamageicon") + " -10" + GameIcons.Keyword("critchanceicon")),
            "+100 Crit Damage -10 Crit Chance", "Native helper's icon-only modifiers");
        Equal(Format("<sprite name=\"Stat_ManaPerOrb\">"), "Unlabeled icon", "Do not guess a shared bare sprite's stat");
        Equal(Format(GameIcons.FormatStat("+2<sprite name=\"Stat_ManaPerOrb\">", "Orb Chance")), "+2 Orb Chance", "Typed tooltip stat");
        Equal(Format(GameIcons.FormatStat("+2<sprite name=\"Stat_ErmongsEgg\">", "Shield Mastery")), "+2 Shield Mastery", "Shared sprite typed meaning");
        Equal(Format(GameIcons.FormatStat("+2<sprite name=\"Stat_ErmongsEgg\">", "Hatched")), "+2 Hatched", "Other typed meaning");
        Equal(Format("+2<sprite name=\"Stat_ManaPerOrb\">Orb Chance"), "+2 Orb Chance", "Card already has actual stat name");
        Equal(Format("<size=200%>N</size>ew"), "New", "Inline styling");
        Equal(Format("First\r\nSecond\rThird\nFourth"), "First\nSecond\nThird\nFourth", "Preserve and normalize authored line breaks");
        Equal(TextUtil.ForSpeech("First\nSecond"), "First, Second", "Speech newline separates unpunctuated parts");
        Equal(TextUtil.ForSpeech("First.\nSecond!\nThird?\nFourth"), "First. Second! Third? Fourth", "Speech preserves sentence punctuation");
        Equal(TextUtil.ForSpeech("First,\nSecond;\nThird:\nFourth"), "First, Second; Third: Fourth", "Speech does not double punctuation");
        Equal(TextUtil.ForSpeech(" First \r\n\r\n Second \r Third "), "First, Second, Third", "Speech trims line edges and skips blank lines");
        Equal(TextUtil.ForSpeech("<b>First.</b>\n<color=red>Second</color>"), "First. Second", "Speech filters tags before testing punctuation");
        Equal(TextUtil.ForSpeech("Cost\n<sprite name=\"RunCurrency\">100"), "Cost, Kwillings 100", "Speech filters icons before flattening lines");
        Equal(TextUtil.ForSpeech("First。\nSecond"), "First。 Second", "Speech recognizes Unicode punctuation");
        Equal(TextUtil.ForSpeech("\n \n"), "", "Empty speech remains empty");
        Equal(TextUtil.ForSpeech(null), null, "Null speech stays null");
        Equal(TextUtil.ForSpeech("No line break."), "No line break.", "Single-line speech is unchanged");
        Equal(TextUtil.ForSpeech("+2 Max HP\nOn combat end, restore 2 HP and this Vestige gains 2 Max HP .\nSets:\nVerdant, 3 of 7"),
            "+2 Max HP, On combat end, restore 2 HP and this Vestige gains 2 Max HP. Sets: Verdant, 3 of 7",
            "Verdant Seed effect and set list are separated by the native period without stray spacing");
        Equal(Message.Join("\n", Message.Raw("First\nSecond"), Message.Raw("Third")).Resolve(),
            "First\nSecond\nThird", "Nested composed readouts preserve newlines");
        Equal(Loc.T("draft.set_threshold_earned", new { threshold = 2, description = "Gain 2 Shield" }),
            "2: Gain 2 Shield\nEarned", "Localized earned marker preserves newline");

        // Independent audit examples across all five shipped languages. The expected text is native
        // wording with only its known accompanying sprite removed, not another implementation of the rules.
        var catalog = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(root, "assets/text-icons.json")));
        // Authored singular/plural forms in UI_Currency_Glyphs and UI_Currency_Kwillings.
        var currencyForms = new Dictionary<string, string[]>
        {
            ["en-US"] = new[] { "Glyph", "Glyphs", "Kwilling", "Kwillings" },
            ["de-DE"] = new[] { "Glyphe", "Glyphen", "Kielling", "Kiellinge" },
            ["fr-FR"] = new[] { "glyphe", "glyphes", "plumini", "pluminis" },
            ["ja-JP"] = new[] { "グリフ", "グリフ", "クウィリング", "クウィリング" },
            ["zh-CN"] = new[] { "铭文", "铭文", "K金", "K金" },
        };
        foreach (string locale in native.Keys)
        {
            LocalizationManager.Language = locale;
            var forms = currencyForms[locale];
            Equal(Format("1 <sprite name=\"GoldCurrency\">"), "1 " + forms[0], locale + " singular Glyph");
            Equal(Format("2 <sprite name=\"GoldCurrency\">"), "2 " + forms[1], locale + " plural Glyphs");
            Equal(Format("<sprite name=\"RunCurrency\">1"), forms[2] + " 1", locale + " singular Kwilling");
            Equal(Format("<sprite name=\"RunCurrency\">2"), forms[3] + " 2", locale + " plural Kwillings");
            foreach (var item in (Dictionary<string, object>)catalog["icons"])
            {
                var icon = (Dictionary<string, object>)item.Value;
                foreach (string key in ((List<object>)icon["labels"]).Cast<string>())
                {
                    string raw = Native(key);
                    if (raw == null) continue;
                    // Native stat names have no sprites. Native replacement labels may have icon tokens.
                    var iconKeywords = (Dictionary<string, object>)catalog["keywords"];
                    raw = Regex.Replace(raw, @"\[([\w.]+)\]", m => iconKeywords.ContainsKey(m.Groups[1].Value)
                        ? "<sprite name=\"" + (string)((Dictionary<string, object>)iconKeywords[m.Groups[1].Value])["sprite"] + "\">" : m.Value);
                    if (!Sprite.IsMatch(raw) || raw.Contains('[')) continue;
                    Equal(Format(raw), Clean(raw), locale + " native label " + key);
                }
            }
        }
        int corpus = 0, completePhrases = 0, sourceRequired = 0;
        using (var csv = new TextFieldParser(Path.Combine(root, "tools/local/icon-audit/results/entries.csv")))
        {
            csv.SetDelimiters(","); csv.HasFieldsEnclosedInQuotes = true; csv.TrimWhiteSpace = false;
            csv.ReadFields();
            while (!csv.EndOfData)
            {
                var row = csv.ReadFields();
                LocalizationManager.Language = row[0];
                string actual = Format(row[5]);
                if (row[1] != "SoReplacementStringsDataStringTable" && !row[2].StartsWith("StatData_replacementString")
                    && actual.Contains("Unlabeled icon"))
                {
                    // Once flattened to a shared sprite, this information is genuinely ambiguous.
                    // Verify the original icon tokens retain their meanings through the source-aware path.
                    string source = Regex.Replace(row[4], @"\[([\w.]+)\]", m => GameIcons.Keyword(m.Groups[1].Value) ?? m.Value);
                    if (!source.Contains("<accessicon") || Format(source).Contains("Unlabeled icon"))
                        throw new Exception("Unresolved gameplay icon: " + row[0] + " " + row[2]);
                    sourceRequired++;
                }
                corpus++;
                if (row[1] != "SoReplacementStringsDataStringTable" && !row[4].Contains("<sprite")
                    && !Regex.IsMatch(row[4], @"\[[\w.]*icon\]", RegexOptions.IgnoreCase))
                {
                    Equal(actual, Clean(row[5]), row[0] + " complete phrase " + row[2]);
                    completePhrases++;
                }
                // Inserted labels may add words; native wording and dynamic placeholders must survive in order.
                var expectedWords = Regex.Matches(Clean(row[5]), @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value).ToArray();
                var actualWords = Regex.Matches(actual, @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value).ToArray();
                int position = 0;
                foreach (string word in actualWords) if (position < expectedWords.Length && word == expectedWords[position]) position++;
                if (position != expectedWords.Length) throw new Exception("Native wording lost: " + row[0] + " " + row[2]);
            }
        }
        Console.WriteLine("PASS: " + checks + " exact text regressions (" + completePhrases + " complete native phrases), plus wording-preservation checks on "
            + corpus + " icon-bearing entries across five locales; " + sourceRequired + " shared-sprite entries retain their original token meanings. No Unity process or screen-reader output.");
    }
}
