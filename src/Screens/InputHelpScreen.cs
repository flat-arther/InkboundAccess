using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    // Ctrl+H lists every input binding that works now. Shift+F1 reads the focused control's.
    internal static class InputHelpScreen
    {
        private static Tree _root;
        private static Widget _owner;

        internal static void Initialize()
        {
            var manager = UIManager.Instance;
            manager.BindGesture(new InputBinding
            {
                Id = "InputHelp.List", Key = Key.H, Ctrl = true, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "inputhelp.open", Action = e => { e.Prevent(); Toggle(); },
            });
            manager.BindGesture(new InputBinding
            {
                Id = "InputHelp.Focus", Key = Key.F1, Shift = true, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "inputhelp.read_focus", Action = e => { e.Prevent(); ScreenReader.Say(FocusHelp(manager)); },
            });
            manager.OnQueueChanged.Subscribe(e => { if (_root != null) ScreenLifecycle.Schedule(CloseOrphan); });
        }

        private static void CloseOrphan()
        {
            if (_owner != null && _owner.Manager == null) Close();
        }

        private static void Toggle()
        {
            var manager = UIManager.Instance;
            if (_root != null && manager.ActiveRoot == _root) { Close(); return; }
            Show();
        }

        internal static void Show()
        {
            var manager = UIManager.Instance;
            if (_root != null && manager.ActiveRoot == _root) { manager.Refocus(); return; }
            // The list describes one moment, so a covered list is replaced.
            manager.Batch(() => { Close(); Open(manager); });
        }

        private static void Open(UIManager manager)
        {
            var focus = manager.FocusedWidget;
            string label = focus?.GetLabel();
            var view = GameViewOf(focus);
            var sections = Sections(InputHelp.Collect(manager), focus);
            _owner = manager.ActiveRoot;
            _root = new Tree("inputhelp");
            HelpOverlay.Configure(manager, _root, "inputhelp.title");
            for (int i = 0; i < sections.Count; i++)
            {
                var section = _root.Add(new TreeItem("inputhelp:" + i) { Label = sections[i].Title });
                foreach (var entry in sections[i].Entries)
                {
                    var row = section.Add(new TreeItem(section.Id + ":" + section.Children.Count) { Label = Describe(entry) });
                    row.DescribeActivation("inputhelp.run");
                    row.OnActivation.Subscribe(e =>
                    {
                        if (e.When == EventWhen.After) Run(manager, entry, focus, label, view);
                    });
                }
            }
            if (sections.Count == 0) _root.Add(new TreeItem("inputhelp:none") { Label = Loc.T("no_bindings") });
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "inputhelp.close", Action = e => { e.Prevent(); Close(); } });
            var first = (TreeItem)_root.Children[0];
            first.Expand(silent: true);
            manager.Add(_root, focusTarget: first);
        }

        private static void Run(UIManager manager, InputHelpEntry entry, Widget focus, string label, GameView view)
        {
            // Closing returns to the original control, so its own confirmations and checks apply.
            Close();
            // The scanner and cursor controls return to their game view, which handles their keys.
            bool same = entry.IsGesture || (view != null ? GameViewOf(manager.FocusedWidget) == view
                : focus != null && manager.FocusedWidget == focus && focus.GetLabel() == label);
            try
            {
                if (!same || !InputHelp.Run(manager, entry.Owner, entry.ActionId))
                    ScreenReader.Say(Loc.T("inputhelp.unavailable"));
            }
            catch (Exception e) { Plugin.Log.LogError($"[inputhelp:{entry.ActionId}] {e}"); }
        }

        private static void Close()
        {
            if (_root == null) return;
            var root = _root;
            _root = null; _owner = null;
            if (root.Manager != null) root.Manager.Remove(root.Id, destroy: true);
        }

        internal static string Describe(InputHelpEntry entry)
        {
            string keys = null;
            foreach (var binding in entry.Bindings)
            {
                string chord = UIManager.ChordText(binding);
                keys = keys == null ? chord : Loc.T("inputhelp.keys", new { first = keys, second = chord });
            }
            return Loc.T("binding_help", new { keys, action = entry.Text });
        }

        internal static string FocusHelp(UIManager manager)
        {
            var lines = FocusEntries(InputHelp.Collect(manager), manager.FocusedWidget)
                .Select(e => Message.Raw(Describe(e))).ToArray();
            return lines.Length == 0 ? Loc.T("no_bindings") : Message.Join("\n", lines).Resolve();
        }

        private static List<InputHelpEntry> FocusEntries(List<InputHelpEntry> entries, Widget focus)
        {
            var view = GameViewOf(focus);
            if (view != null)
                return entries.Where(e => IsGameplay(e, focus) && e.Owner != view.Parent)
                    .OrderBy(e => Array.IndexOf(GameplayGroups, GameplayGroup(e.ActionId))).ToList();
            var parents = entries.Where(e => !e.IsGlobal && e.Owner != focus && e.Owner != GameViewScreen.Root).ToList();
            // Everything on the control itself, then what its parents do beyond basic navigation.
            var found = entries.Where(e => focus != null && e.Owner == focus)
                .Concat(parents.Where(e => e.Group == null && !e.IsPlainEscape)).ToList();
            // Plain rows have no keys of their own. Their list, tree or panel handles them.
            return found.Count > 0 ? found : parents.Where(e => e.Owner == parents[0].Owner).ToList();
        }

        internal static List<(string Title, List<InputHelpEntry> Entries)> Sections(List<InputHelpEntry> entries, Widget focus)
        {
            var sections = new List<(string Title, List<InputHelpEntry> Entries)>();
            void Add(string title, IEnumerable<InputHelpEntry> entries)
            {
                var list = entries.ToList();
                if (list.Count == 0) return;
                if (sections.Count > 0 && sections[sections.Count - 1].Title == title) sections[sections.Count - 1].Entries.AddRange(list);
                else sections.Add((title, list));
            }
            bool Grouped(InputHelpEntry s) => s.Group == InputBindingGroups.Navigation || s.Group == InputBindingGroups.Editing;

            var gameplay = entries.Where(s => IsGameplay(s, focus) && !Grouped(s)).ToList();
            foreach (string group in GameplayGroups)
                Add(Loc.T("inputhelp.group." + group), gameplay.Where(s => GameplayGroup(s.ActionId) == group));
            foreach (var owner in entries.Where(s => !s.IsGlobal && !Grouped(s) && !gameplay.Contains(s)).GroupBy(s => s.Owner))
                Add(Title(owner.Key as Widget), owner);
            Add(Loc.T("inputhelp.everywhere"), entries.Where(s => s.IsGlobal && !Grouped(s)));
            Add(Loc.T("inputhelp.editing"), entries.Where(s => s.Group == InputBindingGroups.Editing));
            Add(Loc.T("inputhelp.navigation"), entries.Where(s => s.Group == InputBindingGroups.Navigation));
            return sections;
        }

        /// <summary>The control's name, or its nearest named parent's.</summary>
        private static string Title(Widget widget)
        {
            for (; widget != null; widget = widget.Parent)
            {
                string label = widget.GetLabel().Split('\n')[0].Trim();
                if (label.Length > 0) return label;
            }
            return Loc.T("inputhelp.screen");
        }

        // With the game view focused, its keys are grouped by what they do.
        private static bool IsGameplay(InputHelpEntry entry, Widget focus)
        {
            var view = GameViewOf(focus);
            if (view == null || !(entry.Owner is Widget owner)) return false;
            for (var widget = focus; widget != view; widget = widget.Parent)
                if (widget == owner) return true;
            return owner == view || owner == view.Parent;
        }

        /// <summary>The scanner and navigation cursor focus their own controls inside the game view.</summary>
        private static GameView GameViewOf(Widget focus)
        {
            for (; focus != null; focus = focus.Parent)
                if (focus is GameView view) return view;
            return null;
        }

        internal static readonly string[] GameplayGroups =
            { "movement", "cursor", "scanner", "combat", "readouts", "screens", "pings", "sounds", "other" };

        internal static string GameplayGroup(string id)
        {
            switch (id)
            {
                case "ReadMovementAnchor": case "ReturnMovementAnchor": case "CursorMove": return "movement";
                case "ListenerToggle": return "cursor";
                case "CastFromHere": case "WorldConfirm": case "WorldCancel": case "WorldEndTurn": case "BindingReadPreview":
                case "BindingReadDetailedPreview": case "IncomingSummary": case "IncomingDetails": return "combat";
                case "HazardAudioToggle": case "WallTonesToggle": return "sounds";
            }
            bool Starts(string prefix) => id.StartsWith(prefix, StringComparison.Ordinal);
            return Starts("Move") ? "movement" : Starts("Cursor") ? "cursor" : Starts("Scanner") ? "scanner"
                : Starts("AimAbility") || Starts("UseConsumable") ? "combat" : Starts("Read") ? "readouts"
                : Starts("Open") || Starts("QuickNav.") ? "screens" : Starts("Ping") ? "pings" : "other";
        }
    }
}
