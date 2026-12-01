using System.Linq;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.Tutorials;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    // F11 or the Help button in Mod Settings. Every tutorial is listed, and reading one here doesn't
    // mark it as read. Documentation can be added beside Tutorials.
    internal static class HelpScreen
    {
        private static readonly string[] FixedKeys = { "Help.Open", "InputHelp.List", "InputHelp.Focus" };
        private static Panel _root;
        private static Widget _owner;
        private static bool _conflictsChecked;

        internal static void Initialize()
        {
            var manager = UIManager.Instance;
            manager.BindGesture(new InputBinding
            {
                Id = "Help.Open", Key = Key.F11, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "help.open",
                Action = e => { e.Prevent(); if (_root != null && manager.ActiveRoot == _root) Close(); else Open(); },
            });
            InputHelpScreen.Initialize();
            manager.OnQueueChanged.Subscribe(e => { if (_root != null) ScreenLifecycle.Schedule(CloseOrphan); });
            manager.OnFocusChanged.Subscribe(e =>
            {
                if (_conflictsChecked || e.FocusedWidget == null) return;
                _conflictsChecked = true;
                ScreenLifecycle.Schedule(ReportConflicts);
            });
        }

        internal static void Open()
        {
            var manager = UIManager.Instance;
            if (_root != null) { HelpOverlay.BringToFront(manager, _root); return; }
            _owner = HelpOverlay.Owner(manager);
            _root = HelpOverlay.Create(manager, "help", "help.title");
            var tree = _root.Add(new Tree("help:tree"));
            var tutorials = new TreeItem("help:tutorials") { Label = Loc.T("help.tutorials") };
            AddTutorial(tutorials, TutorialCatalog.Welcome);
            foreach (var entry in TutorialCatalog.HelpGroups)
            {
                var group = tutorials.Add(new TreeItem("help:" + entry.Key) { Label = Loc.T("help.group." + entry.Key) });
                foreach (string id in entry.Value) AddTutorial(group, id);
            }
            tutorials.Expand(silent: true);
            tree.Add(tutorials);
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "help.close", Action = e => { e.Prevent(); Close(); } });
            manager.Add(_root, focusTarget: tutorials);
        }

        private static void AddTutorial(TreeItem parent, string id)
        {
            var tutorial = parent.Add(new TreeItem("help:tutorial:" + id) { Label = TutorialText.Title(id), SpeakItemCount = false });
            foreach (var row in TutorialText.Rows(id))
            {
                var item = tutorial.Add(new TreeItem(tutorial.Id + ":" + tutorial.Children.Count) { Label = row.Label });
                if (row.Tones == null) continue;
                item.Role = "button";
                item.Description = TutorialRow.PreviewTooltip;
                item.Speech.Role = true;
                item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) row.Play(); });
            }
        }

        private static void CloseOrphan()
        {
            if (_owner != null && _owner.Manager == null) Close();
        }

        private static void Close()
        {
            if (_root == null) return;
            var root = _root;
            _root = null; _owner = null;
            if (root.Manager != null) root.Manager.Remove(root.Id, destroy: true);
        }

        // Help keys can't be assigned to actions now, but earlier settings may still use them.
        private static void ReportConflicts()
        {
            string text = Conflicts(UIManager.Instance);
            if (!string.IsNullOrEmpty(text)) ScreenReader.Say(text);
        }

        internal static string Conflicts(UIManager manager) => Message.Join("\n",
            (from gesture in manager.Gestures
             where FixedKeys.Contains(gesture.Id)
             from action in ModInput.GetGameBindings()
             where action.Key == gesture.Key && action.Shift == gesture.Shift && action.Ctrl == gesture.Ctrl
                && action.Alt == gesture.Alt && action.Gui == gesture.Gui
             select Message.Raw(Loc.T("help.key_conflict", new
             {
                 key = ModSettingsScreen.ChordText(gesture), help = Loc.T(gesture.Description), action = Loc.T(action.Description),
             }))).ToArray()).Resolve();
    }
}
