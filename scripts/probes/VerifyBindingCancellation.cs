using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using ShinyShoe;
using UnityEngine.InputSystem;
using static InkboundAccess.Diagnostics.DevContext;

// Invoke twice in gameplay with no active aim. The first invocation seeds only native
// targeting/HUD presentation fields and dispatches Escape through the mod. The second
// checks the native handlers after frame processing. No binding is cast or resource spent.
public static class InkboundQuery
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static object Run()
    {
        var hand = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.EquipmentHud").GetField("_bindingHand", Flags).GetValue(null);
        if (hand == null) throw new InvalidOperationException("Binding HUD is unavailable");
        var pile = hand.GetType().GetField("handPileUI", Flags).GetValue(hand);
        var list = ((IEnumerable<AbilityUI>)pile.GetType().GetProperty("AbilityUIs").GetValue(pile)).ToArray();
        var selected = typeof(AbilityUI).GetField("isSelected", Flags);
        if (Values.ContainsKey("cancel.verify"))
        {
            if (App.Targeting.IsTargeting || list.Any(ui => (bool)selected.GetValue(ui)))
                throw new InvalidOperationException("Escape left targeting or a binding selected");
            var aim = typeof(Plugin).Assembly.GetType("InkboundAccess.Combat.CursorTargeting");
            if ((bool)aim.GetField("_confirm", Flags).GetValue(null) || aim.GetField("_armedAim", Flags).GetValue(null) != null
                || aim.GetField("_armedWarning", Flags).GetValue(null) != null)
                throw new InvalidOperationException("Escape retained pending or armed confirmation");
            Values.Remove("cancel.verify");
            return "PASS: Escape cleared native targeting and all binding selection flags; pending cast confirmation cleared by native State.Clear";
        }
        if (App.Targeting.IsTargeting || list.Any(ui => (bool)selected.GetValue(ui)))
            throw new InvalidOperationException("Run with no active binding selection");
        var binding = list.First(ui => ui.AbilityData != null && ui.AbilityHandle.IsValid);
        UIManager.Instance.SetFocus(GameViewScreen.View, false);
        App.Targeting.EntityHandle = App.Network.LocalEntityHandleInWorld;
        App.Targeting.AbilityHandle = binding.AbilityHandle;
        App.Targeting.AbilityId = binding.AbilityData.Guid;
        App.Targeting.TargetInfo = binding.AbilityData.GetTargetInfo();
        App.Targeting.IsTargeting = true;
        selected.SetValue(binding, true);
        var confirmation = typeof(Plugin).Assembly.GetType("InkboundAccess.Combat.CursorTargeting");
        confirmation.GetField("_confirm", Flags).SetValue(null, true);
        confirmation.GetField("_armedAim", Flags).SetValue(null, new Func<bool>(() => true));
        confirmation.GetField("_armedWarning", Flags).SetValue(null, "cancellation-fixture");
        Values["cancel.verify"] = true;
        foreach (var phase in new[] { InputPhase.Press, InputPhase.Release })
        {
            var input = new InputEvent();
            typeof(InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { Key.Escape });
            typeof(InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
            UIManager.Instance.Dispatch(input);
        }
        return "Escape dispatched from selected native HUD/targeting fixture; invoke again after frame processing";
    }
}
