#nullable disable warnings
using System;
using System.Linq;
using System.Collections.Generic;
namespace NodeUI
{
    public partial class Widget
    {
        private InputBinding _quickNav;
        private Widget _quickNavScope;

        /// <summary>Register an Alt shortcut after parenting. Prevent the Before event to replace the default action.</summary>
        public void QuickNav(Key key, Widget scope = null, bool exact = false, Func<string> label = null)
        {
            CheckAlive();
            scope = scope ?? Parent;
            if (scope == null || !IsDescendantOf(scope))
                throw new ArgumentException("Quick Nav requires an ancestor scope.", nameof(scope));
            if (key == Key.None) throw new ArgumentException(nameof(key));
            ClearQuickNav();
            bool Visible() => Manager != null && Manager.ActiveRoot == Root && !IsHidden();
            bool Available() => Visible() && CanQuickNav(exact);
            _quickNavScope = scope;
            _quickNav = new InputBinding
            {
                Id = "QuickNav." + key, Key = key, Alt = true, AllowRepeat = false,
                When = e => Visible(), Available = Available,
                HelpText = () => Host.T(QuickNavHelp, ("label", label?.Invoke() ?? GetLabel())),
                Action = e =>
                {
                    e.Prevent();
                    if (!Available()) return;
                    var request = Emit(_quickNavEvent, new ActionEvent { When = EventWhen.Before, Input = e });
                    if (request.Prevented || !Available()) return;
                    if (PerformQuickNav(e, exact) && IsMounted && _quickNavEvent != null)
                        Complete(_quickNavEvent, new ActionEvent { When = EventWhen.After, Input = e });
                },
            };
            ShortcutText = () => _quickNav != null && _quickNavScope.GetBinding(_quickNav.Id) == _quickNav
                ? UIManager.ChordText(_quickNav) : "";
            if (IsMounted) BindQuickNav();
        }

        partial void BindQuickNav()
        {
            if (_quickNav == null) return;
            var scope = _quickNavScope;
            var binding = _quickNav;
            if (!IsDescendantOf(scope)) { ClearQuickNav(); return; }
            if (scope.GetBinding(binding.Id) == binding) return;
            if (scope.GetBinding(binding.Id) != null)
            {
                Host.LogWarning($"Duplicate {binding.Id} on {scope.Id} for {Id}");
                ClearQuickNav();
                return;
            }
            scope.Bind(binding);
        }

        partial void UnbindQuickNav()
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
