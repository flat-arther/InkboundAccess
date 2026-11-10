using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Exploration
{
    // Use the same live values and wording as the Player buffer.
    internal static class PlayerReadouts
    {
        internal static void Initialize()
        {
            Bind("ReadMovement", Key.R, lines => lines.Add(!NavigationCursor.InCombat
                || NavigationCursor.World.GetUnitCombatDBRo().GetGodModeEnabled(NavigationCursor.Player)
                ? Loc.T("buffers.movement_unlimited") : GameBufferSources.MovementLine(NavigationCursor.Player, NavigationCursor.World)));
            Bind("ReadWill", Key.E, lines => lines.Add(GameBufferSources.WillLine(NavigationCursor.Player, NavigationCursor.World)));
            Bind("ReadCurrencies", Key.G, lines => GameBufferSources.AddCurrencies(NavigationCursor.Player, NavigationCursor.World, lines));
            Bind("ReadHealth", Key.H, lines => GameBufferSources.AddHealth(NavigationCursor.Player, NavigationCursor.World, lines, true));
            Bind("ReadEffects", Key.Y, lines => Effects(lines, false));
            Bind("ReadEffectsDetailed", Key.Y, lines => Effects(lines, true), shift: true);
        }

        private static void Effects(List<string> lines, bool detailed)
        {
            GameBufferSources.AddStatuses(NavigationCursor.Player, NavigationCursor.World, lines, true, detailed);
            if (lines.Count == 0) lines.Add(Loc.T("player.no_effects"));
        }

        private static void Bind(string id, Key key, Action<List<string>> collect, bool shift = false)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, Shift = shift, AllowRepeat = false, Description = "player.action." + id,
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    try
                    {
                        GameText.Localization = WorldModel.Application.GetLocalizationRo();
                        var lines = new List<string>();
                        collect(lines);
                        NavigationCursor.Announce(Message.Join("\n", lines.Select(line => Message.Raw(line)).ToArray()).Resolve());
                    }
                    catch (Exception error) { Plugin.Log.LogError($"[player:{id}] {error}"); NavigationCursor.Announce(Loc.T("nav.error")); }
                },
            });
        }
    }
}
