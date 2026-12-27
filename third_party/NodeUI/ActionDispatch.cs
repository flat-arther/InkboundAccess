#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI;

public abstract partial class InputScope
{
    private readonly List<UIAction> actions = new();
    public IReadOnlyList<UIAction> Actions => actions.AsReadOnly();
    public UIAction GetAction(string id) => actions.Find(a => a.Id == id);
    public UIAction RegisterAction(UIAction action)
    {
        CheckAlive();
        if (string.IsNullOrWhiteSpace(action?.Id) || action.Action == null)
            throw new ArgumentException("An action needs an ID and handler.", nameof(action));
        RemoveAction(action.Id);
        actions.Add(action);
        ActionRegistered(action);
        return action;
    }
    public void RemoveAction(string id)
    {
        if (actions.RemoveAll(a => a.Id == id) > 0) ActionRemoved(id);
    }
    partial void ActionRegistered(UIAction action);
    partial void ActionRemoved(string id);
    partial void ClearPhysicalBindings();
    protected void ClearBindings() { actions.Clear(); ClearPhysicalBindings(); }

    internal bool CanRun(UIAction action, InputEvent input) =>
        !Destroyed && action.Accepts(input.ActionPhase) && (action.AllowDisabled || IsEnabled()) &&
        (action.Available?.Invoke() ?? true) && (action.When?.Invoke(input) ?? true);

    internal void DispatchAction(InputEvent input)
    {
        input.CurrentTarget = this as Widget;
        _input?.Throw(input);
        if (input.Prevented) return;
        var action = GetAction(input.ActionId);
        if (action == null) return;
        if (!CanRun(action,input)) return;
        var target = this as Widget ?? input.Target;
        if (target != null && !target.Route("Command",true,action,ActionOrigin.Input))
        {
            input.Prevent();
            return;
        }
        action.Action(input);
        target?.Route("Command",false,action,ActionOrigin.Input);
    }
}

public sealed partial class UIManager
{
    partial void StartAdapter();
    partial void StopAdapter();
    partial void ResetAdapter();
    partial void AdapterFocusChanged(List<Widget> path);

    private static bool IsGlobal(string id) => id is "UI.ReadPath" or "Search.Clear" or "Search.Backspace";

    public bool Dispatch(string actionId, ActionPhase phase = ActionPhase.Started)
    {
        ValidateInputFocus();
        var input = new InputEvent { ActionId = actionId, ActionPhase = phase, Target = FocusedWidget };
        if (IsGlobal(actionId))
        {
            DispatchAction(input);
            if (input.Prevented) return true;
        }
        for (var node = input.Target; node != null; node = node.Parent)
        {
            node.DispatchAction(input);
            if (input.Prevented || node.TrapInput) return true;
        }
        if (!IsGlobal(actionId)) DispatchAction(input);
        return input.Prevented;
    }

    public IReadOnlyList<UIAction> GetAvailableActions(ActionPhase phase = ActionPhase.Started)
    {
        var result = new List<UIAction>();
        var seen = new HashSet<string>();
        void Offer(InputScope owner, bool global = false)
        {
            foreach (var action in owner.Actions)
            {
                if (owner == this && IsGlobal(action.Id) != global) continue;
                var e = new InputEvent { ActionId = action.Id, ActionPhase = phase, Target = FocusedWidget, CurrentTarget = owner as Widget };
                if (!seen.Contains(action.Id) && owner.CanRun(action,e)) { result.Add(action); seen.Add(action.Id); }
            }
        }
        Offer(this, true);
        for (var node = FocusedWidget; node != null; node = node.Parent)
        {
            Offer(node);
            if (node.TrapInput) return result;
        }
        Offer(this);
        return result;
    }

    public bool DispatchText(string text) => ProcessText(text);
    public bool UpdateComposition(string text) => Compose(text);
}
