#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI;

public abstract partial class InputScope
{
    private readonly List<UIAction> actions = new();
    public IReadOnlyList<UIAction> Actions => actions.AsReadOnly();
    public UIAction? GetAction(string id) => actions.Find(a => a.Id == id);
    /// <summary>Register a command or replace an existing command with the same ID in this scope.</summary>
    public UIAction RegisterAction(UIAction action)
    {
        CheckAlive();
        if (action == null || string.IsNullOrWhiteSpace(action.Id) || action.Action == null)
            throw new ArgumentException("An action needs an ID and handler.", nameof(action));
        RemoveAction(action.Id);
        int insert = actions.FindIndex(existing => existing.Priority < action.Priority);
        if (insert < 0) actions.Add(action);
        else actions.Insert(insert, action);
        ActionRegistered?.Invoke(action);
        return action;
    }
    public void RemoveAction(string id)
    {
        if (actions.RemoveAll(a => a.Id == id) > 0) ActionRemoved?.Invoke(id);
    }
    public event Action<UIAction>? ActionRegistered;
    public event Action<string>? ActionRemoved;
    public event Action? BindingsCleared;
    protected void ClearBindings()
    {
        actions.Clear();
        BindingsCleared?.Invoke();
        ActionRegistered = null;
        ActionRemoved = null;
        BindingsCleared = null;
    }

    internal bool CanRun(UIAction action, InputEvent input) =>
        !Destroyed && action.Accepts(input.ActionPhase) && (action.AllowDisabled || IsEnabled()) &&
        (action.Available?.Invoke() ?? true) && (action.When?.Invoke(input) ?? true);

    public void PreviewInput(InputEvent input)
    {
        input.CurrentTarget = this as Widget;
        _input?.Throw(input);
    }

    internal void DispatchAction(InputEvent input)
    {
        PreviewInput(input);
        if (input.Prevented) return;
        var action = GetAction(input.ActionId);
        if (action == null) return;
        ExecuteAction(action, input, input.ActionPhase);
    }

    /// <summary>Execute an adapter-resolved action at this scope using the normal command route.</summary>
    public bool ExecuteAction(UIAction action, InputEvent input, ActionPhase phase = ActionPhase.Started)
    {
        input.ActionId = action.Id;
        input.ActionPhase = phase;
        input.CurrentTarget = this as Widget;
        if (input.Prevented || !CanRun(action,input)) return false;
        var target = this as Widget ?? input.Target;
        var manager = this as UIManager ?? target?.Manager;
        using var origin = new UIManager.OriginScope(manager, ActionOrigin.Input);
        if (target != null && !target.Route("Command",true,action,ActionOrigin.Input))
        {
            input.Prevent();
            return false;
        }
        if (Destroyed || target?.Destroyed == true || target != null && target.Manager != manager) return false;
        action.Action(input);
        target?.Route("Command",false,action,ActionOrigin.Input);
        return true;
    }
}

public sealed partial class UIManager
{
    internal ActionOrigin CurrentOrigin { get; private set; }
    internal readonly struct OriginScope : IDisposable
    {
        private readonly UIManager? manager;
        private readonly ActionOrigin previous;

        public OriginScope(UIManager? manager, ActionOrigin origin)
        {
            this.manager = manager;
            previous = manager?.CurrentOrigin ?? ActionOrigin.Programmatic;
            if (manager != null) manager.CurrentOrigin = origin;
        }

        public void Dispose()
        {
            if (manager != null) manager.CurrentOrigin = previous;
        }
    }

    public event Action? Stopping, InputReset;
    public event Action<IReadOnlyList<Widget>>? FocusPathChanged;
    public bool HasSearchQuery => TypeToFind.HasQuery;

    private bool IsGlobal(string id) => GetAction(id)?.Global == true;

    /// <summary>Route an action through global, focused, ancestor and manager scopes. Returns true when consumed.</summary>
    public bool Dispatch(string actionId, ActionPhase phase = ActionPhase.Started)
    {
        ValidateInputFocus();
        var input = new InputEvent { ActionId = actionId, ActionPhase = phase, Target = FocusedWidget };
        bool global = IsGlobal(actionId);
        if (global)
        {
            DispatchAction(input);
            if (input.Prevented) return true;
        }
        for (var node = input.Target; node != null; node = node.Parent)
        {
            node.DispatchAction(input);
            if (input.Prevented || node.TrapInput) return true;
        }
        if (!global) DispatchAction(input);
        return input.Prevented;
    }

    /// <summary>List currently eligible commands in route order, resolving duplicate IDs to the nearest eligible scope.</summary>
    public IReadOnlyList<UIAction> GetAvailableActions(ActionPhase phase = ActionPhase.Started)
    {
        var result = new List<UIAction>();
        var seen = new HashSet<string>();
        void Offer(InputScope owner, bool global = false)
        {
            foreach (var action in owner.Actions)
            {
                if (owner == this && action.Global != global) continue;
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

    /// <summary>Offer committed text to the focused input path.</summary>
    public bool DispatchText(string text) => ProcessText(text);
    /// <summary>Update transient IME composition without committing it.</summary>
    public bool UpdateComposition(string text) => Compose(text);
}
