using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.UI
{
    /// <summary>One action that works now, with every key that runs it.</summary>
    internal sealed class InputHelpEntry
    {
        /// <summary>The scope that handles the keys. Null for gestures, which work everywhere.</summary>
        internal InputScope Owner;
        internal string ActionId;
        internal readonly List<InputBinding> Bindings = new List<InputBinding>();

        internal string Group => Bindings[0].Group;
        internal bool IsGesture => Owner == null;
        internal bool IsGlobal => Owner == null || Owner is UIManager;

        internal string Text
        {
            get
            {
                var binding = Bindings[0];
                string text = binding.HelpText?.Invoke() ?? binding.Description;
                return Loc.Has(text) ? Loc.T(text) : text;
            }
        }

        /// <summary>Escape doing what players expect, so focus help leaves it out for parents.</summary>
        internal bool IsPlainEscape => !Bindings.Any(b => b.Unusual) && Bindings.Any(b =>
            b.Key == Key.Escape && !b.Shift && !b.Ctrl && !b.Alt && !b.Gui);
    }

    /// <summary>
    /// Finds the input bindings that would work if pressed now, in the order <see cref="UIManager.Dispatch"/> offers
    /// keys. Nothing is run, and no game state is changed.
    /// </summary>
    internal static class InputHelp
    {
        internal static List<InputHelpEntry> Collect(UIManager manager)
        {
            var found = new List<InputHelpEntry>();
            var focus = manager.FocusedWidget;
            // A control capturing a new key receives every key itself.
            if (focus is IKeyCapture) return found;
            var claimed = new HashSet<(Key, bool, bool, bool, bool)>();
            var passed = new List<InputScope>();

            void Offer(InputScope owner, IEnumerable<InputBinding> bindings)
            {
                foreach (var binding in bindings.ToArray())
                {
                    if (binding.Description == null && binding.HelpText == null) continue;
                    try { Check(owner, binding); }
                    catch (Exception e) { Plugin.Log.LogError($"[inputhelp:{binding.Id}] {e}"); }
                }
            }

            void Check(InputScope owner, InputBinding binding)
            {
                var key = binding.Key == Key.NumpadEnter ? Key.Enter : binding.Key;
                var chord = (key, binding.Shift, binding.Ctrl, binding.Alt, binding.Gui);
                if (claimed.Contains(chord)) return;
                var test = new InputEvent
                {
                    Key = key, Shift = binding.Shift, Ctrl = binding.Ctrl, Alt = binding.Alt, Gui = binding.Gui,
                    Phase = binding.Phase == InputPhase.Release ? InputPhase.Release : InputPhase.Press,
                    Target = focus, CurrentTarget = owner as Widget,
                };
                if (passed.Any(scope => scope.ClaimsInput(test))) return;
                if (binding.When != null && !binding.When(test)) return;
                if (owner != null && !owner.IsEnabled() && !binding.AllowDisabled) { claimed.Add(chord); return; }
                if (binding.Available != null && !binding.Available())
                {
                    if (!binding.PassThrough) claimed.Add(chord);
                    return;
                }
                claimed.Add(chord);
                string id = binding.Id.Split(':')[0];
                var entry = found.Find(s => s.Owner == owner && s.ActionId == id);
                if (entry == null) found.Add(entry = new InputHelpEntry { Owner = owner, ActionId = id });
                entry.Bindings.Add(binding);
            }

            Offer(null, manager.Gestures);
            // An active search takes these keys before the focused control.
            if (manager.TypeToFind.HasQuery)
                Offer(manager, manager.GetBindings().Where(b => !b.Shift && !b.Ctrl && !b.Alt && !b.Gui
                    && (b.Key == Key.Escape || (b.Key == Key.Backspace && !(focus is EditBox editor && editor.IsEditing)))));
            for (var widget = focus; widget != null; widget = widget.Parent)
            {
                passed.Add(widget);
                Offer(widget, widget.GetBindings());
                if (widget.TrapInput) return found;
            }
            Offer(manager, manager.GetBindings());
            return found;
        }

        /// <summary>Runs a listed input binding once if it still works, without silencing speech a second time.</summary>
        internal static bool Run(UIManager manager, InputScope owner, string actionId)
        {
            var binding = Collect(manager).Find(s => s.Owner == owner && s.ActionId == actionId)?.Bindings[0];
            if (binding == null) return false;
            void Send(InputPhase phase) => binding.Action(new InputEvent
            {
                Key = binding.Key, Shift = binding.Shift, Ctrl = binding.Ctrl, Alt = binding.Alt, Gui = binding.Gui,
                Phase = phase, IsTap = true, Target = manager.FocusedWidget, CurrentTarget = owner as Widget,
            });
            // Keys that act on both phases get a whole tap, so nothing is left held.
            Send(binding.Phase == InputPhase.Release ? InputPhase.Release : InputPhase.Press);
            if (binding.Phase == InputPhase.Change) Send(InputPhase.Release);
            return true;
        }
    }
}
