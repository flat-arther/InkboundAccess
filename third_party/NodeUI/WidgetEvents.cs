#nullable enable
using System.Collections.Generic;

namespace NodeUI
{
    public enum EventWhen
    {
        Before,
        After,
    }

    public enum FocusDirection
    {
        Enter,
        Leave,
    }

    public enum SpeechElement
    {
        Label,
        Role,
        State,
        Value,
        Description,
        Position,
        Shortcut,
    }

    public enum ChangeKind
    {
        Add,
        Remove,
        Reorder,
        Children,
        State,
        RootState,
    }

    public readonly struct Change
    {
        public readonly ChangeKind Kind;
        public readonly Widget? Widget;

        public Change(ChangeKind kind, Widget widget)
        {
            Kind = kind;
            Widget = widget;
        }
    }

    /// <summary>Payload thrown by a widget or the manager. Source is null for manager events.</summary>
    public class WidgetEvent : EventPayload
    {
        public Widget? Widget { get; internal set; }
    }

    public sealed class FocusEvent : WidgetEvent
    {
        public EventWhen When;
        public FocusDirection Direction;
        public IReadOnlyList<Widget> OldPath = default!;
        public IReadOnlyList<Widget> Path = default!;

        /// <summary>Focus is leaving for help, which returns to this control and its unfinished state.</summary>
        public bool OpensHelp => Direction == FocusDirection.Leave && Path.Count > 0 && Path[0].PreservesPreviousFocus;
    }

    /// <summary>Activation, Cancel, Opened and Closed: a Before phase that can be prevented, then a deferred After.</summary>
    public sealed class ActionEvent : WidgetEvent
    {
        public EventWhen When;
        public InputEvent? Input;
    }

    public sealed class ValueChangeEvent : WidgetEvent
    {
        public EventWhen When;
        public object? OldValue;
        public object? Value;
    }

    public sealed class ChildEvent : WidgetEvent
    {
        public Widget Child = default!;
        public int Index;
        public int OldIndex;
    }

    public sealed class PropertyChangedEvent : WidgetEvent
    {
        public string Property = default!;
    }

    /// <summary>VisibilityChanged (Value = hidden) and EnabledChanged (Value = enabled).</summary>
    public sealed class FlagEvent : WidgetEvent
    {
        public bool? Value;
    }

    public sealed class NavigationEvent : WidgetEvent
    {
        public int Direction;
    }

    public sealed class FocusChangedEvent : WidgetEvent
    {
        public EventWhen When;
        public IReadOnlyList<Widget> OldPath = default!;
        public IReadOnlyList<Widget> Path = default!;
        public Widget? FocusedWidget;
    }

    public sealed class ChangesEvent : WidgetEvent
    {
        public IReadOnlyList<Change> Changes = default!;
        public IReadOnlyList<Widget> Queue = default!;
    }

    /// <summary>Which spoken elements a widget (or the whole manager) includes.</summary>
    public sealed class SpeechSettings
    {
        public bool Label = true;
        public bool Role = true;
        public bool Shortcut = true;
        public bool State = true;
        public bool Value = true;
        public bool Description = true;
        public bool Position = true;

        /// <summary>Skip this widget when it is an ancestor in an announced focus path.</summary>
        public bool IgnoreWhenNotFocused;

        public bool Speaks(SpeechElement element)
        {
            switch (element)
            {
                case SpeechElement.Label: return Label;
                case SpeechElement.Role: return Role;
                case SpeechElement.Shortcut: return Shortcut;
                case SpeechElement.State: return State;
                case SpeechElement.Value: return Value;
                case SpeechElement.Description: return Description;
                default: return Position;
            }
        }
    }

    public sealed class SpeechInfo
    {
        public string Label = "";
        public string Role = "";
        public string Shortcut = "";
        public string State = "";
        public string Value = "";
        public string Description = "";
        public string Position = "";

        public string Get(SpeechElement element)
        {
            switch (element)
            {
                case SpeechElement.Label: return Label;
                case SpeechElement.Role: return Role;
                case SpeechElement.Shortcut: return Shortcut;
                case SpeechElement.State: return State;
                case SpeechElement.Value: return Value;
                case SpeechElement.Description: return Description;
                default: return Position;
            }
        }
    }
}
