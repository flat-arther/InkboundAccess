using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Buffers
{
    internal static class ItemBufferSources
    {
        internal sealed class Subject
        {
            internal Data.AbilityData Binding;
            internal Data.EquipmentData Equipment;
            internal Data.TrinketData Trinket;
            internal Data.StatusEffectData Effect;
            internal Data.VestigeSetData Set;
            internal EntityHandle Owner = EntityHandle.InvalidEntity, Item = EntityHandle.InvalidEntity;
            internal Handle<AbilityInUse> Handle = Handle<AbilityInUse>.Invalid;
            internal bool Alternate;
            internal WorldState.IReadonly World;
            internal AssetLibrary Assets;
            internal RarityType? Rarity;
            internal string ArtworkAddress, ArtworkSprite;
            /// <summary>Screen-specific lines placed before a trinket's description, such as its unlock cost.</summary>
            internal string Preface;
        }

        private sealed class Source { internal Func<Subject> Resolve; internal IReadOnlyList<ReviewBuffer> Snapshot; }
        private static readonly ConditionalWeakTable<Widget, Source> Sources = new ConditionalWeakTable<Widget, Source>();

        internal static IReadOnlyList<ReviewBuffer> Snapshot(Subject subject)
        {
            Prepare(subject);
            return Build(subject).Select(buffer =>
            {
                var lines = buffer.GetLines().ToArray();
                return new ReviewBuffer(buffer.Key, buffer.Label, () => lines);
            }).ToArray();
        }

        internal static void AttachSnapshot(Widget widget, IReadOnlyList<ReviewBuffer> buffers)
        {
            Sources.Remove(widget);
            Sources.Add(widget, new Source { Snapshot = buffers });
            widget.DescriptionOverride = null;
        }

        internal static Widget Attach(Widget widget, Func<Subject> resolve)
        {
            bool needsRenderer = !Sources.TryGetValue(widget, out var source) || source.Snapshot != null;
            if (source != null) source.Resolve = resolve;
            else
            {
                source = new Source { Resolve = resolve };
                Sources.Add(widget, source);
            }
            source.Snapshot = null;
            if (needsRenderer) widget.DescriptionOverride = () => Tooltip(source);
            widget.BindGameAction("PingEquipment", available: () => Screens.ChatScreen.CanPingItem(widget));
            return widget;
        }
        internal static void Detach(Widget widget)
        {
            Sources.Remove(widget);
            widget.DescriptionOverride = null;
            widget.UnbindGameAction("PingEquipment");
        }

        private static string Tooltip(Source source)
        {
            try
            {
                return DescribeTooltip(source.Resolve());
            }
            catch (Exception error)
            {
                Plugin.Log.LogError($"[Item tooltip] {error}");
                return null;
            }
        }

        internal static string DescribeTooltip(Subject subject)
        {
            if (subject == null) return null;
            if (subject.Binding == null && subject.Equipment == null && subject.Trinket == null && subject.Effect == null && subject.Set == null) return null;
            Prepare(subject);
            if (subject.Assets == null || subject.World == null) return null;
            var sections = Build(subject, tooltip: true).ToArray();
            var parts = new List<Message>();
            for (int i = 0; i < sections.Length; i++)
            {
                if (i > 0) parts.Add(Message.Raw(sections[i].Label));
                parts.AddRange(sections[i].GetLines().Select(line => Message.Raw(line)));
            }
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        internal static Widget Equipment(Widget widget, Func<Data.EquipmentData> resolve, Func<EntityHandle> owner = null,
            Func<EntityHandle> item = null) => Attach(widget, () => new Subject { Equipment = resolve(),
                Owner = owner == null ? EntityHandle.InvalidEntity : owner(), Item = item == null ? EntityHandle.InvalidEntity : item() });
        internal static Widget Trinket(Widget widget, Func<Data.TrinketData> resolve, Func<EntityHandle> owner = null,
            Func<string> preface = null)
        {
            Attach(widget, () => new Subject { Trinket = resolve(), Owner = owner == null ? EntityHandle.InvalidEntity : owner(),
                Preface = preface?.Invoke() });
            widget.UnbindGameAction("PingEquipment");
            return widget;
        }
        internal static Widget Effect(Widget widget, Func<Data.StatusEffectData> resolve, Func<EntityHandle> owner = null,
            Func<RarityType?> rarity = null, Func<string> artwork = null) => Attach(widget, () => new Subject { Effect = resolve(),
                Owner = owner == null ? EntityHandle.InvalidEntity : owner(), Rarity = rarity?.Invoke(),
                ArtworkAddress = artwork?.Invoke() });
        internal static Widget Set(Widget widget, Func<Data.VestigeSetData> resolve, Func<EntityHandle> owner = null) =>
            Attach(widget, () => new Subject { Set = resolve(), Owner = owner == null ? EntityHandle.InvalidEntity : owner() });
        internal static Widget Inventory(Widget widget, Func<InventoryItemUI> resolve, Func<EntityHandle> owner = null) =>
            Attach(widget, () => {
                var ui = resolve();
                return ui == null ? null : new Subject { Binding = ui.AbilityData, Equipment = ui.ItemData as Data.EquipmentData,
                    Trinket = ui.TrinketData, Item = ui.ItemEntityHandle, Owner = owner == null ? EntityHandle.InvalidEntity : owner() };
            });
        internal static void Card(Widget widget, Func<CardUI> resolve)
        {
            if (resolve()?.AbilityData != null) { BindingArtwork.BindCard(widget, resolve); return; }
            Attach(widget, () => {
                var card = resolve();
                return card == null ? null : new Subject { Equipment = card.ItemData as Data.EquipmentData, Trinket = card.TrinketData,
                    Effect = card.PassiveStatusEffectData, Item = card.ItemEntityHandle, Owner = card.OwnerEntHandle,
                    ArtworkAddress = card.mainArtSpriteHelper.assetReferenceSprite,
                    ArtworkSprite = card.mainArt.sprite != null ? card.mainArt.sprite.name : null,
                    Rarity = card.AbilityUpgradeData?.Rarity };
            });
        }

        private static Source Find(Widget widget)
        {
            for (var current = widget; current != null; current = current.Parent)
                if (Sources.TryGetValue(current, out var source)) return source;
            return null;
        }

        internal static Subject ResolveForPing(Widget widget)
        {
            for (var current = widget; current != null; current = current.Parent)
            {
                if (!Sources.TryGetValue(current, out var source)) continue;
                var subject = source.Resolve?.Invoke();
                // Augment and set descendants use their containing binding or equipment.
                // Trinkets and copied snapshots have no native item-ping representation.
                if (subject == null || (subject.Binding == null && subject.Equipment == null)) continue;
                Prepare(subject);
                return subject;
            }
            return null;
        }

        internal static bool HasSubject(Widget widget)
        {
            try
            {
                var source = Find(widget);
                if (source?.Snapshot != null) return true;
                var subject = source?.Resolve?.Invoke();
                return subject != null && (subject.Binding != null || subject.Equipment != null || subject.Effect != null
                    || subject.Trinket != null || subject.Set != null);
            }
            catch { return false; }
        }
        internal static IEnumerable<ReviewBuffer> Collect(Widget widget)
        {
            if (widget == null || widget.Manager == null || widget.IsHidden()) return Array.Empty<ReviewBuffer>();
            var source = Find(widget);
            if (source?.Snapshot != null) return source.Snapshot;
            var subject = source?.Resolve?.Invoke();
            if (subject == null) return Array.Empty<ReviewBuffer>();
            Prepare(subject);
            return Build(subject);
        }

        private static void Prepare(Subject subject)
        {
            var app = WorldModel.Application;
            if (app == null) return;
            subject.World = subject.World ?? app.GetWorldClientRo().GetPredictedWorldStateRo();
            subject.Assets = subject.Assets ?? app.AssetLibrary;
            if (!subject.Owner.IsValid) subject.Owner = app.GetNetworkRo().LocalEntityHandleInWorld;
            GameText.Localization = app.GetLocalizationRo();
        }

        internal static Subject Live(EntityHandle owner, WorldState.IReadonly world = null, AssetLibrary assets = null) =>
            new Subject { Owner = owner, World = world, Assets = assets };

        private static bool LiveOwner(Subject subject) => subject.World != null && subject.Owner.IsValid
            && subject.World.GetUnitCombatDBRo().GetHasEntity(subject.Owner);

        private static IEnumerable<ReviewBuffer> Build(Subject subject, bool tooltip = false)
        {
            if (subject.Assets == null || subject.World == null) yield break;
            var related = new List<Data.AbilityData>();
            string id, label;
            IReadOnlyList<string> lines;
            if (subject.Binding != null)
            {
                id = "binding:" + subject.Binding.Guid;
                label = GameText.Key(subject.Binding.NameKey);
                lines = BindingLines(subject, tooltip);
            }
            else if (subject.Equipment != null)
            {
                id = "equipment:" + subject.Equipment.Guid;
                label = GameText.Key(subject.Equipment.NameKey);
                lines = EquipmentLines(subject, tooltip);
            }
            else if (subject.Trinket != null)
            {
                id = "trinket:" + subject.Trinket.Guid;
                label = GameText.Key(subject.Trinket.NameKey);
                lines = TrinketLines(subject, related, tooltip);
            }
            else if (subject.Effect != null)
            {
                id = "augment:" + subject.Effect.Guid;
                label = GameText.Key(subject.Effect.NameKey);
                lines = EffectLines(subject, tooltip);
            }
            else if (subject.Set != null)
            {
                id = "set:" + subject.Set.Guid; label = GameText.Key(subject.Set.HelperData.NameKey);
                var setLines = new List<string>(); var keywords = new List<ItemKeywords.Entry>();
                using (UnitEntityLocalizationContext.GetFromPool(subject.Owner, subject.Owner, DamagePreviewType.HelperData,
                    subject.Assets, subject.World, out var context))
                {
                    if (!tooltip) setLines.Add(label);
                    AddSet(setLines, keywords, subject.Set, subject, context, embedded: false);
                    AddKeywords(setLines, keywords, context, tooltip);
                }
                lines = setLines;
            }
            else yield break;
            // Collection already snapshots these lines once per review gesture.
            string key = "item:" + subject.Owner.Handle + ":" + id;
            yield return new ReviewBuffer(key, label, () => lines);
            foreach (var binding in related.GroupBy(b => b.Guid).Select(g => g.First()))
            {
                var referenced = Live(subject.Owner, subject.World, subject.Assets);
                referenced.Binding = binding; // A reference describes the base binding, not an equipped slot.
                yield return new ReviewBuffer(key + ":binding:" + binding.Guid, GameText.Key(binding.NameKey), () => BindingLines(referenced, tooltip));
            }
        }

        private static List<Data.HelperData> Helpers(Subject subject)
        {
            var helpers = new List<Data.HelperData>();
            StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(subject.Binding, subject.Owner,
                subject.World.GetStatusEffectDBRo(), helpers);
            return helpers;
        }

        internal static IReadOnlyList<string> BindingLines(Subject subject, bool tooltip = false)
        {
            var data = subject.Binding;
            var world = subject.World;
            var abilities = world.GetAbilityDBRo();
            bool live = LiveOwner(subject) && subject.Handle.IsValid
                && abilities.TryGetAbilityInUseDataId(subject.Owner, subject.Handle, out var currentId) && currentId == data.Guid;
            int will = data.GetUnadjustedCostForResource(ResourceType.ManaPoints);
            if (live)
                foreach (var cost in UnitResourceDBHelper.GetAbilityAdjustedResourceCosts(data, subject.Owner,
                    world.GetUnitCombatDBRo(), abilities))
                    if (cost.ResourceType == ResourceType.ManaPoints) will = cost.Amount;
            int remaining = live ? abilities.GetAbilityCooldownTurnCount(subject.Owner, subject.Handle) : 0;
            var tag = data.GetActionTags().FirstOrDefault(t => t != null && !string.IsNullOrWhiteSpace(t.AssetAddressIcon));
            string type = tag == null ? Loc.T("items.binding") : Loc.T("format.binding_type", new { type = GameText.Key(tag.NameKey) });
            var lines = BindingHeader(type, will, remaining, data.CooldownTurnCount);
            bool critical = live && abilities.TryGetAbilityInUseWillCrit(subject.Owner, subject.Handle, out var charged) && charged;
            if (!tooltip) lines.Insert(0, GameText.BindingName(GameText.Key(data.NameKey), critical));
            using (AbilityDataLocalizationContext.GetFromPool(data, live ? subject.Handle : Handle<AbilityInUse>.Invalid,
                subject.Owner, subject.Owner, live ? DamagePreviewType.AbilityState : DamagePreviewType.AbilityData,
                world, GameText.Localization, subject.Assets, out var context))
            {
                if (!live) context.SetUseBaseAmount(true);
                string descriptionKey = subject.Alternate && data.UseVisualStateOverride
                    ? data.AbilityDataVisualStateOverride.DescriptionKey : data.DescriptionKey;
                lines.Add(GameText.Format(descriptionKey, context));
                AddKeywords(lines, tooltip ? ItemKeywords.TooltipGraph(descriptionKey, Helpers(subject), subject.Assets)
                    : ItemKeywords.Expand(descriptionKey, Helpers(subject), subject.Assets), context, tooltip);
            }
            if (!tooltip) lines.Add(Art("binding", data.Guid, subject.Alternate));
            return lines;
        }

        internal static List<string> BindingHeader(string type, int will, int remaining, int turns) =>
            new List<string> { type, GameText.WillCost(will), Cooldown(remaining, turns) };

        internal static string Cooldown(int remaining, int turns) => remaining > 0
            ? Loc.T("items.cooldown", new { remaining, turns }) : Loc.T("items.cooldown_total", new { turns });

        private static string Art(string category, string id, bool alternate = false)
        {
            string key = "artwork." + category + "." + id + (alternate ? ".alternate" : "");
            return Loc.T("items.art", new { text = Loc.T(Loc.Has(key) ? key : "artwork.unavailable") });
        }

        internal static IReadOnlyList<string> EquipmentLines(Subject subject, bool tooltip = false, bool artwork = true)
        {
            var data = subject.Equipment;
            var lines = new List<string>();
            if (!tooltip)
            {
                lines.Add(GameText.Key(data.NameKey));
                lines.Add(RarityName(subject.Rarity ?? data.Rarity));
            }
            ILocalizationParameterContext context;
            IDisposable pool;
            if (subject.Item.IsValid)
            {
                pool = EquipmentDataLocalizationContext.GetFromPool(subject.Owner, data, subject.Item,
                    DamagePreviewType.EquipmentData, subject.World, subject.Assets, out var equipmentContext);
                context = equipmentContext;
            }
            else
            {
                pool = UnitEntityLocalizationContext.GetFromPool(subject.Owner, subject.Owner,
                    DamagePreviewType.EquipmentData, subject.Assets, subject.World, out var unitContext);
                context = unitContext;
            }
            using (pool)
            {
                var stats = data.GetEquipmentAttributeStatEntries().Where(s => s.IsPrimaryAttribute).Select(s => (data: s.StatData, amount: s.Value)).ToList();
                if (subject.Item.IsValid && subject.World.GetEquipmentDBRo().GetHasEntity(subject.Item))
                    foreach (var stat in subject.World.GetEquipmentDBRo().GetEquipmentDynamicStats(subject.Item).GetDynamicStatsRo())
                        if (subject.Assets.TryGetData<Data.StatData>(stat.StatDataGuid, out var statData)) stats.Add((statData, stat.StatValue));
                lines.Add(EquipmentDescription(stats, GameText.Format(data.DescriptionKey, context)));
                var keywords = (tooltip ? ItemKeywords.TooltipGraph(data.DescriptionKey, data.AdditionalHelperDatas, subject.Assets)
                    : ItemKeywords.Expand(data.DescriptionKey, data.AdditionalHelperDatas, subject.Assets,
                        stats.Select(s => s.data))).ToList();
                var sets = data.GetVestigeSetDatas();
                if (sets.Count > 0)
                {
                    if (tooltip) lines.Add(Loc.T("items.sets_header"));
                    foreach (var set in sets.GroupBy(s => s.Guid).Select(g => g.First()))
                        AddSet(lines, keywords, set, subject, context, tooltip);
                }
                AddKeywords(lines, keywords, context, tooltip);
            }
            if (!tooltip && artwork) lines.Add(Art(data.EquipmentType == EquipmentType.Usable || data.EquipmentType == EquipmentType.WorldItem
                ? "consumable" : "vestige", data.Guid));
            return lines;
        }

        internal static string RarityName(RarityType rarity) => Loc.T("items.rarity." + rarity);

        internal static string EquipmentDescription(IEnumerable<(Data.StatData data, int amount)> stats, string effect)
        {
            var parts = stats.GroupBy(s => s.data.Guid).Select(g => Message.Raw(Loc.T("swap.stat",
                new { amount = g.Sum(s => s.amount).ToString("+0;-#;0"), stat = GameText.Key(g.First().data.NameKey) }))).ToList();
            parts.Add(Message.Raw(effect));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        private static IReadOnlyList<string> EffectLines(Subject subject, bool tooltip = false)
        {
            var effect = subject.Effect;
            var lines = new List<string>();
            if (!tooltip)
            {
                lines.Add(GameText.Key(effect.NameKey));
                if (subject.Rarity.HasValue) lines.Add(RarityName(subject.Rarity.Value));
            }
            using (StatusEffectDataLocalizationContext.GetFromPool(effect, subject.Owner, subject.Owner, subject.World, subject.Assets, out var context))
            {
                lines.Add(GameText.Format(effect.DescriptionKey, context));
                AddKeywords(lines, tooltip ? ItemKeywords.TooltipGraph(effect.DescriptionKey, effect.GetAdditionalHelperDatas(), subject.Assets)
                    : ItemKeywords.Expand(effect.DescriptionKey, effect.GetAdditionalHelperDatas(), subject.Assets), context, tooltip);
            }
            if (!tooltip) lines.Add(Loc.T("items.art", new { text = AugmentArtwork.Describe(
                subject.ArtworkAddress ?? effect.AssetAddressIconLarge, subject.ArtworkSprite) }));
            return lines;
        }

        private static IReadOnlyList<string> TrinketLines(Subject subject, List<Data.AbilityData> related, bool tooltip = false)
        {
            var data = subject.Trinket;
            var lines = new List<string>();
            if (!tooltip) lines.Add(GameText.Key(data.NameKey));
            if (!string.IsNullOrEmpty(subject.Preface)) lines.AddRange(subject.Preface.Split('\n'));
            using (TrinketDataLocalizationContext.GetFromPool(subject.Owner, data, DamagePreviewType.TrinketData,
                subject.World, subject.Assets, out var context))
            {
                lines.Add(GameText.Prepared(GameText.Localization.LocalizeSafe(data.DescriptionKey), context));
                var keywords = tooltip ? ItemKeywords.TooltipGraph(data.DescriptionKey, data.AdditionalHelperDatas, subject.Assets, separateBindings: true)
                    : ItemKeywords.Expand(data.DescriptionKey, data.AdditionalHelperDatas, subject.Assets, separateBindings: true);
                var setKeywords = new List<ItemKeywords.Entry>();
                var sets = data.VestigeSetDatas.Concat(keywords.Where(k => k.Set != null).Select(k => k.Set)).GroupBy(s => s.Guid).Select(g => g.First());
                foreach (var set in sets) AddSet(lines, setKeywords, set, subject, context, tooltip);
                foreach (var entry in keywords.Where(k => k.Binding != null)) related.Add(entry.Binding);
                AddKeywords(lines, keywords.Where(k => k.Set == null && k.Binding == null).Concat(setKeywords), context, tooltip);
            }
            if (!tooltip) lines.Add(Art("trinket", data.Guid));
            return lines;
        }

        private static void AddSet(List<string> lines, List<ItemKeywords.Entry> keywords, Data.VestigeSetData set,
            Subject subject, ILocalizationParameterContext context, bool tooltip = false, bool embedded = true)
        {
            if (tooltip)
            {
                lines.Add(GameText.Key(set.HelperData.NameKey));
                return;
            }
            int count = 0;
            if (LiveOwner(subject) && subject.World.GetUnitCombatDBRo().TryGetStatsRo(subject.Owner, out var stats))
                count = stats.GetSetBonusStatEntriesRo().Where(s => s.StatDataGuid == set.SetBonusStatGuid).Select(s => s.StatValue).FirstOrDefault();
            AddSetDetails(lines, set, count, context, embedded);
            foreach (var tier in set.SetTiers)
                keywords.AddRange(ItemKeywords.Expand(tier.HelperData.FirstOrDefault()?.DescriptionKey,
                    tier.HelperData.Skip(1), subject.Assets));
        }

        private static void AddSetDetails(List<string> lines, Data.VestigeSetData set, int count,
            ILocalizationParameterContext context, bool embedded)
        {
            var details = new List<string> { Loc.T("draft.set_count", new { count }) };
            for (int i = 0; i < set.SetTiers.Count; i++)
            {
                var tier = set.SetTiers[i];
                string description = GameText.Format(tier.HelperData.FirstOrDefault()?.DescriptionKey, context);
                string bonus = Loc.T(count >= tier.StatThreshold ? "draft.set_threshold_earned" : "draft.set_threshold",
                    new { threshold = tier.StatThreshold, description });
                details.Add(i == 0
                    ? Message.Join("\n", Message.Raw(Loc.T("items.set_bonuses_header")), Message.Raw(bonus)).Resolve()
                    : bonus);
            }
            if (embedded)
            {
                details.Insert(0, GameText.Key(set.HelperData.NameKey));
                lines.Add(Message.Join("\n", details.Select(text => Message.Raw(text)).ToArray()).Resolve());
            }
            else lines.AddRange(details);
        }

        private static void AddKeywords(List<string> lines, IEnumerable<ItemKeywords.Entry> keywords,
            ILocalizationParameterContext context, bool tooltip = false)
        {
            lines.AddRange(tooltip ? ItemKeywords.TooltipEntries(keywords, context) : ItemKeywords.TextEntries(keywords, context));
        }
    }
}
