using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using InkboundAccess.Localization;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;

namespace InkboundAccess.Screens
{
    /// <summary>Native card text and set branches shared by draft, replacement and equipment views.</summary>
    internal static class ItemPresentation
    {
        internal static (string label, string description) Card(CardUI card, DraftReadContext readContext,
            bool comparison = false, RarityType? passiveRarity = null)
        {
            var player = card.OwnerEntHandle;
            var parts = new List<Message> { Message.Raw(GameText.Of(card.titleLabel)) };
            if (comparison) parts.Insert(0, Message.Raw(GameText.Key("UI_UpgradeDraftScreen_CurrentBinding")));
            var rarity = card.AbilityUpgradeData?.Rarity ?? card.ItemData?.Rarity ?? card.AbilityData?.Rarity;
            if (card.PassiveStatusEffectData != null && card.AbilityUpgradeData == null && passiveRarity.HasValue)
                rarity = passiveRarity;
            if (rarity.HasValue)
            {
                var name = card.rarityVisualData.GetNameKey(rarity.Value);
                if (name != null) parts.Add(Message.Raw(TextUtil.StripRichText(name.GetLocalizedString())));
            }
            if (card.HasCostArea()) parts.Add(Message.Raw(GameText.Of(card.costLocEvent)));
            if (card.soldBanner.activeSelf) parts.Add(Message.Raw(Banner(card.soldBanner)));
            else if (card.disabledBanner.activeSelf && !comparison) parts.Add(Message.Raw(Banner(card.disabledBanner)));
            if (card.questIcon.activeSelf) parts.Add(Message.Raw(Loc.T("draft.quest")));
            if (card.AbilityUpgradeData != null && AbilityDBHelper.TryGetAbilityInUse(player, card.AbilityInUseHandle,
                readContext.abilityDbRo, readContext.assetLibrary, out var binding))
                parts.Add(Message.Raw(GameText.Key(binding.NameKey)));
            string label = Message.Join("\n", parts.ToArray()).Resolve();

            string description;
            if (card.PassiveStatusEffectData != null)
            {
                using (StatusEffectDataLocalizationContext.GetFromPool(card.PassiveStatusEffectData, player, player,
                    readContext.worldStateRo, readContext.assetLibrary, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else if (card.AbilityData != null)
            {
                using (AbilityDataLocalizationContext.GetFromPool(card.AbilityData, ShinyShoe.Ares.WorldHandle.Handle<AbilityInUse>.Invalid,
                    player, player, DamagePreviewType.AbilityData, readContext.worldStateRo, readContext.localizationRo,
                    readContext.assetLibrary, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else if (card.ItemData is ShinyShoe.Ares.SharedSOs.EquipmentData equipment)
            {
                using (EquipmentDataLocalizationContext.GetFromPool(player, equipment, card.ItemEntityHandle,
                    DamagePreviewType.EquipmentData, readContext.worldStateRo, readContext.assetLibrary, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else if (card.ItemData != null)
            {
                using (GenericItemDataLocalizationContext.GetFromPool(card.ItemData, card.ItemEntityHandle, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else description = GameText.Of(card.descriptionLabel);
            if (card.PassiveStatusEffectData != null)
                description = GameText.EffectKeywords(description, card.PassiveStatusEffectData, player, readContext.worldStateRo, readContext.assetLibrary);
            else if (card.AbilityData != null)
                description = GameText.BindingKeywords(description, card.AbilityData, player, readContext.worldStateRo, readContext.assetLibrary);
            else if (card.ItemData is ShinyShoe.Ares.SharedSOs.EquipmentData itemData)
                description = GameText.EquipmentKeywords(description, itemData, player, readContext.worldStateRo, readContext.assetLibrary);
            string details = Message.Join("\n",
                Message.Raw(card.abilityAreaParent.activeSelf && card.AbilityData != null
                    ? GameText.WillCost(card.AbilityData.GetUnadjustedCostForResource(ResourceType.ManaPoints)) : ""),
                Message.Raw(card.cooldownArea.activeSelf && card.AbilityData != null
                    ? GameText.Cooldown(card.AbilityData.CooldownTurnCount) : ""),
                Message.Raw(description)).Resolve();
            return (label, details);
        }

        internal static string ReadVestigeSets(TreeItem item, CardUI card)
            => ReadVestigeSets(item, card.VestigeIcons.Where(icon => icon != null && icon.gameObject.activeSelf
                && icon.VestigeSetState != null).Select(icon => icon.VestigeSetState), card.OwnerEntHandle);

        internal static string ReadVestigeSets(TreeItem item, IEnumerable<VestigeSetState> states,
            EntityHandle owner)
        {
            var names = new List<Message>();
            int index = 0;
            foreach (var state in states)
            {
                string id = item.Id + ":set:" + state.vestigeSetData.Guid;
                TreeItem set;
                if (index < item.Children.Count && item.Children[index].Id == id)
                    set = (TreeItem)item.Children[index];
                else
                {
                    // Membership is stable for a card; discard only a changed suffix on a native refresh.
                    while (item.Children.Count > index) item.Remove(item.Children[index], destroy: true);
                    set = item.Add(new TreeItem(id));
                }
                string name = GameText.Key(state.vestigeSetData.HelperData.NameKey);
                names.Add(Message.Raw(name));
                set.Label = name;
                var data = state.vestigeSetData;
                InkboundAccess.Buffers.ItemBufferSources.Set(set, () => data, () => owner);
                index++;
            }
            while (item.Children.Count > index) item.Remove(item.Children[index], destroy: true);
            if (names.Count > 0) names.Insert(0, Message.Raw(Loc.T("items.sets_header")));
            return Message.Join("\n", names.ToArray()).Resolve();
        }

        private static string Banner(UnityEngine.GameObject banner)
        {
            var parts = new List<Message>();
            foreach (var text in banner.GetComponentsInChildren<TMPro.TMP_Text>()) parts.Add(Message.Raw(GameText.Of(text)));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

    }
}
