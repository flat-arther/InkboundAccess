using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// Read-only game services retained by a draft adapter. Native Components are pooled and their
    /// derived fields are cleared on release; never retain the callback's Components object itself.
    /// </summary>
    internal sealed class DraftReadContext
    {
        internal readonly WorldState.IReadonly worldStateRo;
        internal readonly AbilityDB.IReadonly abilityDbRo;
        internal readonly AbilityDraftDB.IReadonly abilityDraftDbRo;
        internal readonly AssetLibrary assetLibrary;
        internal readonly LocalizationSystem.State.IReadonly localizationRo;
        internal readonly NetworkSystem.State.IReadonly networkRo;

        private DraftReadContext(WorldState.IReadonly world, AbilityDB.IReadonly abilities, AbilityDraftDB.IReadonly drafts,
            AssetLibrary assets, LocalizationSystem.State.IReadonly localization, NetworkSystem.State.IReadonly network)
        {
            worldStateRo = world;
            abilityDbRo = abilities;
            abilityDraftDbRo = drafts;
            assetLibrary = assets;
            localizationRo = localization;
            networkRo = network;
        }

        internal static DraftReadContext Capture(ShinyShoe.UpgradeDraftScreen.Components comps) =>
            new DraftReadContext(comps.worldStateRo, comps.abilityDbRo, comps.abilityDraftDbRo,
                comps.assetLibrary, comps.localizationRo, comps.networkRo);

        internal static DraftReadContext Capture(ShinyShoe.SwapScreen.Components comps) =>
            new DraftReadContext(comps.worldStateRo, null, null, comps.assetLibrary, comps.localizationRo, comps.networkRo);

        internal static DraftReadContext Capture(ShinyShoe.InventoryHandScreen.Components comps) =>
            new DraftReadContext(comps.worldStateRo, comps.worldStateRo.GetAbilityDBRo(), null,
                comps.assetLibrary, comps.localizationRo, comps.networkRo);

        internal static DraftReadContext Capture(ClientApplicationState app, WorldState.IReadonly world) =>
            new DraftReadContext(world, world.GetAbilityDBRo(), null, app.AssetLibrary, app.GetLocalizationRo(), app.GetNetworkRo());
    }
}
