using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// The bottom root of the queue: a transparent panel holding the <see cref="UI.Widgets.GameView"/>. Screens
    /// add HUD regions to it with <see cref="Root"/>.AddChild. It outlives game state changes so those children persist.
    /// </summary>
    public static class GameViewScreen
    {
        public static Panel Root { get; private set; }
        public static GameView View { get; private set; }

        public static void Initialize(UIManager manager)
        {
            Root = new Panel("gameview")
            {
                Transparent = true,
                Layer = float.NegativeInfinity,
            };
            View = Root.AddChild(new GameView("gameview:view"));
            // TODO: mount only while a run is loaded, once the game's FSM states are mapped.
            manager.Add(Root, announce: false);
        }
    }
}
