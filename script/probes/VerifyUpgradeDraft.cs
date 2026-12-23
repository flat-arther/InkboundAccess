using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using TMPro;
using UnityEngine;
using Button = InkboundAccess.UI.Widgets.Button;
using Object = UnityEngine.Object;

// Synthetic game-thread fixtures only: no save, world command, game input, desktop input, or speech output.
public static class InkboundProbe
{
    private static readonly Type Adapter = typeof(InkboundAccess.Screens.UpgradeDraftScreen);
    private static readonly Dictionary<GameUIButton, bool> Enabled = new Dictionary<GameUIButton, bool>();
    private static readonly List<GameObject> Objects = new List<GameObject>();
    private static int Submits;
    private static bool SwapFixture;

    public static string Run()
    {
        var harmonyType = typeof(Plugin).GetField("Harmony", BindingFlags.Static | BindingFlags.NonPublic).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.Draft." + Guid.NewGuid() });
        var instance = typeof(UIManager).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        var previousManager = UIManager.Instance;
        var previousNativeText = GameIcons.NativeText;
        var saved = Adapter.GetFields(BindingFlags.Static | BindingFlags.NonPublic).Where(f => !f.IsInitOnly)
            .ToDictionary(f => f, f => f.GetValue(null));
        UIManager manager = null;
        try
        {
            var nativeText = (Dictionary<string, object>)Json.Parse(System.IO.File.ReadAllText("D:/games/Inkbound/tools/local/icon-audit/results/english.json"));
            GameIcons.NativeText = key => nativeText.TryGetValue(key, out var value) ? value as string : null;
            Check(Adapter.GetField("_root", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) == null,
                "Do not run while a real draft is open");
            Patch(harmony, typeof(ScreenReader).GetMethod("Say"), "Mute");
            Patch(harmony, typeof(Plugin).Assembly.GetType("InkboundAccess.Buffers.ItemBufferSources")
                .GetMethod("Tooltip", BindingFlags.Static | BindingFlags.NonPublic), "NoLiveTooltip");
            Patch(harmony, typeof(GameUIButton).GetMethod("CanBeActivated"), "CanActivate");
            // Fixtures have no draft in the world databases; the native button state stands in for eligibility.
            Patch(harmony, Adapter.GetMethod("CanReroll", BindingFlags.Static | BindingFlags.NonPublic), "Eligible");
            Patch(harmony, Adapter.GetMethod("ItemAllowed", BindingFlags.Static | BindingFlags.NonPublic), "Eligible");
            Patch(harmony, typeof(GameUIBase).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic), "SkipAwake");
            Patch(harmony, typeof(GameUISelectable).GetMethod("OnSubmitCommon", BindingFlags.Instance | BindingFlags.NonPublic), "Submit");
            manager = new UIManager();
            var visual = Component<UpgradeDraftScreenVisual>("draft-fixture");
            Set(visual, "_canvas", visual.GetComponent<Canvas>());
            Set(visual, "_canvasGroup", visual.GetComponent<CanvasGroup>());
            Set(visual, "tweenableCanvas", Component<CanvasGroup>("draft-canvas"));
            Set(visual, "leaveButton", GameButton("Leave"));
            Set(visual, "rerollButton", GameButton("Reroll"));
            Set(visual, "passButton", GameButton("Pass"));
            Set(visual, "screenNoneAvailableText", Text("No Draft Items Available"));
            var cards = new List<CardUI> { Card("Choice A"), Card("Choice B"), Card("Choice C") };
            Set(visual, "cards", cards);
            Static("_screen", new ShinyShoe.UpgradeDraftScreen());
            Static("_visual", visual);
            Static("_draft", true);
            Set(visual, "draftLockTimeRemaining", 1f);
            visual.GetComponent<Canvas>().enabled = false;
            Tick();
            Check((bool)Field(Adapter, "_draft").GetValue(null), "Draft was discarded during temporary opening invisibility");
            visual.GetComponent<Canvas>().enabled = true;
            Set(visual, "isLocked", true);
            Tick();
            Check(Root() == null, "Panel pushed while native transaction lock was active");
            Check(!GameViewScreen.View.IsEnabled(), "World bindings enabled during the opening gap");
            Set(visual, "isLocked", false);
            // A failed first read must not publish a detached root and prevent later mounting.
            Set(cards[0], "<AbilityData>k__BackingField", new ShinyShoe.Ares.SharedSOs.AbilityData());
            try { Call("Build"); throw new InvalidOperationException("Expected invalid fixture card to fail"); }
            catch (TargetInvocationException e) { Check(e.InnerException is NullReferenceException, "Unexpected failure injection"); }
            Check(Root() == null, "Failed construction retained a detached panel");
            Set(cards[0], "<AbilityData>k__BackingField", null);
            Tick();
            var root = Root();
            Check(!(bool)Get(visual, "<IsDraftDoneOpening>k__BackingField") && (float)Get(visual, "draftLockTimeRemaining") > 0f,
                "Early browsing changed the visual intro/timer rather than bypassing its presentation gate");
            Check(root != null && root.Children.Count == 4, "Expected list followed by three action buttons");
            var list = (ListWidget)root.Children[0];
            Check(list.Children.Count == 3 && list.Children.All(w => w is Button), "Choice buttons missing");
            Check(list.Children[0].GetLabel() == "Choice A", "Card title was not read from native text");
            Check(list.Children[0].GetDescription() == "Fixture effect", "Card description missing");
            Check(root.Children[1].GetLabel() == "Reroll" && root.Children[2].GetLabel() == "Pass"
                && root.Children[3].GetLabel() == "Leave", "Action labels/order differ");
            var first = (Button)list.Children[0];
            var second = (Button)list.Children[1];
            var secondGameButton = (GameUIButton)Get(cards[1], "button");
            Enabled[secondGameButton] = false;
            Check(!second.IsEnabled() && !second.IsHidden() && manager.SetFocus(second), "Disabled choice is not inspectable");
            Check(!second.Activate(), "Disabled choice accepted activation");
            Set(visual, "isLocked", true);
            Check(root.IsEnabled() && !first.IsEnabled() && !first.Activate(), "Locked panel accepted activation");
            Set(visual, "isLocked", false);
            Check(root.IsEnabled(), "Panel did not unlock");
            Check(first.Activate(), "Enabled choice did not accept activation");
            Settle(manager);
            Check(Submits == 1, "Choice did not use exactly one normal game-button submit");
            Check((bool)Get(visual, "<IsDraftDoneOpening>k__BackingField") && (float)Get(visual, "draftLockTimeRemaining") == 0f,
                "Early selection did not retire intro bookkeeping");
            manager.SetFocus(second, announce: false);
            Adapter.GetMethod("Set", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                new object[] { visual, new List<ShinyShoe.Ares.RarityType>(), (ShinyShoe.Ares.CurrencyType.Run, 0) });
            Tick();
            Check(ReferenceEquals(root, Root()) && ReferenceEquals(list, root.Children[0])
                && manager.FocusedWidget.Id == second.Id && second.Destroyed,
                "Draft refresh remounted its panel/list or lost logical focus");
            visual.GetComponent<Canvas>().enabled = false; Tick();
            Check(ReferenceEquals(root, Root()) && root.IsEnabled() && root.Walk().Where(w => w is IActivatable).All(w => !w.IsEnabled()), "Draft visibility gap discarded the mounted panel");
            visual.GetComponent<Canvas>().enabled = true; Tick();
            Check(ReferenceEquals(root, Root()), "Draft visibility recovery reopened the panel");
            VerifyReroll(manager, visual, cards);
            root = Root(); list = (ListWidget)root.Children[0];
            first = (Button)list.Children[0]; second = (Button)list.Children[1];

            var banner = (GameObject)Get(cards[0], "soldBanner");
            var bannerText = Text("Purchased");
            bannerText.transform.SetParent(banner.transform);
            banner.SetActive(true);
            Enabled[(GameUIButton)Get(cards[0], "button")] = false;
            Static("_dirty", true);
            Tick();
            Check(ReferenceEquals(first, list.Children[0]) && first.GetLabel().Contains("Purchased") && !first.IsEnabled(),
                "Purchase update lost identity, banner, or disabled state");
            var reroll = (GameUIButton)Get(visual, "rerollButton");
            reroll.gameObject.SetActive(false);
            Check(root.Children[1].IsHidden(), "Unavailable action is visible");
            reroll.gameObject.SetActive(true);
            Enabled[reroll] = false;
            Check(!root.Children[1].IsEnabled() && !root.Children[1].IsHidden(), "Unaffordable action state missing");

            // A completed activation must not survive replacement of the entire choice generation.
            Enabled[(GameUIButton)Get(cards[0], "button")] = true;
            Check(first.Activate(), "Unable to queue stale activation fixture");
            Call("Remove");
            Static("_generation", (int)Adapter.GetField("_generation", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) + 1);
            Settle(manager);
            Check(Submits == 1, "Stale choice submitted after reroll/removal");
            Set(visual, "mode", UpgradeDraftScreenVisual.DraftMode.AbilityAscension);
            Tick();
            list = (ListWidget)Root().Children[0];
            Check(list.Children[0] is StaticText && list.Children[1] is Button, "Ascension comparison is actionable or misplaced");
            Check(manager.FocusedWidget == list.Children[2], "Initial focus did not skip disabled ascension choice");

            Call("Remove");
            cards.ForEach(c => c.gameObject.SetActive(false));
            Tick();
            list = (ListWidget)Root().Children[0];
            Check(list.Children.Count == 1 && list.Children[0] is StaticText
                && list.Children[0].GetLabel() == "No Draft Items Available", "Empty draft message missing");

            Check(TextUtil.StripRichText("<b>2</b><sprite name=\"Resource_Mana\">") == "2 Will", "Will icon lost");
            Check(TextUtil.StripRichText("<sprite name='RunCurrency'> 100") == "Kwillings 100", "Currency icon lost");
            Check(GameText.Prepared("[healicon] 25", null) == "Health 25", "Health token lost");
            Check(GameText.WillCost(1) == "1 Will" && GameText.Cooldown(5) == "5-turn cooldown", "Binding field labels missing");
            var rarityVisual = ScriptableObject.CreateInstance<RarityVisualData>();
            try
            {
                var ability = new ShinyShoe.Ares.SharedSOs.AbilityData();
                Set(ability, "resourceCosts", new List<ShinyShoe.Ares.SharedSOs.ResourceCost> { new ShinyShoe.Ares.SharedSOs.ResourceCost(ShinyShoe.Ares.ResourceType.ManaPoints, 1) });
                Set(ability, "cooldownTurnCount", 5);
                Set(cards[0], "<AbilityData>k__BackingField", ability);
                Set(cards[0], "rarityVisualData", rarityVisual);
                ((GameObject)Get(cards[0], "abilityAreaParent")).SetActive(true);
                ((GameObject)Get(cards[0], "cooldownArea")).SetActive(true);
                ((TextMeshProUGUI)Get(cards[0], "descriptionLabel")).text = "Restore 4 " + GameIcons.Keyword("hpicon") + "HP to yourself or an Ally.";
                var readWorld = new ShinyShoe.Ares.WorldState();
                var app = (ClientApplicationState)typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel")
                    .GetField("Application", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                var readSource = new ShinyShoe.UpgradeDraftScreen.Components();
                Set(readSource, "worldStateRo", readWorld); Set(readSource, "abilityDbRo", readWorld.GetAbilityDBRo());
                Set(readSource, "assetLibrary", app.AssetLibrary); Set(readSource, "localizationRo", app.GetLocalizationRo());
                var readContext = CaptureContext(Adapter, readSource);
                var readout = ((string label, string description))typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.ItemPresentation")
                    .GetMethod("Card", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { cards[0], readContext, false, null });
                Check(readout.description == "1 Will\n5-turn cooldown\nRestore 4 HP to yourself or an Ally.", "Full draft description has unlabeled numbers or duplicate Health");
            }
            finally
            {
                Set(cards[0], "<AbilityData>k__BackingField", null);
                Object.DestroyImmediate(rarityVisual);
            }
            Check(GameText.Prepared("[amount:n0] [manaicon]", new AmountContext()) == "25 Will", "Formatted effect amount lost");
            Check(TextUtil.StripRichText("<size=200%>N</size>ew") == "New", "Inline rich text regressed");
            Check(TextUtil.StripRichText("+2 <sprite name=\"Stat_Shield\"><b>Shield</b>") == "+2 Shield", "Stat icon duplicated its printed name");
            Check(Message.Join("\n", Message.Raw("Reroll"), Message.Raw(TextUtil.StripRichText("<sprite name=\"RunCurrency\"> 50"))).Resolve()
                == "Reroll\nKwillings 50", "Composed cost label lost amount/currency");
            VerifyReleasedContexts(visual, cards);
            VerifyVestigeTree(harmony, manager, visual, cards);
            VerifySwap(harmony, manager);
            VerifyEquipmentSwap(manager);
            return "PASS: vestige set Enter/Space bubble to draft and replacement choices; incoming sets remain nonactivating; equipment swap tree/list, descriptions, native submits, disabled/stale choices, locks, cancellation and refresh; existing draft/binding fixtures. No speech output, world commands or save changes.";
        }
        finally
        {
            Call("Remove");
            Static("_visual", null);
            Static("_draft", false);
            foreach (var go in Objects) if (go != null) Object.DestroyImmediate(go);
            Objects.Clear(); Enabled.Clear();
            foreach (var pair in saved) pair.Key.SetValue(null, pair.Value);
            if (manager != null) manager.Clear();
            instance.SetValue(null, previousManager);
            GameIcons.NativeText = previousNativeText;
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
        }
    }

