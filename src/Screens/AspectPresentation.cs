using System.Collections.Generic;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using AbilityData = ShinyShoe.Ares.SharedSOs.AbilityData;
using CharacterClassData = ShinyShoe.Ares.SharedSOs.CharacterClassData;
using HelperData = ShinyShoe.Ares.SharedSOs.HelperData;

namespace InkboundAccess.Screens
{
    /// <summary>Native passive and starter-binding text shared by aspect selection and read-only previews.</summary>
    internal static class AspectPresentation
    {
        /// <summary>The class's passive: its first default status effect the UI shows, as the class icon tooltip does.</summary>
        internal static string Passive(CharacterClassData data, EntityHandle player, WorldState.IReadonly world, ShinyShoe.SharedDataLoader.AssetLibrary assets, out string name)
        {
            name = "";
            foreach (var effect in data.DefaultStatusEffects)
            {
                var statusEffect = effect.StatusEffectData;
                if (statusEffect == null || statusEffect.GetVisualizeInUILocation() == VisualizeInUILocation.None) continue;
                using (StatusEffectDataLocalizationContext.GetFromPool(statusEffect, player, player, world, assets, out var context))
                {
                    name = Loc.T("class_select.passive_name", new { name = GameText.Format(statusEffect.NameKey, context) });
                    var text = Loc.T("class_select.passive", new
                    {
                        name = GameText.Format(statusEffect.NameKey, context),
                        description = GameText.Format(statusEffect.DescriptionKey, context),
                    });
                    return GameText.WithKeywords(text, statusEffect.GetAdditionalHelperDatas(), context);
                }
            }
            return "";
        }

        /// <summary>A starter binding's Will cost, cooldown, base description and keywords.</summary>
        internal static string Ability(AbilityData ability, EntityHandle player, WorldState.IReadonly world, LocalizationSystem.State.IReadonly localization, ShinyShoe.SharedDataLoader.AssetLibrary assets)
        {
            int mana = 0;
            foreach (var cost in ability.GetResourceCosts())
            {
                if (cost.ResourceType != ResourceType.ManaPoints) continue;
                mana = cost.Amount;
                break;
            }
            var name = GameText.Key(ability.NameKey);
            int cooldown = ability.CooldownTurnCount;
            using (AbilityDataLocalizationContext.GetFromPool(ability, Handle<AbilityInUse>.Invalid, player, player, DamagePreviewType.AbilityData,
                       world, localization, assets, out var context))
            {
                context.SetUseBaseAmount(setUseBaseAmount: true);
                var description = GameText.Format(ability.DescriptionKey, context);
                var text = cooldown > 0
                    ? Loc.T("class_select.ability_cooldown", new { name, mana, cooldown, description })
                    : Loc.T("class_select.ability", new { name, mana, description });
                // The keywords the card's hover tooltip explains, such as a status effect it inflicts.
                var helpers = new List<HelperData>();
                StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(ability, player, world.GetStatusEffectDBRo(), helpers);
                return GameText.WithKeywords(text, helpers, context, sourceKey: ability.DescriptionKey, assets: assets);
            }
        }

    }
}
