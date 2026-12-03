using System;
using System.Collections.Generic;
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
    // F11 or the Help button in Mod Settings. Reading a tutorial here doesn't mark it as read.
    internal static class HelpScreen
    {
        private static readonly string[] FixedKeys = { "Help.Open", "InputHelp.List", "InputHelp.Focus" };
        private static Panel _root;
        private static Widget _owner;
        private static string _lastTopicId;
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
            BuildTopics(_root);
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "help.close", Action = e => { e.Prevent(); Close(); } });
            var lastTopic = _lastTopicId == null ? null : _root.Find(widget => widget.Id == _lastTopicId);
            for (var ancestor = lastTopic?.Parent; ancestor is TreeItem branch; ancestor = branch.Parent)
                branch.Expand(silent: true);
            manager.Add(_root, focusTarget: lastTopic);
        }

        private static void BuildTopics(Panel root)
        {
            var topics = root.Add(new Tree("help:tree"));
            var body = root.Add(new EditBox("help:body") { ReadOnly = true, AlwaysEdit = true });
            var previews = root.Add(new ListWidget("help:previews")
            {
                Label = Loc.T("help.previews"), ConsumeNavigationAtBoundary = true,
            });
            previews.Hidden = new Dynamic<bool>(() => previews.Children.Count == 0);
            body.Description = new Dynamic<string>(() => previews.IsLocallyHidden() ? "" : Loc.T("help.preview_hint"));
            TreeItem selected = null;
            body.Hidden = new Dynamic<bool>(() => selected == null);

            void AddTopic(TreeItem parent, string key, string title, Func<IEnumerable<TutorialRow>> content)
            {
                var topic = parent.Add(new TreeItem("help:" + key) { Label = title });
                topic.OnFocus.Subscribe(e =>
                {
                    if (e.When != EventWhen.Before || e.Direction != FocusDirection.Enter || selected == topic) return;
                    var rows = content().ToArray();
                    if (selected != null) SoundPreview.Stop();
                    selected = topic;
                    _lastTopicId = topic.Id;
                    body.Label = title;
                    body.SetText(Message.Join("\n", rows.Where(row => row.Tones == null)
                        .Select(row => Message.Raw(row.Label)).ToArray()).Resolve());
                    previews.ReplaceChildren(rows.Where(row => row.Tones != null).Select(row =>
                        new Button(topic.Id + ":sound:" + row.SoundId, () =>
                        {
                            if (root.Manager?.ActiveRoot == root) row.Play();
                        }) { Label = row.Label, Description = row.Description ?? TutorialRow.PreviewTooltip }));
                });
                topic.Bind(new InputBinding
                {
                    Id = "Activate", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false,
                    Description = "help.read_topic", Action = e => { e.Prevent(); root.Manager.SetFocus(body); },
                });
            }

            foreach (var category in HelpGuide.Categories)
            {
                var branch = topics.Add(new TreeItem("help:category:" + category.Id) { Label = Loc.T("help.category." + category.Id) });
                foreach (string id in category.Topics)
                    AddTopic(branch, "guide:" + id, Loc.T("help.guide.title." + id), () => HelpGuide.Rows(id));
            }
            var tutorials = topics.Add(new TreeItem("help:tutorials") { Label = Loc.T("help.tutorials") });
            AddTopic(tutorials, "tutorial:" + TutorialCatalog.Welcome, TutorialText.Title(TutorialCatalog.Welcome), () => TutorialText.Rows(TutorialCatalog.Welcome));
            foreach (var entry in TutorialCatalog.HelpGroups)
            {
                var group = tutorials.Add(new TreeItem("help:" + entry.Key) { Label = Loc.T("help.group." + entry.Key) });
                foreach (string id in entry.Value)
                    AddTopic(group, "tutorial:" + id, TutorialText.Title(id), () => TutorialText.Rows(id));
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
