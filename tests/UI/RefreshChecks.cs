using System;
using System.Reflection;
using InkboundAccess.Input;
using InkboundAccess.Events;
using NodeUI;
using NodeUI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

// Runs against the installed widget implementation without Unity, desktop input or speech.
public static class RefreshChecks
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
    }

    public static string Run()
    {
        var manager = new UIManager();
        var root = new Panel("refresh");
        var list = root.Add(new ListWidget("refresh:list"));
        var first = list.Add(new Button("first") { FocusKey = "item:first" });
        var second = list.Add(new Button("second") { FocusKey = "item:second" });
        var cancel = root.Add(new Button("cancel"));
        int unmounts = 0;
        root.OnUnmounted.Subscribe(e => unmounts++);
        manager.Add(root, announce: false, focusTarget: second);
        second.Label = "Changed";
        second.Refresh();
        Check(manager.FocusedWidget == second && unmounts == 0, "Text refresh changed focus or unmounted root");

        var newSecond = new Button("second-new") { FocusKey = "item:second" };
        var newFirst = new Button("first-new") { FocusKey = "item:first" };
        list.ReplaceChildren(new Widget[] { newSecond, newFirst });
        Check(manager.FocusedWidget == newSecond, "Stable key did not survive row replacement/reorder");
        Check(first.Destroyed && second.Destroyed, "Old callbacks survived replacement");
        Check(root.Children[0] == list && root.Children[1] == cancel && unmounts == 0,
            "Subtree refresh replaced unaffected widgets or unmounted root");
        Check(typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager) == null,
            "Equivalent focus restoration queued speech");

        list.ReplaceChildren(new[] { new Button("remaining") });
        Check(manager.FocusedWidget.Id == "remaining", "Deleted row did not fall back by position");
        var coveredFocus = manager.CaptureFocus(root);
        var modal = new Panel("modal") { Layer = 100 };
        var modalButton = modal.Add(new Button("modal:button"));
        manager.Add(modal, announce: false);
        list.ReplaceChildren(new[] { new Button("background") });
        manager.RestoreFocus(root, coveredFocus, announce: false);
        Check(manager.FocusedWidget == modalButton, "Background refresh stole modal focus");
        Check(manager.CaptureFocus(list) == null && !manager.RestoreFocus(list, null), "Out-of-scope capture moved focus");
        manager.Remove(modal.Id, destroy: true, announce: false);
        manager.SetFocus(cancel, announce: false);
        list.ReplaceChildren(new[] { new Button("background-2") });
        Check(manager.FocusedWidget == cancel, "Sibling refresh stole focus");

        var tree = new Tree("tree");
        var parent = tree.Add(new Item("parent"));
        var leaf = parent.Add(new Item("leaf") { FocusKey = "stable:leaf" });
        root.Add(tree);
        manager.SetFocus(leaf, announce: false, exact: true);
        var nextParent = new Item("parent");
        var nextLeaf = nextParent.Add(new Item("leaf-new") { FocusKey = "stable:leaf" });
        tree.ReplaceChildren(new[] { nextParent });
        Check(manager.FocusedWidget == nextLeaf && nextParent.Expanded, "Nested key restoration did not reopen ancestors");

        var dialog = Dialog.Make("dialog", "Title", new[] { new StaticText("body") }, new[] { new Button("ok") });
        manager.Add(dialog, announce: false);
        var row = dialog.ButtonRow;
        var updated = new Button("ok");
        manager.SetFocus(row.Children[0], announce: false);
        dialog.SetButtons(new[] { updated });
        Check(dialog.ButtonRow == row && manager.FocusedWidget == updated && dialog.DefaultAction == updated,
            "Dialog action refresh replaced its row or lost focus/default action");
        dialog.SetButtons(new[] { new Button("extra"), updated }, 1);
        Check(!updated.Destroyed && dialog.ButtonRow == row && manager.FocusedWidget == updated && updated.IndexInParent == 1,
            "Dialog reorder destroyed a surviving button or lost focus");
        Check(unmounts == 0, "Refresh unmounted the screen root");
        CheckPartyInviteIds(manager);
        CheckKeyDown(manager);
        CheckDialogDefaults();
        CheckNameDialogTeardown();
        CheckThanksDialog();
        CheckUpdateDialog();
        CheckDialogReopening();
        CheckLivePredicates();
        CheckScheduledUpdates();
        CheckContinuousRefreshSpeech();
        CheckNavigationAndModalReturn();
        CheckTutorialRows();
        WithTestLog(CheckQuickNav);
        WithTestLog(CheckQuickNavDefaults);
        WithTestLog(CheckDialogShortcuts);
        WithTestLog(CheckNativeDialogShortcuts);
        WithTestLog(CheckNumberedTabs);
        WithTestLog(CheckCivNavigation);
        WithTestLog(CheckSingleLineEditing);
        WithTestLog(CheckChatSuggestions);
        WithTestLog(CheckEditNavigationAndHistory);
        WithTestLog(CheckEditPunctuation);
        WithTestLog(CheckReadOnlyWrap);
        WithTestLog(CheckConversationEnter);
        WithTestLog(CheckExtractorConfirmation);
        WithTestLog(CheckContainerAvailability);
        WithTestLog(CheckOvertRefreshSpeech);
        CheckWidgetIdentity();
        return "PASS: " + checks + " installed UI refresh/focus checks; no game launch, input or speech.";
    }

    private static void CheckNameDialogTeardown()
    {
        var manager = new UIManager();
        var menu = new Panel("mainmenu");
        var play = menu.Add(new Button("mainmenu:play") { Enabled = false });
        manager.Add(menu, announce: false);
        var dialog = new Dialog("name");
        var confirm = dialog.Add(new Button("name:confirm"));
        manager.Add(dialog, announce: false);
        Check(manager.FocusedWidget == confirm, "Name dialog did not cover Play");
        bool returned = false;
        play.OnFocus.Subscribe(e => returned = true);

        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var screen = typeof(InkboundAccess.Screens.MainMenuScreen);
        screen.GetField("_root", flags).SetValue(null, menu);
        screen.GetField("_name", flags).SetValue(null, dialog);
        screen.GetMethod("Teardown", flags).Invoke(null, null);
        Check(menu.Destroyed && dialog.Destroyed && !returned, "Name teardown returned focus to disabled Play");
    }

    private static void CheckWidgetIdentity()
    {
        void Reject(Action action, string message)
        {
            bool rejected = false;
            try { action(); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, message);
        }
        var root = new Panel("ids:root");
        var branch = root.Add(new Panel("ids:branch"));
        var leaf = branch.Add(new Button("ids:leaf"));
        Reject(() => root.Add(new Button(leaf.Id)), "Detached root accepted a duplicate descendant ID");
        var valid = new Button("ids:valid");
        Reject(() => root.AddChildren(new Widget[] { valid, new Button(leaf.Id) }), "Bulk add accepted a later duplicate");
        Check(valid.Parent == null && root.Children.Count == 1, "Rejected bulk add partially attached its children");
        Reject(() => root.AddChildren(new Widget[] { new Button("ids:repeat"), new Button("ids:repeat") }),
            "Bulk add accepted duplicate IDs between incoming siblings");
        Reject(() => root.Add(root), "Detached cached registry accepted a cycle");
        Reject(() => branch.Add(leaf), "Detached cached registry accepted an already-parented widget");
        branch.RemoveChild(leaf);
        var reused = root.Add(new Button(leaf.Id));
        Reject(() => root.Add(branch), "Cached detached tree accepted an already-parented branch");
        root.RemoveChild(branch);
        // Mutating a former child must use its new detached namespace, not its old root's cache.
        branch.Add(new Button(reused.Id));
        Reject(() => root.Add(branch), "Detached reparent ignored a duplicate introduced after removal");
        branch.RemoveChild(reused.Id, destroy: true);
        branch.Add(leaf);
        root.RemoveChild(reused, destroy: true);
        root.Add(branch);
        Reject(() => root.Add(new Button(leaf.Id)), "Reparented subtree was absent from detached ID registry");
        var replacement = new Button(leaf.Id);
        branch.ReplaceChildren(new[] { replacement });
        Check(leaf.Destroyed && replacement.Parent == branch, "Detached replacement could not reuse removed IDs");
        Reject(() => branch.ReplaceChildren(new[] { new Button(root.Id) }), "Detached replacement reused a surviving ancestor ID");
        Check(branch.Children[0] == replacement && !replacement.Destroyed, "Failed detached replacement mutated existing children");

        var manager = new UIManager();
        manager.Add(root, focus: false, announce: false);
        var other = new Panel("ids:other");
        other.Add(new Button("ids:other-leaf"));
        manager.Add(other, focus: false, announce: false);
        Reject(() => branch.Add(new Button("ids:other-leaf")), "Mounted add ignored IDs in another root");
        Reject(() => branch.ReplaceChildren(new[] { new Button("ids:other-leaf") }), "Mounted replacement ignored another root");
        Check(manager.WidgetsById[replacement.Id] == replacement && !replacement.Destroyed,
            "Rejected mounted replacement changed the registry or existing control");
        var newLeaf = new Button(replacement.Id);
        branch.ReplaceChildren(new[] { newLeaf });
        Check(manager.WidgetsById[newLeaf.Id] == newLeaf && replacement.Destroyed,
            "Mounted replacement did not update registry for reused ID");
        Reject(() => branch.AddChildren(new Widget[] { new Button("ids:one"), new Button("ids:one") }),
            "Mounted bulk add accepted duplicate incoming IDs");
        Check(!manager.WidgetsById.ContainsKey("ids:one"), "Failed mounted bulk add partially updated registry");
        branch.RemoveChild(newLeaf);
        Check(!manager.WidgetsById.ContainsKey(newLeaf.Id), "Detached leaf remained in manager registry");
        other.Add(newLeaf);
        Check(manager.WidgetsById[newLeaf.Id] == newLeaf, "Reparented mounted leaf was not registered");
        manager.Remove(root.Id, destroy: false, announce: false);
        root.Add(new Button("ids:other-leaf")); // This root is detached and has its own namespace again.
        Reject(() => manager.Add(root, focus: false, announce: false), "Mount ignored conflict introduced after detaching root");
        Check(root.Manager == null, "Rejected mount partially attached root");
        root.RemoveChild("ids:other-leaf", destroy: true);
        manager.Add(root, focus: false, announce: false);
        Check(root.Manager == manager && manager.WidgetsById[root.Id] == root, "Detached root failed to remount after removing conflict");
        manager.Remove(root.Id, destroy: false, announce: false);
        var afterRemount = root.Add(new Button("ids:after-remount"));
        Reject(() => branch.Add(new Button(afterRemount.Id)), "Detached registry reused stale contents after remount");
        var dead = new Button("ids:dead"); dead.Destroy();
        Reject(() => root.Add(dead), "ID validation accepted a destroyed widget");
        root.Destroy();
        manager.Destroy();
    }

    private static void CheckExtractorConfirmation()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var adapter = typeof(InkboundAccess.Screens.EquipmentSwapScreen);
        var manager = new UIManager();
        var game = new Panel("gameview");
        var scanner = game.Add(new Button("scanner"));
        manager.Add(game, announce: false, focusTarget: scanner);
        var extractor = new Panel("equipmentswap") { Layer = 50 };
        var row = extractor.Add(new Button("vestige"));
        manager.Add(extractor, announce: false, focusTarget: row);
        adapter.GetField("_root", flags).SetValue(null, extractor);
        int requests = 0;
        const string title = "Destroy Test Vestige?";
        const string gains = "You will gain:\n2 Test Set";
        void Open(StaticText details) => adapter.GetMethod("ShowConfirmation", flags).Invoke(null, new object[] {
            title, details, (Func<bool>)(() => true), (Action)(() => requests++)
        });
        Open(null);
        Check(manager.ActiveRoot.GetLabel() == title && manager.FocusedWidget.Id == "equipmentswap:destroy:confirm",
            "Destruction without gain details should focus Confirm under the question title");
        var cancel = (Button)manager.WidgetsById["equipmentswap:destroy:cancel"];
        manager.SetFocus(cancel);
        Send(manager, Key.Enter);
        manager.BeginTick();
        manager.EndTick();
        Check(requests == 0 && manager.FocusedWidget == row, "Cancel landed on " + manager.FocusedWidget?.Id);
        var summary = new StaticText("gains") { Label = gains };
        Open(summary);
        var confirm = (Button)manager.WidgetsById["equipmentswap:destroy:confirm"];
        Check(manager.ActiveRoot.GetLabel() == title && manager.FocusedWidget == summary && summary.GetLabel() == gains,
            "Extractor should focus the gains separately from the question title");
        int transitions = 0;
        manager.OnFocusChanged.Subscribe(e => { if (e.When == EventWhen.Before) transitions++; });
        Send(manager, Key.Enter);
        manager.BeginTick();
        manager.EndTick();
        Check(requests == 1, "Enter on the gains submitted " + requests + " destruction requests");
        Check(manager.FocusedWidget == summary && transitions == 0,
            "Queued destruction returned focus to the extractor");
        adapter.GetMethod("Remove", flags).Invoke(null, null);
        Check(transitions == 1 && manager.FocusedWidget == scanner && extractor.Destroyed && confirm.Destroyed,
            "Extractor closure did not return directly to Game View");
        manager.Destroy();
    }

    private static void CheckConversationEnter()
    {
        // Only managed fields are used on these shells. No Unity objects are created and
        // activation is intercepted before any native callback can run.
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var adapter = typeof(InkboundAccess.Screens.NpcDialogueScreen);
        var stateType = adapter.GetNestedType("Conversation", BindingFlags.NonPublic);
        var state = Activator.CreateInstance(stateType, true);
        var visual = (ShinyShoe.NpcDialogueScreenVisual)System.Runtime.Serialization.FormatterServices
            .GetUninitializedObject(typeof(ShinyShoe.NpcDialogueScreenVisual));
        var rewards = (ShinyShoe.NpcDialogueRewardsUI)System.Runtime.Serialization.FormatterServices
            .GetUninitializedObject(typeof(ShinyShoe.NpcDialogueRewardsUI));
        typeof(ShinyShoe.NpcDialogueRewardsUI).GetField("rewardItems", fields)
            .SetValue(rewards, new System.Collections.Generic.List<ShinyShoe.InventoryItemUI>());
        typeof(ShinyShoe.NpcDialogueScreenVisual).GetField("questRewards", fields).SetValue(visual, rewards);
        adapter.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { visual, state });
        var list = (ListWidget)stateType.GetField("List").GetValue(state);
        list.Hidden = false;
        var line = (StaticText)stateType.GetField("Line").GetValue(state);
        var title = (StaticText)stateType.GetField("Title").GetValue(state);
        var manager = new UIManager();
        var dazzle = typeof(ShinyShoe.NpcDialogueScreenVisual).GetField("isDazzle", fields);
        var announcement = typeof(UIManager).GetField("_focusAnnouncement", fields);
        void Page(bool loading, bool voiced, ShinyShoe.NpcDialogueType type)
        {
            dazzle.SetValue(visual, loading);
            stateType.GetField("Waiting").SetValue(state, loading);
            stateType.GetField("Voiced").SetValue(state, voiced);
            stateType.GetField("Type").SetValue(state, type);
            stateType.GetField("Dirty").SetValue(state, true);
            announcement.SetValue(manager, null);
            adapter.GetMethod("FocusPage", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { manager, state });
        }
        // Native button visibility calls into Unity, unavailable in this managed fixture.
        foreach (var child in list.Children)
            if (child is Button) child.Hidden = true;
        Page(true, false, ShinyShoe.NpcDialogueType.NpcText);
        Check(manager.FocusedWidget == list && list.GetVisibleChildren().Count == 0,
            "Loading conversation exposed a placeholder or action");
        foreach (var child in list.Children)
        {
            child.Hidden = false;
            child.Enabled = true;
            child.Label = child.Id;
        }
        title.Description = "Logbook description";
        Check(title.GetLabel() == title.Id + "\nLogbook description", "Quest name did not include description in the same row");
        int presses = 0;
        Button pressed = null;
        foreach (var name in new[] { "Advance", "Accept", "TurnIn" })
        {
            var button = (Button)stateType.GetField(name).GetValue(state);
            button.OnActivation.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                presses++;
                pressed = button;
                e.Prevent();
            });
        }
        Page(false, true, ShinyShoe.NpcDialogueType.NpcText);
        Check(manager.FocusedWidget == (Button)stateType.GetField("Advance").GetValue(state)
            && announcement.GetValue(manager) != null, "First voiced page did not announce Advance after loading");
        manager.Remove(list.Id, announce: false);
        stateType.GetField("HasPage").SetValue(state, false);
        Page(false, true, ShinyShoe.NpcDialogueType.NpcText);
        Check(manager.FocusedWidget == (Button)stateType.GetField("Advance").GetValue(state)
            && announcement.GetValue(manager) != null, "Direct opening did not announce Advance");
        Page(false, false, ShinyShoe.NpcDialogueType.NpcText);
        Check(manager.FocusedWidget == line && announcement.GetValue(manager) != null,
            "Unvoiced conversation did not announce its line");
        Page(false, true, ShinyShoe.NpcDialogueType.NpcText);
        Check(manager.FocusedWidget == (Button)stateType.GetField("Advance").GetValue(state)
            && announcement.GetValue(manager) == null, "Later voiced line repeated Advance");
        Page(false, true, ShinyShoe.NpcDialogueType.NpcQuestStart);
        Check(manager.FocusedWidget == title && announcement.GetValue(manager) != null,
            "Conversation did not announce the quest-name row");
        void Send(InputPhase phase, bool repeat = false)
        {
            var input = new KeyboardInput();
            foreach (var pair in new[] { ("Key", (object)Key.Enter), ("Phase", (object)phase), ("IsRepeat", (object)repeat) })
                typeof(KeyboardInput).GetProperty(pair.Item1).GetSetMethod(true).Invoke(input, new[] { pair.Item2 });
            manager.Dispatch(input);
        }
        foreach (var mode in new[] { ShinyShoe.NpcDialogueType.NpcText, ShinyShoe.NpcDialogueType.NarratorText,
            ShinyShoe.NpcDialogueType.NpcQuestStart, ShinyShoe.NpcDialogueType.NarratorQuestStart,
            ShinyShoe.NpcDialogueType.NpcQuestEnd, ShinyShoe.NpcDialogueType.NarratorQuestEnd })
        {
            typeof(ShinyShoe.NpcDialogueScreenVisual).GetField("<DialogueType>k__BackingField", fields).SetValue(visual, mode);
            var expected = (Button)stateType.GetField(ShinyShoe.NpcDialogueTypeHelper.IsDialogue(mode) ? "Advance"
                : ShinyShoe.NpcDialogueTypeHelper.IsQuestComplete(mode) ? "TurnIn" : "Accept").GetValue(state);
            foreach (var row in list.Children)
            {
                // Native visibility leaves just the applicable button; inspect every content row and that button.
                if (row is Button && row != expected) continue;
                manager.SetFocus(row, announce: false);
                int before = presses;
                Send(InputPhase.Press);
                Check(presses == before + 1 && pressed == expected, "Enter did not activate exactly one correct action from " + row.Id + " in " + mode);
                Send(InputPhase.Press, true);
                Send(InputPhase.Release);
                Check(presses == before + 1, "Held/released Enter repeated a conversation action");
            }
        }
        typeof(ShinyShoe.NpcDialogueScreenVisual).GetField("isDazzle", fields).SetValue(visual, true);
        manager.SetFocus(line, announce: false);
        int waiting = presses;
        Send(InputPhase.Press);
        Send(InputPhase.Release);
        Check(presses == waiting, "Waiting conversation activated a quest action");
        manager.Remove(list.Id, destroy: true, announce: false);
    }

    private static void WithTestLog(Action action)
    {
        var field = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Plugin")
            .GetField("Log", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = field.GetValue(null);
        using (var log = new BepInEx.Logging.ManualLogSource("NavigationChecks"))
        {
            field.SetValue(null, log);
            try { action(); }
            finally { field.SetValue(null, previous); }
        }
    }
    private static void CheckContainerAvailability()
    {
        var manager = new UIManager();
        int activations = 0;
        // Only the row is locked; its container stays enabled and navigable.
        var root = new Panel("availability");
        var tree = root.Add(new Tree("availability:tree"));
        var item = tree.Add(new Item("availability:item") { Enabled = false });
        item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) activations++; });
        var set = item.Add(new Item("availability:set"));
        var next = tree.Add(new Item("availability:next"));
        var action = root.Add(new Button("availability:action"));
        manager.Add(root, announce: false, focusTarget: item);
        Check(tree.IsEnabled() && action.IsEnabled() && next.IsEnabled(), "A disabled row must not lock its siblings");
        Check(!item.IsEnabled() && !set.IsEnabled(), "A disabled row disables its children");
        Send(manager, Key.Enter);
        Check(activations == 0 && !item.Expanded, "A disabled row must not activate");
        Send(manager, Key.RightArrow);
        Check(item.Expanded && manager.FocusedWidget == item, "A disabled row must still expand for inspection");
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == set, "Navigation must enter a disabled row's children");
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == next, "Navigation must continue past a disabled row");
        Send(manager, Key.UpArrow); Send(manager, Key.LeftArrow);
        Check(manager.FocusedWidget == item, "Left must return from a disabled row's child");
        Send(manager, Key.LeftArrow);
        Check(!item.Expanded, "A disabled row must still collapse");
        manager.Destroy();
    }

    private static void CheckOvertRefreshSpeech()
    {
        var manager = new UIManager();
        var announcement = typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic);
        void Flush() { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); }
        var root = new Panel("overt");
        var list = root.Add(new ListWidget("overt:list"));
        var waiting = list.Add(new StaticText("overt:waiting"));
        var reroll = root.Add(new Button("overt:reroll"));
        manager.Add(root, announce: false, focusTarget: waiting);
        Flush();
        list.ReplaceChildren(new[] { new Button("overt:first"), new Button("overt:second") });
        Check(manager.FocusedWidget.Id == "overt:first" && announcement.GetValue(manager) != null,
            "Replacing the focused control must announce where focus lands");
        Flush();
        list.ReplaceChildren(new[] { new Button("overt:first"), new Button("overt:second") });
        Check(manager.FocusedWidget.Id == "overt:first" && announcement.GetValue(manager) == null,
            "Equivalent restoration must stay silent");
        list.ReplaceChildren(new[] { new Button("overt:third") }, announce: false);
        Check(manager.FocusedWidget.Id == "overt:third" && announcement.GetValue(manager) == null,
            "Background replacement must move focus silently");
        manager.SetFocus(reroll, announce: false);
        Flush();
        manager.Batch(() =>
        {
            list.ReplaceChildren(new[] { new StaticText("overt:placeholder") });
            manager.SetFocus(list.Children[0]);
            list.ReplaceChildren(new[] { new Button("overt:choice"), new Button("overt:other") }, announce: true);
            manager.SetFocus(list.Children[1]);
            manager.SetFocus(list.Children[1], announce: false);
        });
        Check(manager.FocusedWidget.Id == "overt:other" && announcement.GetValue(manager) != null,
            "A later silent equivalent focus must not cancel a batch's announcement");
        manager.Destroy();
    }

    private static void Send(UIManager manager, Key key, bool shift = false, bool ctrl = false, bool alt = false, bool repeat = false)
    {
        var input = new KeyboardInput();
        foreach (var pair in new[] { ("Key", (object)key), ("Phase", (object)InputPhase.Press),
            ("Shift", (object)shift), ("Ctrl", (object)ctrl), ("Alt", (object)alt), ("IsRepeat", (object)repeat) })
            typeof(KeyboardInput).GetProperty(pair.Item1).GetSetMethod(true).Invoke(input, new[] { pair.Item2 });
        manager.Dispatch(input);
    }

    private static void CheckQuickNav()
    {
        var manager = new UIManager();
        var root = new Panel("quick");
        var view = root.Add(new StaticText("view"));
        var list = root.Add(new ListWidget("equipment"));
        var first = list.Add(new StaticText("first"));
        var last = list.Add(new StaticText("last"));
        var run = list.Add(new Button("run"));
        int presses = 0;
        run.OnActivation.Subscribe(e => { if (e.When == EventWhen.Before) presses++; });
        list.QuickNav(Key.E);
        run.QuickNav(Key.R, root);
        view.QuickNav(Key.P);
        first.QuickNav(Key.P, list);
        manager.Add(root, announce: false, focusTarget: last);
        manager.SetFocus(view, announce: false);
        bool Listed(Key key)
        {
            var collect = typeof(NodeUI.KeyboardInput).Assembly.GetType("NodeUI.InputHelp")
                .GetMethod("Collect", BindingFlags.Static | BindingFlags.Public);
            foreach (var entry in (System.Collections.IEnumerable)collect.Invoke(null, new object[] { manager }))
                if ((string)entry.GetType().GetField("ActionId", BindingFlags.Instance | BindingFlags.Public)
                    .GetValue(entry) == "QuickNav." + key) return true;
            return false;
        }
        Check(Listed(Key.E) && Listed(Key.R), "Ctrl+H omitted a visible shortcut");
        list.Hidden = true;
        Check(!Listed(Key.E) && !Listed(Key.R), "Ctrl+H included hidden shortcuts");
        list.Hidden = false;
        Send(manager, Key.E, alt: true);
        Check(manager.FocusedWidget == last, "Quick Nav lost the remembered row");
        var order = list.GetSpeechOrder();
        Check(order[3] == SpeechElement.Value && order[4] == SpeechElement.Shortcut, "Shortcut must follow value");
        list.Speech.Shortcut = false;
        Check(list.BuildSpeech(new[] { SpeechElement.Shortcut }) == "", "Shortcut speech gate ignored");
        list.Speech.Shortcut = true;
        Check(list.BuildSpeech(new[] { SpeechElement.Shortcut }).Length > 0, "Shortcut missing from speech");
        Send(manager, Key.P, alt: true);
        Check(manager.FocusedWidget == first, "Nested shortcut lost priority");
        first.Hidden = true;
        manager.SetFocus(last, announce: false);
        Send(manager, Key.P, alt: true);
        Check(manager.FocusedWidget == view, "Hidden shortcut masked the outer scope");
        Send(manager, Key.R, alt: true);
        Send(manager, Key.R, alt: true, repeat: true);
        Check(presses == 1 && manager.FocusedWidget == view, "Button shortcut moved focus or repeated");
        run.Enabled = false;
        Send(manager, Key.R, alt: true);
        Check(presses == 1 && !Listed(Key.R), "Disabled button remained available");
        run.Enabled = true;
        var modal = new Panel("modal") { Layer = 100 };
        modal.Add(new Button("ok"));
        manager.Add(modal, announce: false);
        Send(manager, Key.R, alt: true);
        Check(presses == 1, "Quick Nav escaped the modal");
        manager.Remove(modal.Id, announce: false);
        root.RemoveChild(list);
        Check(root.GetBinding("QuickNav.R") == null && root.GetBinding("QuickNav.E") == null,
            "Detached subtree left shortcuts behind");
        root.Add(list);
        Send(manager, Key.R, alt: true);
        Check(presses == 2, "Remount lost shortcut");
        list.QuickNav(Key.E, exact: true);
        Send(manager, Key.E, alt: true);
        Check(manager.FocusedWidget == list, "Exact shortcut descended into the list");
        last.Enabled = false;
        last.QuickNav(Key.L);
        Send(manager, Key.L, alt: true);
        Check(manager.FocusedWidget == last, "Disabled non-button could not be inspected");
        run.Destroy();
        Check(root.GetBinding("QuickNav.R") == null, "Destroyed button retained shortcut");
    }

    private static void CheckQuickNavDefaults()
    {
        var manager = new UIManager();
        var root = new Panel("defaults");
        var tree = root.Add(new Tree("tree"));
        var origin = tree.Add(new Item("origin"));
        var other = tree.Add(new Item("other"));
        var dropdown = root.Add(new Dropdown("filter", new[] {
            new DropdownOption { Id = "one", Label = "First" },
            new DropdownOption { Id = "two", Label = "Second" }
        }));
        dropdown.Label = "Sort order";
        dropdown.SetSelected("two", silent: true);
        dropdown.QuickNav(Key.F);
        manager.Add(root, announce: false, focusTarget: origin);
        int stops = 0, completed = 0;
        dropdown.OnFocus.Subscribe(e => { if (e.Direction == FocusDirection.Enter && manager.FocusedWidget == dropdown) stops++; });
        dropdown.OnQuickNav.Subscribe(e => { if (e.When == EventWhen.After) completed++; });
        void Flush() { manager.BeginTick(); manager.EndTick(); manager.BeginTick(); manager.EndTick(); }
        using (dropdown.OnQuickNav.Subscribe(e => { e.Prevent(); other.Focus(); }))
        {
            Send(manager, Key.F, alt: true);
            Check(!dropdown.IsOpen && manager.FocusedWidget == other, "Custom Quick Nav did not replace the default");
        }
        Send(manager, Key.F, alt: true);
        Flush();
        Check(dropdown.IsOpen && manager.FocusedWidget == dropdown.List.Children[1] && completed == 1 && stops == 0,
            "Dropdown did not enter the selected option directly");
        var spoken = manager.BuildAnnouncement(manager.CurrentPath, 1);
        Check(spoken.Count == 2 && spoken[0] == dropdown.List.BuildSpeech()
            && spoken[1] == manager.FocusedWidget.BuildSpeech(),
            "Quick Nav announced the closed dropdown before its list and selected option");
        Send(manager, Key.Escape);
        Flush();
        Check(!dropdown.IsOpen && manager.FocusedWidget == other, "Cancel lost the originating tree row");
        Send(manager, Key.F, alt: true);
        Send(manager, Key.UpArrow);
        Send(manager, Key.Enter);
        Flush();
        Check(dropdown.SelectedId == "one" && manager.FocusedWidget == other && !dropdown.IsOpen,
            "Choosing a new option lost the originating tree row");
        Send(manager, Key.F, alt: true);
        var replacement = new Item("replacement") { FocusKey = other.EffectiveFocusKey };
        tree.ReplaceChildren(new[] { replacement });
        Send(manager, Key.Escape);
        Flush();
        Check(manager.FocusedWidget == replacement, "Dropdown failed to return to a refreshed tree");
        dropdown.Enabled = false;
        Send(manager, Key.F, alt: true);
        Check(!dropdown.IsOpen && manager.FocusedWidget == replacement, "Disabled dropdown opened");
        dropdown.Enabled = true;
        dropdown.Focus();
        spoken = manager.BuildAnnouncement(manager.CurrentPath, 1);
        Check(spoken.Count == 1 && spoken[0] == dropdown.BuildSpeech(),
            "Direct focus lost closed dropdown speech");

        var message = root.Add(new EditBox("chat:message") {
            AlwaysEdit = true, Multiline = false, CommitOnActivation = true, CommitOnFocusLeave = false
        });
        int commits = 0;
        message.OnValueChange.Subscribe(e => { if (e.When == EventWhen.Before) commits++; });
        dropdown.QuickNav(Key.C);
        message.Focus();
        message.InsertText("draft");
        Send(manager, Key.C, alt: true);
        Check(dropdown.IsOpen && manager.FocusedWidget == dropdown.List.Children[0], "Alt+C missed the current channel");
        Send(manager, Key.DownArrow);
        Send(manager, Key.Enter);
        Flush();
        Check(dropdown.SelectedId == "two" && message.IsFocused && message.Buffer == "draft" && commits == 0,
            "Changing channel sent or lost an unsent message");
        Send(manager, Key.C, alt: true);
        Send(manager, Key.Escape);
        Flush();
        Check(!dropdown.IsOpen && message.IsFocused && message.Buffer == "draft" && commits == 0,
            "Cancelling channel choice lost the draft");
        manager.Destroy();
    }

    private static void CheckNumberedTabs()
    {
        var manager = new UIManager();
        var tabs = new TabControl("tabs");
        for (int i = 0; i < 11; i++)
        {
            var page = tabs.AddPage("Page " + i);
            page.Add(new StaticText("first" + i));
            page.Add(new StaticText("second" + i));
        }
        int changes = 0;
        tabs.OnSelectionChanged.Subscribe(e => changes++);
        manager.Add(tabs, announce: false, focusTarget: tabs.GetPage(0).Children[1]);
        Send(manager, Key.Digit0, ctrl: true);
        Check(tabs.ActiveIndex == 9 && manager.FocusedWidget.Id == "first9" && changes == 1, "Ctrl+0 missed tenth tab");
        Send(manager, Key.Digit1, ctrl: true, repeat: true);
        Check(tabs.ActiveIndex == 9, "Held number repeated selection");
        Send(manager, Key.Digit1, ctrl: true);
        Check(tabs.ActiveIndex == 0 && manager.FocusedWidget.Id == "second0" && changes == 2, "Lost remembered tab focus");
        tabs.GetPage(1).Hidden = true;
        tabs.GetTab(2).Enabled = false;
        Send(manager, Key.Digit2, ctrl: true);
        Send(manager, Key.Digit3, ctrl: true);
        Check(tabs.ActiveIndex == 0 && changes == 2, "Numbered tabs ignored hidden or locked state");
        manager.SetFocus(tabs.GetTab(0));
        Send(manager, Key.Digit4, ctrl: true);
        Check(manager.FocusedWidget == tabs.GetTab(3) && changes == 3, "Direct selection left the strip or renumbered tabs");
        Send(manager, Key.Tab, ctrl: true, shift: true);
        Check(tabs.ActiveIndex == 0, "Relative tab selection stopped working");
        manager.Destroy();
    }

    private static void CheckCivNavigation()
    {
        var manager = new UIManager();
        var body = new StaticText("nav:body");
        var first = new Button("nav:first");
        var hidden = new Button("nav:hidden") { Hidden = true };
        var disabled = new Button("nav:disabled") { Enabled = false };
        var last = new Button("nav:last");
        var dialog = Dialog.Make("nav", "", new[] { body }, new[] { first, hidden, disabled, last });
        manager.Add(dialog, announce: false);
        foreach (var target in new Widget[] { first, disabled, last, body })
        {
            Send(manager, Key.Tab);
            Check(manager.FocusedWidget == target, "Dialog Tab skipped a visible action or failed to wrap");
        }
        foreach (var target in new Widget[] { last, disabled, first, body })
        {
            Send(manager, Key.Tab, shift: true);
            Check(manager.FocusedWidget == target, "Dialog Shift+Tab skipped an action or entered the wrong edge");
        }
        Send(manager, Key.End);
        Check(manager.FocusedWidget == last, "Dialog End must reach the last action");
        Send(manager, Key.Home);
        Check(manager.FocusedWidget == body, "Button-row Home must reach the first content row");
        foreach (var target in new Widget[] { first, disabled, last, body })
        {
            Send(manager, Key.DownArrow);
            Check(manager.FocusedWidget == target, "Dialog Down must traverse buttons then bubble at the edge");
        }
        manager.Destroy();

        manager = new UIManager();
        var root = new Panel("nav:root");
        var list = root.Add(new ListWidget("nav:list"));
        var row = list.Add(new HorizontalList("nav:row") { WrapAround = false });
        first = row.Add(new Button("nav:row:first"));
        last = row.Add(new Button("nav:row:last"));
        var next = list.Add(new Button("nav:next"));
        var after = root.Add(new Button("nav:after"));
        manager.Add(root, announce: false);
        Send(manager, Key.RightArrow);
        Check(manager.FocusedWidget == last, "Horizontal Right must move inside the row");
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == next, "Horizontal Up/Down must bubble to the parent list");
        Send(manager, Key.UpArrow);
        Check(manager.FocusedWidget == last, "Re-entering a normal list must restore remembered focus");
        Send(manager, Key.Tab);
        Check(manager.FocusedWidget == after, "Tab must leave an arrow-navigated list as one control");
        Send(manager, Key.Tab, shift: true);
        Check(manager.FocusedWidget == last, "Shift+Tab must restore list focus");

        var tabs = root.Add(new TabControl("nav:tabs"));
        var page = tabs.AddPage("One");
        var pageFirst = page.Add(new Button("nav:page:first"));
        var pageLast = page.Add(new Button("nav:page:last"));
        tabs.AddPage("Two").Add(new Button("nav:page:two"));
        manager.SetFocus(tabs, announce: false, direction: 1);
        Send(manager, Key.Tab);
        Check(manager.FocusedWidget == pageFirst, "Tab strip must enter the first page control");
        Send(manager, Key.Tab);
        Check(manager.FocusedWidget == pageLast, "Tab must traverse the page");
        Send(manager, Key.Tab, shift: true);
        Send(manager, Key.Tab, shift: true);
        Check(tabs.TabStrip.HasFocus, "Shift+Tab at page start must return to the strip");
        Send(manager, Key.RightArrow);
        Check(tabs.ActiveIndex == 1, "Right in tab strip must switch pages");
        Send(manager, Key.Tab, ctrl: true);
        Check(tabs.ActiveIndex == 0, "Ctrl+Tab must cycle pages");

        var menu = root.Add(new Item("nav:menu") { ExpansionMode = ExpansionMode.Submenu });
        var menuFirst = menu.Add(new Button("nav:menu:first"));
        var menuLast = menu.Add(new Button("nav:menu:last"));
        manager.SetFocus(menu, announce: false);
        Send(manager, Key.RightArrow);
        Check(menu.Expanded && manager.FocusedWidget == menuFirst, "Right must enter a collapsed submenu");
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == menuLast, "Submenu Down must navigate its children");
        Send(manager, Key.RightArrow);
        Check(manager.FocusedWidget == menuLast, "Bubbled Right must not re-enter an open submenu");
        Send(manager, Key.LeftArrow);
        Check(!menu.Expanded && manager.FocusedWidget == menu, "Left must collapse back to the submenu");
        manager.SetFocus(menuLast, announce: false);
        var announcement = typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic);
        announcement.SetValue(manager, null);
        menu.Collapse(silent: true);
        Check(manager.FocusedWidget == menu && announcement.GetValue(manager) == null,
            "Silent submenu collapse must let the manager repair focus without speech");

        var tree = root.Add(new Tree("nav:tree"));
        var branch = tree.Add(new Item("nav:branch"));
        var leaf = branch.Add(new Item("nav:leaf"));
        manager.SetFocus(branch, announce: false);
        Send(manager, Key.RightArrow);
        Check(branch.Expanded && manager.FocusedWidget == branch, "Tree Right must expand before descending");
        Send(manager, Key.RightArrow);
        Check(manager.FocusedWidget == leaf, "Tree Right must descend into an expanded branch");
        Send(manager, Key.LeftArrow);
        Check(manager.FocusedWidget == branch && branch.Expanded, "Tree Left must return before collapsing");
        Send(manager, Key.LeftArrow);
        Check(!branch.Expanded, "Tree Left on an expanded branch must collapse it");

        var grid = root.Add(new Grid("nav:grid"));
        grid.AddRow(new Button("nav:g00"), new Button("nav:g01"));
        grid.AddRow(new Button("nav:g10"), new Button("nav:g11"));
        manager.SetFocus(grid, announce: false);
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == grid.GetCell(1, 0), "Grid Down must stay in the current column");
        Send(manager, Key.RightArrow);
        Check(manager.FocusedWidget == grid.GetCell(1, 1), "Grid Right must preserve the row");
        Send(manager, Key.Home);
        Check(manager.FocusedWidget == grid.GetCell(0, 1), "Grid Home must reach the current tier start");
        Send(manager, Key.Home, ctrl: true);
        Check(manager.FocusedWidget == grid.GetCell(0, 0), "Grid Ctrl+Home must reach the grid start");

        var table = root.Add(new DataTable("nav:table"));
        table.SetColumns(new[] { new DataTableColumn { Key = "a", Header = "A", GetCell = o => o.ToString() },
            new DataTableColumn { Key = "b", Header = "B", GetCell = o => o.ToString() } });
        table.RowsProvider = () => new object[] { "one", "two" };
        table.RowKeyGetter = o => o;
        table.RowLabelGetter = o => o.ToString();
        table.Rebuild();
        manager.SetFocus(table.GetCell(1, 0), announce: false);
        Send(manager, Key.RightArrow);
        Check(manager.FocusedWidget == table.GetCell(1, 1), "Table Right must move along a row");
        Send(manager, Key.End);
        Check(manager.FocusedWidget == table.GetCell(2, 1), "Table End must reach the last data row in this column");
        Send(manager, Key.Home, shift: true);
        Check(manager.FocusedWidget == table.GetCell(2, 0), "Table Shift+Home must reach the row start");
        Send(manager, Key.Home, ctrl: true);
        Check(manager.FocusedWidget == table.GetCell(0, 0), "Table Ctrl+Home must reach the header corner");

        var dropdown = root.Add(new Dropdown("nav:dropdown", new[] {
            new DropdownOption { Id = "one", Label = "One" }, new DropdownOption { Id = "two", Label = "Two" } }));
        manager.SetFocus(dropdown, announce: false);
        Send(manager, Key.Enter);
        manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick();
        Check(dropdown.IsOpen && dropdown.List.HasFocus, "Enter must open the dropdown options");
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == dropdown.List.Children[1], "Dropdown Down must move between options");
        Send(manager, Key.Escape);
        manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick();
        Check(!dropdown.IsOpen && manager.FocusedWidget == dropdown, "Escape must return from the options to the dropdown");

        var slider = root.Add(new Slider("nav:slider") { Min = 0, Max = 100 });
        manager.SetFocus(slider, announce: false);
        Send(manager, Key.RightArrow);
        Check(slider.GetRawValue() == 1, "Slider Right must increment one step");
        Send(manager, Key.PageUp);
        Check(slider.GetRawValue() == 11, "Slider PageUp must increment a page");
        Send(manager, Key.End);
        Check(slider.GetRawValue() == 100, "Slider End must reach the maximum");
        var checkbox = root.Add(new Checkbox("nav:checkbox"));
        manager.SetFocus(checkbox, announce: false);
        Send(manager, Key.Space);
        Check(checkbox.IsChecked, "Space must toggle a checkbox");
        manager.Destroy();
    }

    private static void CheckSingleLineEditing()
    {
        var manager = new UIManager();
        var root = new ListWidget("edit:root");
        var edit = root.Add(new EditBox("edit:single") { Multiline = false, AlwaysEdit = true, MaxCharacters = 5 });
        root.Add(new Button("edit:next"));
        manager.Add(root, announce: false);
        Check(edit.InsertText("a\r\nb\rc\nd") && edit.Buffer == "abcd", "Single-line paste must remove all newline forms");
        Check(edit.InsertText("efgh") && edit.Buffer == "abcde", "Paste must stop at the native character limit");
        Send(manager, Key.A, ctrl: true);
        Check(!edit.InsertText("\r\n") && edit.GetSelectedText() == "abcde", "Rejected newline must preserve selection");
        Send(manager, Key.DownArrow);
        Check(manager.FocusedWidget == edit && edit.GetSelectedText() == "", "Single-line Down must remain an editing command");
        Send(manager, Key.A, ctrl: true);
        Check(edit.InsertText("xy") && edit.Buffer == "xy", "Replacement must calculate remaining capacity after selection");
        edit.SetText("1234");
        Check(!edit.InsertText("\U0001F600") && edit.Buffer == "1234", "A length limit must never split a surrogate pair");
        Check(edit.InsertText("z") && edit.Buffer == "1234z", "A one-character insertion must fill remaining capacity");
        Check(!edit.InsertText("q") && edit.Buffer == "1234z", "Typing at the limit must preserve text");
        edit.MaxCharacters = null;
        Check(edit.InsertText("longer") && edit.Buffer == "1234zlonger", "Native zero/unlimited must not impose a mod cap");
        edit.Multiline = true;
        string beforeNewline = edit.Buffer;
        manager.ProcessKey(Key.Enter, shift: true);
        manager.ProcessKey(Key.Enter, InputPhase.Release, shift: true);
        Check(edit.Buffer == beforeNewline + "\n" && edit.IsEditing, "Shift+Enter must insert exactly one newline without committing");
        Check(edit.InsertText("\r\nx") && edit.Buffer.EndsWith("\nx"), "Multiline input must retain normalized newlines");
        manager.Destroy();
    }

    private static void CheckChatSuggestions()
    {
        using var manager = new UIManager();
        var panel = new Panel("chat") { TrapInput = true };
        var edit = panel.Add(new EditBox("chat:message")
        {
            AlwaysEdit = true, Multiline = false, CommitOnFocusLeave = false,
            Suggestions = new TextSuggestions { Items = new[] { "/help", "/hello", "/hide" }, FirstWordOnly = true }
        });
        int submits = 0;
        edit.Committing += (_, e) => submits++;
        manager.Add(panel, announce: false);
        edit.InsertText("/h player");
        edit.SetCaret(2);
        Send(manager, Key.Space, ctrl: true);
        Check(edit.SuggestionsOpen && manager.FocusedWidget.Parent == edit.SuggestionList, "Ctrl+Space focuses a command list");
        manager.ProcessText(" ");
        Check(edit.SuggestionsOpen && edit.Buffer == "/h player" && edit.Cursor == 2,
            "The text event paired with Ctrl+Space cannot edit the draft");
        Send(manager, Key.DownArrow);
        Check(edit.CurrentSuggestion.Text == "/hello" && manager.FocusedWidget.GetLabel() == "/hello", "Down selects the second command");
        Send(manager, Key.UpArrow);
        Check(edit.CurrentSuggestion.Text == "/help", "Up selects the previous command");
        Send(manager, Key.Escape);
        Check(manager.FocusedWidget == edit && edit.Buffer == "/h player" && edit.Cursor == 2, "Escape preserves the draft and caret");
        Send(manager, Key.Space, ctrl: true);
        Send(manager, Key.DownArrow);
        Send(manager, Key.Enter);
        Check(manager.FocusedWidget == edit && edit.Buffer == "/hello player" && submits == 0, "Accept replaces the command without sending");
        Send(manager, Key.Enter);
        Check(submits == 1, "The following Enter submits once");
        Check(typeof(UIManager).Assembly == typeof(KeyboardInput).Assembly, "NodeUI is embedded in the reloadable module");
    }

    private static void CheckEditNavigationAndHistory()
    {
        var manager = new UIManager();
        var edit = new EditBox("edit:multi") { AlwaysEdit = true };
        manager.Add(edit, announce: false);
        edit.SetText("alpha\r\n  beta\tgamma.delta");
        Send(manager, Key.Home, ctrl: true);
        Send(manager, Key.RightArrow, ctrl: true);
        Check(edit.Cursor == 5, "Ctrl+Right must reach the hard line break");
        Send(manager, Key.RightArrow, ctrl: true);
        Check(edit.Cursor == 8, "Ctrl+Right must pass the newline and indentation");
        Send(manager, Key.RightArrow, ctrl: true);
        Check(edit.Cursor == 13, "Ctrl+Right must pass a tab");
        Send(manager, Key.LeftArrow, shift: true, ctrl: true);
        Check(edit.Cursor == 8 && edit.GetSelectedText() == "beta\t", "Ctrl+Shift+Left must select across a tab");
        Send(manager, Key.LeftArrow, shift: true, ctrl: true);
        Check(edit.Cursor == 5 && edit.GetSelectedText() == "\n  beta\t", "Ctrl+Shift+Left must extend across a newline");
        Send(manager, Key.LeftArrow, ctrl: true);
        Check(edit.Cursor == 0 && edit.GetSelectedText() == "", "Ctrl+Left must move from the active end of the selection");
        Send(manager, Key.DownArrow, ctrl: true);
        Check(edit.Cursor == 6, "Ctrl+Down must reach the next paragraph");
        Send(manager, Key.Delete, ctrl: true);
        Check(edit.Buffer == "alpha\ngamma.delta", "Ctrl+Delete must delete through tab and spaces");
        Send(manager, Key.Z, ctrl: true);
        Check(edit.Buffer == "alpha\n  beta\tgamma.delta" && edit.Cursor == 6, "Undo must restore text and caret");
        Send(manager, Key.Y, ctrl: true);
        Check(edit.Buffer == "alpha\ngamma.delta", "Redo must restore the deletion");

        edit.SetText("12345678\nx\n12345678");
        Send(manager, Key.Home, ctrl: true);
        for (int i = 0; i < 5; i++) Send(manager, Key.RightArrow);
        Send(manager, Key.DownArrow);
        Send(manager, Key.DownArrow);
        Check(edit.Cursor == 16, "Vertical movement must recover its column after a short line");

        edit.SetText("");
        edit.OnCharInput("e");
        edit.OnCharInput("\u0301");
        edit.OnCharInput("\U0001F469\u200D\U0001F680");
        Send(manager, Key.LeftArrow);
        Check(edit.Cursor == 2, "Left must keep a joined emoji together");
        Send(manager, Key.Backspace);
        Check(edit.Buffer == "\U0001F469\u200D\U0001F680", "Backspace must delete the accent with its letter");
        Send(manager, Key.Z, ctrl: true);
        Check(edit.Buffer == "e\u0301\U0001F469\u200D\U0001F680" && edit.Cursor == 2, "Undo must restore the whole grapheme and caret");
        Send(manager, Key.Z, ctrl: true);
        Check(edit.Buffer == "", "Adjacent typed text must undo as a run");
        Send(manager, Key.Y, ctrl: true);
        Send(manager, Key.A, ctrl: true);
        edit.InsertText("replacement");
        Send(manager, Key.Z, ctrl: true);
        Check(edit.GetSelectedText() == "e\u0301\U0001F469\u200D\U0001F680", "Undo must restore a replaced selection");

        manager.Destroy();
    }

    private static void CheckReadOnlyWrap()
    {
        var manager = new UIManager();
        var reader = new EditBox("edit:reader") { ReadOnly = true, AlwaysEdit = true };
        manager.Add(reader, announce: false);
        const string first = "This sentence is longer than the review section target, so it should stay whole when the reader reaches the end of the line.";
        const string second = "Second sentence. Third sentence.";
        string original = first + " " + second + "\n\nFinal";
        reader.SetText(original);
        Check(reader.GetValue() == first, "A sentence longer than the review target must stay whole");
        Send(manager, Key.End);
        Check(reader.Cursor == first.Length + 1 && reader.GetValue() == first,
            "End must include the wrap separator and keep the caret on the current line");
        Send(manager, Key.Home);
        Send(manager, Key.End, shift: true);
        Check(reader.GetSelectedText() == first + " ", "Shift+End must select through the original wrap separator");
        Send(manager, Key.DownArrow);
        Check(reader.GetValue() == second, "Down must group short sentences like the Interface review buffer");
        Send(manager, Key.Home);
        Check(reader.Cursor == first.Length + 1, "Home must reach the start of the wrapped line");
        Send(manager, Key.Home, ctrl: true, shift: true);
        Check(reader.GetSelectedText() == first + " ", "A selection across a wrap must retain the original separator");
        Send(manager, Key.DownArrow, ctrl: true);
        Check(reader.GetValue() == "", "Paragraph movement must skip soft breaks and preserve blank lines");
        Send(manager, Key.DownArrow);
        Check(reader.GetValue() == "Final", "Down must reach the next authored paragraph");
        Send(manager, Key.A, ctrl: true);
        Check(reader.GetSelectedText() == original, "Wrap must leave the full selection identical to the original");
        Send(manager, Key.X, ctrl: true);
        Check(reader.Buffer == original, "Read-only text must reject cut");

        string firstCjk = new string('\u6587', 119) + "\u3002";
        string secondCjk = "\u6B21\u306E\u6587\u3002";
        reader.SetText(firstCjk + secondCjk);
        Check(reader.GetValue() == firstCjk, "Full-width punctuation must end a sentence without a space");
        Send(manager, Key.DownArrow);
        Check(reader.GetValue() == secondCjk, "Down must advance to the next sentence after full-width punctuation");
        manager.Destroy();
    }

    private static void CheckEditPunctuation()
    {
        const string text = "a.b a,b a-b a/b a_b a+b a!b";
        var manager = new UIManager();
        var edit = new EditBox("edit:punctuation") { AlwaysEdit = true };
        edit.SetText(text);
        manager.Add(edit, announce: false);
        Send(manager, Key.Home, ctrl: true);
        foreach (int stop in new[] { 4, 8, 10, 12, 16, 20, 21, 24, 26, 27 })
        {
            Send(manager, Key.RightArrow, ctrl: true);
            Check(edit.Cursor == stop, "Ctrl+Right must match the Windows EDIT punctuation stop at " + stop);
        }
        foreach (int stop in new[] { 26, 24, 21, 20, 16, 12, 10, 8, 4, 0 })
        {
            Send(manager, Key.LeftArrow, ctrl: true);
            Check(edit.Cursor == stop, "Ctrl+Left must match the Windows EDIT punctuation stop at " + stop);
        }
        Send(manager, Key.RightArrow, shift: true, ctrl: true);
        Check(edit.GetSelectedText() == "a.b ", "Word selection must keep embedded periods with the word");
        Send(manager, Key.Home, ctrl: true);
        Send(manager, Key.Delete, ctrl: true);
        Check(edit.Buffer == text.Substring(4), "Word deletion must keep embedded periods with the word");
        manager.Destroy();
    }

    private static void CheckNavigationAndModalReturn()
    {
        var manager = new UIManager();
        var root = new Panel("return-owner");
        var tree = root.Add(new Tree("return-tree") { SimplifyNavigation = true });
        var parent = tree.Add(new Item("return-parent"));
        var child = parent.Add(new Item("return-child"));
        var announcement = typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic);
        manager.Add(root, announce: false, focusTarget: child);
        int transitions = 0;
        manager.OnFocusChanged.Subscribe(e => { if (e.When == EventWhen.Before) transitions++; });
        var left = new KeyboardInput();
        typeof(KeyboardInput).GetProperty("Key").GetSetMethod(true).Invoke(left, new object[] { Key.LeftArrow });
        typeof(KeyboardInput).GetProperty("Phase").GetSetMethod(true).Invoke(left, new object[] { InputPhase.Press });
        manager.Dispatch(left);
        Check(manager.FocusedWidget == parent && !parent.Expanded,
            "Simplified Left must collapse and focus the parent");
        Check(announcement.GetValue(manager) != null,
            "Simplified Left must announce the manager's repaired parent focus");
        Check(transitions == 1, "Simplified Left must produce one focus transition");
        announcement.SetValue(manager, null);
        manager.SetFocus(parent);
        Check(transitions == 1 && announcement.GetValue(manager) == null,
            "Setting the current focus again must be a no-op, not a speech workaround");
        manager.Refocus();
        Check(announcement.GetValue(manager) != null, "An intentional reread must use Refocus");
        announcement.SetValue(manager, null);
        for (int opening = 0; opening < 2; opening++)
        {
            var modal = new Panel("return-modal") { Layer = 100 };
            modal.Add(new StaticText("return-modal:text"));
            manager.Add(modal, announce: false);
            int before = transitions;
            manager.Remove(modal.Id, destroy: true);
            Check(manager.FocusedWidget == parent && announcement.GetValue(manager) != null,
                "Queue removal alone must announce remembered focus on every cycle");
            Check(transitions == before + 1, "Modal closure must produce one focus transition");
            announcement.SetValue(manager, null);
            var capture = manager.CaptureFocus(root);
            manager.RestoreFocus(root, capture, announce: false);
            Check(announcement.GetValue(manager) == null,
                "Equivalent background restoration must stay silent");
        }
        manager.SetFocus(child, announce: false, exact: true);
        transitions = 0;
        parent.Collapse(silent: true);
        Check(manager.FocusedWidget == parent && transitions == 1 && announcement.GetValue(manager) == null,
            "Silent subtree updates must let the manager repair focus without speech");
        manager.SetFocus(child, announce: false, exact: true);
        transitions = 0;
        parent.Collapse();
        Check(manager.FocusedWidget == parent && transitions == 1 && announcement.GetValue(manager) != null,
            "Direct ancestor collapse must repair and announce focus once");
        announcement.SetValue(manager, null);
        var lower = new Panel("return-lower") { Layer = 100 };
        lower.Add(new StaticText("return-lower:text"));
        manager.Add(lower, announce: false);
        var upper = new Panel("return-upper") { Layer = 200 };
        var upperText = upper.Add(new StaticText("return-upper:text"));
        manager.Add(upper, announce: false);
        transitions = 0;
        manager.Remove(lower.Id, destroy: true);
        Check(manager.FocusedWidget == upperText && transitions == 0 && announcement.GetValue(manager) == null,
            "Removing a covered root must not restore or announce another root");
        manager.Remove(upper.Id, destroy: true);
        Check(manager.FocusedWidget == parent && transitions == 1 && announcement.GetValue(manager) != null,
            "Closing the remaining top root must restore the remembered path once");
        manager.Destroy();
    }

    private static void CheckDialogReopening()
    {
        var manager = new UIManager();
        bool visible = false;
        var underlying = new Panel("underlying");
        underlying.Hidden = new Dynamic<bool>(() => visible);
        var background = underlying.Add(new StaticText("background"));
        manager.Add(underlying, announce: false);
        var text = new StaticText("reopen:text");
        var dialog = Dialog.Make("reopen", "", new[] { text }, new[] { new Button("reopen:accept") });
        dialog.Layer = 100;
        dialog.Hidden = new Dynamic<bool>(() => !visible);
        manager.Add(dialog, announce: false);
        var announcement = typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int opening = 0; opening < 2; opening++)
        {
            visible = true;
            manager.Batch(() => background.Refresh(), announce: false);
            Check(manager.FocusedWidget == background && announcement.GetValue(manager) == null,
                "An unrelated background refresh must not discover a newly visible dialog or move focus");
            manager.RootStateChanged(dialog);
            Check(manager.FocusedWidget == text && announcement.GetValue(manager) != null,
                "Every native dialog opening must move focus and queue its announcement");
            manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick();
            background.Refresh();
            Check(announcement.GetValue(manager) == null, "Ordinary refresh must not repeat opening speech");
            visible = false;
            manager.RootStateChanged(dialog);
            Check(manager.ActiveRoot == underlying, "Dialog hiding must return to the underlying root");
            manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick();
        }
        var cover = new Panel("cover-reopening") { Layer = 200 };
        var coverText = cover.Add(new StaticText("cover-reopening:text"));
        manager.Add(cover, announce: false);
        visible = true;
        manager.RootStateChanged(dialog);
        Check(manager.FocusedWidget == coverText && announcement.GetValue(manager) == null,
            "A dialog reopening under another modal must not steal focus or announce");
        manager.Destroy();
    }

    private static void CheckLivePredicates()
    {
        var manager = new UIManager();
        var root = new Panel("live-predicates");
        bool hidden = false, enabled = true;
        int activations = 0;
        var first = root.Add(new Button("live:first", () => activations++)
        { Hidden = new Dynamic<bool>(() => hidden), Enabled = new Dynamic<bool>(() => enabled) });
        var second = root.Add(new Button("live:second"));
        manager.Add(root, announce: false, focusTarget: first);
        enabled = false;
        Check(!first.Activate() && manager.FocusedWidget == first, "Disabled predicates are live at activation without refresh");
        enabled = true;
        hidden = true;
        Check(!manager.SetFocus(first) && !first.Activate(), "Hidden predicates are live at focus and activation without refresh");
        var input = new KeyboardInput();
        typeof(KeyboardInput).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { Key.DownArrow });
        typeof(KeyboardInput).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { InputPhase.Press });
        manager.Dispatch(input);
        Check(manager.FocusedWidget == second && activations == 0, "Input repairs a hidden focus from live predicates");
        hidden = false;
        manager.SetFocus(first, announce: false);
        hidden = true;
        root.Refresh();
        Check(manager.FocusedWidget == second,
            "A native mode/content refresh must repair a newly hidden action without capture/restore");
        hidden = false;
        manager.SetFocus(first, announce: false);
        int hiddenReads = 0, enabledReads = 0;
        var unrelated = root.Add(new Button("live:unrelated")
        {
            Hidden = new Dynamic<bool>(() => { hiddenReads++; return false; }),
            Enabled = new Dynamic<bool>(() => { enabledReads++; return true; }),
        });
        hiddenReads = enabledReads = 0;
        unrelated.Label = "Updated content";
        unrelated.Refresh();
        Check(hiddenReads == 0 && enabledReads == 0,
            "Content updates must not evaluate or snapshot an unfocused widget's predicates");
        var queued = typeof(UIManager).GetField("_focusAnnouncement", BindingFlags.Instance | BindingFlags.NonPublic);
        manager.Refocus(root);
        var announcement = queued.GetValue(manager);
        manager.SetFocus(first, announce: false);
        Check(ReferenceEquals(announcement, queued.GetValue(manager)), "Equivalent silent focus must preserve pending speech");
        manager.Destroy();
    }

    private static void CheckScheduledUpdates()
    {
        var lifecycle = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.ScreenLifecycle");
        var schedule = lifecycle.GetMethod("Schedule", BindingFlags.Static | BindingFlags.NonPublic);
        var tick = lifecycle.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic);
        var shutdown = lifecycle.GetMethod("Shutdown", BindingFlags.Static | BindingFlags.NonPublic);
        shutdown.Invoke(null, null);
        int changes = 0;
        Action changed = () => changes++;
        schedule.Invoke(null, new object[] { changed });
        schedule.Invoke(null, new object[] { changed });
        tick.Invoke(null, null);
        Check(changes == 1, "Native updates in the same frame must coalesce");
        tick.Invoke(null, null);
        Check(changes == 1, "No native event means no content refresh on later ticks");
        schedule.Invoke(null, new object[] { changed });
        shutdown.Invoke(null, null);
        tick.Invoke(null, null);
        Check(changes == 1, "Shutdown must retire queued screen updates");
    }

    private static void CheckNativeDialogShortcuts()
    {
        var method = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.SimpleDialogScreen")
            .GetMethod("Shortcut", BindingFlags.Static | BindingFlags.NonPublic);
        var option = method.GetParameters()[0].ParameterType;
        Key Resolve(string name) => (Key)method.Invoke(null, new[] { Enum.Parse(option, name) });
        Check(Resolve("Accept") == Key.A && Resolve("Abandon") == Key.A && Resolve("Cancel") == Key.X,
            "Native dialog action mapping changed");
        Check(Resolve("Yes") == Key.Y && Resolve("No") == Key.N && Resolve("Submit") == Key.S,
            "Native Yes, No or Submit shortcut missing");
        Check(Resolve("NONE") == Key.None && Resolve("Delete") == Key.None && Resolve("HowToVerify") == Key.None,
            "Unmapped native action was given a shortcut");
    }

    private static void CheckDialogShortcuts()
    {
        var manager = new UIManager();
        var text = new StaticText("prompt") { Label = "Prompt" };
        var field = new EditBox("message") { AlwaysEdit = true, CommitOnFocusLeave = false };
        var replay = new Checkbox("replay");
        int accepts = 0, cancels = 0;
        var accept = new Button("accept", () => accepts++) { Label = "Accept" };
        var cancel = new Button("cancel", () => cancels++) { Label = "Cancel" };
        var dialog = Dialog.Make("shortcuts", "", new Widget[] { text, field, replay }, new[] { accept, cancel });
        dialog.SetActionShortcuts(Key.A, Key.X);
        field.QuickNav(Key.F);
        replay.QuickNav(Key.R);
        manager.Add(dialog, announce: false, focusTarget: text);
        void Alt(Key key)
        {
            Send(manager, key, alt: true);
            manager.BeginTick();
            manager.EndTick();
        }
        Check(text.GetInfo().Shortcut == "" && dialog.ButtonRow.GetInfo().Shortcut == "",
            "Dialog text or button row acquired a shortcut");
        Alt(Key.A);
        Check(accepts == 1 && text.IsFocused, "Dialog action was not accessible from static content");
        Alt(Key.F);
        field.InsertText("draft");
        Alt(Key.R);
        Check(replay.IsFocused && !replay.IsChecked && field.Buffer == "draft",
            "Quick Nav toggled the checkbox or discarded the draft");
        Alt(Key.F);
        Alt(Key.X);
        Check(cancels == 1 && field.IsFocused && field.Buffer == "draft", "Dialog shortcut failed while editing");
        dialog.SetActionShortcuts(Key.X, Key.None);
        Alt(Key.X);
        Alt(Key.A);
        Check(accepts == 2 && cancels == 1 && dialog.GetBinding("QuickNav.A") == null && cancel.GetInfo().Shortcut == "",
            "Mode change left a stale dialog shortcut");
        accept.Hidden = true;
        Alt(Key.X);
        Check(accepts == 2, "Hidden dialog action ran");
        manager.Destroy();
    }

    private static void CheckThanksDialog()
    {
        var screen = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.ThanksScreen", true);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var parse = screen.GetMethod("Parse", flags);
        var show = screen.GetMethod("Show", flags);
        foreach (bool supporter in new[] { false, true })
        {
            string json = @"{""games"":{""inkbound"":{""specialThanks"":[""One"",""Two""]}},""patreon"":" +
                (supporter ? "[\"Member\"]" : "[]") + "}";
            var credits = (string[])parse.Invoke(null, new object[] { json });
            Check(credits[0] == "One\nTwo" && credits[1] == (supporter ? "Member" : ""), "Credit order changed");
            var manager = new UIManager();
            var menu = new Panel("mainmenu");
            menu.Add(new Button("play"));
            manager.Add(menu, announce: false);
            var welcome = new Dialog("welcome") { Layer = 2 };
            var intro = welcome.Add(new StaticText("intro"));
            manager.Add(welcome, announce: false);
            show.Invoke(null, new object[] { menu, credits, null });
            Check(manager.FocusedWidget == intro, "Thanks interrupted Welcome");
            manager.Remove("welcome", destroy: true, announce: false);
            Check(manager.FocusedWidget.Id == "thanks:special", "Welcome did not hand focus directly to credits");
            var dialog = (Dialog)manager.ActiveRoot;
            Check(dialog.DefaultAction.Id == "thanks:continue", "Credits default opened a link");
            if (supporter)
            {
                Check(dialog.Children[1].Id == "thanks:supporters", "Supporter row missing");
            }
            Check(dialog.Children[supporter ? 2 : 1].Id == "thanks:reopen", "Reopening instructions out of order");
            manager.Destroy();
        }
    }

    private static void CheckUpdateDialog()
    {
        var screen = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.UpdateScreen", true);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var parse = screen.GetMethod("NewerVersion", flags);
        string Read(string tag, string draft = "false", string preview = "false")
        {
            string json = "{\"tag_name\":\"" + tag + "\",\"draft\":" + draft + ",\"prerelease\":" + preview + "}";
            return (string)parse.Invoke(null, new object[] { json, "0.9.9" });
        }
        Check(Read("v0.10.0") == "0.10.0" && Read("v1.0.0") == "1.0.0", "Numeric update comparison");
        foreach (string tag in new[] { "v0.9.9", "v0.9.8", "v1.0.0-beta", "v1.00.0", "v1.0.0/path", "setup-test-1" })
            Check(Read(tag) == null, "Unexpected update for " + tag);
        Check(Read("v2.0.0", "true") == null && Read("v2.0.0", "false", "true") == null,
            "Draft or prerelease announced");
        var pending = screen.GetField("_pending", flags);
        var show = screen.GetMethod("ShowWhenReady", flags);
        foreach (var key in new[] { Key.Escape, Key.Enter })
        {
            var manager = new UIManager();
            var menu = new Panel("mainmenu") { Hidden = true };
            menu.Add(new Button("play"));
            manager.Add(menu, announce: false);
            pending.SetValue(null, "0.10.0");
            void Present() => show.Invoke(null, new object[] { null, menu });
            Present();
            Check(manager.Get("update") == null, "Update interrupted gameplay");
            menu.Hidden = false;
            var welcome = new Dialog("welcome") { Layer = 1000 };
            var intro = welcome.Add(new StaticText("intro"));
            manager.Add(welcome, announce: false);
            Present();
            var dialog = (Dialog)manager.ActiveRoot;
            Check(dialog.Id == "update" && dialog.GetLayer() == float.MaxValue &&
                manager.FocusedWidget.Id == "update:message", "Update did not lead the startup dialogs");
            Check(dialog.ButtonRow.Children[0].Id == "update:changes" && dialog.DefaultAction.Id == "update:continue",
                "Update default must not open a browser");
            Press(manager, key);
            Present();
            Check(manager.FocusedWidget == intro && manager.Get("update") == null, "Update repeated or lost underlying focus");
            manager.Destroy();
        }
    }

    private static void CheckDialogDefaults()
    {
        var manager = new UIManager();
        int accepted = 0, cancelled = 0;
        var text = new StaticText("default:text");
        var accept = new Button("default:accept", () => accepted++);
        var cancel = new Button("default:cancel", () => cancelled++);
        var dialog = Dialog.Make("default", "", new[] { text }, new[] { accept, cancel });
        dialog.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) { e.Prevent(); cancelled++; } });
        manager.Add(dialog, announce: false, focusTarget: text);
        void Tap(Key key) => Press(manager, key);
        Tap(Key.Enter);
        Check(accepted == 1 && cancelled == 0 && manager.FocusedWidget == text,
            "Enter on text must bubble to the affirmative dialog default without moving focus");
        Tap(Key.Escape);
        Check(accepted == 1 && cancelled == 1, "Escape must remain independent of the affirmative default");
        accept.Enabled = false;
        Tap(Key.Enter);
        Check(accepted == 1 && cancelled == 1, "Disabled affirmative action must not fall back to Cancel");
        accept.Enabled = true;
        accept.Hidden = true;
        Tap(Key.Enter);
        Check(accepted == 1 && cancelled == 1, "Hidden default action must not activate");
        accept.Hidden = false;
        dialog.SetButtons(new[] { cancel, accept }, 1);
        Tap(Key.Enter);
        Check(accepted == 2 && cancelled == 1, "An explicitly selected default must override button order");
        manager.SetFocus(cancel, announce: false);
        Tap(Key.Enter);
        Check(accepted == 2 && cancelled == 2, "A focused button must handle Enter before the dialog default");
        manager.Destroy();
        var info = Dialog.Make("info", "", new[] { new StaticText("info:text") }, Array.Empty<Button>());
        Check(info.ButtonRow == null && info.DefaultAction == null && info.Children.Count == 1,
            "An Escape-only screen must not create an empty action row or a default button");
        info.Destroy();
    }

    private static void Press(UIManager manager, Key key)
    {
        foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
        {
            var input = new KeyboardInput();
            typeof(KeyboardInput).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key });
            typeof(KeyboardInput).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
            manager.Dispatch(input);
        }
        manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick();
    }

    private static void CheckTutorialRows()
    {
        var content = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.TutorialDialogContent", true);
        var create = content.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic);
        var refresh = content.GetMethod("Refresh", BindingFlags.Static | BindingFlags.NonPublic);
        var rowType = content.Assembly.GetType("InkboundAccess.Screens.TutorialRow", true);
        var toneType = content.Assembly.GetType("InkboundAccess.Screens.PreviewTone", true);
        var text = rowType.GetMethod("Text", BindingFlags.Static | BindingFlags.NonPublic);
        var sound = rowType.GetMethod("Sound", BindingFlags.Static | BindingFlags.NonPublic);
        // Lines starting with * are sounds.
        object Rows(string lines)
        {
            var list = (System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(rowType));
            foreach (string line in lines.Split('\n'))
                if (line.StartsWith("*"))
                    list.Add(sound.Invoke(null, new object[] { line.Substring(1), System.Linq.Expressions.Expression.Lambda(
                        typeof(Func<>).MakeGenericType(toneType.MakeArrayType()),
                        System.Linq.Expressions.Expression.NewArrayInit(toneType)).Compile() }));
                else foreach (var row in (System.Collections.IEnumerable)text.Invoke(null, new object[] { line })) list.Add(row);
            return list;
        }
        var rows = (Widget[])create.Invoke(null, new[] { "tutorial-rows", Rows("Purpose\n\nFirst control\nSecond control") });
        Check(rows.Length == 3 && rows[1].Label.Get() == "First control", "Tutorial explanations are separate readable rows");
        var continueButton = new Button("tutorial-rows:continue");
        var dialog = Dialog.Make("tutorial-rows", "Screen name", rows, new[] { continueButton });
        var manager = new UIManager();
        manager.Add(dialog, announce: false, focusTarget: rows[1]);
        var buttons = dialog.ButtonRow;
        refresh.Invoke(null, new[] { dialog, Rows("Purpose\nUpdated control\nSecond control") });
        Check(dialog.GetContent()[1] == rows[1] && rows[1].Label.Get() == "Updated control",
            "Tutorial refresh updates existing text rows in place");
        Check(manager.FocusedWidget == rows[1] && dialog.ButtonRow == buttons && dialog.DefaultAction == continueButton,
            "Tutorial text refresh retains focus and Continue");
        refresh.Invoke(null, new[] { dialog, Rows("Purpose\nUpdated control\nSecond control\nAnother control") });
        Check(dialog.GetContent().Count == 4 && dialog.Children[4] == buttons && dialog.GetContent()[0] == rows[0],
            "Additional explanation rows precede the unchanged button row");
        refresh.Invoke(null, new[] { dialog, Rows("Purpose\n*north\n*south\nUpdated control") });
        var south = dialog.GetContent()[2];
        Check(dialog.GetContent().Count == 4 && dialog.GetContent()[1] is Button && south is Button
            && dialog.GetContent()[3] == rows[1] && dialog.Children[4] == buttons && manager.FocusedWidget == rows[1],
            "Sound previews follow their text without replacing it or moving focus");
        Check(south.GetDescription() == InkboundAccess.Localization.Loc.T("tutorial.preview_sound"),
            "Sound previews have a tooltip");
        bool played = false, continued = false;
        ((Button)south).OnActivation.Subscribe(e => { if (e.When == EventWhen.Before) { played = true; e.Prevent(); } });
        continueButton.OnActivation.Subscribe(e => continued = true);
        manager.SetFocus(south, announce: false);
        Press(manager, Key.Enter);
        Check(played && !continued && manager.ActiveRoot == dialog, "Enter plays a focused preview without pressing Continue");
        refresh.Invoke(null, new[] { dialog, Rows("Purpose\n*south\nUpdated control") });
        Check(manager.FocusedWidget == south && dialog.GetContent()[1] == south && dialog.GetContent()[2] == rows[1],
            "Removing a sound that was turned off keeps the focused preview");
        var cover = new Panel("tutorial-cover") { Layer = 1000 };
        var close = cover.Add(new Button("tutorial-cover:close"));
        manager.Add(cover, announce: false, focusTarget: close);
        refresh.Invoke(null, new[] { dialog, Rows("Purpose\nUpdated control") });
        Check(manager.FocusedWidget == close && dialog.GetContent().Count == 2,
            "Refreshing covered tutorial content does not steal focus");
        manager.Remove(cover.Id, destroy: true, announce: false);
        manager.Remove(dialog.Id, destroy: true, announce: false);
    }

    private static void CheckContinuousRefreshSpeech()
    {
        var manager = new UIManager();
        manager.Speech.Role = manager.Speech.State = manager.Speech.Value =
            manager.Speech.Description = manager.Speech.Position = false;
        var speech = new System.Collections.Generic.List<string>();
        manager.Output = speech.Add;
        var log = new BepInEx.Logging.ManualLogSource("RefreshChecks");
        var logField = typeof(InkboundAccess.Plugin).GetField("Log", BindingFlags.Static | BindingFlags.NonPublic);
        var previousLog = logField.GetValue(null);
        logField.SetValue(null, log);
        log.LogEvent += (sender, e) =>
        {
            var text = e.Data.ToString();
            if (text.StartsWith("Say: ")) speech.Add(text.Substring(5));
        };
        try
        {
            var root = new ListWidget("mode-test");
            var mode = root.Add(new Dropdown("mode-test:mode", new[]
            {
                new DropdownOption { Id = "online", Value = false, Label = "Online" },
                new DropdownOption { Id = "offline", Value = true, Label = "Offline" },
            }) { Label = "Mode" });
            mode.SetValue(false, silent: true);
            var region = root.Add(new Dropdown("mode-test:region", new[]
            {
                new DropdownOption { Id = "default", Label = "Default" },
                new DropdownOption { Id = "other", Label = "Other region" },
            }) { Label = "Region" });
            region.SetSelected("default", silent: true);
            int closed = 0;
            root.Bind(new InputBinding { Id = "Cancel", Key = Key.Escape, AllowRepeat = false,
                Action = e => { e.Prevent(); closed++; } });
            manager.Add(root, focusTarget: mode);
            void Frame(bool restoreEquivalent = false)
            {
                var focus = restoreEquivalent ? manager.CaptureFocus(root) : null;
                manager.Batch(() =>
                {
                    foreach (var widget in root.Walk()) widget.Refresh();
                    if (restoreEquivalent) manager.RestoreFocus(root, focus, announce: false);
                });
                manager.EndTick();
                manager.BeginTick();
            }
            for (int i = 0; i < 4; i++) Frame(restoreEquivalent: true);
            Check(speech.Count == 1 && speech[0].Contains("Mode"),
                "Continuous modal refresh starved or repeated the opening announcement");
            manager.SetFocus(region);
            for (int i = 0; i < 4; i++) Frame(restoreEquivalent: true);
            Check(speech.Count == 2 && speech[1].Contains("Region"),
                "Continuous modal refresh starved or repeated navigation speech");
            Check(manager.FocusedWidget == region && !root.Destroyed,
                "Continuous refresh changed the modal root or focus");
            void Send(Key key)
            {
                foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
                {
                    var input = new KeyboardInput();
                    typeof(KeyboardInput).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key });
                    typeof(KeyboardInput).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
                    manager.Dispatch(input);
                }
            }
            foreach (var dropdown in new[] { mode, region })
            {
                manager.SetFocus(dropdown);
                for (int i = 0; i < 4; i++) Frame();
                int beforeOpen = speech.Count;
                Send(Key.Enter);
                for (int i = 0; i < 4; i++) Frame();
                Check(dropdown.IsOpen && manager.FocusedWidget.Parent == dropdown.List,
                    "Enter did not enter " + dropdown.Id + " options");
                Check(speech.Count > beforeOpen && speech[speech.Count - 1].Contains(dropdown.Options[0].Label.Get()),
                    "Enter did not announce selected option for " + dropdown.Id);
                Send(Key.DownArrow);
                for (int i = 0; i < 4; i++) Frame();
                Check(manager.FocusedWidget == dropdown.List.Children[1], "Option navigation failed");
                Send(Key.Escape);
                for (int i = 0; i < 4; i++) Frame();
                Check(!dropdown.IsOpen && manager.FocusedWidget == dropdown && closed == 0,
                    "Escape reopened dropdown or closed the modal");
                Check(dropdown.SelectedIndex == 0, "Escape committed the browsed option");
                int selections = 0;
                dropdown.ValueSetter = value => selections++;
                Send(Key.Enter);
                for (int i = 0; i < 4; i++) Frame();
                Send(Key.DownArrow);
                for (int i = 0; i < 4; i++) Frame();
                Send(Key.Enter);
                for (int i = 0; i < 5; i++) Frame();
                Check(dropdown.SelectedIndex == 1 && selections == 1,
                    "Enter did not commit exactly one selection for " + dropdown.Id);
                Check(!dropdown.IsOpen && manager.FocusedWidget == dropdown && closed == 0,
                    "Selection did not close dropdown and return focus");
            }
            Send(Key.Escape);
            Check(closed == 1, "Escape on collapsed dropdown did not close modal");
        }
        finally { logField.SetValue(null, previousLog); log.Dispose(); }
    }

    private static void CheckKeyDown(UIManager manager)
    {
        int opened = 0, submitted = 0, closed = 0, rootClosed = 0, navigation = 0;
        var root = new Panel("keydown") { Layer = 300 };
        var modal = new Panel("keydown:modal") { Layer = 400 };
        var submit = modal.Add(new Button("keydown:submit", () => submitted++));
        var open = root.Add(new Button("keydown:open", () =>
        {
            opened++;
            manager.Add(modal, announce: false, focusTarget: submit);
        }));
        int immediate = 0;
        open.OnActivation.Subscribe(e => { if (e.When == EventWhen.Before) immediate++; });
        modal.Bind(new InputBinding { Id = "close", Key = Key.Escape, AllowRepeat = false,
            Action = e => { e.Prevent(); closed++; manager.Remove(modal.Id, announce: false); } });
        root.Bind(new InputBinding { Id = "close", Key = Key.Escape, AllowRepeat = false,
            Action = e => { e.Prevent(); rootClosed++; } });
        root.Bind(new InputBinding { Id = "navigate", Key = Key.RightArrow,
            Action = e => { e.Prevent(); navigation++; } });
        manager.Add(root, announce: false, focusTarget: open);
        void Send(Key key, InputPhase phase, bool repeat = false)
        {
            var input = new KeyboardInput();
            foreach (var pair in new[] { ("Key", (object)key), ("Phase", (object)phase), ("IsRepeat", (object)repeat) })
                typeof(KeyboardInput).GetProperty(pair.Item1).GetSetMethod(true).Invoke(input, new[] { pair.Item2 });
            manager.Dispatch(input);
        }
        void Flush() { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); }
        Send(Key.Enter, InputPhase.Press);
        Check(immediate == 1, "Button waited for key-up");
        Flush();
        Check(opened == 1 && manager.FocusedWidget == submit, "Key-down did not open/focus modal");
        Send(Key.Enter, InputPhase.Press, true);
        Send(Key.Enter, InputPhase.Release);
        Flush();
        Check(opened == 1 && submitted == 0, "Held/released opening Enter activated the new modal");
        Send(Key.Enter, InputPhase.Press);
        Flush();
        Check(submitted == 1, "Fresh Enter press did not activate modal");
        Send(Key.Enter, InputPhase.Release);
        Send(Key.Escape, InputPhase.Press);
        Check(closed == 1, "Escape close waited for key-up");
        Send(Key.Escape, InputPhase.Press, true);
        Send(Key.Escape, InputPhase.Release);
        Check(rootClosed == 0, "Held Escape closed the newly uncovered screen");
        Send(Key.RightArrow, InputPhase.Press);
        Send(Key.RightArrow, InputPhase.Press, true);
        Check(navigation == 2, "Navigation lost held-key repeat");
        var rebound = open.GetBinding("Activate:" + Key.Enter).WithChord(Key.F1, false, false, false, false);
        Check(rebound.Phase == InputPhase.Press && !rebound.AllowRepeat, "Remapping lost press/repeat policy");
        manager.Remove(root.Id, destroy: true, announce: false);
        modal.Destroy();
    }

    private static void CheckPartyInviteIds(UIManager manager)
    {
        var assembly = typeof(NodeUI.KeyboardInput).Assembly;
        var hud = assembly.GetType("InkboundAccess.Screens.PartyHud", true);
        var key = (string)hud.GetField("InviteActionKey", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        var rowFactory = assembly.GetType("InkboundAccess.Screens.LivePartyBuild", true)
            .GetMethod("Row", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (bool panelFirst in new[] { true, false })
        {
            var tree = new Tree("party");
            var panel = new Panel("party:invite") { Layer = 200 };
            var close = panel.Add(new Button("party:invite:close"));
            manager.Add(tree, focus: false, announce: false);
            Item RefreshRow() => (Item)rowFactory.Invoke(null,
                new object[] { tree, key, (Func<string>)(() => "Invite"), null });
            if (panelFirst) manager.Add(panel, announce: false, focusTarget: close);
            var row = RefreshRow();
            if (!panelFirst) manager.Add(panel, announce: false, focusTarget: close);
            Check(row.Id != panel.Id && manager.Get(row.Id) == row && manager.Get(panel.Id) == panel,
                "Party invite action collides with invitation panel");
            for (int i = 0; i < 3; i++)
            {
                var focus = manager.CaptureFocus(tree);
                var refreshed = RefreshRow();
                manager.RestoreFocus(tree, focus, announce: false);
                Check(refreshed == row && tree.Children.Count == 1, "Party refresh duplicated/replaced invite action");
                Check(manager.FocusedWidget == close, "Party refresh stole invitation panel focus");
            }
            manager.Remove(panel.Id, destroy: true, announce: false);
            manager.Remove(tree.Id, destroy: true, announce: false);
        }
    }
}
