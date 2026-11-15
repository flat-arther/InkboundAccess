using InkboundAccess.UI;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Ties a mod widget to the game button it stands for.</summary>
    public static class GameButtons
    {
        /// <summary>
        /// The widget is hidden while the game button is inactive, enabled only while the game would accept a
        /// press, and plays the button's hover sound on focus.
        /// </summary>
        public static T Mirror<T>(this T widget, GameUIButton button) where T : Widget
        {
            widget.Hidden = new Dynamic<bool>(() => button == null || !button.gameObject.activeInHierarchy);
            widget.Enabled = new Dynamic<bool>(() => button != null && button.CanBeActivated());
            widget.SetFocusSound(() =>
            {
                if (button != null && button.CanBeActivated()) button.PlayHoverAudio();
            });
            if (button != null)
            {
                System.Action changed = () => ScreenLifecycle.Refresh(widget);
                button.StateChangedSignal.AddListener(changed);
                widget.Own(() => button.StateChangedSignal.RemoveListener(changed));
            }
            return widget;
        }

        /// <summary>
        /// Presses the button the way a user's submit does: a Submit UI action goes through the game's input
        /// system to the screen, which checks the button, plays its select sound and runs its handler.
        /// </summary>
        public static bool Click(GameUIButton button)
        {
            if (button == null || !button.CanBeActivated()) return false;
            button.OnSubmitCommon(null);
            return true;
        }
    }
}
