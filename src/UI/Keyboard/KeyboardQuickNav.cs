#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    internal sealed partial class KeyboardScope
    {
        private bool observing;
        private Widget Widget => (Widget)owner;
        private InputBinding _quickNav;
        private Widget _quickNavScope;

        /// <summary>Register an Alt shortcut after parenting. Prevent the Before event to replace the default action.</summary>
        public void QuickNav(Key key, Widget scope = null, bool exact = false, Func<string> label = null)
        {
            CheckAlive();
            scope = scope ?? Widget.Parent;
            if (scope == null || !Widget.IsDescendantOf(scope))
                throw new ArgumentException("Quick Nav requires an ancestor scope.", nameof(scope));
            if (key == Key.None) throw new ArgumentException(nameof(key));
            ClearQuickNav();
            if (!observing)
            {
                observing = true;
                Widget.OnMounted.Subscribe(_ => BindQuickNav());
                Widget.OnUnmounted.Subscribe(_ => UnbindQuickNav());
            }
            bool Visible() => Widget.Manager != null && Widget.Manager.ActiveRoot == Widget.Root && !Widget.IsHidden();
            bool Available() => Visible() && Widget.CanInvokeShortcut(exact);
            _quickNavScope = scope;
            _quickNav = new InputBinding
            {
                Id = "QuickNav." + key, Key = key, Alt = true, AllowRepeat = false,
                When = e => Visible(), Available = Available,
                HelpText = () => Host.T(Widget.ShortcutDescription, ("label", label?.Invoke() ?? Widget.GetLabel())),
                Action = e =>
                {
                    e.Prevent();
                    if (!Available()) return;
                    Widget.InvokeShortcut(e, exact);
                },
            };
            Widget.ShortcutText = () => _quickNav != null && _quickNavScope.GetBinding(_quickNav.Id) == _quickNav
                ? KeyboardScope.ChordText(_quickNav) : "";
            if (Widget.IsMounted) BindQuickNav();
        }

        private void BindQuickNav()
        {
            if (_quickNav == null) return;
            var scope = _quickNavScope;
            var binding = _quickNav;
            if (!Widget.IsDescendantOf(scope)) { ClearQuickNav(); return; }
            if (scope.GetBinding(binding.Id) == binding) return;
            if (scope.GetBinding(binding.Id) != null)
            {
                Host.Default.LogWarning($"Duplicate {binding.Id} on {scope.Id} for {Widget.Id}");
                ClearQuickNav();
                return;
            }
            scope.Bind(binding);
        }

        private void UnbindQuickNav()
        {
            if (_quickNav != null && _quickNavScope.GetBinding(_quickNav.Id) == _quickNav)
                _quickNavScope.Unbind(_quickNav.Id);
        }

        public void ClearQuickNav()
        {
            UnbindQuickNav();
            _quickNav = null;
            _quickNavScope = null;
        }

    }
}
