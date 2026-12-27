#nullable disable warnings
using NodeUI.Widgets;

namespace NodeUI;

public abstract partial class InputScope
{
    partial void ActionRemoved(string id)
    {
        _bindings.RemoveAll(b => b.Source?.Id == id);
        if (this is UIManager manager) manager.UnbindGesture(id);
    }

    partial void ActionRegistered(UIAction action)
    {
        void Map(Key key, bool shift = false, bool ctrl = false, bool alt = false, string id = null)
        {
            var binding = new InputBinding
            {
                Source = action, Id = id ?? action.Id, Key = key, Shift = shift, Ctrl = ctrl, Alt = alt,
                Phase = action.Phase == ActionPhase.Released ? InputPhase.Release : InputPhase.Press,
                Description = action.Description, Group = action.Group, HelpText = action.HelpText,
                AllowRepeat = action.AllowRepeat, AllowDisabled = action.AllowDisabled,
                Unusual = action.Unusual, PassThrough = action.PassThrough,
                Available = () => action.Available?.Invoke() ?? true,
                When = e => !(key == Key.Space && action.Id == "Activate" &&
                    this is Button { Parent.Parent: Dropdown dropdown } && dropdown.List.Selection.Multiple)
                    && (action.When?.Invoke(e) ?? true),
                Action = e => action.Action(e)
            };
            if (this is UIManager manager && action.Id == "UI.ReadPath") manager.BindGesture(binding);
            else Bind(binding);
        }

        switch (action.Id)
        {
            case "Activate":
                if (this is Item) Map(Key.Enter);
                else
                {
                    Map(Key.Enter, id: "Activate:Enter");
                    if (this is not MenuItem) Map(Key.Space, id: "Activate:Space");
                }
                break;
            case "Toggle":
                if (this is TriStateCheckbox) Map(Key.Space);
                else
                {
                    Map(Key.Enter, id: "Toggle:Enter");
                    Map(Key.Space, id: "Toggle:Space");
                }
                break;
            case "Open":
                Map(Key.Enter, id: "Open:Enter");
                Map(Key.Space, id: "Open:Space");
                Map(Key.DownArrow, alt: true, id: "OpenAlt");
                break;
            case "EditOrCommit": Map(Key.Enter, id: "Enter"); break;
            case "Previous": Map(this is HorizontalList ? Key.LeftArrow : Key.UpArrow); break;
            case "Next": Map(this is HorizontalList ? Key.RightArrow : Key.DownArrow); break;
            case "UI.ReadPath": Map(Key.F2, shift: true); break;
            case "Search.Clear": Map(Key.Escape); break;
            case "Search.Backspace": Map(Key.Backspace); break;
            case "Branch.Expand": Map(Key.RightArrow); break;
            case "Branch.Open": Map(Key.Enter); break;
            case "Branch.Collapse": Map(Key.LeftArrow); break;
            case "Branch.Cancel": Map(Key.Escape); break;
            case "Branch.Previous": Map(Key.UpArrow); break;
            case "Branch.Next": Map(Key.DownArrow); break;
            case "SearchBackspace": Map(Key.Backspace); break;
            case "SearchClear": Map(Key.Escape); break;
            case "NextControl": Map(Key.Tab); break;
            case "PreviousControl": Map(Key.Tab, shift: true); break;
            case "First": Map(Key.Home); break;
            case "Last": Map(Key.End); break;
            case "PagePrevious": Map(Key.PageUp); break;
            case "PageNext": Map(Key.PageDown); break;
            case "Up": Map(Key.UpArrow); break;
            case "Down": Map(Key.DownArrow); break;
            case "Left": Map(Key.LeftArrow); break;
            case "Right": Map(Key.RightArrow); break;
            case "RowFirst": Map(Key.Home, shift: true); break;
            case "RowLast": Map(Key.End, shift: true); break;
            case "TableFirst": Map(Key.Home, ctrl: true); break;
            case "TableLast": Map(Key.End, ctrl: true); break;
            case "PreviousColumn": Map(Key.LeftArrow, ctrl: true); break;
            case "NextColumn": Map(Key.RightArrow, ctrl: true); break;
            case "Cancel": Map(Key.Escape); break;
            case "DefaultAction": Map(Key.Enter); break;
            case "PreviousButton": Map(Key.UpArrow); break;
            case "NextButton": Map(Key.DownArrow); break;
            case "CloseOptions": Map(Key.UpArrow, alt: true); break;
            case "ToggleOption": Map(Key.Space); break;
            case "Indent": Map(Key.Tab); break;
            case "Newline": Map(Key.Enter, shift: true); break;
            case "DeleteBack": Map(Key.Backspace); break;
            case "DeleteWordBack": Map(Key.Backspace, ctrl: true); break;
            case "DeleteForward": Map(Key.Delete); break;
            case "DeleteWordForward": Map(Key.Delete, ctrl: true); break;
            case "CursorLeft": Map(Key.LeftArrow); break;
            case "SelectLeft": Map(Key.LeftArrow, shift: true); break;
            case "WordLeft": Map(Key.LeftArrow, ctrl: true); break;
            case "SelectWordLeft": Map(Key.LeftArrow, ctrl: true, shift: true); break;
            case "CursorRight": Map(Key.RightArrow); break;
            case "SelectRight": Map(Key.RightArrow, shift: true); break;
            case "WordRight": Map(Key.RightArrow, ctrl: true); break;
            case "SelectWordRight": Map(Key.RightArrow, ctrl: true, shift: true); break;
            case "LineStart": Map(Key.Home); break;
            case "SelectToLineStart": Map(Key.Home, shift: true); break;
            case "LineEnd": Map(Key.End); break;
            case "SelectToLineEnd": Map(Key.End, shift: true); break;
            case "DocumentStart": Map(Key.Home, ctrl: true); break;
            case "DocumentEnd": Map(Key.End, ctrl: true); break;
            case "SelectToDocumentStart": Map(Key.Home, ctrl: true, shift: true); break;
            case "SelectToDocumentEnd": Map(Key.End, ctrl: true, shift: true); break;
            case "LineUp": Map(Key.UpArrow); break;
            case "LineDown": Map(Key.DownArrow); break;
            case "SelectLineUp": Map(Key.UpArrow, shift: true); break;
            case "SelectLineDown": Map(Key.DownArrow, shift: true); break;
            case "ParagraphUp": Map(Key.UpArrow, ctrl: true); break;
            case "ParagraphDown": Map(Key.DownArrow, ctrl: true); break;
            case "SelectParagraphUp": Map(Key.UpArrow, ctrl: true, shift: true); break;
            case "SelectParagraphDown": Map(Key.DownArrow, ctrl: true, shift: true); break;
            case "Copy": Map(Key.C, ctrl: true); break;
            case "Cut": Map(Key.X, ctrl: true); Map(Key.Delete, shift: true, id: "CutDelete"); break;
            case "Paste": Map(Key.V, ctrl: true); Map(Key.Insert, shift: true, id: "PasteInsert"); break;
            case "Undo": Map(Key.Z, ctrl: true); break;
            case "Redo": Map(Key.Y, ctrl: true); break;
            case "SelectAll": Map(Key.A, ctrl: true); break;
            case "FirstGrid": Map(Key.Home, ctrl: true); break;
            case "LastGrid": Map(Key.End, ctrl: true); break;
            case "SelectToggle": Map(Key.Space, ctrl: true); break;
            case "SelectRow": Map(Key.Space); break;
            case "SelectRows": Map(Key.A, ctrl: true); break;
            case "ExtendUp": Map(Key.UpArrow, shift: true); break;
            case "ExtendDown": Map(Key.DownArrow, shift: true); break;
            case "NextPage": Map(Key.Tab, ctrl: true); break;
            case "PreviousPage": Map(Key.Tab, ctrl: true, shift: true); break;
            case "OpenSuggestions": Map(Key.Space, ctrl: true); break;
            case "PreviousInput": Map(Key.PageUp); break;
            case "NextInput": Map(Key.PageDown); break;
            case "NextSuggestion": Map(Key.DownArrow); break;
            case "PreviousSuggestion": Map(Key.UpArrow); break;
            case "AcceptSuggestion": Map(Key.Enter); break;
            case "DismissSuggestions": Map(Key.Escape); break;
            case "Expand": Map(Key.RightArrow); break;
            case "Collapse": Map(Key.LeftArrow); break;
            case "ToggleExpand": Map(Key.Enter); break;
            case "FirstTree": Map(Key.Home, ctrl: true); break;
            case "LastTree": Map(Key.End, ctrl: true); break;
            case "Minimum": Map(Key.Home); break;
            case "Maximum": Map(Key.End); break;
            case "Decrease": Map(Key.LeftArrow); break;
            case "Increase": Map(Key.RightArrow); break;
            case "PageDecrease": Map(Key.PageDown); break;
            case "PageIncrease": Map(Key.PageUp); break;
            case "SelectPage.0": Map(Key.Digit1, ctrl: true); break;
            case "SelectPage.1": Map(Key.Digit2, ctrl: true); break;
            case "SelectPage.2": Map(Key.Digit3, ctrl: true); break;
            case "SelectPage.3": Map(Key.Digit4, ctrl: true); break;
            case "SelectPage.4": Map(Key.Digit5, ctrl: true); break;
            case "SelectPage.5": Map(Key.Digit6, ctrl: true); break;
            case "SelectPage.6": Map(Key.Digit7, ctrl: true); break;
            case "SelectPage.7": Map(Key.Digit8, ctrl: true); break;
            case "SelectPage.8": Map(Key.Digit9, ctrl: true); break;
            case "SelectPage.9": Map(Key.Digit0, ctrl: true); break;
        }
    }
}
