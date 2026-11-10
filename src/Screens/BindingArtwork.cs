using System;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>Binding artwork lookup and custom review-buffer registration.</summary>
    internal static class BindingArtwork
    {
        internal static Widget Bind(Widget widget, Func<Data.AbilityData> resolve, Func<bool> alternate = null,
            Func<EntityHandle> owner = null, Func<ShinyShoe.Ares.WorldHandle.Handle<AbilityInUse>> handle = null)
        {
            return InkboundAccess.Buffers.ItemBufferSources.Attach(widget, () =>
            {
                var subject = new InkboundAccess.Buffers.ItemBufferSources.Subject {
                    Binding = resolve(), Alternate = alternate?.Invoke() == true,
                    Owner = owner == null ? EntityHandle.InvalidEntity : owner(),
                    Handle = handle == null ? ShinyShoe.Ares.WorldHandle.Handle<AbilityInUse>.Invalid : handle() };
                return subject;
            });
        }
        internal static string Describe(Data.AbilityData data, bool alternate = false)
        {
            string key = data == null ? null : "artwork.binding." + data.Guid + (alternate ? ".alternate" : "");
            return Loc.T(key != null && LocalizationManager.Has("ui", key) ? key : "artwork.unavailable");
        }

        internal static bool Alternate(Data.AbilityData data, EntityHandle owner, WorldState.IReadonly world) =>
            data != null && data.UseVisualStateOverride && world != null && owner.IsValid
            && world.GetUnitCombatDBRo().GetHasEntity(owner)
            && AbilityDBHelper.TryGetAbilityVisualOverride(owner, data, world.GetStatusEffectDBRo(), out var visual)
            && visual != null;

        internal static void BindCard(Widget widget, Func<CardUI> resolve)
        {
            Bind(widget, () => resolve()?.AbilityData, () =>
            {
                var card = resolve();
                var data = card?.AbilityData;
                if (data == null || !data.UseVisualStateOverride) return false;
                // Use the native requested asset while loading, then the assigned sprite identity.
                // Drafts can deliberately show base art even when the owner has an override status.
                string address = data.AbilityDataVisualStateOverride.AssetAddressIconLargeOverride;
                string requested = card.mainArtSpriteHelper.assetReferenceSprite;
                string name = card.mainArt.sprite != null ? card.mainArt.sprite.name : null;
                return UsesAlternateAsset(requested, name, address);
            }, () => resolve()?.OwnerEntHandle ?? EntityHandle.InvalidEntity,
                () => resolve()?.AbilityInUseHandle ?? ShinyShoe.Ares.WorldHandle.Handle<AbilityInUse>.Invalid);
        }

        internal static bool UsesAlternateAsset(string requested, string assignedName, string alternateAddress) =>
            !string.IsNullOrEmpty(requested) ? requested == alternateAddress
            : !string.IsNullOrEmpty(assignedName) && !string.IsNullOrEmpty(alternateAddress)
                && alternateAddress.EndsWith("[" + assignedName + "]", StringComparison.Ordinal);
    }
}
