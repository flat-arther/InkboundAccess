using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Localization;
using NodeUI.Widgets;

namespace InkboundAccess.Screens
{
    internal enum ChatOutput { Disabled, HistoryOnly, HistoryAndSpeech }

    internal static partial class ChatScreen
    {
        private static readonly Dictionary<Category, ConfigEntry<ChatOutput>> Outputs = new Dictionary<Category, ConfigEntry<ChatOutput>>();
        private static readonly HashSet<Category> HiddenCategories = new HashSet<Category>();
        internal static IEnumerable<ConfigEntry<ChatOutput>> OutputSettings => Outputs.Values;
        internal static ConfigEntry<float> LocalSoundVolume, PartySoundVolume;

        internal static void InitializeSettings(ConfigFile config)
        {
            LocalSoundVolume = config.Bind("Chat audio", "ChatLocalVolume", 1f,
                new ConfigDescription("Local player-message cue volume, including your own messages. Zero mutes the cue.",
                    new AcceptableValueRange<float>(0, 1)));
            PartySoundVolume = config.Bind("Chat audio", "ChatPartyVolume", 1f,
                new ConfigDescription("Party player-message cue volume, including your own messages. Zero mutes the cue.",
                    new AcceptableValueRange<float>(0, 1)));
            foreach (Category category in Enum.GetValues(typeof(Category)))
            {
                var setting = config.Bind("Chat announcements", category.ToString(), DefaultOutput(category),
                    "Disable this category, keep it in history only, or keep it in history and speak incoming messages.");
                Outputs[category] = setting;
                setting.SettingChanged += (s, e) => { _dirty = true; ScreenLifecycle.Schedule(Tick); };
            }
            _dirty = true; ScreenLifecycle.Schedule(Tick);
        }

        private static ChatOutput DefaultOutput(Category category) => category == Category.Npc
            ? ChatOutput.HistoryOnly : ChatOutput.HistoryAndSpeech;
        private static ChatOutput Delivery(Category category) => Outputs.TryGetValue(category, out var setting)
            ? setting.Value : DefaultOutput(category);
        private static bool Visible(Category category) => Delivery(category) != ChatOutput.Disabled && !HiddenCategories.Contains(category);
        private static bool Spoken(Category category) => Delivery(category) == ChatOutput.HistoryAndSpeech;

        internal static Dropdown CreateOutputControl(string id, ConfigEntry<ChatOutput> setting)
        {
            var category = (Category)Enum.Parse(typeof(Category), setting.Definition.Key);
            var dropdown = new Dropdown(id, Enum.GetValues(typeof(ChatOutput)).Cast<ChatOutput>().Select(mode => new DropdownOption {
                Id = mode.ToString(), Value = mode, Label = new Dynamic<string>(() => Loc.T("chat.output." + mode)),
                Description = new Dynamic<string>(() => Loc.T("chat.output_help." + mode)),
            })) {
                Label = new Dynamic<string>(() => OutputLabel(category)),
                Value = new Dynamic<string>(() => Loc.T("chat.output." + setting.Value)),
                ValueSetter = value => setting.Value = (ChatOutput)value,
            };
            dropdown.SetValue(setting.Value, silent: true);
            dropdown.Listen(dropdown.OnOpened, e => {
                if (e.When == EventWhen.Before) dropdown.SetValue(setting.Value, silent: true);
            });
            return dropdown;
        }

        private static string OutputLabel(Category category)
        {
            switch (category)
            {
                case Category.Local: return GameText.UI("UI_ChatScreen_CheckboxLobby");
                case Category.Party: return GameText.UI("UI_ChatScreen_CheckboxParty");
                case Category.Npc: return Loc.T("chat.output.voiced_npc");
                case Category.NpcUnvoiced: return Loc.T("chat.output.unvoiced_npc");
                case Category.Pings: return GameText.UI("UI_ChatScreen_CheckboxPings");
                case Category.Emotes: return GameText.UI("UI_MenuBar_EmoteTitle");
                default: return GameText.UI("UI_ChatScreen_SystemHeader");
            }
        }
    }
}
