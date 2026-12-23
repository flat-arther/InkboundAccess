using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    internal static class ModMenuScreen
    {
        internal static void Initialize()
        {
            var manager = UIManager.Instance;
            manager.BindGesture(new InputBinding
            {
                Id = "ModMenu.Open", Key = Key.M, Ctrl = true, Phase = InputPhase.Press,
                Description = "modmenu.open", AllowRepeat = false,
                Action = e => { e.Prevent(); Open(manager); },
            });
        }

        private static void Open(UIManager manager)
        {
            if (manager.Get("modmenu") != null) return;
            var owner = HelpOverlay.Owner(manager);
            var menu = new ListWidget("modmenu")
            {
                Label = new Dynamic<string>(() => Loc.T("modmenu.title", new { name = Plugin.Name, version = Plugin.Version })),
                TrapInput = true, PreservesPreviousFocus = true, ConsumeNavigationAtBoundary = true,
                Layer = manager.GetQueue().Select(w => w.GetLayer()).DefaultIfEmpty(0).Max() + 1,
            };
            void Add(string id, string label, System.Action action) =>
                menu.Add(new Button("modmenu:" + id, action) { Label = new Dynamic<string>(() => Loc.T(label)) });
            Add("settings", "modmenu.settings", ModSettingsScreen.Open);
            Add("help", "help.title", HelpScreen.Open);
            Add("glossary", "modsettings.glossary", ModSettingsScreen.OpenGlossary);
            Add("bindings", "inputhelp.title", () =>
            {
                // Restore the original input context before collecting its available commands.
                manager.Remove(menu.Id, destroy: true, announce: false);
                InputHelpScreen.Show();
            });
            if (manager.Get("thanks") == null)
                Add("thanks", "thanks.view", new ThanksScreen(menu).Open);
            Add("discord", "main_menu.discord", () => ExternalLinks.OpenBrowser(ExternalLinks.Discord));
            Add("patreon", "thanks.patreon", () => ExternalLinks.OpenBrowser(ExternalLinks.Patreon));
            menu.Bind(new InputBinding
            {
                Id = "Close", Key = Key.Escape, AllowRepeat = false, Description = "modmenu.close",
                Action = e => { e.Prevent(); manager.Remove(menu.Id, destroy: true); },
            });
            menu.Listen(manager.OnQueueChanged, e =>
            {
                if (owner == null || owner.Manager == manager) return;
                ScreenLifecycle.Schedule(() =>
                {
                    if (menu.Manager != manager || owner.Manager == manager) return;
                    manager.Batch(() =>
                    {
                        ModSettingsScreen.CloseGlossary();
                        manager.Remove(menu.Id, destroy: true);
                    });
                });
            });
            manager.Add(menu);
        }
    }
}