    private static void VerifyReroll(UIManager manager, UpgradeDraftScreenVisual visual, List<CardUI> cards)
    {
        var root = Root(); var list = root.Children[0]; var actions = root.Children.Skip(1).ToArray();
        var oldChoice = (IActivatable)list.Children[0];
        int before = Submits;
        Check(oldChoice.Activate(), "Cannot queue pre-reroll stale fixture");
        Call("BeginReroll");
        var waiting = list.Children.Single();
        Check(waiting is StaticText && waiting.GetLabel() == "Rerolling" && waiting.HasFocus,
            "Waiting text did not replace/focus the choices");
        foreach (var action in actions) Check(!action.IsEnabled() && !((Button)action).Activate(), "Waiting action remained enabled");
        foreach (var phase in new[] { InkboundAccess.Input.InputPhase.Press, InkboundAccess.Input.InputPhase.Release })
        {
            var input = new InkboundAccess.Input.InputEvent();
            typeof(InkboundAccess.Input.InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { UnityEngine.InputSystem.Key.Escape });
            typeof(InkboundAccess.Input.InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
            manager.Dispatch(input);
            // Single actions dispatch on initial key-down; the waiting scope still owns Escape.
            if (phase == InkboundAccess.Input.InputPhase.Press)
                Check(input.Prevented, "Waiting Escape press was not blocked");
            Check(root.IsEnabled(), "Waiting panel blocked reading/navigation");
        }
        Settle(manager);
        Check(Submits == before, "Waiting Escape or stale choice submitted");
        var screen = Field(Adapter, "_screen").GetValue(null);
        Set(screen, "<IsClosing>k__BackingField", true);
        visual.GetComponent<Canvas>().enabled = false;
        Tick();
        Check(ReferenceEquals(Root(), root) && ReferenceEquals(root.Children[0], list)
            && ReferenceEquals(list.Children[0], waiting), "Native reroll close unmounted the panel");
        Set(screen, "<IsClosing>k__BackingField", false);
        visual.GetComponent<Canvas>().enabled = true;
        Set(visual, "<IsDraftDoneOpening>k__BackingField", false);
        Set(visual, "draftLockTimeRemaining", 1f);
        Set(visual, "isLocked", true);
        ((TextMeshProUGUI)Get(cards[0], "titleLabel")).text = "Rerolled Choice A";
        Adapter.GetMethod("Set", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
            new object[] { visual, new List<ShinyShoe.Ares.RarityType>(), (ShinyShoe.Ares.CurrencyType.Run, 0) });
        Tick();
        Check(ReferenceEquals(Root(), root) && ReferenceEquals(list.Children[0], waiting), "Choices refreshed while native transaction lock was active");
        Set(visual, "isLocked", false);
        Tick();
        Check(ReferenceEquals(Root(), root) && ReferenceEquals(root.Children[0], list), "Reroll replaced root/list widgets");
        Check(list.Children.Count == 3 && list.Children[0].GetLabel() == "Rerolled Choice A"
            && manager.FocusedWidget == list.Children[0], "Reroll choices/focus did not refresh: count=" + list.Children.Count
                + ", label=" + list.Children[0].GetLabel() + ", focus=" + manager.FocusedWidget?.Id);
        for (int i = 0; i < actions.Length; i++) Check(ReferenceEquals(root.Children[i + 1], actions[i]), "Reroll replaced an action widget");
        Check(root.Children[3].IsEnabled() && waiting.Destroyed, "Reroll controls did not re-enable or waiting text survived");
    }

    private static void VerifyVestigeTree(object harmony, UIManager manager, UpgradeDraftScreenVisual visual, List<CardUI> cards)
    {
        ((GameObject)Get(cards[0], "soldBanner")).SetActive(false);
        Patch(harmony, typeof(GameText).GetMethod("Key"), "SetName");
        Patch(harmony, typeof(GameText).GetMethod("Format"), "SetEffect");
        var firstSet = FixtureSet("probe:first", 2, 4);
        var secondSet = FixtureSet("probe:second", 1);
        var firstIcon = Component<VestigeIconUI>("first-set");
        var secondIcon = Component<VestigeIconUI>("second-set");
        Set(firstIcon, "<VestigeSetState>k__BackingField", new VestigeSetState(firstSet, new ShinyShoe.Ares.StatEntryState("", 2, false, false)));
        Set(secondIcon, "<VestigeSetState>k__BackingField", new VestigeSetState(secondSet, new ShinyShoe.Ares.StatEntryState("", 0, false, false)));
        Set(cards[0], "vestigeIcons", new List<VestigeIconUI> { firstIcon, secondIcon });
        Set(visual, "mode", UpgradeDraftScreenVisual.DraftMode.Item);
        Tick();
        var tree = Root().Children[0] as Tree;
        Check(tree != null && tree.Children.Count == 3, "Vestige choices were not a tree");
        var choice = tree.Children[0] as TreeItem;
        Check(choice != null && choice.Children.Count == 2 && !choice.Expanded, "Vestige sets were not collapsed child rows");
        Check(choice.GetDescription().EndsWith("Fixture Set A\nFixture Set B"), "Choice description omitted set names");
        Check(choice.Children[0].GetDescription() == "" && choice.Children[1].GetDescription() == "",
            "Set breakdowns must be in review buffers, not UI tooltips");
        manager.SetFocus(choice);
        Check(tree.ExpandCurrent() && choice.Expanded && manager.FocusedWidget == choice, "Right did not expand choice");
        Check(tree.ExpandCurrent() && manager.FocusedWidget == choice.Children[0], "Right did not enter first set");
        int before = Submits;
        DispatchKey(manager, UnityEngine.InputSystem.Key.Enter);
        DispatchKey(manager, UnityEngine.InputSystem.Key.Space);
        Settle(manager);
        Check(Submits == before + 2, "Set row Enter/Space did not submit the parent vestige exactly once per key");
        Check(tree.Navigate(1) && manager.FocusedWidget == choice.Children[1], "Down did not navigate sets");
        Check(tree.CollapseCurrent() && manager.FocusedWidget == choice, "Left did not return to choice");
        Check(tree.CollapseCurrent() && !choice.Expanded, "Left did not collapse choice");
        DispatchKey(manager, UnityEngine.InputSystem.Key.Enter); Settle(manager);
        Check(Submits == before + 3, "Tree choice did not submit native card");
        var button = (GameUIButton)Get(cards[0], "button"); Enabled[button] = false;
        Check(!choice.IsEnabled() && !choice.Activate(), "Disabled vestige remained actionable");
        Enabled[button] = true;
        VerifyReroll(manager, visual, cards);
        Check(Root().Children[0] is Tree && Root().Children[0].Children[0].Children.Count == 2,
            "Reroll lost tree structure or sets");
        Call("Remove");
    }

    private static ShinyShoe.Ares.SharedSOs.VestigeSetData FixtureSet(string name, params int[] thresholds)
    {
        var helper = new ShinyShoe.Ares.SharedSOs.HelperData(); Set(helper, "titleKey", name);
        var data = new ShinyShoe.Ares.SharedSOs.VestigeSetData(); Set(data, "helperData", helper); Set(data, "id", name);
        var tiers = new List<ShinyShoe.Ares.SharedSOs.VestigeSetTier>();
        foreach (int threshold in thresholds)
        {
            var effect = new ShinyShoe.Ares.SharedSOs.HelperData(); Set(effect, "descriptionKey", "probe:" + threshold);
            var tier = new ShinyShoe.Ares.SharedSOs.VestigeSetTier(); Set(tier, "statThreshold", threshold);
            Set(tier, "helperData", new List<ShinyShoe.Ares.SharedSOs.HelperData> { effect }); tiers.Add(tier);
        }
        Set(data, "setBonusTiers", tiers); return data;
    }

    private static void DispatchKey(UIManager manager, UnityEngine.InputSystem.Key key)
    {
        foreach (var phase in new[] { InkboundAccess.Input.InputPhase.Press, InkboundAccess.Input.InputPhase.Release })
        {
            var input = new InkboundAccess.Input.InputEvent();
            typeof(InkboundAccess.Input.InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key });
            typeof(InkboundAccess.Input.InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
            manager.Dispatch(input);
        }
    }

    public static bool SetName(string key, ref string __result)
    {
        if (key != "probe:first" && key != "probe:second") return true;
        __result = key == "probe:first" ? "Fixture Set A" : "Fixture Set B"; return false;
    }
    public static bool SetEffect(string key, ref string __result)
    {
        if (key == null || !key.StartsWith("probe:")) return true;
        __result = "Gain " + key.Substring(6) + " Shield"; return false;
    }

    private static object CaptureContext(Type adapter, object source)
    {
        var context = Field(adapter, "_comps").FieldType;
        return context.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(m => m.Name == "Capture" && m.GetParameters()[0].ParameterType == source.GetType()).Invoke(null, new[] { source });
    }

    private static void VerifyReleasedContexts(UpgradeDraftScreenVisual visual, List<CardUI> cards)
    {
        var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        // An isolated empty world: never attach it to the client or issue commands to it.
        var world = new ShinyShoe.Ares.WorldState();
        var abilities = world.GetAbilityDBRo() ?? new ShinyShoe.Ares.AbilityDB();
        var drafts = world.GetAbilityDraftDBRo() ?? new ShinyShoe.Ares.AbilityDraftDB();
        var assets = app.AssetLibrary;
        var source = new ShinyShoe.UpgradeDraftScreen.Components();
        Set(source, "worldStateRo", world); Set(source, "abilityDbRo", abilities); Set(source, "abilityDraftDbRo", drafts);
        Set(source, "assetLibrary", assets); Set(source, "localizationRo", app.GetLocalizationRo()); Set(source, "networkRo", app.GetNetworkRo());
        var captured = CaptureContext(Adapter, source);
        source.OnReleaseGenericPoolObject();
        Check(Get(source, "worldStateRo") == null && Get(source, "abilityDbRo") == null && Get(source, "abilityDraftDbRo") == null,
            "Native pool-release fixture did not clear draft fields");
        Check(ReferenceEquals(Get(captured, "worldStateRo"), world) && ReferenceEquals(Get(captured, "abilityDbRo"), abilities)
            && ReferenceEquals(Get(captured, "abilityDraftDbRo"), drafts) && ReferenceEquals(Get(captured, "assetLibrary"), assets),
            "Draft adapter retained the released pool object");

        var swapSource = new ShinyShoe.SwapScreen.Components();
        Set(swapSource, "worldStateRo", world); Set(swapSource, "assetLibrary", assets);
        var swapCaptured = CaptureContext(typeof(BindingSwapScreen), swapSource);
        swapSource.OnReleaseGenericPoolObject();
        Check(Get(swapSource, "worldStateRo") == null
            && ReferenceEquals(Get(swapCaptured, "worldStateRo"), world) && ReferenceEquals(Get(swapCaptured, "assetLibrary"), assets),
            "Replacement adapter retained the released pool object");

        Call("Remove");
        Static("_comps", captured);
        Set(visual, "mode", UpgradeDraftScreenVisual.DraftMode.AbilityUpgrade);
        cards.ForEach(c => c.gameObject.SetActive(true));
        var effect = new ShinyShoe.Ares.SharedSOs.StatusEffectData();
        Set(effect, "helperData", new ShinyShoe.Ares.SharedSOs.HelperData());
        var upgrade = new ShinyShoe.Ares.SharedSOs.AbilityUpgradeData();
        Set(upgrade, "statusEffect", effect);
        Set(cards[0], "<AbilityUpgradeData>k__BackingField", upgrade);
        Set(cards[0], "<PassiveStatusEffectData>k__BackingField", effect);
        // A valid but absent handle forces the native DB lookup without touching a real binding.
        Set(cards[0], "<AbilityInUseHandle>k__BackingField", new ShinyShoe.Ares.WorldHandle.Handle<ShinyShoe.Ares.WorldHandle.AbilityInUse>(123456));
        ((TextMeshProUGUI)Get(cards[0], "descriptionLabel")).text = "Fixture augment effect.";
        var rarity = ScriptableObject.CreateInstance<RarityVisualData>();
        Set(cards[0], "rarityVisualData", rarity);
        try
        {
            Tick();
            var root = Root();
            Check(root != null && root.Manager != null && root.Children[0].Children.Count == 3,
                "Augment panel did not mount after native context release");
            Check(root.Children[0].Children[0].GetDescription() == "Fixture augment effect.", "Augment readout lost its description");
        }
        finally
        {
            Call("Remove");
            Set(cards[0], "<AbilityUpgradeData>k__BackingField", null);
            Set(cards[0], "<PassiveStatusEffectData>k__BackingField", null);
            Object.DestroyImmediate(rarity);
        }
    }

    private static void VerifySwap(object harmony, UIManager manager)
    {
        var adapter = typeof(BindingSwapScreen);
        var rarity = ScriptableObject.CreateInstance<RarityVisualData>();
        var saved = adapter.GetFields(BindingFlags.Static | BindingFlags.NonPublic).Where(f => !f.IsInitOnly)
            .ToDictionary(f => f, f => f.GetValue(null));
        try
        {
            Check(saved.Keys.First(f => f.Name == "_root").GetValue(null) == null, "Do not run during a real replacement");
            Patch(harmony, typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.DraftReplacement").GetMethod("CanReplace", BindingFlags.Static | BindingFlags.NonPublic), "AllowedSlot");
            SwapFixture = true;
            var screen = new ShinyShoe.SwapScreen();
            screen.SwapType = ShinyShoe.SwapScreen.SwapScreenType.Ability;
            var comps = new ShinyShoe.SwapScreen.Components();
            var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
            var app = (ClientApplicationState)model.GetField("Application", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Set(comps, "networkRo", app.GetNetworkRo());
            Set(comps, "worldStateRo", app.GetWorldClientRo().GetPredictedWorldStateRo());
            Set(comps, "assetLibrary", app.AssetLibrary);
            Set(comps, "localizationRo", app.GetLocalizationRo());
            var visual = Component<SwapScreenVisual>("swap-fixture");
            Set(visual, "_canvas", visual.GetComponent<Canvas>());
            Set(visual, "_canvasGroup", visual.GetComponent<CanvasGroup>());
            Set(visual, "tweenableCanvas", Component<CanvasGroup>("swap-canvas"));
            Set(visual, "abilitySwapLabel", Text("Choose a Binding to replace..."));
            Set(visual, "rightCardUI", Card("Incoming Binding"));
            Set((CardUI)Get(visual, "rightCardUI"), "<AbilityData>k__BackingField", new ShinyShoe.Ares.SharedSOs.AbilityData());
            Set((CardUI)Get(visual, "rightCardUI"), "rarityVisualData", rarity);
            var hand = Component<AbilityHandScreenVisual>("hand-fixture");
            var pile = Component<AbilityPileUI>("pile-fixture");
            var slots = new List<AbilityUI>();
            for (int i = 0; i < 3; i++)
            {
                var ui = Component<AbilityUI>("slot-" + i);
                Set(ui, "<AbilityData>k__BackingField", new ShinyShoe.Ares.SharedSOs.AbilityData());
                Set(ui, "<AbilityHandle>k__BackingField", new ShinyShoe.Ares.WorldHandle.Handle<ShinyShoe.Ares.WorldHandle.AbilityInUse>(i + 1));
                Set(ui, "<AbilityLocationIndex>k__BackingField", i);
                Set(ui, "button", GameButton("slot-" + i));
                slots.Add(ui);
            }
            Set(pile, "abilityUIs", slots); Set(hand, "handPileUI", pile);
            Field(adapter, "_screen").SetValue(null, screen); Field(adapter, "_comps").SetValue(null, CaptureContext(adapter, comps));
            Field(adapter, "_visual").SetValue(null, visual); Field(adapter, "_hand").SetValue(null, hand);
            Set(visual, "<IsScreenOpening>k__BackingField", true);
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check(Field(adapter, "_root").GetValue(null) != null, "Replacement panel waited for presentation opening flag");
            Set(visual, "<IsScreenOpening>k__BackingField", false);
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            var root = (Widget)Field(adapter, "_root").GetValue(null);
            Check(root != null && root.Children.Count == 2, "Replacement list/cancel missing");
            visual.GetComponent<Canvas>().enabled = false;
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check(ReferenceEquals(root, Field(adapter, "_root").GetValue(null)) && root.IsEnabled() && root.Walk().Where(w => w is IActivatable).All(w => !w.IsEnabled()),
                "Temporary binding invisibility removed the panel or left actions enabled");
            visual.GetComponent<Canvas>().enabled = true;
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check(ReferenceEquals(root, Field(adapter, "_root").GetValue(null)), "Binding visibility reopened the panel");
            var list = root.Children[0];
            Check(list.Children.Count == 2 && list.Children[0] is StaticText && list.Children[1].Id == "bindingswap:slot:1",
                "Replacement did not restrict to allowed slots");
            var choice = (Button)list.Children[1];
            manager.SetFocus(choice, announce: false);
            var cancelControl = root.Children[1];
            var oldChoice = choice;
            Field(adapter, "_dirty").SetValue(null, true);
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check(ReferenceEquals(root, Field(adapter, "_root").GetValue(null))
                && ReferenceEquals(list, root.Children[0]) && ReferenceEquals(cancelControl, root.Children[1])
                && oldChoice.Destroyed && manager.FocusedWidget.Id == oldChoice.Id,
                "Binding refresh replaced panel/actions or lost logical focus");
            choice = (Button)list.Children[1];
            int before = Submits;
            Check(choice.Activate(), "Replacement choice disabled"); Settle(manager);
            Check(Submits == before + 1, "Replacement did not submit native hand button");
            var handle = Get(slots[1], "<AbilityHandle>k__BackingField");
            Set(slots[1], "<AbilityHandle>k__BackingField", new ShinyShoe.Ares.WorldHandle.Handle<ShinyShoe.Ares.WorldHandle.AbilityInUse>(99));
            Check(!choice.IsEnabled() && !choice.Activate(), "Changed binding identity remained actionable");
            Set(slots[1], "<AbilityHandle>k__BackingField", handle);
            int cancelled = 0; visual.OnCloseScreenInput = () => cancelled++;
            var cancel = (Button)root.Children[1];
            Check(cancel.Activate(), "Cancel unavailable"); Settle(manager);
            Check(cancelled == 1, "Native cancel callback not used");
            Set(visual, "isLocked", true);
            Check(!choice.IsEnabled() && !cancel.IsEnabled(), "Replacement lock ignored");
            Set(screen, "<IsClosing>k__BackingField", true);
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Check(root.Destroyed && Field(adapter, "_root").GetValue(null) == null,
                "Closing binding replacement retained or reopened its panel");
        }
        finally
        {
            adapter.GetMethod("Remove", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            // Destroy occurs in the outer cleanup; it must not clear restored real adapter references.
            Field(adapter, "_visual").SetValue(null, null);
            foreach (var pair in saved) pair.Key.SetValue(null, pair.Value);
            SwapFixture = false;
            Object.DestroyImmediate(rarity);
        }
    }

    private static void VerifyEquipmentSwap(UIManager manager)
    {
        var adapter = typeof(EquipmentSwapScreen);
        var saved = adapter.GetFields(BindingFlags.Static | BindingFlags.NonPublic).Where(f => !f.IsInitOnly)
            .ToDictionary(f => f, f => f.GetValue(null));
        var rarity = ScriptableObject.CreateInstance<RarityVisualData>();
        try
        {
            Check(Field(adapter, "_root").GetValue(null) == null, "Do not run during a real item swap");
            var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
            var app = (ClientApplicationState)model.GetField("Application", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            foreach (bool vestige in new[] { true, false })
            {
                var screen = new ShinyShoe.SwapScreen();
                screen.SwapType = vestige ? ShinyShoe.SwapScreen.SwapScreenType.Vestige : ShinyShoe.SwapScreen.SwapScreenType.Consumable;
                var comps = new ShinyShoe.SwapScreen.Components();
                Set(comps, "worldStateRo", new ShinyShoe.Ares.WorldState());
                Set(comps, "assetLibrary", app.AssetLibrary); Set(comps, "networkRo", app.GetNetworkRo());
                Set(comps, "localizationRo", app.GetLocalizationRo());
                var visual = Component<SwapScreenVisual>("equipment-swap");
                Set(visual, "_canvas", visual.GetComponent<Canvas>());
                Set(visual, "_canvasGroup", visual.GetComponent<CanvasGroup>());
                Set(visual, "tweenableCanvas", Component<CanvasGroup>("equipment-canvas"));
                Set(visual, "vestigeSwapLabel", Text("Replace a vestige"));
                Set(visual, "consumableSwapLabel", Text("Replace a consumable"));
                var equipment = new ShinyShoe.Ares.SharedSOs.EquipmentData();
                Set(equipment, "id", "probe:equipment"); Set(equipment, "description", "probe:effect");
                Set(equipment, "equipmentType", vestige ? ShinyShoe.Ares.EquipmentType.Accessory : ShinyShoe.Ares.EquipmentType.WorldItem);
                var setData = FixtureSet("probe:first", 2, 4);
                if (vestige) Set(equipment, "vestigeSetDatas", new List<ShinyShoe.Ares.SharedSOs.VestigeSetData> { setData });
                var card = Card("Fixture incoming"); Set(card, "<ItemData>k__BackingField", equipment);
                Set(card, "<ItemEntityHandle>k__BackingField", new ShinyShoe.Ares.EntityHandle(800));
                Set(card, "rarityVisualData", rarity);
                var icon = Component<VestigeIconUI>("incoming-set");
                Set(icon, "<VestigeSetState>k__BackingField", new VestigeSetState(setData, new ShinyShoe.Ares.StatEntryState("", 0, false, false)));
                Set(card, "vestigeIcons", vestige ? new List<VestigeIconUI> { icon } : new List<VestigeIconUI>());
                Set(visual, "leftCardUI", card); Set(visual, "rightCardUI", card);
                var hand = Component<InventoryHandScreenVisual>("inventory-hand");
                Set(hand, "swapInteractionType", ShinyShoe.Ares.SwapInteractionType.ActivelySwapping);
                var fields = vestige ? new[] { "accessoryItem1", "accessoryItem2" } : new[] { "worldItem1", "worldItem2" };
                var nativeSlots = new List<InventoryItemUI>();
                for (int i = 0; i < 2; i++)
                {
                    var ui = Component<InventoryItemUI>(fields[i]);
                    Set(ui, "<ItemData>k__BackingField", equipment);
                    Set(ui, "<ItemEntityHandle>k__BackingField", new ShinyShoe.Ares.EntityHandle(810 + i));
                    Set(ui, "<InventoryHandle>k__BackingField", new ShinyShoe.Ares.WorldHandle.Handle<ShinyShoe.Ares.WorldHandle.Inventory>(i + 1));
                    Set(ui, "button", GameButton(fields[i])); Set(ui, "rarityVisualData", rarity);
                    Set(ui, "swapHighlighted", i == 0); Set(hand, fields[i], ui); nativeSlots.Add(ui);
                }
                Field(adapter, "_screen").SetValue(null, screen); Field(adapter, "_visual").SetValue(null, visual);
                Field(adapter, "_hand").SetValue(null, hand); Field(adapter, "_active").SetValue(null, true);
                Field(adapter, "_context").SetValue(null, CaptureContext(typeof(BindingSwapScreen), comps));
                comps.OnReleaseGenericPoolObject();
                var tick = adapter.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic);
                Set(visual, "<IsScreenOpening>k__BackingField", true); tick.Invoke(null, null);
                Check(Field(adapter, "_root").GetValue(null) != null, "Item swap waited for presentation opening flag");
                Set(visual, "<IsScreenOpening>k__BackingField", false); tick.Invoke(null, null);
                var root = (Widget)Field(adapter, "_root").GetValue(null);
                Check(root != null && root.Children.Count == 2, "Item swap failed to mount after pooled release");
                visual.GetComponent<Canvas>().enabled = false; tick.Invoke(null, null);
                Check(ReferenceEquals(root, Field(adapter, "_root").GetValue(null)) && root.IsEnabled() && !root.Children[1].IsEnabled() && root.Children[0].Children.Skip(1).All(w => !w.IsEnabled()),
                    "Temporary item invisibility removed the panel or left actions enabled");
                visual.GetComponent<Canvas>().enabled = true; tick.Invoke(null, null);
                var choices = root.Children[0];
                Check((choices is Tree) == vestige && choices.Children.Count == 3, "Wrong item swap choices structure");
                var incoming = choices.Children[0]; var choice = choices.Children[1];
                Check(incoming.GetLabel().StartsWith(vestige ? "Incoming vestige\n" : "Incoming consumable\n"), "Incoming label missing");
                Check((vestige ? incoming.GetDescription() : incoming.GetLabel()).Contains("Fixture effect"), "Incoming description missing");
                Check(choice.GetDescription().Contains("Gain effect Shield"), "Equipped effect description missing");
                Check(!choices.Children[2].IsEnabled(), "Unhighlighted item enabled");
                int before = Submits;
                manager.SetFocus(incoming); DispatchKey(manager, UnityEngine.InputSystem.Key.Enter); Settle(manager);
                Check(Submits == before, "Incoming item submitted replacement");
                if (vestige)
                {
                    var tree = (Tree)choices; var row = (TreeItem)incoming;
                    Check(row.Children.Count == 1 && row.Expanded, "Incoming vestige did not expand");
                    Check(choice.Children.Count == 1 && choice.Children[0].GetDescription() == "", "Equipped set rows must keep long descriptions in buffers");
                    tree.ExpandCurrent(); DispatchKey(manager, UnityEngine.InputSystem.Key.Enter);
                    DispatchKey(manager, UnityEngine.InputSystem.Key.Space); Settle(manager);
                    Check(Submits == before, "Incoming set submitted replacement");
                    manager.SetFocus(choice); tree.ExpandCurrent(); tree.ExpandCurrent();
                    DispatchKey(manager, UnityEngine.InputSystem.Key.Enter); DispatchKey(manager, UnityEngine.InputSystem.Key.Space); Settle(manager);
                    Check(Submits == before + 2, "Equipped set Enter/Space did not submit the parent replacement exactly once per key");
                }
                manager.SetFocus(choice, exact: true); DispatchKey(manager, UnityEngine.InputSystem.Key.Enter); Settle(manager);
                Check(Submits == before + (vestige ? 3 : 1), "Replacement did not submit native inventory button");
                Set(visual, "isLocked", true); Check(!choice.IsEnabled(), "Item swap ignored native lock"); Set(visual, "isLocked", false);
                Set(nativeSlots[0], "<ItemEntityHandle>k__BackingField", new ShinyShoe.Ares.EntityHandle(999));
                Check(!choice.IsEnabled(), "Stale equipment remained actionable");
                var cancelButton = root.Children[1];
                string focusedKey = manager.FocusedWidget.EffectiveFocusKey;
                tick.Invoke(null, null);
                Check(ReferenceEquals(root, Field(adapter, "_root").GetValue(null))
                    && ReferenceEquals(choices, root.Children[0]) && ReferenceEquals(cancelButton, root.Children[1]),
                    "Changed inventory reopened the replacement panel");
                Check(manager.FocusedWidget.EffectiveFocusKey == focusedKey && choice.Destroyed
                    && choices.Children[1].IsEnabled(), "Inventory refresh lost focus or retained stale choices");
                root = (Widget)Field(adapter, "_root").GetValue(null);
                int cancelled = 0; visual.OnCloseScreenInput = () => cancelled++;
                Check(((Button)root.Children[1]).Activate(), "Item swap cancel disabled"); Settle(manager);
                Check(cancelled == 1, "Native item swap cancel not invoked");
                Set(visual, "requireModificationTaken", true); Check(!root.Children[1].IsEnabled(), "Required swap allowed cancellation");
                Set(screen, "<IsClosing>k__BackingField", true); tick.Invoke(null, null); tick.Invoke(null, null);
                Check(root.Destroyed && Field(adapter, "_root").GetValue(null) == null,
                    "Closing item replacement retained or reopened its panel");
                Set(screen, "<IsClosing>k__BackingField", false);
                adapter.GetMethod("Remove", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
                if (vestige)
                {
                    // Modification has no incoming card, even when SwapType still holds an old mode.
                    Field(adapter, "_modification").SetValue(null, true);
                    screen.SwapType = ShinyShoe.SwapScreen.SwapScreenType.Consumable;
                    card.gameObject.SetActive(false);
                    Set(visual, "vestigeActionLabel", Text("Extract a vestige"));
                    Set(visual, "requireModificationTaken", false);
                    Set(hand, "swapInteractionType", ShinyShoe.Ares.SwapInteractionType.Action);
                    Set(hand, "actionInteractableHandle", new ShinyShoe.Ares.EntityHandle(950));
                    Set(nativeSlots[0], "swapHighlighted", false);
                    Set(nativeSlots[1], "swapHighlighted", true);
                    tick.Invoke(null, null);
                    root = (Widget)Field(adapter, "_root").GetValue(null);
                    choices = root.Children[0];
                    Check(root.GetLabel() == "Extract a vestige" && choices is Tree && choices.Children.Count == 2,
                        "Modification must use instruction and vestige tree without incoming row");
                    Check(((Tree)choices).DefaultIndex == 1 && !choices.Children[0].IsEnabled(), "Modification eligibility/default focus wrong");
                    choice = choices.Children[1];
                    Check(choice.GetDescription().Contains("Gain effect Shield") && choice.Children.Count == 1,
                        "Modification lost effect or set breakdown");
                    before = Submits;
                    manager.SetFocus(choice); ((Tree)choices).ExpandCurrent(); ((Tree)choices).ExpandCurrent();
                    DispatchKey(manager, UnityEngine.InputSystem.Key.Enter); DispatchKey(manager, UnityEngine.InputSystem.Key.Space); Settle(manager);
                    Check(Submits == before + 2, "Modification set activation did not submit native parent");
                    Set(hand, "isLocked", true); Check(!choice.IsEnabled(), "Modification ignored hand lock"); Set(hand, "isLocked", false);
                    Set(hand, "actionInteractableHandle", ShinyShoe.Ares.EntityHandle.InvalidEntity);
                    Check(!choice.IsEnabled(), "Modification accepted invalid service handle");
                    Set(hand, "actionInteractableHandle", new ShinyShoe.Ares.EntityHandle(951));
                    tick.Invoke(null, null);
                    Check(!choice.IsEnabled(), "Changed service handle retained stale callback");
                    root = (Widget)Field(adapter, "_root").GetValue(null);
                    Set(visual, "requireModificationTaken", true);
                    Check(!root.Children[1].IsEnabled(), "Required modification allowed cancellation");
                    Set(visual, "requireModificationTaken", false);
                    before = cancelled;
                    ((Button)root.Children[1]).Activate(); Settle(manager);
                    Check(cancelled == before + 1, "Modification cancel did not use native handler");
                    adapter.GetMethod("Remove", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
                    Field(adapter, "_modification").SetValue(null, false);
                }
            }
        }
        finally
        {
            adapter.GetMethod("Remove", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Field(adapter, "_visual").SetValue(null, null);
            foreach (var pair in saved) pair.Key.SetValue(null, pair.Value);
            Object.DestroyImmediate(rarity);
        }
    }

    private static T Component<T>(string name) where T : Component
    {
        var go = new GameObject(name); Objects.Add(go);
        var component = go.AddComponent<T>();
        if (component is Behaviour behaviour) behaviour.enabled = false;
        return component;
    }
    private static TextMeshProUGUI Text(string text)
    {
        var component = Component<TextMeshProUGUI>("text"); component.text = text; return component;
    }
    private static GameUIButton GameButton(string label)
    {
        var button = Component<GameUIButton>(label); Enabled[button] = true; Set(button, "label", Text(label)); return button;
    }
    private static CardUI Card(string name)
    {
        var card = Component<CardUI>(name);
        Set(card, "titleLabel", Text(name)); Set(card, "descriptionLabel", Text("Fixture effect"));
        Set(card, "button", GameButton(name));
        foreach (var field in new[] { "soldBanner", "disabledBanner", "questIcon", "costArea", "abilityAreaParent", "cooldownArea" })
        {
            var go = new GameObject(field); Objects.Add(go); go.SetActive(false); Set(card, field, go);
        }
        return card;
    }
    private static FieldInfo Field(Type type, string name)
    {
        for (; type != null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (field != null) return field;
        }
        throw new MissingFieldException(name);
    }
    private static object Get(object target, string name) => Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => Field(target.GetType(), name).SetValue(target, value);
    private static void Static(string name, object value) => Field(Adapter, name).SetValue(null, value);
    private static Widget Root() => (Widget)Field(Adapter, "_root").GetValue(null);
    private static void Call(string name) => Adapter.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
    private static void Tick() => Call("Tick");
    private static void Settle(UIManager manager) { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static bool Mute() => false;
    public static bool NoLiveTooltip(ref string __result) { __result = null; return false; }
    private sealed class AmountContext : ILocalizationParameterContext
    {
        public bool TryGetLocalizationParameterReplacementText(string param, out string value) { value = ""; return false; }
        public bool TryGetLocalizationParameterPluralAmount(string param, out int amount) { amount = 25; return param == "amount"; }
    }
    public static bool SkipAwake() => false;
    public static bool Eligible(ref bool __result) { __result = true; return false; }
    public static bool AllowedSlot(int slot, ref bool __result) { if (!SwapFixture) return true; __result = slot == 1; return false; }
    public static bool CanActivate(GameUIButton __instance, ref bool __result)
    {
        if (!Enabled.TryGetValue(__instance, out var value)) return true;
        __result = value; return false;
    }
    public static bool Submit(GameUISelectable __instance)
    {
        if (__instance is GameUIButton button && Enabled.ContainsKey(button)) { Submits++; return false; }
        return true;
    }
    private static void Patch(object harmony, MethodInfo original, string prefix)
    {
        var type = harmony.GetType(); var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters().Length >= 2
            && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[patch.GetParameters().Length]; args[0] = original;
        args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundProbe).GetMethod(prefix) });
        patch.Invoke(harmony, args);
    }
}
