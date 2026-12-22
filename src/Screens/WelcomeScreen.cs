using BepInEx.Configuration;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.Tutorials;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    internal static class WelcomeScreen
    {
        private static ConfigEntry<bool> _acknowledged;

        internal static void Initialize(ConfigFile config) => _acknowledged = config.Bind("Tutorial progress",
            "WelcomeAcknowledged", false, "Whether the Inkbound Access welcome dialog has been dismissed.");

        internal static void Track(MainMenuScreenVisual visual, Widget menu)
        {
            if (_acknowledged == null || _acknowledged.Value) return;
            var manager = UIManager.Instance;
            menu.Listen(manager.OnFocusChanged, e =>
            {
                if (e.FocusedWidget?.Root == menu) ScreenLifecycle.Schedule(ShowWhenReady);
            });

            void ShowWhenReady()
            {
                if (_acknowledged.Value || manager.ActiveRoot != menu || menu.Manager != manager || menu.IsHidden()) return;
                var rows = TutorialDialogContent.Create(TutorialCatalog.Welcome, TutorialText.Rows(TutorialCatalog.Welcome));
                if (rows.Length == 0) return;
                Dialog dialog = null;
                void Dismiss()
                {
                    if (manager.ActiveRoot != dialog || menu.Manager != manager || menu.IsHidden()) return;
                    _acknowledged.Value = true;
                    dialog.RemoveFromParent(destroy: true);
                }

                var button = new Button("welcome:continue", Dismiss) { Label = Loc.T("tutorial.continue") };
                dialog = Dialog.Make(TutorialCatalog.Welcome, TutorialText.Title(TutorialCatalog.Welcome), rows, new[] { button });
                dialog.SetActionShortcuts(Key.C);
                dialog.Layer = menu.GetLayer() + 1;
                dialog.Hidden = new Dynamic<bool>(() => menu.Manager != manager || menu.IsHidden());
                dialog.OnCancel.Subscribe(e =>
                {
                    if (e.When != EventWhen.Before) return;
                    e.Prevent();
                    Dismiss();
                });
                menu.Own(() => dialog.RemoveFromParent(destroy: true));
                ScreenLifecycle.Track(visual, dialog);
                manager.Add(dialog, focusTarget: rows[0]);
            }
        }
    }
}
