using System;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;
using GameScreen = ShinyShoe.SwapScreen;

namespace InkboundAccess.Screens
{
    /// <summary>Completes the full-slot binding draft through the game's binding-hand buttons.</summary>
    [HarmonyPatch]
    public static class BindingSwapScreen
    {
        private static GameScreen _screen;
        private static DraftReadContext _comps;
        private static SwapScreenVisual _visual;
        private static AbilityHandScreenVisual _hand;
        private static Panel _root;
        private static int _generation;
        private static bool _dirty;

        internal static bool BlocksWorldInput => _screen != null && !_screen.IsClosing
            && _screen.SwapType == GameScreen.SwapScreenType.Ability && _visual != null && _visual.IsVisible();

        private static bool Ready => _screen != null && _screen.SwapType == GameScreen.SwapScreenType.Ability
            && !_screen.IsClosing && _visual != null
            && DraftPresentation.CanBrowse(_visual, _visual.GetAbilityCardUI())
            && _hand != null && !_hand.isLocked;

        private static AbilityUI Resolve(int slot)
        {
            if (_hand == null) return null;
            foreach (var ui in _hand.handPileUI.AbilityUIs)
                if (ui != null && ui.AbilityLocationIndex == slot && ui.AbilityData != null) return ui;
            return null;
        }

