using System;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

namespace InkboundAccess.Screens
{
    internal static class EventOutputControls
    {
        internal static Dropdown Create(string id, ConfigEntry<EventOutput> setting, Dynamic<string> label)
        {
            var options = Enum.GetValues(typeof(EventOutput)).Cast<EventOutput>().Select(mode => new DropdownOption {
                Id = mode.ToString(), Value = mode, Label = new Dynamic<string>(() => Loc.T("log.output." + mode)),
                Description = new Dynamic<string>(() => Loc.T("log.output_help." + mode)) });
            var dropdown = new Dropdown(id, options) {
                Label = label,
                Description = new Dynamic<string>(() => Loc.T("modsettings.help.event." + setting.Definition.Key)),
                Value = new Dynamic<string>(() => Loc.T("log.output." + setting.Value)),
                ValueSetter = value => setting.Value = (EventOutput)value,
            };
            dropdown.SetValue(setting.Value, silent: true);
            dropdown.Listen(dropdown.OnOpened, e => {
                if (e.When == EventWhen.Before) dropdown.SetValue(setting.Value, silent: true);
            });
            return dropdown;
        }
    }
}
