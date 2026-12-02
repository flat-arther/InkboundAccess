using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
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
        // Native state as last built, and actions awaiting their inventory result, by trinket GUID.
        private static readonly Dictionary<string, (bool unlocked, bool equipped, bool favorite)> States
            = new Dictionary<string, (bool, bool, bool)>();
        private static readonly Dictionary<string, bool> Pending = new Dictionary<string, bool>();

        private static bool Ready => _screen != null && _screen.IsOpen() && _screen.isInitialized
            && _visual != null && _visual.hasFirstSet && _visual.IsVisible()
            && _visual.IsInteractable();

        private static TrinketVisualEntry Resolve(string guid) => _visual == null ? null
            : _visual.originalTrinketVisualEntries.FirstOrDefault(e => e.trinketData.Guid == guid);

        private static string Id(string guid, bool favorite) => "trinkets:" + (favorite ? "favorite:" : "item:") + guid;

        private static string Label(string guid, bool favorite)
        {
            var entry = Resolve(guid);
            if (entry == null) return "";
            // Tree rows carry the native favorite mark; every Favorites row is one already.
            return Message.Join("\n", Message.Raw(GameText.Key(entry.trinketData.NameKey)),
                Message.Raw(!entry.isUnlocked ? Loc.T("trinkets.locked")
                    : entry.isEquipped ? Loc.T("trinkets.equipped") : ""),
                Message.Raw(!favorite && entry.isFavorite ? Loc.T("trinkets.favorite") : "")).Resolve();
        }

        /// <summary>Unlock cost and, when the balance falls short, the native red-cost cue in words.</summary>
        private static string Cost(TrinketVisualEntry entry)
        {
            if (entry == null || entry.isUnlocked) return "";
            long cost = entry.trinketData.TrinketCurrencyCost;
            return Message.Join("\n", Message.Raw(Loc.T(cost == 1 ? "trinkets.unlock_cost_one" : "trinkets.unlock_cost",
                new { amount = cost })), Message.Raw(Affordable(entry) ? "" : Loc.T("trinkets.not_enough_keys"))).Resolve();
        }

        private static bool Affordable(TrinketVisualEntry entry) => _visual.lastCurrencyAmount >= entry.trinketData.TrinketCurrencyCost;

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
            return Message.Join("\n", Message.Raw(Cost(entry)), Message.Raw(text)).Resolve();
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

        // For help: never previews, since that changes the native screen. The focused row is already previewed.
        private static bool CanUse(string guid, bool favorite)
        {
            var entry = Resolve(guid);
            return Ready && entry != null && (_visual.lastTrinketEntry != entry
                || (favorite ? _visual.favoriteCheckbox.Button : _visual.unlockButton).CanBeActivated());
        }

        private static void Act(string guid, bool favorite)
        {
            if (!Ready || UIManager.Instance?.GetTop() != _root || !Preview(guid)) return;
            var entry = Resolve(guid);
            var button = favorite ? _visual.favoriteCheckbox.Button : _visual.unlockButton;
            if (!button.CanBeActivated())
            {
                // The row remains inspectable even when its Unlock action is unavailable.
                if (!favorite && entry != null && !entry.isUnlocked && !Affordable(entry))
                    ScreenReader.Say(Loc.T("trinkets.not_enough_keys"));
                else UIManager.Instance.FocusedWidget?.Announce(SpeechElement.Description);
                return;
            }
            // Explicit data avoids a queued input signal acting on a later preview. These are
            // the same controller callbacks as ApplyScreenInput, preserving native commands,
            // confirmation, and equip/unlock/unequip audio. Favorite state waits for inventory.
            button.PlaySelectAudio();
            if (favorite) _visual.OnFavoriteButtonSelected?.Invoke(entry.trinketData);
            else _visual.OnActionButtonPressed?.Invoke(entry.trinketData);
            // Feedback waits for the authoritative inventory change; a cancelled unlock says nothing.
            Pending[entry.trinketData.Guid] = favorite;
        }

        /// <summary>Speaks the results of pending actions whose native state has now changed.</summary>
        /// <returns>GUIDs equipped as a result of a pending action.</returns>
        private static HashSet<string> AnnounceResults()
        {
            var moved = new HashSet<string>();
            foreach (var entry in _visual.originalTrinketVisualEntries)
            {
                string guid = entry.trinketData.Guid;
                if (!Pending.TryGetValue(guid, out bool favorite) || !States.TryGetValue(guid, out var old)) continue;
                string key = favorite
                    ? (old.favorite == entry.isFavorite ? null : entry.isFavorite ? "trinkets.favorited" : "trinkets.unfavorited")
                    : old.unlocked != entry.isUnlocked ? (entry.isUnlocked ? "trinkets.unlocked" : null)
                    : old.equipped != entry.isEquipped ? (entry.isEquipped ? "trinkets.equipped" : "trinkets.unequipped_result")
                    : null;
                if (key == null) continue;
                Pending.Remove(guid);
                if (!favorite && !old.equipped && entry.isEquipped) moved.Add(guid);
                ScreenReader.Say(Loc.T(key));
            }
            return moved;
        }

        private static Widget Row(TrinketVisualEntry entry, bool favorite)
        {
            string guid = entry.trinketData.Guid;
            Widget row = favorite ? (Widget)new MenuItem(Id(guid, true)) : new TreeItem(Id(guid, false));
            row.Label = new Dynamic<string>(() => Label(guid, favorite));
            row.Description = new Dynamic<string>(() => Tooltip(guid));
            // The unlock cost precedes the description in both the tooltip and the review buffer.
            ItemBufferSources.Trinket(row, () => Resolve(guid)?.trinketData, () => _visual.playerEntHandle,
                preface: () => Cost(Resolve(guid)));
            // Categories have no activation subscriber. Only a focused leaf may mutate state.
            row.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) Guard(() => Act(guid, false)); });
            row.DescribeActivation("trinkets.activate", available: () => CanUse(guid, false));
            row.Bind(new InputBinding
            {
                Id = "Favorite", Key = Key.Enter, Ctrl = true, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "trinkets.toggle_favorite", When = e => row.IsFocused, Available = () => CanUse(guid, true),
                Action = e => { e.Prevent(); Guard(() => Act(guid, true)); },
            });
            if (favorite)
                row.Bind(new InputBinding
                {
                    Id = "RemoveFavorite", Key = Key.Delete, Phase = InputPhase.Press, AllowRepeat = false,
                    Description = "trinkets.remove_favorite", When = e => row.IsFocused,
                    Available = () => Resolve(guid)?.isFavorite == true && CanUse(guid, true),
                    Action = e => { e.Prevent(); Guard(() => { if (Resolve(guid)?.isFavorite == true) Act(guid, true); }); },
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
            Message.Raw(Loc.T(_visual.lastCurrencyAmount == 1 ? "trinkets.keys_one" : "trinkets.keys",
                new { count = _visual.lastCurrencyAmount })),
            Message.Raw(TextUtil.StripRichText(_visual.keyDescriptionLocString.GetLocalizedString()))).Resolve();

        private static void Build(HashSet<string> moved = null)
        {
            var manager = UIManager.Instance;
            bool first = _root == null;
            var focused = first ? null : manager.FocusedWidget;
            bool hasFocus = !first && _root.Contains(focused);
            string key = hasFocus ? focused.Id : _lastFocus;
            var oldFavorites = first ? new string[0] : _root.Find(w => w.Id == "trinkets:favorites")
                .Children.Select(w => w.Id).ToArray();
            int favoriteIndex = Array.IndexOf(oldFavorites, key);
            // Equipping moves the leaf to the top of the tree; focus keeps its position in the
            // group the player was browsing instead of following the trinket. Unequipping follows it.
            string stayParent = null;
            int stayIndex = -1;
            if (hasFocus && moved != null && focused.Id.StartsWith("trinkets:item:") && moved.Contains(ResolveGuid(focused.Id)))
            { stayParent = focused.Parent?.Id; stayIndex = focused.IndexInParent; }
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
            ScreenLifecycle.Track(_visual, _root);
            var children = new Widget[] { tree, favorites };
            Widget target = null;
            if (stayParent != null && children.SelectMany(w => w.Walk()).FirstOrDefault(w => w.Id == stayParent) is Widget parent
                && parent.Children.Count > 0)
                target = parent.Children[Math.Min(stayIndex, parent.Children.Count - 1)];
            target = target ?? children.SelectMany(w => w.Walk()).FirstOrDefault(w => w.Id == key);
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
                        string targetId = target.Id;
                        tree.Destroy(); favorites.Destroy();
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
            if (!Ready) return;
            // Both accessible projections use the full native backing list.
            if (_visual.currentFilter != TrinketsScreenVisual.FilterType.All)
                _visual.OnUpdateFilterType(TrinketsScreenVisual.FilterType.All, _world, _assets);
            string identity = _screen.lastHash + ":" + _visual.lastCurrencyAmount + ":" + GameText.Key("UI_TrinketsScreen_Title")
                + ":" + string.Join(";", _visual.originalTrinketVisualEntries.Select(e => e.trinketData.Guid
                    + ":" + e.isUnlocked + ":" + e.isEquipped + ":" + e.isFavorite));
            if (_root == null || identity != _identity)
            {
                Details.Clear();
                Build(_root != null ? AnnounceResults() : null);
                _identity = identity;
                States.Clear();
                foreach (var e in _visual.originalTrinketVisualEntries)
                    States[e.trinketData.Guid] = (e.isUnlocked, e.isEquipped, e.isFavorite);
            }
        }

        internal static void Shutdown()
        {
            _root?.RemoveFromParent(destroy: true);
            _root = null; _screen = null; _visual = null; _world = null; _assets = null;
            _identity = _lastFocus = null;
            Details.Clear(); States.Clear(); Pending.Clear();
        }

        internal static void LanguageChanged()
        {
            _identity = null;
            Details.Clear();
            ScreenLifecycle.Schedule(Tick);
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[TrinketsScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), nameof(NativeScreen.OnRegisterVisual))]
        internal static void Register(NativeScreen __instance, TrinketsScreenVisual visual, NativeScreen.Components comps) => Guard(() =>
        {
            Shutdown();
            _screen = __instance; _visual = visual; _world = comps.worldStateRo; _assets = comps.assetLibrary;
            GameText.Localization = comps.localizationRo;
            ScreenLifecycle.Schedule(Tick);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), nameof(NativeScreen.OnUnRegisterVisual))]
        private static void Unregister(NativeScreen __instance) => Guard(() => { if (__instance == _screen) Shutdown(); });
    }
}