        private static void Build()
        {
            int generation = ++_generation;
            var root = new Panel("bindingswap")
            {
                Layer = 50,
                Label = GameText.Of(_visual.abilitySwapLabel),
                Enabled = new Dynamic<bool>(() => Ready),
            };
            var list = root.Add(new ListWidget("bindingswap:choices"));
            var incoming = _visual.GetAbilityCardUI();
            var readout = UpgradeDraftScreen.BindingCard(incoming);
            list.Add(new StaticText("bindingswap:incoming")
            {
                Label = Message.Join("\n", Message.Raw(Loc.T("swap.incoming_binding")), Message.Raw(readout.label)).Resolve(),
                Description = readout.description,
            });
            BindingArtwork.BindCard(list.Children[0], () => _visual == null ? null : _visual.GetAbilityCardUI());
            foreach (var ui in _hand.handPileUI.AbilityUIs)
            {
                if (ui == null || ui.AbilityData == null || !UpgradeDraftScreen.CanReplace(ui.AbilityLocationIndex)) continue;
                int slot = ui.AbilityLocationIndex;
                var handle = ui.AbilityHandle;
                var player = _comps.networkRo.LocalEntityHandleInWorld;
                string description;
                using (AbilityDataLocalizationContext.GetFromPool(ui.AbilityData, handle, player, player,
                    DamagePreviewType.AbilityData, _comps.worldStateRo, _comps.localizationRo, _comps.assetLibrary, out var context))
                    description = GameText.Format(ui.AbilityData.DescriptionKey, context);
                description = GameText.BindingKeywords(description, ui.AbilityData, player, _comps.worldStateRo, _comps.assetLibrary);
                var button = new Button("bindingswap:slot:" + slot, () => Guard(() =>
                {
                    if (!Ready || generation != _generation || !UpgradeDraftScreen.CanReplace(slot)) return;
                    var current = Resolve(slot);
                    if (current == null || current.AbilityHandle != handle || !current.GetGameUIButton().CanBeActivated()) return;
                    DraftPresentation.PrepareForAction(_visual);
                    if (Ready && generation == _generation && UpgradeDraftScreen.CanReplace(slot)
                        && Resolve(slot)?.AbilityHandle == handle) GameButtons.Click(Resolve(slot).GetGameUIButton());
                }))
                {
                    Label = GameText.Key(ui.AbilityData.NameKey),
                    Description = Message.Join("\n", Message.Raw(GameText.WillCost(WillCost(ui))),
                        Message.Raw(GameText.Cooldown(ui.AbilityData.CooldownTurnCount)),
                        Message.Raw(description)).Resolve(),
                    Enabled = new Dynamic<bool>(() => Ready && generation == _generation && UpgradeDraftScreen.CanReplace(slot)
                        && Resolve(slot)?.AbilityHandle == handle && Resolve(slot).GetGameUIButton().CanBeActivated()),
                };
                button.SetFocusSound(() => Resolve(slot)?.GetGameUIButton().PlayHoverAudio());
                BindingArtwork.Bind(button, () => Resolve(slot)?.AbilityData,
                    () => BindingArtwork.Alternate(Resolve(slot)?.AbilityData, _comps.networkRo.LocalEntityHandleInWorld, _comps.worldStateRo),
                    () => _comps.networkRo.LocalEntityHandleInWorld, () => Resolve(slot)?.AbilityHandle ?? Handle<AbilityInUse>.Invalid);
                list.Add(button);
            }
            list.DefaultIndex = 1;
            root.Add(new Button("bindingswap:cancel", () => Guard(Cancel))
            {
                Label = new Dynamic<string>(() => GameText.DialogOption("Cancel")),
                Enabled = new Dynamic<bool>(() => Ready && !_visual.requireModificationTaken),
            });
            root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                When = e => Ready && !_visual.requireModificationTaken,
                Action = e => { e.Prevent(); Guard(Cancel); },
            });
            if (_root != null)
            {
                var children = list.GetChildren();
                list.ClearChildren(destroy: false);
                _root.Children[0].ReplaceChildren(children, announce: false);
                _root.Label = root.Label;
                root.Destroy();
                _dirty = false;
                return;
            }
            ScreenLifecycle.Track(_visual, root);
            try { UIManager.Instance.Add(root); }
            catch { if (root.Manager != null) root.RemoveFromParent(destroy: true); throw; }
            _root = root;
            _dirty = false;
        }

        private static void Cancel()
        {
            if (Ready && !_visual.requireModificationTaken)
            {
                DraftPresentation.PrepareForAction(_visual);
                if (Ready) _visual.OnCloseScreenInput?.Invoke();
            }
        }

        private static int WillCost(AbilityUI ui)
        {
            if (_comps.worldStateRo != null)
                foreach (var cost in UnitResourceDBHelper.GetAbilityAdjustedResourceCosts(ui.AbilityData,
                    _comps.networkRo.LocalEntityHandleInWorld, _comps.worldStateRo.GetUnitCombatDBRo(), _comps.worldStateRo.GetAbilityDBRo()))
                    if (cost.ResourceType == ResourceType.ManaPoints) return cost.Amount;
            return ui.AbilityData.GetUnadjustedCostForResource(ResourceType.ManaPoints);
        }

        internal static void Tick() => Guard(() =>
        {
            if (_screen == null || _visual == null || _screen.IsClosing
                || _screen.SwapType != GameScreen.SwapScreenType.Ability)
            {
                Remove();
                return;
            }
            if ((_root == null || _dirty) && Ready && UIManager.Instance != null) Build();
        });

        private static void Remove()
        {
            _dirty = false;
            if (_root == null) return;
            if (!_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _generation++;
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[BindingSwapScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        private static void Register(GameScreen __instance, SwapScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Remove();
            _screen = __instance;
            _visual = visual;
            _comps = DraftReadContext.Capture(comps);
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(AbilityHandScreen), "OnRegisterVisual")]
        private static void RegisterHand(AbilityHandScreenVisual visual) { _hand = visual; }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "HandleEventOpenSwapScreen")]
        private static void Open(GameScreen __instance, EventOpenSwapScreen ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen || comps.networkRo.LocalEntityHandleInWorld != ev.PlayerEntityHandle) return;
            _comps = DraftReadContext.Capture(comps);
            _generation++;
            _dirty = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "HandleEventCloseSwapScreen")]
        private static void Close(GameScreen __instance, EventCloseSwapScreen ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen || comps.networkRo.LocalEntityHandleInWorld != ev.PlayerEntityHandle) return;
            Remove();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(SwapScreenVisual), nameof(SwapScreenVisual.OnDestroyInternal))]
        private static void Destroy(SwapScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            Remove();
            _screen = null;
            _comps = null;
            _visual = null;
            _hand = null;
        });
    }
}
