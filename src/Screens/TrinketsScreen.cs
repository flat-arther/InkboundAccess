using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;
using NativeScreen = ShinyShoe.TrinketsScreen;

namespace InkboundAccess.Screens
{
    /// <summary>Trinkets grouped by equipment state, with an independent favorites list.</summary>
    [HarmonyPatch]
    internal static class TrinketsScreen
    {
        private static NativeScreen _screen;
        private static TrinketsScreenVisual _visual;
        // These services are independent of the native pooled callback Components.
        private static WorldState.IReadonly _world;
        private static ShinyShoe.SharedDataLoader.AssetLibrary _assets;
        private static Panel _root;
        private static string _identity, _lastFocus;
        private static bool _building;
        private static readonly Dictionary<string, string> Details = new Dictionary<string, string>();

        private static bool Ready => _screen != null && _screen.IsOpen() && _screen.isInitialized
            && _visual != null && _visual.hasFirstSet && _visual.IsVisible()
            && _visual.IsInteractable();

        private static TrinketVisualEntry Resolve(string guid) => _visual == null ? null
            : _visual.originalTrinketVisualEntries.FirstOrDefault(e => e.trinketData.Guid == guid);

        private static string Id(string guid, bool favorite) => "trinkets:" + (favorite ? "favorite:" : "item:") + guid;

        private static string Label(string guid)
        {
            var entry = Resolve(guid);
            if (entry == null) return "";
            return Message.Join("\n", Message.Raw(GameText.Key(entry.trinketData.NameKey)),
                Message.Raw(!entry.isUnlocked ? Loc.T("trinkets.locked")
                    : entry.isEquipped ? Loc.T("trinkets.equipped") : "")).Resolve();
        }

        private static string Tooltip(string guid)
        {
            var entry = Resolve(guid);
            if (entry == null) return "";
            if (!Details.TryGetValue(guid, out string text))
            {
                var data = entry.trinketData;
                using (TrinketDataLocalizationContext.GetFromPool(_visual.playerEntHandle, data,
                    DamagePreviewType.TrinketData, _world, _assets, out var context))
                    text = GameText.WithKeywords(Message.Join("\n",
                        // LocalizeSafe expands native data-name references (e.g. [Invocation GUID])
                        // before our parameter/icon formatter handles numbers and text icons.
                        Message.Raw(GameText.Prepared(GameText.Localization.LocalizeSafe(data.DescriptionKey), context)),
                        Message.Raw(GameText.Prepared(GameText.Localization.LocalizeSafe(data.FlavorTextKey), context))).Resolve(), data.AdditionalHelperDatas, context,
                        sourceKey: data.DescriptionKey, assets: _assets);
                Details[guid] = text;
            }
            return Message.Join("\n", Message.Raw(text), Message.Raw(entry.isUnlocked ? ""
                : Loc.T(entry.trinketData.TrinketCurrencyCost == 1 ? "trinkets.unlock_cost_one" : "trinkets.unlock_cost",
                    new { amount = entry.trinketData.TrinketCurrencyCost }))).Resolve();
        }

        private static bool Preview(string guid)
        {
            if (!Ready) return false;
            var entry = Resolve(guid);
            if (entry == null || !_visual.trinketVisualEntries.Contains(entry)) return false;
            _visual.FocusTrinket(entry, _world, _assets);
            if (_visual.paginationHelper.RefreshNextTick) _visual.RenderCurrentPage();
            return _visual.lastTrinketEntry == entry;
        }

        private static GameUIButton Slot(string guid) => _visual?.trinketSelectionUIs
            .FirstOrDefault(ui => ui != null && ui.gameObject.activeInHierarchy && ui.Entry?.trinketData.Guid == guid)
            ?.GetItem().GetGameUIButton();

        private static GameUIButton NavigationButton() => _visual?.trinketSelectionUIs
            .FirstOrDefault(ui => ui != null && ui.gameObject.activeInHierarchy)?.GetItem().GetGameUIButton();

        private static void Act(string guid, bool favorite)
        {
            if (!Ready || UIManager.Instance?.GetTop() != _root || !Preview(guid)) return;
            var entry = Resolve(guid);
            var button = favorite ? _visual.favoriteCheckbox.Button : _visual.unlockButton;
            if (!button.CanBeActivated())
            {
                // The row remains inspectable even when its Unlock action is unavailable.
                UIManager.Instance.FocusedWidget?.Announce(SpeechElement.Description);
                return;
            }
            // Explicit data avoids a queued input signal acting on a later preview. These are
            // the same controller callbacks as ApplyScreenInput, preserving native commands,
            // confirmation, and equip/unlock/unequip audio. Favorite state waits for inventory.
            button.PlaySelectAudio();
            if (favorite) _visual.OnFavoriteButtonSelected?.Invoke(entry.trinketData);
            else _visual.OnActionButtonPressed?.Invoke(entry.trinketData);
        }

