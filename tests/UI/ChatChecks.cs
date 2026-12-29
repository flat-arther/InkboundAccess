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
using NodeUI;
using NodeUI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares.Networking;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

// Exercises the installed adapter's real classifier, bounded history and widget reconciliation.
// No Unity session, networking, screen-reader initialization or desktop input is used.
public static class ChatChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly Type Adapter = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Screens.ChatScreen", true);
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
                WebSocketMessage.ChatMode.Local, ChatSystemFilterType.AlwaysOn)?.ToString()
                == (key == MsgLocKey.JoinedParty || key == MsgLocKey.LeftParty ? null : "System"), "Communication notice routing: " + key);
        }
        var quoted = new MsgLocalizedText { textKey = MsgLocKey.RawText.GetKey(), textArgs = new[] {
            new MsgLocalizedTextArg { name = "text", value = "FriendshipIncreased: I leveled up!" },
        } };
        Check(find.Invoke(null, new object[] { quoted, 0 }) == null, "Player-authored quoted notice was routed to Events");
    }

    private static void CheckPartyEvents()
    {
        var history = (IList)Get("History");
        history.Clear();
        var self = new PartyMember { playerId = "self", characterDisplayName = "Self", isLeader = true };
        var other = new PartyMember { playerId = "other", characterDisplayName = "Other" };
        Func<MsgLocKey, string, string> localize = (key, name) => key + ":" + name;
        string partyName = null;
        string Text(int index) => (string)history[index].GetType().GetField("Text", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(history[index]);
        void Update(string id, params PartyMember[] members) => Call("UpdateParty", id, members, "self", partyName, localize);
        Update("solo", self);
        Check(history.Count == 0, "Solo startup creates no party notice");
        Update("party", self, other);
        Check(history.Count == 1, "Own party join recorded once");
        Check(Text(0) == "You joined Self's party.", "Own join uses You and player name as fallback");
        Update("party", self, other);
        Check(history.Count == 1, "Repeated roster refresh duplicates no notice");
        var third = new PartyMember { playerId = "third", characterDisplayName = "Third" };
        Update("party", self, other, third);
        Check(history.Count == 2, "Another member join recorded");
        self.isLeader = false; other.isLeader = true;
        Update("party", self, other, third);
        Check(history.Count == 3, "Leader change recorded despite mutable native roster");
        Update("party", self, other);
        Check(history.Count == 4, "Member departure recorded");
        Update("solo", self);
        Check(history.Count == 5, "Own departure recorded");
        Check(Text(4) == "You left Other's party.", "Own leave retains the departed party's leader name");
        partyName = "Ink Readers";
        Update("named", self, other);
        Check(Text(5) == "You joined Ink Readers.", "Own join prefers explicit party name");
        partyName = null;
        Update("solo", self);
        Check(Text(6) == "You left Ink Readers.", "Own leave keeps the old name after switching to solo");
        var response = new PartyWrapper { name = "Ink Readers", members = new[] { self, other } };
        bool completed = false;
        Action<RequestResult, PartyWrapper> complete = (result, party) => {
            completed = true;
            Check(result.Success && ReferenceEquals(party, response), "Name capture forwards original response");
            Check((string)Call("PartyNameFor", (object)party.members) == "Ink Readers", "Name is available before native completion");
        };
        var wrapped = (Action<RequestResult, PartyWrapper>)Call("WithPartyName", complete);
        wrapped(new RequestResult(true), response);
        response.name = "Changed later";
        Check(completed && (string)Call("PartyNameFor", (object)response.members) == "Ink Readers", "Party name copied without retaining mutable response");
        var failed = new PartyWrapper { name = "Stale", members = new[] { self } };
        ((Action<RequestResult, PartyWrapper>)Call("WithPartyName", new object[] { null }))(new RequestResult(false), failed);
        Check(Call("PartyNameFor", (object)failed.members) == null, "Failed response cannot supply a party name");
        Check((string)Call("PartyTitle", "  ", new[] { other }) == "Other's party", "Blank party name falls back to player name");
        Check(history.Cast<object>().All(e => e.GetType().GetField("Category", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(e).ToString() == "System"), "Party activity stays in System");
        history.Clear();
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

    private static void CheckBufferShortcuts()
    {
        var manager = new UIManager();
        var review = (ReviewBuffers)Activator.CreateInstance(typeof(ReviewBuffers), BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { manager }, null);
        var gestures = manager.GetGestures();
        var keys = new[] { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6,
            Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.Minus, Key.Equals };
        try
        {
            for (int i = 0; i < keys.Length; i++)
            {
                var binding = gestures.Single(g => g.Id == "Buffers.Select" + i);
                Check(binding.Key == keys[i] && binding.Alt && !binding.Ctrl && !binding.Shift
                    && binding.Phase == InputPhase.Press && !binding.AllowRepeat, "Fixed Alt buffer shortcut " + i);
            }
        }
        finally { review.Dispose(); }
        Check(!gestures.Any(g => g.Id.StartsWith("Buffers.")), "Disposing buffers unregisters review gestures");
        manager.Destroy();
    }

    private static void CheckItemPings()
    {
        Check((string)Call("PingText", "Sam pinged Item.", null, "Rare\nDescription") == "Sam pinged Item.\nRare\nDescription",
            "Native inventory/binding announcements include the description without needing a location");
        Check((string)Call("PingText", "Sam pinged Item.", "North 5 meters", "Rare\nDescription")
            == "Sam pinged Item.\nNorth 5 meters\nRare\nDescription", "Native ground item includes location and description");
    }

    public static string Run()
    {
        foreach (string category in new[] { "Local", "Party", "Npc", "NpcUnvoiced", "Pings", "Emotes", "System" })
        {
            string expected = category == "Local" ? "ChatLocal" : category == "Party" ? "ChatParty" : null;
            foreach (string sender in new[] { "local-player", "other-player" })
                Check((string)Call("PlayerMessageCue", new ChatUIEntry { fromPlayerId = sender }, Category(category)) == expected,
                    "Player cue routing includes own echo and excludes other message types: " + category);
            foreach (string sender in new[] { null, "", "FROM_NPC" })
                Check(Call("PlayerMessageCue", new ChatUIEntry { fromPlayerId = sender }, Category(category)) == null,
                    "Non-player entry must not play a chat cue: " + category);
        }
        Message.LocalizationResolver = (table, key) => key == "chat.player_message" ? "{channel}, {sender}: {text}"
            : key == "chat.npc_message" ? "{sender}: {text}"
            : key == "chat.party_you_joined" ? "You joined {party}."
            : key == "chat.party_you_left" ? "You left {party}."
            : key == "chat.party_player_name" ? "{player}'s party"
            : key == "chat.party_unnamed" ? "the party"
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
        CheckBufferShortcuts();
        CheckItemPings();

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
        foreach (string category in new[] { "Local", "Party", "Npc", "NpcUnvoiced", "Pings", "Emotes", "System" })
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
        config[new ConfigDefinition("Chat audio", "ChatLocalVolume")].BoxedValue = 0f;
        config[new ConfigDefinition("Chat audio", "ChatPartyVolume")].BoxedValue = .35f;
        config.Save();
        var loaded = new ConfigFile(configPath, true);
        Call("InitializeSettings", loaded);
        Check((float)loaded[new ConfigDefinition("Chat audio", "ChatLocalVolume")].BoxedValue == 0f,
            "Local cue mute survives restart");
        Check((float)loaded[new ConfigDefinition("Chat audio", "ChatPartyVolume")].BoxedValue == .35f,
            "Party cue volume is saved independently");
        Check(!(bool)Call("Spoken", Category("Local")) && (bool)Call("Visible", Category("Local")), "History-only survives restart");
        Check(!(bool)Call("Visible", Category("System")), "Disabled survives restart");
        CheckPartyEvents();
        Check((bool)Call("Spoken", Category("Npc")), "Saved NPC speech choice overrides history-only default");
        var npcSetting = loaded[new ConfigDefinition("Chat announcements", "Npc")];
        npcSetting.BoxedValue = npcSetting.DefaultValue;
        Check(!(bool)Call("Spoken", Category("Npc")) && (bool)Call("Visible", Category("Npc")), "Reset restores NPC history-only default");
        foreach (var pair in loaded.Where(pair => pair.Key.Section == "Chat announcements"))
            pair.Value.BoxedValue = Mode("HistoryAndSpeech");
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
            var itemPing = ModInput.GetGameBindings().Single(binding => binding.Id == "PingEquipment");
            Check(itemPing.Key == Key.Enter && itemPing.Ctrl && !itemPing.Shift && !itemPing.AllowRepeat,
                "Item ping preserves its remappable Ctrl+Enter action");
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
            foreach (var id in new[] { "PingCharacter", "PingCursor", "PingScanner", "PingEquipment" }) ModInput.UnregisterGameAction(id);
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
        pingEntry.GetType().GetField("ReadText", EntryFields).SetValue(pingEntry,
            new Func<string>(() => (string)Call("PingText", "Sam pinged Item.", relativeLocation, "Equipment description\nKeywords")));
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
            Check(input.AlwaysEdit && input.CommitOnActivation && !input.CommitOnFocusLeave && !input.Multiline, "Edit-box commit policy");
            Check(channel.Options.Count == 2 && channel.Options[0].Value.Equals(WebSocketMessage.ChatMode.Local)
                && channel.Options[1].Value.Equals(WebSocketMessage.ChatMode.Party), "Send-channel choices");
            Check(filters.Children.Count == 7 && filters.Children.Any(c => c.Id == "chat:filter:Emotes"), "Communication filters include independent voiced and unvoiced NPC settings");
            Call("RefreshHistory");
            manager.Add(root, announce: false, focusTarget: input);
            Check(manager.FocusedWidget == input, "Direct mount did not land on Message");
            Check(history.Children.Count == 5 && history.Children[0] is Button && history.Children[2] is StaticText, "Actionable/static history rows");
            var pingRow = history.Children[3];
            Check(pingRow.GetLabel() == "Sam pinged Item.\nNorth 5 meters\nEquipment description\nKeywords", "Ping message includes description and live location");
            Check(string.IsNullOrEmpty(pingRow.GetDescription()), "Ping details do not repeat in a separate tooltip");
            relativeLocation = "South 2 meters";
            Check(pingRow.GetLabel().Contains(relativeLocation) && pingRow.GetLabel().EndsWith("Equipment description\nKeywords"),
                "Ping location refresh retains copied description in the message");
            var itemSources = Adapter.Assembly.GetType("InkboundAccess.Buffers.ItemBufferSources");
            var pingBuffers = ((System.Collections.Generic.IEnumerable<ReviewBuffer>)itemSources.GetMethod("Collect", Static)
                .Invoke(null, new object[] { pingRow })).ToArray();
            Check(pingBuffers.Length == 1 && pingBuffers[0].GetLines().SequenceEqual(detailLines), "Ping details missing from custom review buffer");
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(ReferenceEquals(pingRow, history.Children[3]), "Ping refresh replaced unchanged row");
            Check(input.Suggestions.FirstWordOnly && !input.Suggestions.IncludeHistory &&
                input.Suggestions.HistoryLimit > 0, "Chat command and recall policies");
            var commands = input.Suggestions.Provider;
            input.Suggestions.Provider = query => new[] { "/help", "/hello" };
            int attempts = 0;
            input.Committing += (_, e) => attempts++;
            void Press(Key key, bool ctrl = false)
            {
                manager.ProcessKey(key, ctrl: ctrl);
                manager.ProcessKey(key, InputPhase.Release, ctrl: ctrl);
            }
            var spoken = new System.Collections.Generic.List<string>();
            manager.Announced += spoken.Add;
            input.SetText("/zzz");
            int caret = input.Cursor;
            Press(Key.F2);
            Check(!input.SuggestionsOpen && input.Buffer == "/zzz" && input.Cursor == caret &&
                manager.FocusedWidget == input && attempts == 0, "F2 with no matches preserves the draft");
            input.SetText("");
            input.InsertText("/");
            Check(spoken.Contains(Host.T("edit.suggestion_count", ("count", 2))), "Slash announces count");
            spoken.Clear();
            input.InsertText("h");
            Check(!spoken.Contains(Host.T("edit.suggestion_count", ("count", 2))), "Unchanged matches stay quiet");
            input.InsertText("ell");
            Check(spoken.Contains(Host.T("edit.one_suggestion")), "Changed matches reannounce");
            input.SetText("");
            input.InsertText("/");
            Check(!input.SuggestionsOpen && input.SuggestionItems.Count == 2, "Slash only announces matches");
            Press(Key.F2);
            Check(input.SuggestionsOpen, "F2 opens chat suggestions");
            Press(Key.DownArrow);
            Press(Key.Enter);
            Check(input.Buffer == "/hello" && !input.SuggestionsOpen && attempts == 0, "Enter replaces without sending");
            input.SetText("/");
            Press(Key.F2);
            Press(Key.Escape);
            Check(input.Buffer == "/" && !input.SuggestionsOpen && manager.ActiveRoot == root, "Escape keeps chat open");
            input.Suggestions.Provider = commands;
            var recall = root.Add(new EditBox("fixture:recall") { AlwaysEdit = true, Suggestions = input.Suggestions });
            manager.SetFocus(recall, announce: false);
            recall.InsertText("previous message");
            recall.Commit();
            manager.SetFocus(input, announce: false);
            root.RemoveChild(recall, destroy: true);
            input.SetText("unfinished");
            Press(Key.PageUp);
            Check(input.Buffer == "previous message", "Page Up recalls prior input");
            Press(Key.PageDown);
            Check(input.Buffer == "unfinished" && attempts == 0, "Page Down restores draft without sending");
            manager.Announced -= spoken.Add;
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
            var chatBuffer = ((System.Collections.Generic.IEnumerable<ReviewBuffer>)Call("Buffers")).Single();
            Check(chatBuffer.DefaultPosition == -1 && chatBuffer.RememberPosition, "Chat opts into bottom default and position memory");
            Check(chatBuffer.GetLineKeys().Count == chatBuffer.GetLines().Count, "Chat supplies stable IDs for every retained message");
            var eventSource = Adapter.Assembly.GetType("InkboundAccess.Events.GameEventLog");
            eventSource.GetMethod("InitializeSettings", Static).Invoke(null, new object[] { loaded });
            var eventBuffer = ((System.Collections.Generic.IEnumerable<ReviewBuffer>)eventSource.GetMethod("Buffers", Static).Invoke(null, null)).Single();
            Check(eventBuffer.DefaultPosition == -1 && eventBuffer.RememberPosition && eventBuffer.GetLineKeys != null,
                "Events opts into shared position memory with stable entry IDs");
            Check(chatBuffer.Key == "chat" && chatBuffer.GetLines().SequenceEqual(history.Children.Select(row => row.GetLabel())),
                "Chat review buffer matches chronological history including dynamic ping readouts");
            var localFilter = (Checkbox)filters.Children[0];
            Check(filters.Children.All(c => c is Checkbox) && localFilter.ValueGetter(), "History filters are checked checkboxes");
            var setting = loaded[new ConfigDefinition("Chat announcements", "Local")];
            var settingsScreen = Adapter.Assembly.GetType("InkboundAccess.Screens.ModSettingsScreen");
            var settingsTree = new Tree("chat-test-settings");
            settingsScreen.GetMethod("BuildAnnouncements", Static).Invoke(null, new object[] { settingsTree });
            Check(settingsTree.Children.Count == 2 && settingsTree.Children[0].Id.EndsWith(":events")
                && settingsTree.Children[1].Id.EndsWith(":chat"), "Mod Settings groups Events before Chat");
            var chatSettings = (Container)settingsTree.Children[1];
            Check(chatSettings.Children.Count == 8 && chatSettings.Children.Take(7).All(c => c is Dropdown)
                && chatSettings.Children.Last().Id == chatSettings.Id + ":reset", "Seven chat dropdowns followed by reset");
            var exposed = (IList)settingsScreen.GetField("Exposed", Static).GetValue(null);
            var audioSettings = new Tree("chat-test-audio");
            foreach (var pair in loaded.Where(pair => pair.Key.Section == "Chat audio"))
                settingsScreen.GetMethod("AddEntry", Static).Invoke(null, new object[] { audioSettings, pair.Value });
            Check(audioSettings.Children.Count == 2 && audioSettings.Children.All(c => c is Slider),
                "Chat audio exposes independent volume sliders");
            Check(((Slider)audioSettings.Children.Single(c => c.Id.EndsWith(":ChatLocalVolume"))).GetRawValue() == 0
                && Math.Abs(((Slider)audioSettings.Children.Single(c => c.Id.EndsWith(":ChatPartyVolume"))).GetRawValue() - 35) < .001,
                "Chat volumes display saved percentages");
            Check(loaded.All(pair => exposed.Contains(pair.Value)), "Chat and audio preferences participate in settings reset");
            audioSettings.Destroy();
            var shared = (Dropdown)chatSettings.Children[0];
            manager.SetFocus(localFilter, announce: false);
            localFilter.ValueSetter(false);
            Check((bool)Call("Spoken", Category("Local")), "Hiding history does not suppress incoming speech");
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 4 && manager.FocusedWidget == localFilter, "Filter refresh moved focus or included hidden category");
            Check(chatBuffer.GetLines().SequenceEqual(history.Children.Select(row => row.GetLabel())), "Chat buffer follows history checkboxes live");
            Check(input.Buffer == "Unsent draft" && root.Children[0] == input && root.Children[1] == channel, "History refresh recreated unrelated controls");
            shared.ValueSetter(Mode("HistoryOnly"));
            Check(!localFilter.ValueGetter() && (bool)Get("_dirty"), "Speech setting leaves history checkbox unchanged");
            Check(!(bool)Call("Spoken", Category("Local")), "Mod Settings changes speech independently");
            localFilter.ValueSetter(true);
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
            foreach (Checkbox filter in filters.Children) filter.ValueSetter(false);
            manager.Batch(() => Call("RefreshHistory"), announce: false);
            Check(history.Children.Count == 1 && history.Children[0].Id == "chat:empty", "Empty filtered history");
            Check(chatBuffer.GetLines().SequenceEqual(new[] { "chat.empty" }), "Chat buffer remains available with no visible messages");
            Check(unmounts == 0, "Refresh unmounted chat");
        }
        finally { Call("Shutdown"); manager.Destroy(); }
        return "PASS: " + checks + " installed chat classifier, shortcuts, layout, draft, history and focus checks; no game launch, network sends or speech.";
    }
}
