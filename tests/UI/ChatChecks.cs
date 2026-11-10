using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares.Networking;
using UnityEngine.InputSystem;

// Exercises the installed adapter's real classifier, bounded history and widget reconciliation.
// No Unity session, networking, screen-reader initialization or desktop input is used.
public static class ChatChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly Type Adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.ChatScreen", true);
    private static int checks;
    private static object Call(string method, params object[] args) => Adapter.GetMethod(method, Static).Invoke(null, args);
    private static object Get(string field) => Adapter.GetField(field, Static).GetValue(null);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
    private static object Category(string name) => Enum.Parse(Adapter.GetNestedType("Category", BindingFlags.NonPublic), name);
    private static string Classify(string channel, WebSocketMessage.ChatMode mode, ChatSystemFilterType filter)
        => Call("Classify", new ChatUIEntry { channel = channel }, mode, filter)?.ToString();
    private static void Record(string category, string text, bool clickable = false)
        => Call("Record", Category(category), text, new ChatUIEntry { allowPlayerInteract = clickable,
            fromPlayerId = clickable ? "fixture-player" : "", fromDisplayName = clickable ? "Fixture player" : "" });

    public static string Run()
    {
        Message.LocalizationResolver = (table, key) => key == "chat.player_message" ? "{channel}, {sender}: {text}"
            : key == "chat.channel_lobby" ? "Lobby" : key == "chat.channel_party" ? "Party" : key;
        Check(Classify("server", WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn) == "Local", "Local classification");
        Check(Classify("party", WebSocketMessage.ChatMode.Party, ChatSystemFilterType.AlwaysOn) == "Party", "Party classification");
        Check(Classify("npcchat", WebSocketMessage.ChatMode.Local, ChatSystemFilterType.NpcChat) == "Npc", "NPC alias disambiguation");
        Check(Classify("system", WebSocketMessage.ChatMode.Gameplay, ChatSystemFilterType.DraftUpgrades) == null, "Upgrade narration leaked through NPC alias");
        foreach (var filter in new[] { ChatSystemFilterType.CombatSelf, ChatSystemFilterType.CombatParty, ChatSystemFilterType.CombatEnemy,
            ChatSystemFilterType.StatusSelf, ChatSystemFilterType.StatusParty, ChatSystemFilterType.StatusEnemy, ChatSystemFilterType.DraftPicks })
            Check(Classify("system", WebSocketMessage.ChatMode.Gameplay, filter | ChatSystemFilterType.AlwaysOn) == null, "Narration leaked: " + filter);
        Check(Classify("system", WebSocketMessage.ChatMode.Gameplay, ChatSystemFilterType.Pings) == "Pings", "Ping classification");
        Check(Classify("system", WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn) == "System", "System classification");
        Check(Classify("alert", WebSocketMessage.ChatMode.Alert, 0) == "System", "Alert classification");
        Check(Classify("server", WebSocketMessage.ChatMode.None, 0) == null, "Unknown mode should be omitted");

        foreach (var key in new[] { MsgLocKey.EquipmentUnlocked, MsgLocKey.CosmeticUnlocked,
            MsgLocKey.CosmeticBundleUnlocked, MsgLocKey.VaultDustObtained, MsgLocKey.VaultDustRefunded })
        {
            var reward = new ChatUIEntry { channel = "system", locText = new MsgLocalizedText { textKey = key.GetKey() } };
            Check(Call("Classify", reward, WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn) == null,
                "Reward leaked into system chat: " + key);
            reward.locText = new MsgLocalizedText { textKey = MsgLocKey.ChatFormatNoParse.GetKey(), textArgs = new[]
                { new MsgLocalizedTextArg { name = "text", valueLoc = reward.locText } } };
            Check(Call("Classify", reward, WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn) == null,
                "Nested reward leaked into chat: " + key);
        }
        var raw = new MsgLocalizedText { textKey = MsgLocKey.RawText.GetKey(), textArgs = new[]
            { new MsgLocalizedTextArg { name = "text", value = "hi [party]" } } };
        var wrapped = new MsgLocalizedText { textKey = MsgLocKey.ChatFormatNoParse.GetKey(), textArgs = new[]
            { new MsgLocalizedTextArg { name = "text", valueLoc = raw } } };
        var developer = new MsgLocalizedText { textKey = MsgLocKey.ChatFormatDevTeam.GetKey(), textArgs = new[]
            { new MsgLocalizedTextArg { name = "text", valueLoc = wrapped } } };
        var player = new ChatUIEntry { channel = "server", fromDisplayName = "FlatArther",
            locText = new MsgLocalizedText { textKey = MsgLocKey.ChatFormatFromName.GetKey(), textArgs = new[]
                { new MsgLocalizedTextArg { name = "text", valueLoc = developer } } } };
        Func<MsgLocalizedText, string> resolveBody = body =>
        {
            Check(ReferenceEquals(body, raw), "Formatting did not unwrap native sender/developer/no-parse wrappers");
            return body.textArgs[0].value;
        };
        Check((string)Call("FormatMessage", player, Category("Local"), resolveBody) == "Lobby, FlatArther: hi [party]", "Lobby format/bracket preservation");
        Check((string)Call("FormatMessage", player, Category("Party"), resolveBody) == "Party, FlatArther: hi [party]", "Party format/bracket preservation");
        raw.textArgs[0].value = "Vestige Unlocked! Whittling Mitts";
        Check(Call("Classify", player, WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn)?.ToString() == "Local",
            "Player quoting a reward was incorrectly excluded");
        var notice = new ChatUIEntry { channel = "system", locText = raw };
        Func<MsgLocalizedText, string> resolveNotice = body => "Ordinary system notice";
        Check((string)Call("FormatMessage", notice, Category("System"), resolveNotice) == "Ordinary system notice", "System notice was reformatted as player chat");

        // Register the actual remappable definitions against an isolated gameplay root.
        var gameplay = new Panel("chat-test-gameplay");
        var viewType = typeof(GameViewScreen);
        var rootField = viewType.GetField("<Root>k__BackingField", Static);
        rootField.SetValue(null, gameplay);
        try
        {
            Call("Initialize");
            var bindings = ModInput.GetGameBindings().Where(b => b.Id == "OpenChat" || b.Id == "OpenPartyChat").ToArray();
            Check(bindings.Length == 2, "Missing opening actions");
            foreach (var binding in bindings)
            {
                Check(binding.Key == Key.Backslash && binding.Phase == InputPhase.Press && !binding.AllowRepeat, "Incorrect chat key/phase");
                Check(binding.Shift == (binding.Id == "OpenPartyChat"), "Incorrect party modifier");
            }
        }
        finally
        {
            rootField.SetValue(null, null);
            gameplay.Destroy();
            ModInput.UnregisterGameAction("OpenChat"); ModInput.UnregisterGameAction("OpenPartyChat");
        }

        Record("Local", "First", true);
        Record("Party", "Second", true);
        Record("Npc", "NPC"); Record("Pings", "Ping"); Record("System", "Notice");
        Call("CreatePanel");
        var root = (Panel)Get("_root");
        root.Hidden = false; // No native visual in this offline fixture.
        var input = (EditBox)Get("_input");
        var channel = (Dropdown)Get("_channel");
        channel.Enabled = true;
        var history = (ListWidget)Get("_history");
        var filters = (ListWidget)root.Children[3];
        var manager = new UIManager();
        int unmounts = 0;
        root.OnUnmounted.Subscribe(e => unmounts++);
        try
        {
            Check(root.Children.Select(c => c.Id).SequenceEqual(new[] { "chat:message", "chat:channel", "chat:history", "chat:filters", "chat:close" }), "Panel order");
            Check(input.AlwaysEdit && input.EnterToCommit && !input.CommitOnFocusLeave && !input.Multiline, "Edit-box commit policy");
            Check(channel.Options.Count == 2 && channel.Options[0].Value.Equals(WebSocketMessage.ChatMode.Local)
                && channel.Options[1].Value.Equals(WebSocketMessage.ChatMode.Party), "Send-channel choices");
            Check(filters.Children.Count == 5, "Communication filters must have five entries");
            Call("RefreshHistory");
            manager.Add(root, announce: false, focusTarget: input);
            Check(manager.FocusedWidget == input, "Direct mount did not land on Message");
            Check(history.Children.Count == 5 && history.Children[0] is Button && history.Children[2] is StaticText, "Actionable/static history rows");
            input.SetText("Unsent draft");
            int commits = 0;
            input.OnValueChange.Subscribe(e => commits++);
            manager.SetFocus(channel, announce: false);
            Check(commits == 0 && input.Buffer == "Unsent draft", "Tabbing sent or lost the draft");

            var first = history.Children[0];
            var second = history.Children[1];
            manager.SetFocus(second, announce: false);
            Record("Local", "Incoming");
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(manager.FocusedWidget == second && history.Children[0] == first && unmounts == 0, "Incoming message moved focus or recreated rows/root");
            var localFilter = (Checkbox)filters.Children[0];
            manager.SetFocus(localFilter, announce: false);
            localFilter.ValueSetter(false);
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 4 && manager.FocusedWidget == localFilter, "Filter refresh moved focus or included hidden category");
            Check(input.Buffer == "Unsent draft" && root.Children[0] == input && root.Children[1] == channel, "History refresh recreated unrelated controls");
            localFilter.ValueSetter(true);
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 6 && manager.FocusedWidget == localFilter, "Re-enabling filter did not restore retained history");

            manager.SetFocus(second, announce: false);
            var modal = new Panel("chat-test-modal") { Layer = 100 };
            var button = modal.Add(new Button("chat-test-modal:button"));
            manager.Add(modal, announce: false);
            Record("Party", "Covered incoming");
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(manager.FocusedWidget == button && unmounts == 0, "Background history refresh stole popup focus");
            manager.Remove(modal.Id, destroy: true, announce: false);
            manager.SetFocus(second, announce: false);
            for (int i = 0; i < 205; i++) Record("Local", "Retained " + i);
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(((ICollection)Get("History")).Count == 200 && history.Children.Count == 200, "History bound");
            Check(second.Destroyed && manager.FocusedWidget.Parent == history, "Eviction did not fall back within history");
            Check(history.Children[0].GetLabel() == "Retained 5" && history.Children.Last().GetLabel() == "Retained 204", "History order or eviction");
            foreach (Checkbox filter in filters.Children) filter.ValueSetter(false);
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 1 && history.Children[0].Id == "chat:empty", "Empty filtered history");
            Check(unmounts == 0, "Refresh unmounted chat");
        }
        finally { Call("Shutdown"); manager.Destroy(); }
        return "PASS: " + checks + " installed chat classifier, shortcuts, layout, draft, history and focus checks; no game launch, network sends or speech.";
    }
}