        private static Widget Row(TrinketVisualEntry entry, bool favorite)
        {
            string guid = entry.trinketData.Guid;
            Widget row = favorite ? (Widget)new MenuItem(Id(guid, true)) : new TreeItem(Id(guid, false));
            row.Label = new Dynamic<string>(() => Label(guid));
            row.Description = new Dynamic<string>(() => Tooltip(guid));
            ItemBufferSources.Trinket(row, () => Resolve(guid)?.trinketData, () => _visual.playerEntHandle);
            var itemTooltip = row.DescriptionOverride;
            row.DescriptionOverride = () =>
            {
                var current = Resolve(guid);
                return Message.Join("\n", Message.Raw(itemTooltip()), Message.Raw(current == null || current.isUnlocked ? ""
                    : Loc.T(current.trinketData.TrinketCurrencyCost == 1 ? "trinkets.unlock_cost_one" : "trinkets.unlock_cost",
                        new { amount = current.trinketData.TrinketCurrencyCost }))).Resolve();
            };
            // Categories have no activation subscriber. Only a focused leaf may mutate state.
            row.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) Guard(() => Act(guid, false)); });
            row.Bind(new InputBinding
            {
                Id = "Favorite", Key = Key.Enter, Ctrl = true, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "trinkets.toggle_favorite", When = e => row.IsFocused,
                Action = e => { e.Prevent(); Guard(() => Act(guid, true)); },
            });
            row.SetFocusSound(() => Slot(guid)?.PlayHoverAudio());
            row.OnFocus.Subscribe(e =>
            {
                if (e.When != EventWhen.Before || e.Direction != FocusDirection.Enter) return;
                _lastFocus = row.Id;
                if (!_building) Guard(() => Preview(guid));
            });
            return row;
        }

        private static TreeItem Category(string key, IEnumerable<TrinketVisualEntry> entries, HashSet<string> expanded)
        {
            var category = new TreeItem("trinkets:" + key) { Label = Loc.T("trinkets." + key) };
            foreach (var entry in entries) category.Add(Row(entry, false));
            category.SetExpanded(expanded.Contains(category.Id), silent: true);
            category.SetFocusSound(() => NavigationButton()?.PlayHoverAudio());
            // Expansion/collapse are accessible actions without a corresponding native category.
            category.OnExpanded.Subscribe(e => NavigationButton()?.PlaySelectAudio());
            category.OnCollapsed.Subscribe(e => NavigationButton()?.PlaySelectAudio());
            category.OnFocus.Subscribe(e =>
            { if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter) _lastFocus = category.Id; });
            return category;
        }

        private static string TreeLabel() => Message.Join("\n", Message.Raw(GameText.UI("UI_TrinketsScreen_Title")),
            Message.Raw(GameText.Of(_visual.currencyLocEvent)),
            Message.Raw(TextUtil.StripRichText(_visual.keyDescriptionLocString.GetLocalizedString()))).Resolve();

        private static void Build()
        {
            var manager = UIManager.Instance;
            bool first = _root == null;
            var focused = first ? null : manager.FocusedWidget;
            bool hasFocus = !first && _root.Contains(focused);
            string key = hasFocus ? focused.Id : _lastFocus;
            var oldFavorites = first ? new string[0] : _root.Find(w => w.Id == "trinkets:favorites")
                .Children.Select(w => w.Id).ToArray();
            int favoriteIndex = Array.IndexOf(oldFavorites, key);
            var expanded = new HashSet<string>(first ? Enumerable.Empty<string>()
                : _root.Walk().OfType<TreeItem>().Where(i => i.Expanded).Select(i => i.Id));
            var entries = _visual.originalTrinketVisualEntries.ToArray();
            var tree = new Tree("trinkets:all") { Label = new Dynamic<string>(TreeLabel) };
            tree.SetFocusSound(() => NavigationButton()?.PlayHoverAudio());
            foreach (var entry in entries.Where(e => e.isEquipped && e.isUnlocked)) tree.Add(Row(entry, false));
            var unequipped = Category("unequipped", entries.Where(e => e.isUnlocked && !e.isEquipped), expanded);
            if (unequipped.Children.Count > 0) tree.Add(unequipped);
            var locked = Category("locked", entries.Where(e => !e.isUnlocked), expanded);
            if (locked.Children.Count > 0) tree.Add(locked);
            if (tree.Children.Count == 0) tree.Add(new TreeItem("trinkets:empty") { Label = Loc.T("trinkets.empty") });
            var favorites = new ListWidget("trinkets:favorites") { Label = GameText.UI("UI_TrinketsScreen_FilterType_Favorites") };
            favorites.SetFocusSound(() => NavigationButton()?.PlayHoverAudio());
            foreach (var entry in entries.Where(e => e.isFavorite)) favorites.Add(Row(entry, true));
            int favoriteCount = favorites.Children.Count;
            if (favoriteCount == 0) favorites.Add(new StaticText("trinkets:favorites:empty") { Label = Loc.T("trinkets.no_favorites") });
            var close = new Button("trinkets:close", () => Guard(() =>
            { if (Ready) GameButtons.Click(_visual.xButton); }))
            { Label = new Dynamic<string>(() => GameText.DialogOption("Close")) }.Mirror(_visual.xButton);
            close.OnFocus.Subscribe(e =>
            { if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter) _lastFocus = close.Id; });
            if (first)
            {
                _root = new Panel("trinkets")
                {
                    Layer = 50, Label = new Dynamic<string>(() => GameText.Key("UI_TrinketsScreen_Title")),
                    Hidden = new Dynamic<bool>(() => !Ready),
                };
                _root.Bind(new InputBinding
                {
                    Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                    Action = e => { e.Prevent(); Guard(() => { if (Ready) GameButtons.Click(_visual.xButton); }); },
                });
            }
            var children = new Widget[] { tree, favorites, close };
            Widget target = children.SelectMany(w => w.Walk()).FirstOrDefault(w => w.Id == key);
            if (target == null && favoriteIndex >= 0 && favoriteCount > 0)
                target = favorites.Children[Math.Min(favoriteIndex, favoriteCount - 1)];
            if (target == null && first && favoriteCount > 0)
            {
                var equipped = entries.FirstOrDefault(e => e.isFavorite && e.isEquipped);
                target = equipped == null ? favorites.Children[0] : favorites.Find(w => w.Id == Id(equipped.trinketData.Guid, true));
            }
            target = target ?? tree.Children[0];
            string targetGuid = ResolveGuid(target.Id);
            if (targetGuid != null) Preview(targetGuid);
            _building = true;
            try
            {
                manager.Batch(() =>
                {
                    if (first) _root.AddChildren(children);
                    else
                    {
                        var rows = tree.GetChildren();
                        tree.ClearChildren(destroy: false);
                        _root.Children[0].ReplaceChildren(rows);
                        rows = favorites.GetChildren();
                        favorites.ClearChildren(destroy: false);
                        _root.Children[1].ReplaceChildren(rows);
                        _root.Children[1].Label = favorites.Label;
                        _root.Children[2].Label = close.Label;
                        string targetId = target.Id;
                        tree.Destroy(); favorites.Destroy(); close.Destroy();
                        target = _root.Find(w => w.Id == targetId) ?? _root.Children[0];
                    }
                    manager.PrepareFocus(_root, target.Id);
                    if (first) manager.Add(_root, focusTarget: target);
                    else if (hasFocus) manager.SetFocus(target, announce: target.Id != key);
                }, announce: first || target.Id != key);
            }
            finally { _building = false; }
            _lastFocus = target.Id;
            // Silent equivalent-focus restoration does not emit an Enter event for ancestors.
            if (_root.Contains(manager.FocusedWidget) && ResolveGuid(target.Id) is string guid) Preview(guid);
        }

        private static string ResolveGuid(string id) => id != null && (id.StartsWith("trinkets:item:")
            || id.StartsWith("trinkets:favorite:")) ? id.Substring(id.LastIndexOf(':') + 1) : null;

        internal static void Tick()
        {
            if (_visual == null) { if (_root != null) Shutdown(); return; }
            if (!Ready) { _root?.Refresh(); return; }
            // Both accessible projections use the full native backing list.
            if (_visual.currentFilter != TrinketsScreenVisual.FilterType.All)
                _visual.OnUpdateFilterType(TrinketsScreenVisual.FilterType.All, _world, _assets);
            string identity = _screen.lastHash + ":" + _visual.lastCurrencyAmount + ":" + GameText.Key("UI_TrinketsScreen_Title")
                + ":" + string.Join(";", _visual.originalTrinketVisualEntries.Select(e => e.trinketData.Guid
                    + ":" + e.isUnlocked + ":" + e.isEquipped + ":" + e.isFavorite));
            if (_root == null || identity != _identity)
            {
                Details.Clear();
                Build();
                _identity = identity;
            }
            _root.Refresh();
        }

        internal static void Shutdown()
        {
            _root?.RemoveFromParent(destroy: true);
            _root = null; _screen = null; _visual = null; _world = null; _assets = null;
            _identity = _lastFocus = null;
            Details.Clear();
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[TrinketsScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), nameof(NativeScreen.OnRegisterVisual))]
        private static void Register(NativeScreen __instance, TrinketsScreenVisual visual, NativeScreen.Components comps) => Guard(() =>
        {
            Shutdown();
            _screen = __instance; _visual = visual; _world = comps.worldStateRo; _assets = comps.assetLibrary;
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), nameof(NativeScreen.OnUnRegisterVisual))]
        private static void Unregister(NativeScreen __instance) => Guard(() => { if (__instance == _screen) Shutdown(); });
    }
}
