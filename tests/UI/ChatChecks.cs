using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.IO;
using BepInEx.Configuration;
using InkboundAccess.Buffers;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares.Networking;
using ShinyShoe.EcsEventSystem;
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
    private static object Mode(string name) => Enum.Parse(Adapter.Assembly.GetType("InkboundAccess.Screens.ChatOutput"), name);
    private static string Classify(string channel, WebSocketMessage.ChatMode mode, ChatSystemFilterType filter)
        => Call("Classify", new ChatUIEntry { channel = channel }, mode, filter)?.ToString();
    private static void Record(string category, string text, bool clickable = false)
        => Call("Record", Category(category), text, new ChatUIEntry { allowPlayerInteract = clickable,
            fromPlayerId = clickable ? "fixture-player" : "", fromDisplayName = clickable ? "Fixture player" : "" });

    private static void CheckNotices()
    {
        var notices = Adapter.Assembly.GetType("InkboundAccess.Events.ChatNotices");
        var find = notices.GetMethod("Find", Static);
        var describe = notices.GetMethod("Describe", Static);
        foreach (var key in new[] { MsgLocKey.LeveledUp, MsgLocKey.FriendshipIncreased,
            MsgLocKey.MutatorActivated, MsgLocKey.RunQuestAbandoned })
        {
            var body = new MsgLocalizedText { textKey = key.GetKey(), textArgs = new[] {
                new MsgLocalizedTextArg { name = MsgLocArg.PlayerName.GetArgName(), value = "Teammate" },
            } };
            var entry = new ChatUIEntry { channel = "system", locText = body };
            foreach (var mode in new[] { WebSocketMessage.ChatMode.Local, WebSocketMessage.ChatMode.Party,
                WebSocketMessage.ChatMode.Gameplay })
                Check(Call("Classify", entry, mode, ChatSystemFilterType.AlwaysOn) == null, "Gameplay notice leaked into chat: " + key + mode);
            var wrapper = new MsgLocalizedText { textKey = MsgLocKey.GeneralList.GetKey(), textArgs = new[] {
                new MsgLocalizedTextArg { name = "text", valueLoc = body },
            } };
            Check(ReferenceEquals(find.Invoke(null, new object[] { wrapper, 0 }), body), "Nested notice identity: " + key);
            entry.locText = wrapper;
            Check(Call("Classify", entry, WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn) == null, "Nested notice leaked into chat: " + key);
            Func<MsgLocalizedText, string> localize = value => {
                Check(ReferenceEquals(value, body), "Localize the native notice without its presentation wrapper: " + key);
                return "<b>Native notice</b>";
            };
            var fact = describe.Invoke(null, new object[] { body, "Local player", localize });
            object Field(string name) => fact.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fact);
            Check((string)Field("Effect") == "Native notice", "Preserve native notice wording: " + key);
            Check(Field("Category").ToString() == (key == MsgLocKey.MutatorActivated ? "Exploration" : "Progression"), "Events category: " + key);
            Check(Field("People").ToString() == (key == MsgLocKey.LeveledUp ? "Allies" : "Self"), "Events participant: " + key);
            if (key == MsgLocKey.LeveledUp)
            {
                Func<MsgLocalizedText, string> unexpected = value => { throw new Exception("Local level-up echo was localized"); };
                Check(describe.Invoke(null, new object[] { body, "Teammate", unexpected }) == null, "Local level-up echo duplicates the banner");
            }
        }
        foreach (var key in new[] { MsgLocKey.InvitedYou, MsgLocKey.JoinedParty, MsgLocKey.LeftParty,
            MsgLocKey.PlayerReported, MsgLocKey.CommandNotSupported, MsgLocKey.ServerShutdown_Minutes })
        {
            var body = new MsgLocalizedText { textKey = key.GetKey() };
            Check(find.Invoke(null, new object[] { body, 0 }) == null, "Communication notice was routed to Events: " + key);
            Check(Call("Classify", new ChatUIEntry { channel = "system", locText = body },
                WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn)?.ToString() == "System", "Communication notice omitted from chat: " + key);
        }
        var quoted = new MsgLocalizedText { textKey = MsgLocKey.RawText.GetKey(), textArgs = new[] {
            new MsgLocalizedTextArg { name = "text", value = "FriendshipIncreased: I leveled up!" },
        } };
        Check(find.Invoke(null, new object[] { quoted, 0 }) == null, "Player-authored quoted notice was routed to Events");
    }

    private static void CheckNpcRouting()
    {
        var receive = Adapter.GetNestedType("ReceiveNpcMessage", BindingFlags.NonPublic);
        var send = Adapter.GetNestedType("SendChatter", BindingFlags.NonPublic);
        var source = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(EventShowChatter));
        var args = new[] { source, null };
        var chatter = new WebSocketMessage.ChatMessageIncoming { channel = "npcchat" };
        send.GetMethod("Prefix", Static).Invoke(null, args);
        Call("CaptureNpcMessage", chatter);
        send.GetMethod("Finalizer", Static).Invoke(null, new[] { args[1] });

        var incoming = new object[] { chatter, null };
        receive.GetMethod("Prefix", Static).Invoke(null, incoming);
        Check(Classify("npcchat", WebSocketMessage.ChatMode.Local, ChatSystemFilterType.NpcChat) == "NpcUnvoiced",
            "Unvoiced chatter retains its setting after deferred native chat delivery");
        receive.GetMethod("Finalizer", Static).Invoke(null, new[] { incoming[1] });
        Check(Classify("npcchat", WebSocketMessage.ChatMode.Local, ChatSystemFilterType.NpcChat) == "Npc",
            "Chatter delivery cannot change the next NPC message's setting");
    }

    public static string Run()
    {
        Message.LocalizationResolver = (table, key) => key == "chat.player_message" ? "{channel}, {sender}: {text}"
            : key == "chat.npc_message" ? "{sender}: {text}"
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
        CheckNotices();
        CheckNpcRouting();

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
        var npc = new ChatUIEntry { channel = "npcchat", fromDisplayName = "<b>Test NPC</b>",
            locText = new MsgLocalizedText { textKey = MsgLocKey.ChatFormatFromNameNpc.GetKey(), textArgs = new[]
                { new MsgLocalizedTextArg { name = MsgLocArg.Text.GetArgName(), valueLoc = raw } } } };
        Check((string)Call("FormatMessage", npc, Category("Npc"), resolveBody) == "Test NPC: hi [party]", "NPC name/body format and wrapper removal");
        Check(string.IsNullOrWhiteSpace((string)Call("FormatMessage", npc, Category("Npc"), new Func<MsgLocalizedText, string>(body => "  "))), "Empty NPC body stays empty");
        npc.fromDisplayName = null;
        Check((string)Call("FormatMessage", npc, Category("Npc"), new Func<MsgLocalizedText, string>(body => "Native fallback")) == "Native fallback", "Unnamed NPC preserves native formatting");
        raw.textArgs[0].value = "Vestige Unlocked! Whittling Mitts";
        Check(Call("Classify", player, WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn)?.ToString() == "Local",
            "Player quoting a reward was incorrectly excluded");
        var notice = new ChatUIEntry { channel = "system", locText = raw };
        Func<MsgLocalizedText, string> resolveNotice = body => "Ordinary system notice";
        Check((string)Call("FormatMessage", notice, Category("System"), resolveNotice) == "Ordinary system notice", "System notice was reformatted as player chat");

        string configPath = Path.Combine(Path.GetDirectoryName(typeof(ChatChecks).Assembly.Location), "chat-" + Guid.NewGuid().ToString("N") + ".cfg");
        var config = new ConfigFile(configPath, false);
        Call("InitializeSettings", config);
        foreach (string category in new[] { "Local", "Party", "Npc", "NpcUnvoiced", "Pings", "System" })
        {
            var setting = config[new ConfigDefinition("Chat announcements", category)];
            Check(setting.BoxedValue.ToString() == (category == "Npc" ? "HistoryOnly" : "HistoryAndSpeech"), "Default chat output: " + category);
            if (category == "Npc") Check(!(bool)Call("Spoken", Category(category)) && (bool)Call("Visible", Category(category)), "NPC defaults to reviewable history without speech");
            foreach (string mode in new[] { "Disabled", "HistoryOnly", "HistoryAndSpeech" })
            {
                setting.BoxedValue = Mode(mode);
                Check((bool)Call("Visible", Category(category)) == (mode != "Disabled"), "History gate: " + category + mode);
                Check((bool)Call("Spoken", Category(category)) == (mode == "HistoryAndSpeech"), "Speech gate: " + category + mode);
            }
        }
        config[new ConfigDefinition("Chat announcements", "Local")].BoxedValue = Mode("HistoryOnly");
        config[new ConfigDefinition("Chat announcements", "System")].BoxedValue = Mode("Disabled");
        config.Save();
        var loaded = new ConfigFile(configPath, true);
        Call("InitializeSettings", loaded);
        Check(!(bool)Call("Spoken", Category("Local")) && (bool)Call("Visible", Category("Local")), "History-only survives restart");
        Check(!(bool)Call("Visible", Category("System")), "Disabled survives restart");
        Check((bool)Call("Spoken", Category("Npc")), "Saved NPC speech choice overrides history-only default");
        var npcSetting = loaded[new ConfigDefinition("Chat announcements", "Npc")];
        npcSetting.BoxedValue = npcSetting.DefaultValue;
        Check(!(bool)Call("Spoken", Category("Npc")) && (bool)Call("Visible", Category("Npc")), "Reset restores NPC history-only default");
        foreach (var pair in loaded) pair.Value.BoxedValue = Mode("HistoryAndSpeech");
        File.Delete(configPath);
        loaded.SaveOnConfigSet = false;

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
            var pings = ModInput.GetGameBindings().Where(b => b.Id == "PingCharacter" || b.Id == "PingCursor" || b.Id == "PingScanner").ToArray();
            Check(pings.Length == 3, "Missing remappable ping actions");
            foreach (var binding in pings)
            {
                Check(binding.Key == Key.J && !binding.AllowRepeat && !binding.Ctrl, "Ping default key and repeat policy");
                Check(binding.Shift == (binding.Id == "PingCursor") && binding.Alt == (binding.Id == "PingScanner"), "Ping source modifier");
            }
            Check((bool)Call("ShouldCapturePing", true, true, true, true), "Local input must enter history immediately");
            Check(!(bool)Call("ShouldCapturePing", true, true, false, true), "Local authoritative echo must not duplicate history");
            Check((bool)Call("ShouldCapturePing", true, false, false, true), "Teammate authoritative ping must enter history");
            Check(!(bool)Call("ShouldCapturePing", true, false, false, false), "Unrelated hub player must not enter party history");
            Check(!(bool)Call("ShouldCapturePing", false, false, false, true), "World teardown must not inspect stale ping state");
        }
        finally
        {
            rootField.SetValue(null, null);
            gameplay.Destroy();
            ModInput.UnregisterGameAction("OpenChat"); ModInput.UnregisterGameAction("OpenPartyChat");
            foreach (var id in new[] { "PingCharacter", "PingCursor", "PingScanner" }) ModInput.UnregisterGameAction(id);
        }

        Record("Local", "First", true);
        Record("Party", "Second", true);
        Record("Npc", "NPC"); Record("Pings", "Ping"); Record("System", "Notice");
        int beforeNativePing = ((ICollection)Get("History")).Count;
        Call("Incoming", null, new ChatUIEntry(), WebSocketMessage.ChatMode.Gameplay, ChatSystemFilterType.Pings, null);
        Check(((ICollection)Get("History")).Count == beforeNativePing, "Native ping text duplicated the event-backed entry");
        var pingEntry = ((IEnumerable)Get("History")).Cast<object>().ElementAt(3);
        const BindingFlags EntryFields = BindingFlags.Instance | BindingFlags.NonPublic;
        string relativeLocation = "North 5 meters";
        pingEntry.GetType().GetField("ReadText", EntryFields).SetValue(pingEntry, new Func<string>(() => relativeLocation));
        pingEntry.GetType().GetField("Tooltip", EntryFields).SetValue(pingEntry, "Equipment description\nKeywords");
        var detailLines = new[] { "Original item", "Original details" };
        pingEntry.GetType().GetField("Buffers", EntryFields).SetValue(pingEntry,
            new[] { new ReviewBuffer("fixture:ping", "Original item", () => detailLines) });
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
            Check(root.Children.Select(c => c.Id).SequenceEqual(new[] { "chat:message", "chat:channel", "chat:history", "chat:filters" }), "Panel order without a redundant Close button");
            Check(input.AlwaysEdit && input.EnterToCommit && !input.CommitOnFocusLeave && !input.Multiline, "Edit-box commit policy");
            Check(channel.Options.Count == 2 && channel.Options[0].Value.Equals(WebSocketMessage.ChatMode.Local)
                && channel.Options[1].Value.Equals(WebSocketMessage.ChatMode.Party), "Send-channel choices");
            Check(filters.Children.Count == 6, "Communication filters include independent voiced and unvoiced NPC settings");
            Call("RefreshHistory");
            manager.Add(root, announce: false, focusTarget: input);
            Check(manager.FocusedWidget == input, "Direct mount did not land on Message");
            Check(history.Children.Count == 5 && history.Children[0] is Button && history.Children[2] is StaticText, "Actionable/static history rows");
            var pingRow = history.Children[3];
            Check(pingRow.GetLabel() == "North 5 meters", "Ping relative location label");
            Check(pingRow.GetDescription() == "Equipment description\nKeywords", "Ping tooltip must retain equipment details separately from its short label");
            relativeLocation = "South 2 meters";
            Check(pingRow.GetLabel() == relativeLocation, "Ping location does not refresh on read");
            var itemSources = Adapter.Assembly.GetType("InkboundAccess.Buffers.ItemBufferSources");
            var pingBuffers = ((System.Collections.Generic.IEnumerable<ReviewBuffer>)itemSources.GetMethod("Collect", Static)
                .Invoke(null, new object[] { pingRow })).ToArray();
            Check(pingBuffers.Length == 1 && pingBuffers[0].GetLines().SequenceEqual(detailLines), "Ping details missing from custom review buffer");
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(ReferenceEquals(pingRow, history.Children[3]), "Ping refresh replaced unchanged row");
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
            var localFilter = (Dropdown)filters.Children[0];
            Check(filters.Children.All(c => c is Dropdown) && localFilter.Options.Count == 3, "Three-level output dropdowns");
            var setting = loaded[new ConfigDefinition("Chat announcements", "Local")];
            var settingsScreen = Adapter.Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
            var settingsTree = new Tree("chat-test-settings");
            settingsScreen.GetMethod("BuildAnnouncements", Static).Invoke(null, new object[] { settingsTree });
            Check(settingsTree.Children.Count == 2 && settingsTree.Children[0].Id.EndsWith(":events")
                && settingsTree.Children[1].Id.EndsWith(":chat"), "F12 groups Events before Chat");
            var chatSettings = (Container)settingsTree.Children[1];
            Check(chatSettings.Children.Count == 6 && chatSettings.Children.All(c => c is Dropdown), "F12 exposes six chat dropdowns");
            var exposed = (IList)settingsScreen.GetField("Exposed", Static).GetValue(null);
            Check(loaded.All(pair => exposed.Contains(pair.Value)), "Chat preferences participate in settings reset");
            var shared = (Dropdown)chatSettings.Children[0];
            manager.SetFocus(localFilter, announce: false);
            localFilter.ValueSetter(Mode("Disabled"));
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 4 && manager.FocusedWidget == localFilter, "Filter refresh moved focus or included hidden category");
            Check(input.Buffer == "Unsent draft" && root.Children[0] == input && root.Children[1] == channel, "History refresh recreated unrelated controls");
            shared.ValueSetter(Mode("HistoryOnly"));
            Check(localFilter.GetValue() == "chat.output.HistoryOnly" && (bool)Get("_dirty"), "Shared preference updates mounted dropdown and marks history dirty");
            localFilter.Open();
            Check(localFilter.RawValue.Equals(Mode("HistoryOnly")), "Opening dropdown primes current shared preference");
            localFilter.Close(silent: true);
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 6 && manager.FocusedWidget == localFilter, "Re-enabling filter did not restore retained history");
            Record("Local", "History only incoming");
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Last().GetLabel() == "History only incoming" && !(bool)Call("Spoken", Category("Local")), "History-only incoming remains reviewable without automatic speech");
            settingsTree.Destroy();
            exposed.Clear();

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
            foreach (Dropdown filter in filters.Children) filter.ValueSetter(Mode("Disabled"));
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 1 && history.Children[0].Id == "chat:empty", "Empty filtered history");
            Check(unmounts == 0, "Refresh unmounted chat");
        }
        finally { Call("Shutdown"); manager.Destroy(); }
        return "PASS: " + checks + " installed chat classifier, shortcuts, layout, draft, history and focus checks; no game launch, network sends or speech.";
    }
}
