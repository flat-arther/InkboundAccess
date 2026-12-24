using System;
using System.Collections.Generic;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.UI.Widgets
{
    /// <summary>Widgets a dialog's default action (Enter) can trigger.</summary>
    public interface IActivatable
    {
        bool Activate(InputEvent input = null);
    }

    /// <summary>Plain spoken text. The description is folded into the label.</summary>
    public class StaticText : Widget
    {
        public StaticText(string id = null) : base(id)
        {
            Role = "text";
            Speech.Role = false;
        }

        public override string GetLabel()
        {
            var label = base.GetLabel();
            var description = base.GetDescription();
            if (description == "" || description == label) return label;
            if (label == "") return description;
            return label + "\n" + description;
        }

        public override string GetDescription() => "";
    }

    /// <summary>Activates on initial Enter or Space press. Before can be prevented; After fires at the end of the next frame.</summary>
    public class Button : Widget, IActivatable
    {
        public Button(string id = null, Action activated = null) : base(id)
        {
            Role = "button";
            BindActivation(Key.Enter);
            BindActivation(Key.Space);
            if (activated != null) OnActivation.Subscribe(e => { if (e.When == EventWhen.After) activated(); });
        }

        private void BindActivation(Key key) => Bind(new InputBinding
        {
            Id = "Activate:" + key, Key = key, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
            Action = e => { e.Prevent(); Activate(e); },
        });

        protected override string QuickNavHelp => "input.activate_button";
        protected override bool CanQuickNav(bool exact) => IsEnabled();

        protected override bool PerformQuickNav(InputEvent input, bool exact)
        {
            var label = GetLabel().Split('\n')[0];
            if (!Activate(input)) return false;
            InkboundAccess.Speech.ScreenReader.Say(Loc.T("input.button_pressed", new { label }));
            return true;
        }

        public virtual bool Activate(InputEvent input = null) => ActivateWidget(this, input);

        /// <summary>Shared activation: Before (preventable), then a deferred After.</summary>
        internal static bool ActivateWidget(Widget widget, InputEvent input)
        {
            if (widget.IsHidden() || !widget.IsEnabled())
            {
                if (ModLog.Tracing) ModLog.Trace($"[ui] Activation blocked for hidden or disabled {widget.Id}");
                return false;
            }
            var e = widget.EmitEvent(widget.OnActivation, new ActionEvent { When = EventWhen.Before, Input = input });
            if (e.Prevented || widget.Destroyed)
            {
                if (ModLog.Tracing) ModLog.Trace($"[ui] Activation cancelled for {widget.Id}, destroyed={widget.Destroyed}");
                return false;
            }
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[ui] Activate {widget.Id}");
            widget.Complete(widget.OnActivation, new ActionEvent { When = EventWhen.After, Input = input });
            return true;
        }
    }

    /// <summary>Menu entry: activates on Enter only and doesn't speak its role.</summary>
    public class MenuItem : Button
    {
        public MenuItem(string id = null, Action activated = null) : base(id, activated)
        {
            Role = "menu_item";
            Unbind("Activate:" + Key.Space);
            Speech.Role = false;
        }
    }

    public class Tab : Widget
    {
        public Tab(string id = null) : base(id)
        {
            Role = "tab";
        }
    }

    /// <summary>The in-game view. Game action bindings (<see cref="ModInput.RegisterGameAction"/>) apply only here.</summary>
    public class GameView : Widget
    {
        public GameView(string id = null) : base(id)
        {
            Role = "silent";
            Label = new Dynamic<string>(() => Loc.T("game_view"));
        }

        public override IReadOnlyList<InputBinding> GetBindings()
        {
            var bindings = new List<InputBinding>(base.GetBindings());
            bindings.AddRange(ModInput.GetGameBindings());
            return bindings;
        }
    }
}
