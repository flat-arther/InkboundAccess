using System;
using InkboundAccess.Exploration;
using InkboundAccess.UI;

namespace InkboundAccess.Screens
{
    /// <summary>One native draft submit after required layer bookkeeping; never survives its owner.</summary>
    internal static class DraftSubmission
    {
        private static Widget _root;
        private static UIManager _manager;
        private static Func<bool> _current;
        private static Action _submit;

        internal static void Submit(Widget root, Func<bool> current, Action submit)
        {
            if (_root != null || root?.Manager == null || root.Manager.ActiveRoot != root || !current()) return;
            _root = root;
            _manager = root.Manager;
            _current = current;
            _submit = submit;
            Tick();
        }

        internal static void Tick()
        {
            if (_root == null) return;
            try
            {
                if (_root.Destroyed || _root.Manager != _manager || _manager.ActiveRoot != _root || !_current())
                { Shutdown(); return; }
                // Prepare queues the native default-layer callback. The gamepad system consumes
                // all input until that callback is processed, even in keyboard/mouse mode.
                if (WorldModel.Application?.GamepadUIContextSystem.WaitForTransition == true) return;
                var submit = _submit;
                Shutdown();
                submit();
            }
            catch { Shutdown(); throw; }
        }

        internal static void Shutdown()
        {
            _root = null;
            _manager = null;
            _current = null;
            _submit = null;
        }
    }
}
