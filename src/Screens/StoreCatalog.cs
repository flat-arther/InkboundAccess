using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    internal static class StoreCatalog
    {
        internal static string Key(StoreItemEntry entry) => entry?.cosmeticData?.Guid ?? entry?.cosmeticBundleData?.Guid ?? "";
        internal static CosmeticSlotType Type(StoreItemEntry entry)
        {
            var slot = entry?.cosmeticData?.CosmeticSlotType ?? CosmeticSlotType.None;
            return CosmeticSlotTypeHelper.IsEmoteSlot(slot) ? CosmeticSlotType.Emote1 : slot;
        }
        internal static IEnumerable<StoreItemEntry> Entries(Data.CosmeticSetData set)
        {
            foreach (var cosmetic in set.CosmeticDatas)
            {
                int cost = cosmetic.CostData?.PremiumCurrencyCost ?? 0;
                yield return new StoreItemEntry { cosmeticData = cosmetic, currentCost = cost, originalCost = cost };
            }
            foreach (var bundle in set.CosmeticBundleDatas)
            {
                int cost = bundle.CostData?.PremiumCurrencyCost ?? 0;
                yield return new StoreItemEntry { cosmeticBundleData = bundle, currentCost = cost, originalCost = cost };
            }
        }
        internal static bool Matches(StoreItemEntry entry, ISet<CosmeticSlotType> types, ISet<CharacterClassType> aspects)
        {
            if (!types.Contains(Type(entry))) return false;
            var compatible = entry.cosmeticData?.CharacterClassFilter ?? entry.cosmeticBundleData?.CharacterClassFilter;
            return aspects.Count == 0 || compatible == null || compatible.Count == 0 || compatible.Any(aspects.Contains);
        }
        internal static bool Purchasable(int cost, bool owned, bool initialized, int balance, bool offline)
            => !owned && initialized && !offline && cost >= 0 && balance >= cost;
        internal static bool PriceMatches(StoreItemEntry entry, int quoted) => entry != null && entry.currentCost == quoted
            && (entry.cosmeticData?.CostData?.PremiumCurrencyCost ?? entry.cosmeticBundleData?.CostData?.PremiumCurrencyCost ?? 0) == quoted;
        internal static string Label(string name, string type, int cost, string currency, bool owned, bool initialized, int balance, bool offline,
            string ownedText, string freeText)
        {
            string price = owned ? ownedText : cost == 0 ? freeText
                : Loc.T("store.price", new { amount = cost.ToString("N0"), currency });
            string label = Loc.T("store.item_label", new { name, type, cost = price });
            string state = owned ? "" : offline ? Loc.T("store.offline") : !initialized ? Loc.T("store.balance_unavailable")
                : balance < cost ? Loc.T("store.cannot_afford") : "";
            return state.Length == 0 ? label : Loc.T("store.item_state", new { label, state });
        }
    }
}
