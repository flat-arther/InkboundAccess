using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using InkboundAccess;
using InkboundAccess.Buffers;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using NodeUI;
using NodeUI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;
using ShinyShoe.SharedDataLoader;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using Data = ShinyShoe.Ares.SharedSOs;

public static class ItemBufferChecks
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static int checks;
    static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks++; }
    static void Set(object target, string field, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var member = type.GetField(field, Instance | BindingFlags.DeclaredOnly);
            if (member != null) { member.SetValue(target, value); return; }
        }
        throw new MissingFieldException(field);
    }
    static T Data<T>(string id) where T : Data.BaseData
    {
        var data = (T)FormatterServices.GetUninitializedObject(typeof(T)); Set(data, "id", id); return data;
    }
    static Data.HelperData Helper(string id, string name, string description)
    {
        var helper = Data<Data.HelperData>(id); Set(helper, "titleKey", name); Set(helper, "descriptionKey", description); return helper;
    }
    sealed class Assets : AssetLibrary
    {
        internal Assets(Dictionary<Type, object> data) : base(false) { Set(this, "_baseDataTypeToBaseDatas", data); }
        protected override AssetLibraryManifest CreateManifest() => throw new NotSupportedException();
        protected override YamlTextResult LoadYamlTextOrBinary(AssetLibraryManifest.Entry entry) => throw new NotSupportedException();
    }
    sealed class Lookup : IReplacementStringLookup
    {
        internal readonly Dictionary<string, ReplacementStringData> Entries = new Dictionary<string, ReplacementStringData>();
        internal void Add(string token, string key) { var item = new ReplacementStringData(); Set(item, "_replacement", key); Entries[token] = item; }
        public bool TryGetReplacementString(string name, out ReplacementStringData data) => Entries.TryGetValue(name, out data);
    }
    sealed class Localization : LocalizationSystem.State.IReadonly
    {
        internal readonly Dictionary<string, string> Text = new Dictionary<string, string>();
        internal readonly Lookup Lookup = new Lookup();
        public IReplacementStringLookup ReplacementStringLookupRo => Lookup;
        public ILocSoGuidLookup LocSoGuidLookupRo => null;
        public IReadOnlyList<Locale> AvailableLanguages => Array.Empty<Locale>();
        public Locale GetCurrentLanguage() => null;
        public string GetInkKeyFromEnglish(string speaker, string english) => "";
        public TableReference FindTable(string key) => default;
        public string Localize(MsgLocalizedText text) => "";
        public string LocalizeList(IEnumerable<string> items) => string.Join("\n", items);
        public string Localize(string key, (string, object) first, params (string, object)[] more) => Localize(key);
        public string Localize(string key, ILocalizationParameterContext context = null, IEnumerable<object> args = null, bool applyParameters = true, string languageCode = null)
            => Text.TryGetValue(key ?? "", out var value) ? applyParameters ? ApplyParameters(value, context) : value : "";
        public string LocalizeToEnglish(string key, ILocalizationParameterContext context = null, IEnumerable<object> args = null, bool applyParameters = true)
            => Localize(key, context, args, applyParameters);
        public bool TryLocalize(string key, out string value) => TryLocalize(key, null, null, false, null, out value);
        public bool TryLocalize(string key, ILocalizationParameterContext context, IEnumerable<object> args, bool applyParameters, string languageCode, out string value)
        { value = Localize(key, context, args, applyParameters, languageCode); return Text.ContainsKey(key ?? ""); }
        public string ApplyParameters(string text, ILocalizationParameterContext context = null, IEnumerable<object> args = null)
            => Regex.Replace(text, @"\[([^\]]+)\]", m => Lookup.TryGetReplacementString(m.Groups[1].Value, out var entry) ? Localize(entry.ReplacementTextKey) : m.Value);
    }

    public static string Run(string pluginDir)
    {
        typeof(Plugin).GetField("Log", Static).SetValue(null, new ManualLogSource("ItemBufferChecks"));
        typeof(LocalizationManager).GetField("_root", Static).SetValue(null, System.IO.Path.Combine(pluginDir, "assets", "locale"));
        typeof(LocalizationManager).GetMethod("LoadLanguage", Static).Invoke(null,
            new[] { (object)"en-US", typeof(LocalizationManager).GetField("_fallbackTables", Static).GetValue(null) });
        Message.LocalizationResolver = LocalizationManager.Get;
        typeof(Plugin).Assembly.GetType("InkboundAccess.UI.NodeAdapter").GetMethod("Initialize", Static).Invoke(null, null);
        var config = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "item-buffer-" + Guid.NewGuid().ToString("N") + ".cfg"), false);
        typeof(Plugin).Assembly.GetType("InkboundAccess.Events.GameEventLog")
            .GetMethod("InitializeSettings", Static).Invoke(null, new object[] { config });
        var loc = new Localization();
        foreach (var pair in new[] { ("binding.name", "Runic Strike"), ("binding.desc", "Deal ten damage and inflict [outer]."),
            ("outer.name", "Outer"), ("outer.desc", "Inflicts [inner]."), ("inner.name", "Inner"), ("inner.desc", "Restores one Will. Mentions [outer]."),
            ("set.name", "Bastion"), ("set.desc", "Bastion set"), ("tier1.desc", "+1 Shielding"), ("tier2.desc", "+2 Shielding"),
            ("tier3.desc", "+3 Shielding"), ("tier5.desc", "+5 Shielding"), ("tier.extra", "+1 maximum HP"),
            ("trinket.name", "Trinket"), ("trinket.desc", "Start with [c1MVGCPC]."), ("item.name", "Vestige"), ("item.desc", "Inflict [outer].") }) loc.Text[pair.Item1] = pair.Item2;
        loc.Lookup.Add("outer", "outer.name"); loc.Lookup.Add("inner", "inner.name"); loc.Lookup.Add("c1MVGCPC", "binding.name");
        GameText.Localization = loc;
        var outer = Helper("outer", "outer.name", "outer.desc"); var inner = Helper("inner", "inner.name", "inner.desc");
        Data.StatData Stat(string id, string name, string description)
        {
            var stat = Data<Data.StatData>(id); Set(stat, "statName", name); Set(stat, "description", description); return stat;
        }
        loc.Text["physical.name"] = "Physical Damage";
        loc.Text["physical.desc"] = "Damage from Physical sources deal +1% damage per point.";
        loc.Text["shielding.name"] = "Shielding";
        loc.Text["shielding.desc"] = "Amount of Shield you start the turn with.";
        loc.Text["raw.name"] = "Raw stat";
        loc.Text["physical.alias"] = "Physical Damage";
        loc.Text["stats.desc"] = "[physical-helper] [physical] [outer] [shielding]";
        loc.Lookup.Add("physical", "physical.name"); loc.Lookup.Add("shielding", "shielding.name");
        loc.Lookup.Add("physical-helper", "physical.alias");
        var statHelper = Helper("physical-helper", "physical.alias", "physical.desc");
        Set(statHelper, "isStatHelper", true);
        var physical = Stat("physical", "physical.name", "physical.desc");
        var shielding = Stat("shielding", "shielding.name", "shielding.desc");
        var raw = Stat("raw", "raw.name", "");
        loc.Text["hemorrhage.name"] = "Hemorrhage";
        loc.Text["hemorrhage.status.desc"] = "On being hit, deal Bleed damage and lose one stack of [se]Hemorrhage[/se].";
        loc.Text["hemorrhage.binding.name"] = "Hemorrhage";
        loc.Text["hemorrhage.binding.desc"] = "Deal 718 damage. Inflict one stack of [se]Hemorrhage[/se]. [hemo-binding]";
        var hemorrhage = Helper("hemo-status", "hemorrhage.name", "hemorrhage.status.desc");
        Data.StatusEffectData Status(string id, Data.HelperData helper, VisualizeInUILocation location = VisualizeInUILocation.Default)
        {
            var status = Data<Data.StatusEffectData>(id); Set(status, "helperData", helper); Set(status, "visualizeInUILocation", location); return status;
        }
        foreach (var pair in new[] { ("hex.name", "Hex"), ("hex.desc", "Bonus [magic] to the target."),
            ("shatter.name", "Shatter"), ("shatter.desc", "Bonus [physical] to the target."),
            ("crit.name", "Critical Charge"), ("crit.desc", "Increases binding damage."),
            ("cooldown.name", "Cooldown"), ("cooldown.desc", "Turns until the binding can be used."),
            ("magic.name", "Magic Damage"), ("magic.desc", "Damage from magic sources."),
            ("chance.name", "Crit Chance"), ("chance.desc", "Chance to gain a Critical Charge."),
            ("movement.bad.name", "Movement"), ("movement.bad.desc", "+20 Movement Per Turn"),
            ("movement.name", "Movement"), ("movement.desc", "The distance you can move on your turn."),
            ("movement.token", "Movement"),
            ("order.desc", "[physical] [crit] [cooldown] [hex] [chance] [shatter] [movement]") }) loc.Text[pair.Item1] = pair.Item2;
        var hex = Helper("hex", "hex.name", "hex.desc"); var shatter = Helper("shatter", "shatter.name", "shatter.desc");
        var crit = Helper("crit", "crit.name", "crit.desc"); Set(crit, "isStatHelper", true);
        var cooldown = Helper("cooldown", "cooldown.name", "cooldown.desc"); Set(cooldown, "isStatHelper", true);
        var movementBad = Helper("movement-bad", "movement.bad.name", "movement.bad.desc");
        var movement = Helper("movement", "movement.name", "movement.desc"); Set(movement, "isStatHelper", true);
        var magic = Stat("magic", "magic.name", "magic.desc"); var chance = Stat("chance", "chance.name", "chance.desc");
        foreach (string token in new[] { "hex", "shatter", "crit", "cooldown", "magic", "chance" }) loc.Lookup.Add(token, token + ".name");
        loc.Lookup.Add("movement", "movement.token");
        var hemorrhageBinding = Data<Data.AbilityData>("hemo-binding");
        Set(hemorrhageBinding, "abilityName", "hemorrhage.binding.name");
        Set(hemorrhageBinding, "description", "hemorrhage.binding.desc");
        var binding = Data<Data.AbilityData>("c1MVGCPC");
        Set(binding, "abilityName", "binding.name"); Set(binding, "description", "binding.desc"); Set(binding, "cooldownTurnCount", 5);
        Set(binding, "actionTags", new List<Data.ActionTagData>()); Set(binding, "resourceCosts", new List<Data.ResourceCost>());
        Set(binding, "helperDatas", new List<Data.AbilityAdditionalHelperDataWrapper>());
        var set = Data<Data.VestigeSetData>("set"); Set(set, "helperData", Helper("sethelper", "set.name", "set.desc")); Set(set, "setBonusStat", "setstat");
        var tiers = new List<Data.VestigeSetTier>();
        foreach (int threshold in new[] { 1, 2, 3, 5 })
        {
            var tier = new Data.VestigeSetTier(); Set(tier, "statThreshold", threshold);
            var helpers = new List<Data.HelperData> { Helper("tier" + threshold, "set.name", "tier" + threshold + ".desc") };
            if (threshold == 2) helpers.Add(Helper("extra", "set.name", "tier.extra"));
            Set(tier, "helperData", helpers); tiers.Add(tier);
        }
        Set(set, "setBonusTiers", tiers);
        foreach (var pair in new[] { ("bleed.name", "Bleed"), ("bleed.desc", "Deal [physical] per stack after an enemy attacks."),
            ("vigor.name", "Vigor"), ("vigor.desc", "Restore HP on hitting and lose a stack."),
            ("attack.name", "Attack Binding"), ("attack.desc", "A binding that deals damage."),
            ("bleeddamage.name", "Bleed Damage"), ("bleeddamage.desc", "Additional damage per Bleed stack."),
            ("eviscerator.name", "Eviscerator"), ("eviscerator.desc", ""),
            ("eviscerator.trinket", "Gain [eviscerator] set bonus."),
            ("eviscerator.2.desc", "+5 [bleeddamage]"),
            ("eviscerator.3.desc", "+10 [bleeddamage]. Bonus [attack] damage against enemies with [bleed]."),
            ("eviscerator.6.desc", "+15 [bleeddamage]. Gain [vigor] when dealing Bleed damage.") }) loc.Text[pair.Item1] = pair.Item2;
        var bleed = Helper("bleed", "bleed.name", "bleed.desc"); var vigor = Helper("vigor", "vigor.name", "vigor.desc");
        var attack = Helper("attack", "attack.name", "attack.desc"); Set(attack, "isStatHelper", true);
        var bleedDamage = Stat("bleeddamage", "bleeddamage.name", "bleeddamage.desc");
        var eviscerator = Data<Data.VestigeSetData>("eviscerator");
        Set(eviscerator, "helperData", Helper("eviscerator-header", "eviscerator.name", "eviscerator.desc"));
        Set(eviscerator, "setBonusStat", "eviscerator-stat");
        var evisceratorTiers = new List<Data.VestigeSetTier>();
        var evisceratorHelpers = new List<Data.HelperData>();
        foreach (int threshold in new[] { 2, 3, 6 })
        {
            string key = "eviscerator." + threshold;
            loc.Text[key + ".name"] = "Eviscerator " + threshold;
            var helper = Helper(key, key + ".name", key + ".desc"); evisceratorHelpers.Add(helper);
            var tier = new Data.VestigeSetTier(); Set(tier, "statThreshold", threshold);
            Set(tier, "helperData", new List<Data.HelperData> { helper }); evisceratorTiers.Add(tier);
        }
        Set(eviscerator, "setBonusTiers", evisceratorTiers);
        // Like Molten's native tier, a secondary helper is a real status, not tier text.
        Set(evisceratorTiers[0], "helperData", new List<Data.HelperData> { evisceratorHelpers[0], bleed });
        foreach (string token in new[] { "bleed", "vigor", "attack", "bleeddamage", "eviscerator" }) loc.Lookup.Add(token, token + ".name");
        var item = Data<Data.EquipmentData>("item"); Set(item, "equipmentName", "item.name"); Set(item, "description", "item.desc");
        loc.Text["heat.name"] = "Heat"; loc.Text["heat.desc"] = "Build toward [full].";
        loc.Text["full.name"] = "Full Charge"; loc.Text["full.desc"] = "Adds [physical] and [crit].";
        loc.Text["hazard.name"] = "Hazard Aura"; loc.Text["hazard.desc"] = "Creates an aura and gains [heat].";
        loc.Text["special.desc"] = "[hazard] [hex] [heat] [chance] [crit] [full] [c1MVGCPC]";
        var heat = Helper("heat", "heat.name", "heat.desc");
        var full = Helper("full", "full.name", "full.desc");
        var hazard = Helper("hazard", "hazard.name", "hazard.desc");
        foreach (string token in new[] { "heat", "full", "hazard" }) loc.Lookup.Add(token, token + ".name");
        var trinket = Data<Data.TrinketData>("trinket"); Set(trinket, "trinketName", "trinket.name"); Set(trinket, "description", "trinket.desc");
        Set(trinket, "vestigeSetDatas", new List<Data.VestigeSetData> { set, set }); Set(trinket, "additionalHelperDatas", new List<Data.HelperData>());
        var assets = new Assets(new Dictionary<Type, object> {
            { typeof(Data.HelperData), new List<Data.HelperData> { movementBad, outer, inner, statHelper, hemorrhage, hex, shatter, crit, cooldown, movement, bleed, vigor, attack, heat, full, hazard }
                .Concat(evisceratorHelpers).ToList() },
            { typeof(Data.StatData), new List<Data.StatData> { physical, shielding, raw, magic, chance, bleedDamage } },
            { typeof(Data.StatusEffectData), new List<Data.StatusEffectData> { Status("outer-status", outer), Status("inner-status", inner),
                Status("hemorrhage-status", hemorrhage), Status("hex-status", hex), Status("shatter-status", shatter),
                Status("crit-native", crit), Status("movement-upgrade", movementBad, VisualizeInUILocation.None), Status("bleed-status", bleed), Status("vigor-status", vigor) } },
            { typeof(Data.AbilityData), new List<Data.AbilityData> { binding, hemorrhageBinding } }, { typeof(Data.VestigeSetData), new List<Data.VestigeSetData> { set, eviscerator } } });
        var assembly = typeof(Plugin).Assembly;
        var source = assembly.GetType("InkboundAccess.Buffers.ItemBufferSources");
        var subjectType = source.GetNestedType("Subject", BindingFlags.NonPublic);
        var lines = (List<string>)source.GetMethod("BindingHeader", Static).Invoke(null,
            new object[] { "Physical binding", 2, 3, 5 });
        Check(lines.Count == 3, "Binding metadata must have three entries");
        Check(lines[0] == "Physical binding", "Binding metadata begins with type alone");
        Check(lines[1].Contains("2") && lines[2] == "3 remaining\n5 turn cooldown", "Will/cooldown order");
        var readyHeader = (List<string>)source.GetMethod("BindingHeader", Static).Invoke(null,
            new object[] { "Physical binding", 2, 0, 5 });
        var tooltipHeader = (List<string>)source.GetMethod("BindingHeader", Static).Invoke(null,
            new object[] { "Physical binding", 2, 0, 5 });
        Check(readyHeader[2] == "5 turn cooldown" && tooltipHeader[2] == readyHeader[2],
            "Ready bindings must omit zero remaining in both layouts");
        Check(tooltipHeader[0] == "Physical binding" && !tooltipHeader.Any(line => line.Contains("Art description")),
            "Tooltip header must preserve binding type and omit artwork");
        Check(Loc.T("format.binding_type", new { type = "Physical Binding" }) == "Physical Binding",
            "Binding type must retain native wording without a Binding type prefix");
        var tooltipText = new StaticText("tooltip:static") { Label = "Binding", DescriptionOverride = () => Message.Join("\n",
            tooltipHeader.Select(line => Message.Raw(line)).ToArray()).Resolve() };
        Check(tooltipText.GetLabel().Contains("5 turn cooldown") && !tooltipText.GetLabel().Contains("Art description"),
            "Static item text must fold the projected tooltip into its label without artwork");
        Check((string)source.GetMethod("Cooldown", Static).Invoke(null, new object[] { 0, 0 }) == "0 turn cooldown",
            "Hiding zero remaining must not remove the total cooldown entry");
        var graphType = assembly.GetType("InkboundAccess.Screens.ItemKeywords");
        var graph = (IEnumerable)graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "binding.desc", new[] { outer, outer }, assets, null, false });
        var ids = graph.Cast<object>().Select(e => (string)e.GetType().GetField("Id", Instance).GetValue(e)).ToArray();
        Check(ids.SequenceEqual(new[] { "helper:outer", "helper:inner" }), "Nested references must be depth-first, deduplicated and cycle-safe");
        loc.Text["caption.desc"] = "Inflict [se]Outer[/se].";
        var captionGraph = (IEnumerable)graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "caption.desc", null, assets, null, false });
        Check(captionGraph.Cast<object>().Count() == 2, "Styled keyword captions must include nested explanations");
        var trinketGraph = (IEnumerable)graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "trinket.desc", null, assets, null, true });
        var references = trinketGraph.Cast<object>().ToArray();
        Check(references.Length == 1 && references[0].GetType().GetField("Binding", Instance).GetValue(references[0]) == binding,
            "Trinket reference should identify a binding without expanding its keywords inline");
        string tooltip = GameText.WithKeywords("effect", new[] { outer, outer }, null, sourceKey: "binding.desc", assets: assets);
        Check(tooltip.Split(new[] { "\nOuter\n" }, StringSplitOptions.None).Length == 2 && tooltip.Contains("\nInner\n"), "Tooltip omitted nested keyword or duplicated root");
        var statGraph = graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "stats.desc", new[] { outer }, assets, new[] { physical, shielding, physical, raw }, false });
        var statLines = (IReadOnlyList<string>)graphType.GetMethod("TextEntries", Static).Invoke(null,
            new object[] { statGraph, null, (Func<Data.StatData, string>)(stat => stat == physical ? "10" : stat == shielding ? "+2" : "0") });
        Check(statLines.Count == 5 && statLines[0].StartsWith("Outer\n") && statLines[1].StartsWith("Inner\n"),
            "All keywords must precede all stats, even a stat encountered before a keyword");
        Check(statLines[2] == "Physical Damage: 10\nDamage from Physical sources deal +1% damage per point.",
            "Physical Damage value/explanation must share one entry without duplicates");
        Check(statLines[3] == "Shielding: +2\nAmount of Shield you start the turn with.",
            "Signed stat amount/explanation must share one entry");
        Check(statLines[4] == "Raw stat: 0", "Stats with zero values and no explanation must remain reviewable");
        var definitionsOnly = (IReadOnlyList<string>)graphType.GetMethod("TextEntries", Static).Invoke(null, new object[] { statGraph, null, null });
        Check(definitionsOnly.Count == 4 && definitionsOnly[2].StartsWith("Physical Damage\n"),
            "A definition without an authoritative value must not invent one");
        var nativeOnly = new List<string>();
        source.GetMethod("AddKeywords", Static).Invoke(null, new object[] { nativeOnly, statGraph, null, false });
        Check(nativeOnly.SequenceEqual(definitionsOnly), "Bottom stat explanations must not repeat values already in the description");
        var vestigeStats = new[] { (physical, 12), (shielding, 1), (physical, 8) };
        string vestigeDescription = (string)source.GetMethod("EquipmentDescription", Static).Invoke(null, new object[] { vestigeStats, "" });
        Check(vestigeDescription == "+20 Physical Damage\n+1 Shielding",
            "Stat-only vestiges must retain all combined bonuses in their description entry");
        string effectAndStats = (string)source.GetMethod("EquipmentDescription", Static).Invoke(null, new object[] { vestigeStats, "Effect text" });
        Check(effectAndStats == vestigeDescription + "\nEffect text", "Retaining stats must not discard authored effect text");
        var hemorrhageGraph = graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "hemorrhage.binding.desc", new[] { hemorrhage }, assets, null, false });
        var hemorrhageLines = (IReadOnlyList<string>)graphType.GetMethod("TextEntries", Static).Invoke(null, new object[] { hemorrhageGraph, null, null });
        Check(hemorrhageLines.Count == 1 && hemorrhageLines[0].StartsWith("Hemorrhage\nOn being hit")
            && !hemorrhageLines[0].Contains("718"), "Same-named status must not resolve to or recurse through the binding");
        var physical2 = Stat("physical-copy2", "physical.name", "physical.desc");
        var physical3 = Stat("physical-copy3", "physical.name", "physical.desc");
        var duplicateGraph = graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { null, null, assets, new[] { physical, physical2, physical3 }, false });
        var duplicateLines = (IReadOnlyList<string>)graphType.GetMethod("TextEntries", Static).Invoke(null, new object[] { duplicateGraph, null, null });
        Check(duplicateLines.Count == 1, "Equivalent native stat definitions must not repeat under different IDs");
        var orderedGraph = graphType.GetMethod("Expand", Static).Invoke(null, new object[] { "order.desc", null, assets, null, false });
        var orderedLines = (IReadOnlyList<string>)graphType.GetMethod("TextEntries", Static).Invoke(null, new object[] { orderedGraph, null, null });
        Check(orderedLines.Take(2).Select(line => line.Split('\n')[0]).SequenceEqual(new[] { "Hex", "Shatter" }),
            "Hex and Shatter must precede all basic explanations despite being encountered later");
        Check(orderedLines.Skip(2).Select(line => line.Split('\n')[0]).SequenceEqual(
            new[] { "Physical Damage", "Critical Charge", "Cooldown", "Magic Damage", "Crit Chance", "Movement" }),
            "All basics must share one encounter-ordered group, without moving stats behind other basics");
        Check(orderedLines.Last() == "Movement\nThe distance you can move on your turn." && !orderedLines.Any(line => line.Contains("+20")),
            "Movement must use the native basic definition, never a same-named upgrade bonus");
        var tooltipKeywords = (IReadOnlyList<string>)graphType.GetMethod("TooltipEntries", Static).Invoke(null, new object[] { orderedGraph, null });
        Check(tooltipKeywords.Select(line => line.Split('\n')[0]).SequenceEqual(new[] { "Hex", "Shatter" }),
            "Tooltips must keep status effects and omit all basic mechanic/stat explanations");
        var tooltipAppend = new List<string>();
        source.GetMethod("AddKeywords", Static).Invoke(null, new object[] { tooltipAppend, orderedGraph, null, true });
        Check(tooltipAppend.SequenceEqual(tooltipKeywords) && orderedLines.Count > tooltipAppend.Count,
            "Tooltip projection must not remove basic explanations from buffers");
        var specialGraph = graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "special.desc", new[] { heat, full, hazard, heat }, assets, null, true });
        var specialTooltip = (IReadOnlyList<string>)graphType.GetMethod("TooltipEntries", Static).Invoke(null, new object[] { specialGraph, null });
        Check(specialTooltip.Select(line => line.Split('\n')[0]).SequenceEqual(new[] { "Hex", "Hazard Aura", "Heat", "Full Charge" }),
            "Tooltips must retain non-status special helpers and nested definitions once, with statuses first");
        Check(!specialTooltip.Any(line => line.StartsWith("Physical Damage\n") || line.StartsWith("Critical Charge\n")
            || line.StartsWith("Crit Chance\n") || line.StartsWith("Runic Strike\n")),
            "Special helper traversal must still omit base definitions and inline binding definitions");
        loc.Text["stats-only.desc"] = "+100 [crit]";
        var ownGraph = graphType.GetMethod("TooltipGraph", Static).Invoke(null,
            new object[] { "stats-only.desc", new[] { hex, shatter }, assets, false });
        var ownLines = (IReadOnlyList<string>)graphType.GetMethod("TooltipEntries", Static).Invoke(null, new object[] { ownGraph, null });
        Check(ownLines.Count == 0, "Stat-only vestige tooltips must not inherit supplemental set statuses");
        var explicitGraph = graphType.GetMethod("TooltipGraph", Static).Invoke(null,
            new object[] { "special.desc", new[] { heat, full, hazard, shatter }, assets, true });
        var explicitLines = (IReadOnlyList<string>)graphType.GetMethod("TooltipEntries", Static).Invoke(null, new object[] { explicitGraph, null });
        Check(explicitLines.SequenceEqual(specialTooltip), "Tooltip roots must come from item text while retaining nested special definitions");
        var tierTooltipGraph = graphType.GetMethod("TooltipGraph", Static).Invoke(null,
            new object[] { "eviscerator.trinket", evisceratorHelpers.Concat(new[] { bleed }), assets, true });
        var tierTooltipLines = (IReadOnlyList<string>)graphType.GetMethod("TooltipEntries", Static).Invoke(null, new object[] { tierTooltipGraph, null });
        Check(tierTooltipLines.Count == 0, "A set reference must not expand its tiers or supplemental statuses into the item tooltip");
        var setGraph = graphType.GetMethod("Expand", Static).Invoke(null,
            new object[] { "eviscerator.trinket", evisceratorHelpers.Concat(new[] { bleed }), assets, null, true });
        var setKeywords = (IReadOnlyList<string>)graphType.GetMethod("TextEntries", Static).Invoke(null, new object[] { setGraph, null, null });
        Check(!setKeywords.Any(line => line.StartsWith("Eviscerator")), "Set header and tiers must not leak into separate keyword entries");
        Check(setKeywords.Select(line => line.Split('\n')[0]).SequenceEqual(
            new[] { "Bleed", "Vigor", "Bleed Damage", "Attack Binding", "Physical Damage" }),
            "Suppressing tiers must preserve all nested statuses and basic definitions once, in order");
        var addSetDetails = source.GetMethod("AddSetDetails", Static);
        var fullSet = new List<string>();
        addSetDetails.Invoke(null, new object[] { fullSet, eviscerator, 2, null, false });
        var setKeywordsList = Activator.CreateInstance(typeof(List<>).MakeGenericType(graphType.GetNestedType("Entry", BindingFlags.NonPublic)));
        var setSubjectForLines = Activator.CreateInstance(subjectType, true); Set(setSubjectForLines, "Assets", assets);
        var setTooltipLines = new List<string>();
        source.GetMethod("AddSet", Static).Invoke(null, new object[] { setTooltipLines, setKeywordsList, eviscerator, setSubjectForLines, null, true, true });
        Check(setTooltipLines.SequenceEqual(new[] { "Eviscerator" }) && ((IList)setKeywordsList).Count == 0,
            "Item tooltips must list set names without breakdowns or set-derived keyword roots");
        setTooltipLines.Clear();
        source.GetMethod("AddSet", Static).Invoke(null, new object[] { setTooltipLines, setKeywordsList, eviscerator, setSubjectForLines, null, false, true });
        var setChildDefinitions = (IReadOnlyList<string>)graphType.GetMethod("TooltipEntries", Static).Invoke(null, new object[] { setKeywordsList, null });
        Check(setTooltipLines.Count == 1 && setTooltipLines[0].StartsWith("Eviscerator\nEarned set count: 0\nSet bonuses:\n")
            && setTooltipLines[0].Contains("+15 Bleed Damage") && setChildDefinitions.Any(line => line.StartsWith("Vigor\n")),
            "An item buffer uses one entry per set and retains the tier breakdown and its status explanations");
        setTooltipLines.Clear();
        source.GetMethod("AddSet", Static).Invoke(null, new object[] { setTooltipLines, setKeywordsList, eviscerator, setSubjectForLines, null, false, false });
        Check(setTooltipLines.First() == "Earned set count: 0",
            "Set child tooltip must begin with count because the row label already names the set");
        Check(fullSet.Count == 4 && fullSet[1].Contains("+5 Bleed Damage") && fullSet[2].Contains("+10 Bleed Damage")
            && fullSet[3].Contains("+15 Bleed Damage") && fullSet[3].Contains("Vigor")
            && !fullSet.Any(line => line.Contains("per stack after an enemy attacks")),
            "The breakdown must retain all tiers without merging secondary status definitions into the tier text");
        string setTooltip = GameText.WithKeywords("Trinket effect", evisceratorHelpers, null, sourceKey: "eviscerator.trinket", assets: assets);
        Check(!setTooltip.Contains("Eviscerator 2") && !setTooltip.Contains("+5 Bleed Damage") && setTooltip.Contains("Vigor"),
            "Shared tooltip explanations must omit tier breakdowns while retaining their keywords");
        Check(Loc.T("buffers.movement", new { remaining = "5", max = "8" }) == "Movement: 5 of 8 meters"
            && Loc.T("stats.movement_conversion", new { name = "Movement" }) ==
                "Movement is measured in tenths of a meter, so 10 is 1 meter.",
            "Movement reads remaining distance and allowance and explains the stat's units");
        var setEntries = new List<string>();
        addSetDetails.Invoke(null, new object[] { setEntries, set, 4, null, false });
        Check(setEntries.SequenceEqual(new[] { "Earned set count: 4", "Set bonuses:\n1: +1 Shielding\nEarned",
            "2: +2 Shielding\nEarned", "3: +3 Shielding\nEarned", "5: +5 Shielding" }),
            "Dedicated set review must have a count entry and one entry per tier with its own earned status and native tier text");
        var embeddedSet = new List<string>();
        addSetDetails.Invoke(null, new object[] { embeddedSet, set, 4, null, true });
        Check(embeddedSet.Single() == "Bastion\n" + string.Join("\n", setEntries), "Embedded set bonuses share one entry");
        var draftSets = assembly.GetType("InkboundAccess.Screens.ItemPresentation").GetMethods(Static)
            .Single(method => method.Name == "ReadVestigeSets" && method.GetParameters().Length == 3);
        var vestige = new Item("vestige");
        var state = new VestigeSetState(set, null);
        var owner = EntityHandle.InvalidEntity;
        Check((string)draftSets.Invoke(null, new object[] { vestige, new[] { state }, owner }) == "Sets:\nBastion",
            "Vestige descriptions must introduce their set names with a header");
        Check((string)draftSets.Invoke(null, new object[] { vestige, Array.Empty<VestigeSetState>(), owner }) == "",
            "Vestiges without sets must omit the header");
        var collection = new BufferCollection();
        var buffers = new[] {
            new ReviewBuffer("set", "Bastion", () => new[] { "Bastion" }.Concat(setEntries).ToArray()),
            new ReviewBuffer("trinket", "Trinket", () => new[] { "Trinket", "Description", embeddedSet[0] }),
            new ReviewBuffer("binding", "Runic Strike", () => lines) };
        using (collection.Register(() => buffers, 0))
        {
            Check(collection.Run(BufferCommand.FirstLine).Text == "Bastion", "Dedicated set buffer opens on its name");
            foreach (string entry in setEntries)
                Check(collection.Run(BufferCommand.NextLine).Text == entry, "Review moves through each threshold in the dedicated set buffer");
            Check(collection.Run(BufferCommand.Next).Text == "Trinket", "Review steps into the trinket buffer");
            Check(collection.Run(BufferCommand.NextLine).Text == "Description", "Trinket description second");
            Check(collection.Run(BufferCommand.NextLine).Text == embeddedSet[0], "Embedded set takes one review step");
            Check(collection.Run(BufferCommand.Next).Label == "Runic Strike", "Related binding cycle order");
        }
        var bindingSubject = Activator.CreateInstance(subjectType, true); Set(bindingSubject, "Binding", binding);
        var manager = new UIManager(); var root = new Panel("items"); var row = root.Add(new Item("binding"));
        var child = row.Add(new StaticText("details")); row.Expand(silent: true, skipAnnouncement: true);
        var attach = source.GetMethod("Attach", Static);
        var resolver = typeof(ItemBufferChecks).GetMethod("ResolveSubject", Static).MakeGenericMethod(subjectType);
        Current = bindingSubject;
        InkboundAccess.Input.ModInput.RegisterGameAction(new NodeUI.InputBinding {
            Id = "PingEquipment", Key = UnityEngine.InputSystem.Key.Enter, AlternateKey = UnityEngine.InputSystem.Key.P,
            Ctrl = true, AllowRepeat = false, Action = e => e.Prevent(),
        });
        var resolveDelegate = Delegate.CreateDelegate(typeof(Func<>).MakeGenericType(subjectType), resolver);
        attach.Invoke(null, new object[] { row, resolveDelegate });
        var renderer = row.DescriptionOverride;
        row.Description = "Original description";
        Check(row.GetDescription() == "Original description", "Unavailable item context must retain the ordinary description");
        attach.Invoke(null, new object[] { row, resolveDelegate });
        Check(ReferenceEquals(row.DescriptionOverride, renderer), "Resolver refresh must retain the description renderer");
        var setSubject = Activator.CreateInstance(subjectType, true); Set(setSubject, "Set", set);
        Current = setSubject;
        Check(row.GetDescription() == "Original description", "Unavailable standalone set context must retain its ordinary description");
        row.Description = "Refreshed original description";
        Check(row.GetDescription() == "Refreshed original description", "Set fallback descriptions must remain refreshable");
        Current = bindingSubject;
        manager.Add(root, announce: false, focusTarget: child);
        Check((bool)source.GetMethod("HasSubject", Static).Invoke(null, new object[] { child }), "Detail descendants must inherit typed context");
        Check(ReferenceEquals(source.GetMethod("ResolveForPing", Static).Invoke(null, new object[] { child }), bindingSubject),
            "Item ping resolves the containing item from detail focus outside Equipment");
        source.GetMethod("Set", Static).Invoke(null, new object[] { child, new Func<Data.VestigeSetData>(() => set), null });
        Check(ReferenceEquals(source.GetMethod("ResolveForPing", Static).Invoke(null, new object[] { child }), bindingSubject),
            "Set details resolve their native containing item rather than an unsupported set ping");
        source.GetMethod("Detach", Static).Invoke(null, new object[] { child });
        Check(!row.GetBindings().Any(b => b.Id.StartsWith("PingEquipment:")), "A binding preview without a live native handle exposes no ping action");
        bool pingAvailable = false;
        var availableRow = root.Add(new Item("live-availability"));
        availableRow.BindGameAction("PingEquipment", available: () => pingAvailable);
        Check(!availableRow.GetBindings().Any(b => b.Id.StartsWith("PingEquipment:")), "Unavailable contextual actions are absent from the binding list");
        pingAvailable = true;
        Check(availableRow.GetBindings().Count(b => b.Id.StartsWith("PingEquipment:")) == 2,
            "Available contextual actions expose both remapped chords without rebuilding the control");
        pingAvailable = false;
        Check(!availableRow.GetBindings().Any(b => b.Id.StartsWith("PingEquipment:")), "Both action chords disappear immediately when their native target becomes unavailable");
        Check(row.GetBindings().All(b => b.Key != UnityEngine.InputSystem.Key.F2), "Item buffers must not bind F2");
        Check(manager.FocusedWidget == child, "Buffer registration moved focus");
        Current = null;
        Check(!(bool)source.GetMethod("HasSubject", Static).Invoke(null, new object[] { child }), "Vanished item retained typed context");
        Check(source.GetMethod("ResolveForPing", Static).Invoke(null, new object[] { child }) == null, "Vanished item cannot supply a stale ping subject");
        source.GetMethod("Detach", Static).Invoke(null, new object[] { row });
        Check(row.DescriptionOverride == null && row.GetDescription() == "Refreshed original description",
            "Detaching item context must restore the ordinary widget description");
        Check(!row.GetBindings().Any(b => b.Id.StartsWith("PingEquipment:")), "Detaching item context removes its ping action");
        var snapshotRow = root.Add(new Item("snapshot"));
        source.GetMethod("AttachSnapshot", Static).Invoke(null, new object[] { snapshotRow,
            new[] { new ReviewBuffer("snapshot-item", "Saved item", () => new[] { "Copied description" }) } });
        Check(!snapshotRow.GetBindings().Any(b => b.Id.StartsWith("PingEquipment:"))
            && source.GetMethod("ResolveForPing", Static).Invoke(null, new object[] { snapshotRow }) == null,
            "Copied snapshots cannot fabricate a native item ping");
        var trinketRow = root.Add(new Item("trinket"));
        source.GetMethod("Trinket", Static).Invoke(null,
            new object[] { trinketRow, new Func<Data.TrinketData>(() => trinket), null, null });
        Check(source.GetMethod("ResolveForPing", Static).Invoke(null, new object[] { trinketRow }) == null
            && !trinketRow.GetBindings().Any(b => b.Id.StartsWith("PingEquipment:")),
            "Trinkets retain their existing controls without a ping action or subject");
        InkboundAccess.Input.ModInput.UnregisterGameAction("PingEquipment");
        manager.Clear();
        var reviewRoot = new Panel("review-refresh");
        var reviewRow = reviewRoot.Add(new Button("review:item") { Label = "Item", FocusKey = "review:item" });
        var otherRow = reviewRoot.Add(new Button("review:other") { Label = "Other item" });
        manager.Add(reviewRoot, announce: false, focusTarget: reviewRow);
        using (var review = (ReviewBuffers)Activator.CreateInstance(typeof(ReviewBuffers), Instance, null,
            new object[] { manager }, null))
        using (review.Collection.Register(() => new[] {
            new ReviewBuffer("test:trinket", "Trinket", () => new[] { "Art", "Effect" }),
            new ReviewBuffer("test:binding", "Related binding", () => new[] { "Type", "Will", "Cooldown" }),
            new ReviewBuffer("test:player", "Player", () => new[] { "HP", "Will" }) }, 6))
        {
            var capture = manager.CaptureFocus(reviewRoot);
            review.Collection.AutoSelect();
            Check(review.Collection.SelectShortcut(10).Label == Loc.T("buffers.chat"), "Select Chat directly from Interface");
            Check(review.Collection.Run(BufferCommand.Next).Label == Loc.T("log.title"), "Events follows Chat after all item sources");
            Check(review.Collection.Run(BufferCommand.Next).Label == Loc.T("buffers.interface"), "Events wraps to Interface when gameplay sources are unavailable");
            manager.RestoreFocus(reviewRoot, capture, announce: false);
            Check(review.Collection.Run(BufferCommand.Next).Label == "Trinket", "Refreshing the same focused row must preserve the cycle position");
            manager.RestoreFocus(reviewRoot, capture, announce: false);
            Check(review.Collection.Run(BufferCommand.Next).Label == "Related binding", "Related binding must remain reachable across refreshes");
            manager.RestoreFocus(reviewRoot, capture, announce: false);
            Check(review.Collection.Run(BufferCommand.NextLine).Text == "Will", "Refresh must preserve the selected buffer and line");
            manager.RestoreFocus(reviewRoot, capture, announce: false);
            Check(review.Collection.Run(BufferCommand.NextLine).Text == "Cooldown", "Refresh must retain a nonzero review line index");
            manager.RestoreFocus(reviewRoot, capture, announce: false);
            Check(review.Collection.Run(BufferCommand.Previous).Label == "Trinket", "Reverse cycling must preserve its position across refreshes");
            var replacement = new Button("review:replacement") { Label = "Item", FocusKey = "review:item" };
            otherRow = new Button("review:other") { Label = "Other item" };
            reviewRoot.ReplaceChildren(new[] { replacement, otherRow });
            Check(manager.FocusedWidget == replacement && review.Collection.Run(BufferCommand.Next).Label == "Related binding",
                "Equivalent widget replacement must retain review selection");
            manager.SetFocus(otherRow, announce: false);
            Check(review.Collection.Run(BufferCommand.NextLine).Label == Loc.T("buffers.interface"), "Actual focus movement must select its own context");
        }
        manager.Clear(); GameText.Localization = null;
        return checks + " item buffer checks passed";
    }
    static object Current;
    static T ResolveSubject<T>() => (T)Current;
}
