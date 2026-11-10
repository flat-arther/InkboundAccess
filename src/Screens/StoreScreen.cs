using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using UnityEngine;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using Tree = InkboundAccess.UI.Widgets.Tree;
using InputBinding = InkboundAccess.Input.InputBinding;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    /// <summary>Catalogue tree and filters; native visual preview; explicit purchase confirmation.</summary>
    [HarmonyPatch]
    internal static class StoreScreen
    {
        private sealed class Target { internal string Id; internal StoreItemEntry Entry; internal bool Content; }
        private static LevelPassStoreScreenVisual _shell;
        private static StoreScreenVisual _store;
        private static StoreBuyItemScreenVisual _buy;
        private static AssetLibrary _assets;
        private static NetworkSystem.State _network;
        private static InventoryDB.IReadonly _inventory;
        private static EntityHandle _player;
        private static CurrencyVisualData _currency;
        private static Panel _root;
        private static Tree _tree;
        private static ListWidget _filters;
        private static Dialog _confirmation;
        private static string _confirmId, _confirmName, _previewId;
        private static int _quotedCost;
        private static bool _mounted, _ownsPreview, _previewOpening, _buying, _purchaseSeenBusy, _dirty;
        private static bool _closing;
        private static float _nextRefresh;
        private static Dictionary<string, Target> Targets = new Dictionary<string, Target>();
        private static readonly HashSet<CosmeticSlotType> Types = new HashSet<CosmeticSlotType>();
        private static readonly HashSet<CosmeticSlotType> KnownTypes = new HashSet<CosmeticSlotType>();
        private static readonly Dictionary<Widget, (bool, bool, string)> States = new Dictionary<Widget, (bool, bool, string)>();
        internal static bool BlocksWorldInput => _shell != null && _shell.IsVisible();
        private static bool Visible => BlocksWorldInput && _store != null && _store.IsVisible();
        private static bool PreviewReady => _ownsPreview && _buy != null && _buy.IsVisible() && _buy.IsInteractable() && !_buy.isLocked;
        private static bool Ready => Visible && !_closing && !_buying && ((_shell.IsInteractable() && _store.IsInteractable()) || PreviewReady);
        private static bool HasBalance => _network?.HasSuccessfullyQueriedPremiumCurrency ?? false;
        private static int Balance => _network?.PremiumCurrency ?? 0;
        private static bool Offline => _shell == null || _shell.isOfflineMode;
        private static bool Owned(StoreItemEntry entry) => _inventory != null && CosmeticsHelper.IsCosmeticOwned(_player, StoreCatalog.Key(entry), _inventory);
        private static Target Resolve(string id) => id != null && Targets.TryGetValue(id, out var target) ? target : null;
        private static bool CanPurchase(Target target) => target != null && !target.Content && Ready
            && StoreCatalog.Purchasable(target.Entry.currentCost, Owned(target.Entry), HasBalance, Balance, Offline);
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[StoreScreen] {error}"); }
        }
        private static string CurrencyName(int amount) => _currency != null ? GameText.CurrencyName(_currency.ShinesVisualEntry, amount) : Loc.T("icon.vault_dust");
        private static string TypeName(CosmeticSlotType type)
        {
            var labels = _buy != null ? _buy.storeFocusUI.cosmeticSlotTypeVisualData : _store?.storeItems.FirstOrDefault()?.cosmeticSlotTypeVisualData;
            string text = labels == null ? "" : TextUtil.StripRichText((type == CosmeticSlotType.None
                ? labels.GetCosmeticBundleLocString() : labels.GetCosmeticSlotTypeLocString(type, useFullEmoteName: false)).GetLocalizedString());
            return text.Length > 0 ? text : GameText.CosmeticSlot(type, fullEmoteName: false);
        }
        private static string Name(StoreItemEntry entry) => GameText.Key(entry?.cosmeticData?.NameKey ?? entry?.cosmeticBundleData?.NameKey);
        private static string Label(string id)
        {
            var target = Resolve(id);
            if (target == null) return "";
            string name = Name(target.Entry), type = TypeName(StoreCatalog.Type(target.Entry));
            return target.Content ? Loc.T("store.content_label", new { name, type })
                : StoreCatalog.Label(name, type, target.Entry.currentCost, CurrencyName(target.Entry.currentCost), Owned(target.Entry), HasBalance, Balance, Offline,
                    GameText.UI("UI_Owned"), GameText.UI("UI_CardUI_Free"));
        }

        private static void Build()
        {
            _root = new Panel("store") { Layer = 65, TrapInput = true, Label = new Dynamic<string>(() => GameText.UI("UI_MenuBar_LevelPassStoreTitle")),
                Hidden = new Dynamic<bool>(() => !Visible), Enabled = new Dynamic<bool>(() => Ready) };
            _tree = _root.Add(new Tree("store:tree") { Label = new Dynamic<string>(() => HasBalance
                ? Loc.T("store.tree_balance", new { amount = Balance.ToString("N0"), currency = CurrencyName(Balance) }) : Loc.T("store.tree_loading")) });
            _filters = _root.Add(new ListWidget("store:filters") { Label = new Dynamic<string>(() => Loc.T("store.filters")) });
            foreach (var radio in _store.classRadioButtons)
            {
                var native = radio.checkbox;
                _filters.Add(new Checkbox("store:aspect:" + radio.classType)
                {
                    Label = new Dynamic<string>(() => GameText.Key(_assets.GetOrLoadGlobalGameData().AllCharacterClassData.FirstOrDefault(a => a.ClassType == radio.classType)?.NameKey)),
                    ValueGetter = () => native.IsChecked,
                    ValueSetter = value => Guard(() =>
                    {
                        if (!Ready || UIManager.Instance?.ActiveRoot != _root || value == native.IsChecked) return;
                        // Use the native checkbox handler while our visual preview owns the native top layer.
                        native.Button.PlaySelectAudio(); native.Toggle();
                        _store.OnFilterUpdated?.Invoke(_store.hideFullyOwnedCosmeticPagesCheckbox.IsChecked); _dirty = true;
                    }),
                });
            }
            var hide = _store.hideFullyOwnedCosmeticPagesCheckbox;
            _filters.Add(new Checkbox("store:hide-owned") { Label = new Dynamic<string>(() => GameText.UI("UI_StoreScreen_OwnedCosmeticsFilter")), ValueGetter = () => hide.IsChecked,
                ValueSetter = value => Guard(() =>
                {
                    if (!Ready || UIManager.Instance?.ActiveRoot != _root || value == hide.IsChecked) return;
                    hide.Button.PlaySelectAudio(); hide.Toggle(); _store.OnFilterUpdated?.Invoke(hide.IsChecked); _dirty = true;
                }) });
            var close = _root.Add(new Button("store:close", () => Guard(Close)) { Label = new Dynamic<string>(() => GameText.DialogOption("Close")) });
            SettingsControls.BindClose(_root, close);
            _root.BindGameAction("OpenStore", e => { e.Prevent(); Guard(Close); }, "cosmetics.close");
        }
        private static void Close()
        {
            if (!Ready || UIManager.Instance?.ActiveRoot != _root) return;
            _closing = true;
            _previewId = null;
            // Parent closure already destroys its preview. A separate queued preview-close can
            // otherwise run after the scene has unloaded and touch destroyed StoreFocusUI objects.
            _shell.OnXButtonClicked?.Invoke(_shell.xButton.GetButtonSelectedAudioEvent());
        }
        private static TreeItem ItemRow(Target target)
        {
            string id = target.Id;
            var row = new TreeItem(id) { Label = new Dynamic<string>(() => Label(id)),
                Description = new Dynamic<string>(() => { var item = Resolve(id)?.Entry; return GameText.Key(item?.cosmeticData?.DescriptionKey ?? item?.cosmeticBundleData?.DescriptionKey); }),
                Enabled = new Dynamic<bool>(() => target.Content || CanPurchase(Resolve(id))) };
            CosmeticArtwork.Bind(row, () => Resolve(id)?.Entry?.cosmeticData, () => "store",
                () => Resolve(id)?.Entry?.cosmeticBundleData);
            if (!target.Content) row.OnActivation.Subscribe(e => { if (e.When == EventWhen.After && e.Widget == row) Guard(() => Confirm(id)); });
            row.OnFocus.Subscribe(e => Guard(() =>
            {
                if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter && UIManager.Instance?.ActiveRoot == _root)
                { _previewId = id; UpdatePreview(); }
            }));
            // Disabled bundles must still expand for read-only inspection.
            row.Bind(new InputBinding { Id = "ExpandContents", Key = UnityEngine.InputSystem.Key.RightArrow, AllowDisabled = true, Description = "action.expand",
                When = e => row.IsFocused && row.Children.Count > 0, Action = e =>
                {
                    e.Prevent();
                    if (!row.Expanded) { row.Expand(silent: true); row.Announce(SpeechElement.Value); }
                    else UIManager.Instance.SetFocus(row.Children[0]);
                } });
            row.Bind(new InputBinding { Id = "CollapseContents", Key = UnityEngine.InputSystem.Key.LeftArrow, AllowDisabled = true, Description = "action.collapse",
                When = e => row.IsFocused && row.Expanded, Action = e => { e.Prevent(); row.Collapse(silent: true); row.Announce(SpeechElement.Value); } });
            return row;
        }

        private static void Reconcile()
        {
            var sets = _assets.GetOrLoadGlobalGameData().AllCosmeticSets;
            var aspects = new HashSet<CharacterClassType>(_store.classRadioButtons.Where(a => a.checkbox.IsChecked).Select(a => a.classType));
            foreach (var type in sets.SelectMany(StoreCatalog.Entries).Select(StoreCatalog.Type).Distinct().OrderBy(t => (int)t))
            {
                if (KnownTypes.Add(type)) Types.Add(type);
                string id = "store:type:" + type;
                if (_filters.Children.Any(w => w.Id == id)) continue;
                var filter = type;
                _filters.Add(new Checkbox(id) { Label = new Dynamic<string>(() => TypeName(filter)), ValueGetter = () => Types.Contains(filter),
                    ValueSetter = enabled => { if (enabled) Types.Add(filter); else Types.Remove(filter); _dirty = true; } }, _filters.Children.Count - 1);
            }
            var nextTargets = new Dictionary<string, Target>();
            var visibleSets = new List<(Data.CosmeticSetData Set, List<Target> Items)>();
            foreach (var set in sets)
            {
                var entries = StoreCatalog.Entries(set).ToArray();
                if (_store.hideFullyOwnedCosmeticPagesCheckbox.IsChecked && entries.All(Owned)) continue;
                var items = new List<Target>();
                foreach (var entry in entries)
                {
                    if (!StoreCatalog.Matches(entry, Types, aspects)) continue;
                    string id = "store:set:" + set.Guid + ":item:" + StoreCatalog.Key(entry);
                    var target = new Target { Id = id, Entry = entry };
                    nextTargets[id] = target; items.Add(target);
                    if (entry.cosmeticBundleData != null) foreach (var content in entry.cosmeticBundleData.Cosmetics)
                    {
                        string childId = id + ":content:" + content.Guid;
                        int cost = content.CostData?.PremiumCurrencyCost ?? 0;
                        nextTargets[childId] = new Target { Id = childId, Content = true,
                            Entry = new StoreItemEntry { cosmeticData = content, currentCost = cost, originalCost = cost } };
                    }
                }
                if (items.Count > 0) visibleSets.Add((set, items));
            }
            var focus = _root.Manager?.CaptureFocus(_tree);
            Targets = nextTargets;
            var keepSets = new HashSet<string>();
            int setIndex = 0;
            foreach (var set in visibleSets)
            {
                string id = "store:set:" + set.Set.Guid;
                keepSets.Add(id);
                var branch = _tree.Children.FirstOrDefault(w => w.Id == id) as TreeItem;
                if (branch == null) branch = _tree.Add(new TreeItem(id) { Label = new Dynamic<string>(() => GameText.Key(set.Set.NameKey)) });
                if (branch.IndexInParent != setIndex) _tree.ReorderChild(branch, setIndex);
                setIndex++;
                var keepItems = new HashSet<string>();
                int itemIndex = 0;
                foreach (var target in set.Items)
                {
                    keepItems.Add(target.Id);
                    var row = branch.Children.FirstOrDefault(w => w.Id == target.Id) as TreeItem;
                    if (row == null) row = branch.Add(ItemRow(target));
                    if (row.IndexInParent != itemIndex) branch.ReorderChild(row, itemIndex);
                    itemIndex++;
                    var keepContents = new HashSet<string>();
                    if (target.Entry.cosmeticBundleData != null)
                    {
                        int childIndex = 0;
                        foreach (var content in target.Entry.cosmeticBundleData.Cosmetics)
                        {
                            string childId = target.Id + ":content:" + content.Guid;
                            keepContents.Add(childId);
                            var child = row.Children.FirstOrDefault(w => w.Id == childId);
                            if (child == null) child = row.Add(ItemRow(nextTargets[childId]));
                            if (child.IndexInParent != childIndex) row.ReorderChild(child, childIndex);
                            childIndex++;
                        }
                    }
                    foreach (var child in row.GetChildren()) if (!keepContents.Contains(child.Id)) row.Remove(child, destroy: true);
                }
                foreach (var child in branch.GetChildren()) if (!keepItems.Contains(child.Id)) branch.Remove(child, destroy: true);
            }
            if (keepSets.Count == 0) keepSets.Add("store:empty");
            foreach (var branch in _tree.GetChildren()) if (!keepSets.Contains(branch.Id)) _tree.Remove(branch, destroy: true);
            if (_tree.Children.Count == 0) _tree.Add(new TreeItem("store:empty") { Label = new Dynamic<string>(() => Loc.T("logbook.no_results")) });
            if (focus != null) _root.Manager.RestoreFocus(_tree, focus, announce: false);
            if (_previewId != null && Resolve(_previewId) == null) _previewId = null;
            _dirty = false;
        }

        private static void UpdatePreview()
        {
            if (_closing) return;
            var active = UIManager.Instance?.ActiveRoot;
            if (_root?.Manager != null && active != _root && active != _confirmation) return;
            var target = Resolve(_previewId);
            if (target == null || !Visible || _buying || _buy == null) return;
            if (_buy.IsVisible())
            {
                _previewOpening = false;
                if (_buy.isLocked) return;
                if (StoreCatalog.Key(_buy.storeFocusUI.ItemEntry) != StoreCatalog.Key(target.Entry)
                    || _buy.storeFocusUI.ItemEntry.currentCost != target.Entry.currentCost
                    || _buy.storeFocusUI.isOwned != Owned(target.Entry)) _buy.Set(target.Entry, Owned(target.Entry));
            }
            else if (!_previewOpening)
            {
                _ownsPreview = _previewOpening = true;
                _store.OnStoreItemSelected?.Invoke(target.Entry, Owned(target.Entry));
            }
        }
        private static void Confirm(string id)
        {
            var target = Resolve(id);
            if (UIManager.Instance?.ActiveRoot != _root || !CanPurchase(target)) return;
            _previewId = id; UpdatePreview(); _confirmId = id; _confirmName = Name(target.Entry); _quotedCost = target.Entry.currentCost;
            var purchase = new Button("store:confirm:purchase", () => Guard(Purchase))
                { Label = new Dynamic<string>(() => { string label = GameText.Label(_buy?.storeFocusUI.purchaseButton);
                    return label.Length > 0 ? label : GameText.UI("UI_StoreBuyItem_ConfirmPurchase"); }), Enabled = new Dynamic<bool>(CanConfirm) };
            var cancel = new Button("store:confirm:cancel", CancelConfirmation) { Label = new Dynamic<string>(() => {
                string label = GameText.Label(_buy?.storeFocusUI.cancelButton); return label.Length > 0 ? label : GameText.DialogOption("Cancel"); }) };
            _confirmation = Dialog.Make("store:confirm", new Dynamic<string>(() => Message.Join("\n",
                Message.Raw(GameText.UI("UI_StoreBuyItem_ConfirmPurchase")), Message.Raw(_confirmName),
                Message.Raw(_quotedCost == 0 ? GameText.UI("UI_CardUI_Free")
                    : Loc.T("store.price", new { amount = _quotedCost.ToString("N0"), currency = CurrencyName(_quotedCost) }))).Resolve()),
                new Widget[0], new[] { purchase, cancel });
            _confirmation.Layer = 75;
            _confirmation.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) { e.Prevent(); CancelConfirmation(); } });
            UIManager.Instance.Add(_confirmation, focusTarget: purchase);
        }
        private static bool CanConfirm()
        {
            var target = Resolve(_confirmId);
            return !_buying && CanPurchase(target) && StoreCatalog.PriceMatches(target.Entry, _quotedCost) && PreviewReady
                && StoreCatalog.Key(_buy.storeFocusUI.ItemEntry) == StoreCatalog.Key(target.Entry)
                && _buy.storeFocusUI.ItemEntry.currentCost == _quotedCost && _buy.storeFocusUI.purchaseButton.CanBeActivated();
        }
        private static void Purchase()
        {
            if (UIManager.Instance?.ActiveRoot != _confirmation || !CanConfirm()) return;
            if (GameButtons.Click(_buy.storeFocusUI.purchaseButton)) { _buying = true; _purchaseSeenBusy = false; CancelConfirmation(); }
        }
        private static void CancelConfirmation()
        {
            if (_confirmation != null && !_confirmation.Destroyed) _confirmation.RemoveFromParent(destroy: true);
            _confirmation = null; _confirmId = _confirmName = null;
        }
        internal static void Tick() => Guard(() =>
        {
            if (_shell == null || _store == null) { RemoveStore(); return; }
            if (_root == null && Ready)
            {
                ScreenOpening.Mark(ScreenName.LevelPassStore, "native catalogue ready");
                Build(); _dirty = true;
            }
            if (_root == null) return;
            if (_buying)
            {
                if (_buy != null && _buy.isLocked) _purchaseSeenBusy = true;
                if (_buy == null || !_buy.IsVisible() || (_purchaseSeenBusy && !_buy.isLocked)) { _buying = false; _dirty = true; }
            }
            if (_dirty || Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + .25f;
                (_root.Manager ?? UIManager.Instance).Batch(() => { Reconcile(); Refresh(_root); }, announce: false);
            }
            if (!_mounted && Ready)
            {
                _mounted = true; UIManager.Instance.Add(_root, focusTarget: _tree.GetDefaultChild());
                ScreenOpening.Mark(ScreenName.LevelPassStore, "accessible focus");
            }
            UpdatePreview();
            if (_confirmation != null) _confirmation.Manager.Batch(() => Refresh(_confirmation), announce: false);
        });
        private static void Refresh(Widget root)
        {
            foreach (var widget in root.Walk())
            {
                var state = (widget.IsHidden(), widget.IsEnabled(), widget.GetLabel());
                if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                States[widget] = state; widget.Refresh();
            }
            foreach (var widget in States.Keys.Where(w => w.Destroyed).ToArray()) States.Remove(widget);
        }
        private static void RemoveStore()
        {
            CancelConfirmation();
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _tree = null; _filters = null; _previewId = null;
            _closing = false;
            _mounted = _ownsPreview = _previewOpening = _buying = _purchaseSeenBusy = false; Targets.Clear(); States.Clear();
        }
        internal static void Shutdown() { RemoveStore(); _shell = null; _store = null; _buy = null; _assets = null; _network = null; _inventory = null; _currency = null; }
        [HarmonyPostfix, HarmonyPatch(typeof(LevelPassStoreScreen), "OnRegisterVisual")]
        private static void RegisterShell(LevelPassStoreScreenVisual visual) => Guard(() => { if (_shell != visual) RemoveStore(); _shell = visual; });
        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.StoreScreen), "OnRegisterVisual")]
        private static void RegisterStore(StoreScreenVisual visual, ShinyShoe.StoreScreen.Components comps) => Guard(() =>
        {
            if (_store != visual) RemoveStore();
            _store = visual; _assets = comps.assetLibrary; _network = comps.network; _inventory = comps.inventoryDbRo;
            _player = comps.networkRo.LocalEntityHandleInWorld; GameText.Localization = comps.localizationRo;
            _currency = Resources.FindObjectsOfTypeAll<CurrencyVisualData>().FirstOrDefault();
        });
        [HarmonyPostfix, HarmonyPatch(typeof(StoreBuyItemScreen), "OnRegisterVisual")]
        private static void RegisterBuy(StoreBuyItemScreenVisual visual) => Guard(() => _buy = visual);
        [HarmonyPostfix, HarmonyPatch(typeof(StoreBuyItemScreenVisual), nameof(StoreBuyItemScreenVisual.Set))]
        private static void SetPreview(StoreBuyItemScreenVisual __instance) => Guard(() => { if (__instance == _buy) _dirty = true; });
        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _shell)) { RemoveStore(); _shell = null; }
            if (ReferenceEquals(__instance, _store)) { RemoveStore(); _store = null; }
            if (ReferenceEquals(__instance, _buy)) { CancelConfirmation(); _buy = null; }
        });
    }
}
