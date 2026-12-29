using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Buffers;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using NodeUI.Widgets;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using ShinyShoe.Ares.Networking;
using UnityEngine.InputSystem;
using Button = NodeUI.Widgets.Button;
using InputBinding = NodeUI.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>Communication-only chat, using native formatting, channels and send/player handlers.</summary>
    [HarmonyPatch]
    internal static partial class ChatScreen
    {
        private enum Category { Local, Party, Npc, NpcUnvoiced, Pings, Emotes, System }
        private sealed class Entry
        {
            internal long Id;
            internal Category Category;
            internal string Text, PlayerId, PlayerName;
            internal Func<string> ReadText;
            internal bool Clickable;
            internal IReadOnlyList<ReviewBuffer> Buffers;
        }

        private const int HistoryLimit = 200;
        private static readonly List<Entry> History = new List<Entry>();
        private static readonly HashSet<string> RewardKeys = new HashSet<string>(new[]
        {
            MsgLocKey.CosmeticUnlocked.GetKey(), MsgLocKey.CosmeticBundleUnlocked.GetKey(),
            MsgLocKey.EquipmentUnlocked.GetKey(), MsgLocKey.VaultDustObtained.GetKey(), MsgLocKey.VaultDustRefunded.GetKey(),
        });
        private static ShinyShoe.ChatScreen _screen;
        private static ChatScreenVisual _visual;
        private static MessagingSystem.State _messaging;
        private static IPlayerAccountSystemStateReadonly _playerAccount;
        private static Panel _root;
        private static EditBox _input;
        private static TMPro.TMP_InputField _nativeField;
        private static bool _wasReadOnly;
        private static Dropdown _channel;
        private static ListWidget _history;
        private static long _nextId;
        private static bool _dirty, _openingParty, _syncingText;

        private static WebSocketMessage.ChatMode _lastMode;

        private static WebSocketMessage.ChatMode CurrentMode => _messaging?.CurrentChatMode ?? WebSocketMessage.ChatMode.Local;
        internal static IEnumerable<ReviewBuffer> Buffers()
        {
            yield return new ReviewBuffer("chat", Loc.T("buffers.chat"), () => {
                var lines = History.Where(entry => Visible(entry.Category)).Select(entry => entry.ReadText?.Invoke() ?? entry.Text).ToArray();
                return lines.Length == 0 ? new[] { Loc.T("chat.empty") } : lines;
            }, defaultPosition: -1, rememberPosition: true,
                getLineKeys: () => History.Where(entry => Visible(entry.Category)).Select(entry => entry.Id.ToString()).ToArray());
        }
        private static bool Ready => _visual != null && _screen != null && _screen.IsOpen()
            && _visual.IsVisible() && _visual.IsInteractable() && !_visual.isLocked;
        private static bool CanSend => Ready && _messaging != null && _messaging.IsWebSocketAvailable()
            && _visual.inputFieldContainer.enabled;

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[ChatScreen] {error}"); }
        }

        internal static void Initialize()
        {
            InitializePings();
            foreach (bool party in new[] { false, true })
            {
                bool toParty = party;
                string id = party ? "OpenPartyChat" : "OpenChat";
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = id, Key = Key.Backslash, Shift = party, Phase = InputPhase.Press, AllowRepeat = false,
                    Description = party ? "chat.open_party" : "chat.open",
                    When = e => Ready,
                    Action = e => { e.Prevent(); Guard(() => Open(toParty)); },
                });
                GameViewScreen.Root.BindGameAction(id);
            }
        }

        internal static bool CanOpen => Ready;

        internal static void Open(bool party)
        {
            if (!Ready) return;
            _openingParty = party;
            if (party) _visual.OnChatModeChanged?.Invoke(WebSocketMessage.ChatMode.Party);
            _visual.SetVisualMode(ChatScreenVisual.VisualMode.Full);
            // Native channel changes are deferred. Mount only after Party is authoritative so
            // the first focus announcement names the requested recipient.
        }

        internal static string ChannelName(WebSocketMessage.ChatMode mode) => GameText.Key(
            mode == WebSocketMessage.ChatMode.Party ? "UI_Chat_Mode_Party" : "UI_Chat_Mode_Local");

        private static void Build()
        {
            var manager = UIManager.Instance;
            CreatePanel();
            RefreshHistory();
            _history.DefaultIndex = Math.Max(0, _history.Children.Count - 1);
            _lastMode = CurrentMode;
            _channel.SetValue(CurrentMode, silent: true);
            _input.SetText(_visual.inputFieldContainer.Text);
            // TMP also receives legacy keyboard events, even when ModInput consumes
            // the Input System event. An extra space would overwrite the draft and
            // dismiss the suggestion list on the next SyncInputText.
            _nativeField = _visual.inputFieldContainer.inputField.InputField;
            _wasReadOnly = _nativeField.readOnly;
            _nativeField.readOnly = true;
            ScreenLifecycle.Track(_visual, _root);
            manager.Add(_root, focusTarget: _input);
        }

        private static readonly TextSuggestions CommandSuggestions = new()
        {
            Provider = CommandNames, FirstWordOnly = true, IncludeHistory = false, HistoryLimit = 50
        };

        private static IEnumerable<string> CommandNames(string query)
        {
            if (query.Length > 0 && !query.StartsWith("/", StringComparison.Ordinal)) yield break;
            var localization = GameText.Localization;
            if (localization != null)
                foreach (EventSlashCommand.SlashCommand command in Enum.GetValues(typeof(EventSlashCommand.SlashCommand)))
                    if (command != EventSlashCommand.SlashCommand.Invalid &&
                        localization.TryLocalize(command.GetNameKey(), null, null, false, null, out var name) &&
                        !string.IsNullOrWhiteSpace(name))
                        yield return "/" + name;
            if (_visual == null) yield break;
            foreach (var channel in _visual.chatModeSlashCommands)
            {
                if (!string.IsNullOrWhiteSpace(channel.slashCommandLocalized)) yield return "/" + channel.slashCommandLocalized;
                if (!string.IsNullOrWhiteSpace(channel.slashCommandShortcutLocalized)) yield return "/" + channel.slashCommandShortcutLocalized;
            }
        }

        private static void CreatePanel()
        {
            _root = new Panel("chat") { Label = new Dynamic<string>(() => GameText.UI("UI_Chat_TabNameDefault_Chat")), Layer = 55, TrapInput = true,
                Hidden = new Dynamic<bool>(() => _visual == null || !_visual.IsVisible()) };
            _input = _root.Add(new EditBox("chat:message")
            {
                Label = new Dynamic<string>(() => Loc.T("chat.message", new { channel = ChannelName(CurrentMode) })),
                Description = new Dynamic<string>(() => CanSend ? "" : Loc.T("chat.unavailable")),
                AlwaysEdit = true, CommitOnActivation = true, CommitOnFocusLeave = false, Multiline = false,
                Suggestions = CommandSuggestions,
                MaxCharacters = _visual?.inputFieldContainer.inputField.InputField.characterLimit > 0
                    ? (int?)_visual.inputFieldContainer.inputField.InputField.characterLimit : null,
            });
            _input.CommitValidator = text => CanSend ? null : Loc.T("chat.unavailable");
            _input.OnValueChange.Subscribe(e =>
            {
                if (e.When == EventWhen.Before && (!CanSend || UIManager.Instance?.ActiveRoot != _root)) { e.Prevent(); return; }
                if (e.When == EventWhen.After) Guard(() => Send((string)e.Value));
            });
            _input.OnTextChange.Subscribe(e => Guard(SyncNativeText));
            _channel = _root.Add(new Dropdown("chat:channel", new[]
            {
                new DropdownOption { Id = "local", Value = WebSocketMessage.ChatMode.Local,
                    Label = new Dynamic<string>(() => ChannelName(WebSocketMessage.ChatMode.Local)) },
                new DropdownOption { Id = "party", Value = WebSocketMessage.ChatMode.Party,
                    Label = new Dynamic<string>(() => ChannelName(WebSocketMessage.ChatMode.Party)) },
            }) { Label = new Dynamic<string>(() => Loc.T("chat.channel")), Enabled = new Dynamic<bool>(() => Ready) });
            _channel.ValueSetter = value => Guard(() =>
            {
                if (Ready && UIManager.Instance?.ActiveRoot == _root)
                    _visual.OnChatModeChanged?.Invoke((WebSocketMessage.ChatMode)value);
            });
            _history = _root.Add(new ListWidget("chat:history") { Label = new Dynamic<string>(() => Loc.T("chat.history")),
                WrapAround = false, ConsumeNavigationAtBoundary = true });
            var filters = _root.Add(new ListWidget("chat:filters") { Label = new Dynamic<string>(() => Loc.T("log.filters")) });
            _input.QuickNav(Key.M);
            _channel.QuickNav(Key.C);
            _history.QuickNav(Key.H);
            filters.QuickNav(Key.F);
            foreach (Category category in Enum.GetValues(typeof(Category)))
            {
                var type = category;
                filters.Add(new Checkbox("chat:filter:" + type) {
                    Label = new Dynamic<string>(() => OutputLabel(type)),
                    ValueGetter = () => !HiddenCategories.Contains(type),
                    ValueSetter = value => { if (value) HiddenCategories.Remove(type); else HiddenCategories.Add(type);
                        _dirty = true; ScreenLifecycle.Schedule(Tick); },
                });
            }
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "chat.close", Action = e => { e.Prevent(); Guard(Close); } });
        }

        private static void SyncNativeText()
        {
            if (_syncingText || _input == null || _root?.Manager == null || !Ready) return;
            _visual.inputFieldContainer.Text = _input.Buffer;
            // Preserve the game's localized /channel shortcuts, including changing channel on Space.
            _visual.Update();
            SyncInputText();
        }

        private static void SyncInputText()
        {
            string native = _visual.inputFieldContainer.Text;
            if (native == _input.Buffer) return;
            _syncingText = true;
            try { _input.SetText(native); }
            finally { _syncingText = false; }
        }

        private static void Send(string text)
        {
            if (!CanSend || UIManager.Instance?.ActiveRoot != _root) return;
            string trimmed = (text ?? "").Trim();
            if (trimmed.Length == 0) return;
            _visual.OnChatTextSent?.Invoke(trimmed);
            // Keep the panel open, as in the reference template. Only explicit commit sends.
            _input.SetText("");
            _visual.inputFieldContainer.Clear();
        }

        internal static void SendPartyText(string text) => Guard(() =>
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var app = Exploration.WorldModel.Application;
            var party = app?.GetPartyRo();
            var messaging = app?.Messaging;
            var playerAccount = app?.GetPlayerAccountRo();
            // Sharing does not operate the chat editor. Covering menus may hide or
            // lock that visual while the independent messaging connection stays ready.
            if (messaging == null || !messaging.IsWebSocketAvailable() || playerAccount == null
                || string.IsNullOrWhiteSpace(party?.PartyId))
            {
                ScreenReader.Say(Loc.T("chat.unavailable"));
                return;
            }
            // Send literal text through the native channel transport. It must not be
            // interpreted as a slash command or change the player's channel/draft.
            messaging.SendChannelMessage(WebSocketMessage.ChatMode.Party, party.PartyId,
                playerAccount.CurrentCharacterDisplayName, playerAccount.PlayerId, text.Trim(), null);
        });

        private static void Close()
        {
            if (_visual != null && _visual.IsConsumingInputs)
            {
                _visual.SetVisualMode(ChatScreenVisual.VisualMode.Default);
                _visual.InstaHideAllChats();
            }
            RemovePanel();
        }

        private static void RemovePanel()
        {
            if (_nativeField != null) _nativeField.readOnly = _wasReadOnly;
            _nativeField = null;
            var manager = _root?.Manager;
            if (manager != null) manager.Remove(_root.Id, destroy: true);
            else if (_root != null && !_root.Destroyed) _root.Destroy();
            _root = null; _input = null; _channel = null; _history = null;
            _openingParty = false;
        }

        private static Category? Classify(ChatUIEntry entry, WebSocketMessage.ChatMode mode, ChatSystemFilterType filter)
        {
            if (IsReward(entry.locText) || ChatNotices.Find(entry.locText) != null) return null;
            // Confirmed roster changes provide one mod-only notice, including our own join.
            if (IsRosterNotice(entry.locText)) return null;
            // NpcChat and DraftUpgrades share the same enum bit. Only the native NPC channel
            // identifies dialogue; upgrades carrying that bit must still be excluded.
            if (entry.channel == "npcchat")
                return _incomingNpc == NpcPresentation.Voiced ? Category.Npc : Category.NpcUnvoiced;
            const ChatSystemFilterType combat = ChatSystemFilterType.CombatSelf | ChatSystemFilterType.CombatParty
                | ChatSystemFilterType.CombatEnemy | ChatSystemFilterType.StatusSelf | ChatSystemFilterType.StatusParty
                | ChatSystemFilterType.StatusEnemy | ChatSystemFilterType.DraftPicks | ChatSystemFilterType.DraftUpgrades;
            if ((filter & combat) != 0) return null;
            if ((filter & ChatSystemFilterType.Pings) != 0) return Category.Pings;
            if (mode == WebSocketMessage.ChatMode.Alert || mode == WebSocketMessage.ChatMode.Gameplay || entry.channel == "system")
                return Category.System;
            if (mode == WebSocketMessage.ChatMode.Party) return Category.Party;
            if (mode == WebSocketMessage.ChatMode.Local) return Category.Local;
            return null;
        }

        private static bool IsReward(MsgLocalizedText text, int depth = 0)
        {
            if (text == null || depth > 16) return false;
            if (RewardKeys.Contains(text.textKey)) return true;
            return text.textArgs != null && text.textArgs.Any(arg => arg != null && IsReward(arg.valueLoc, depth + 1));
        }

        private static string FormatMessage(ChatUIEntry entry, Category category, Func<MsgLocalizedText, string> localize)
        {
            var body = entry.locText;
            bool player = (category == Category.Local || category == Category.Party) && !string.IsNullOrEmpty(entry.fromDisplayName);
            bool npc = (category == Category.Npc || category == Category.NpcUnvoiced) && !string.IsNullOrEmpty(entry.fromDisplayName);
            if (player || npc)
            {
                // Unwrap native sender/developer/no-parse presentation using structured arguments,
                // preserving the censored body and any brackets the player actually typed.
                for (int depth = 0; body != null && depth < 16; depth++)
                {
                    if (body.textKey != MsgLocKey.ChatFormatFromName.GetKey()
                        && body.textKey != MsgLocKey.ChatFormatFromNameNpc.GetKey()
                        && body.textKey != MsgLocKey.ChatFormatDevTeam.GetKey()
                        && body.textKey != MsgLocKey.ChatFormatNoParse.GetKey()) break;
                    var argument = body.textArgs?.FirstOrDefault(arg => arg != null && arg.name == MsgLocArg.Text.GetArgName());
                    if (argument?.valueLoc == null) break;
                    body = argument.valueLoc;
                }
            }
            string text = TextUtil.StripRichText(localize(body));
            if (npc && !string.IsNullOrWhiteSpace(text))
                return Loc.T("chat.npc_message", new { sender = TextUtil.StripRichText(entry.fromDisplayName), text });
            if (!player || string.IsNullOrWhiteSpace(text)) return text;
            return Loc.T("chat.player_message", new
            {
                channel = Loc.T(category == Category.Party ? "chat.channel_party" : "chat.channel_lobby"),
                sender = TextUtil.StripRichText(entry.fromDisplayName), text,
            });
        }

        private static void Record(Category category, string text, ChatUIEntry native)
        {
            History.Add(new Entry { Id = ++_nextId, Category = category, Text = text,
                PlayerId = native.fromPlayerId, PlayerName = native.fromDisplayName,
                Clickable = native.allowPlayerInteract && !string.IsNullOrEmpty(native.fromPlayerId)
                    && !string.IsNullOrEmpty(native.fromDisplayName) });
            if (History.Count > HistoryLimit) History.RemoveRange(0, History.Count - HistoryLimit);
            _dirty = true; ScreenLifecycle.Schedule(Tick);
        }

        private static void Activate(long id)
        {
            if (!Ready || UIManager.Instance?.ActiveRoot != _root) return;
            var entry = History.FirstOrDefault(e => e.Id == id);
            if (entry == null || !entry.Clickable || !Visible(entry.Category)) return;
            _visual.OnChatUiSelected?.Invoke(new ChatUIEntry { allowPlayerInteract = true,
                fromPlayerId = entry.PlayerId, fromDisplayName = entry.PlayerName });
        }

        private static void RefreshHistory()
        {
            var manager = _root.Manager;
            var focus = manager?.CaptureFocus(_history);
            var entries = History.Where(e => Visible(e.Category)).ToArray();
            var keep = new HashSet<string>(entries.Select(e => "chat:entry:" + e.Id));
            if (entries.Length == 0) keep.Add("chat:empty");
            foreach (var child in _history.GetChildren())
                if (!keep.Contains(child.Id)) _history.Remove(child, destroy: true);
            for (int index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                string id = "chat:entry:" + entry.Id;
                var row = _history.Children.FirstOrDefault(c => c.Id == id);
                if (row == null)
                {
                    // Ping labels already contain the complete announcement and live location.
                    if (entry.Category == Category.Pings)
                    {
                        row = new Widget(id) { Role = "text" };
                        row.Speech.Role = false;
                    }
                    else row = entry.Clickable ? (Widget)new Button(id, () => Guard(() => Activate(entry.Id))) : new StaticText(id);
                    row.Label = new Dynamic<string>(() => entry.ReadText?.Invoke() ?? entry.Text);
                    if (entry.Buffers != null) ItemBufferSources.AttachSnapshot(row, entry.Buffers);
                    _history.Add(row);
                }
                if (row.IndexInParent != index) _history.ReorderChild(row, index);
            }
            if (entries.Length == 0 && _history.Children.Count == 0)
                _history.Add(new StaticText("chat:empty") { Label = new Dynamic<string>(() => Loc.T("chat.empty")) });
            if (focus != null) manager.RestoreFocus(_history, focus, announce: false);
            _dirty = false;
        }

        internal static void Tick() => Guard(() =>
        {
            if (_visual == null || _screen == null || !_screen.IsOpen()) { RemovePanel(); return; }
            if (!_visual.IsConsumingInputs) { if (_root != null) RemovePanel(); return; }
            if (_openingParty && CurrentMode != WebSocketMessage.ChatMode.Party) return;
            _openingParty = false;
            if (_root == null)
            {
                if (Ready) Build();
                return;
            }
            var manager = _root.Manager;
            manager.Batch(() =>
            {
                if (_dirty) RefreshHistory();
                if (_lastMode != CurrentMode)
                {
                    _lastMode = CurrentMode;
                    _channel.SetValue(CurrentMode, silent: true);
                    _channel.Refresh(); _input.Refresh();
                }
                if (Ready) SyncInputText();

            }, announce: false);
        });

        internal static void Shutdown()
        {
            RemovePanel();
            _screen = null; _visual = null; _messaging = null; _playerAccount = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.ChatScreen), "OnRegisterVisual")]
        internal static void Register(ShinyShoe.ChatScreen __instance, ChatScreenVisual visual, ShinyShoe.ChatScreen.Components comps) => Guard(() =>
        {
            if (_visual != visual) RemovePanel();
            _screen = __instance; _visual = visual; _messaging = comps.messaging;
            _playerAccount = comps.playerAccount;
            ScreenLifecycle.Schedule(Tick);
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(ChatScreenVisual), nameof(ChatScreenVisual.AddIncomingChatMessage))]
        private static void Incoming(ChatScreenVisual __instance, ChatUIEntry chatUiEntry, WebSocketMessage.ChatMode chatMode,
            ChatSystemFilterType chatSystemFilterType, LocalizationSystem.State.IReadonly localizationRo) => Guard(() =>
        {
            if (__instance != _visual) return;
            // Native ping events supply richer, persistent entries, including ground locations.
            if ((chatSystemFilterType & ChatSystemFilterType.Pings) != 0) return;
            var notice = ChatNotices.Find(chatUiEntry.locText);
            if (notice != null)
            {
                var fact = ChatNotices.Describe(notice, _playerAccount?.CurrentCharacterDisplayName,
                    body => localizationRo.Localize(body));
                if (fact != null) GameEventLog.Notification(fact.Effect, fact.Category, fact.People);
                return;
            }
            var category = Classify(chatUiEntry, chatMode, chatSystemFilterType);
            if (!category.HasValue) return;
            string text = FormatMessage(chatUiEntry, category.Value, body => localizationRo.Localize(body));
            if (string.IsNullOrWhiteSpace(text)) return;
            Record(category.Value, text, chatUiEntry);
            // Includes our native send echo. Sound is independent of history/speech filters.
            string cue = PlayerMessageCue(chatUiEntry, category.Value);
            float volume = category == Category.Local ? LocalSoundVolume?.Value ?? 1f : PartySoundVolume?.Value ?? 1f;
            if (cue != null && volume > 0 && Plugin.Audio != null)
            {
                Plugin.Audio.SetVolume(cue, volume);
                Plugin.Audio.Play(cue);
            }
            // The conversation adapter already reads unvoiced panel text when it focuses the line.
            if (Spoken(category.Value) && (category.Value != Category.NpcUnvoiced || _incomingNpc != NpcPresentation.UnvoicedPanel))
                ScreenReader.Say(text);
        });

        private static string PlayerMessageCue(ChatUIEntry entry, Category category)
        {
            if (string.IsNullOrWhiteSpace(entry.fromPlayerId) || entry.fromPlayerId == "FROM_NPC") return null;
            return category == Category.Local ? "ChatLocal" : category == Category.Party ? "ChatParty" : null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
