using System;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>The appearance screen's name editor. Requests and errors remain owned by the game.</summary>
    [HarmonyPatch]
    internal static class NameChangeScreen
    {
        private static NameChangeScreenVisual _visual;
        private static Dialog _root;
        private static EditBox _name;
        private static bool Usable => _visual != null && _visual.IsVisible() && _visual.IsInteractable();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[NameChange] {e}"); }
        }

        private static void Close() { if (Usable) GameButtons.Click(_visual.xButton); }

        private static void Submit()
        {
            if (!Usable) return;
            if (_name.IsEditing && !_name.Commit()) return;
            _visual.inputFieldContainer.Text = _name.Text;
            _visual.OnCharacterNameChanged(_name.Text);
            GameButtons.Click(_visual.confirmButton);
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(true);
            _root = null; _visual = null; _name = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.NameChangeScreen), nameof(ShinyShoe.NameChangeScreen.OnRegisterVisual))]
        internal static void Register(NameChangeScreenVisual visual) => Guard(() =>
        {
            Teardown();
            if (UIManager.Instance == null) return;
            _visual = visual;
            _name = new EditBox("appearance:name-dialog:edit")
            {
                // The shipped field has no titleLocEvent; its native screen caption names the action.
                Label = new Dynamic<string>(() => GameText.UI("UI_NameChange_ChangeName")), Multiline = false,
                AlwaysEdit = true,
                EnterToCommit = false,
                MaxCharacters = visual.inputFieldContainer.inputField.InputField.characterLimit > 0
                    ? (int?)visual.inputFieldContainer.inputField.InputField.characterLimit : null,
                Description = new Dynamic<string>(() => Loc.T("appearance.name_help", new { action = GameText.Label(visual.confirmButton) })),
            };
            _name.SetFocusSound(() => Guard(() => { if (Usable) visual.inputFieldContainer.Button.PlayHoverAudio(); }));
            _name.OnInput.Subscribe(e => Guard(() =>
            {
                if (Usable && e.Phase == Input.InputPhase.Press && !e.IsRepeat && ((e.Key == Key.Enter && !_name.IsEditing) || (e.Key == Key.Escape && _name.IsEditing)))
                    visual.inputFieldContainer.Button.PlaySelectAudio();
            }));
            _name.OnValueChange.Subscribe(e => Guard(() =>
            {
                if (Usable && e.When == EventWhen.Before) visual.inputFieldContainer.Button.PlaySelectAudio();
            }));
            var confirm = new Button("appearance:name-dialog:confirm", () => Guard(Submit))
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.confirmButton)),
            }.Mirror(visual.confirmButton);
            var close = new Button("appearance:name-dialog:close", () => Guard(Close))
            {
                Label = new Dynamic<string>(() => GameText.DialogOption("Close")),
            }.Mirror(visual.xButton);
            _root = Dialog.Make("appearance:name-dialog", new Dynamic<string>(() => GameText.UI("UI_NameChange_ChangeName")), new Widget[] { _name }, new[] { confirm, close });
            _name.QuickNav(Key.N);
            _root.SetActionShortcuts(Key.C, Key.X);
            _root.Layer = 75;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            _root.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) { e.Prevent(); Guard(Close); } });
            ScreenLifecycle.Track(visual, _root);
            UIManager.Instance.Add(_root);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(NameChangeScreenVisual), nameof(NameChangeScreenVisual.SetVisible))]
        private static void Visible(NameChangeScreenVisual __instance, bool visible) => Guard(() =>
        {
            if (__instance != _visual) return;
            if (visible) _name?.SetText("");
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() => { if (__instance == _visual) Teardown(); });
    }
}
