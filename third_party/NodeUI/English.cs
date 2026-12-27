#nullable enable
using System.Collections.Generic;

namespace NodeUI;

internal static class English
{
    internal static readonly Dictionary<string,string> Text = new()
    {
        ["edit.activate"] = "Editing {label}: {text}",
        ["edit.activate_selected"] = "Editing {label}: {text} selected",
        ["edit.activate_selected_count"] = "Editing {label}: {count} characters selected",
        ["edit.blank"] = "blank",
        ["edit.cancelled"] = "Edit cancelled",
        ["edit.committed"] = "{text} committed",
        ["edit.copied"] = "Copied {text}",
        ["edit.copied_count"] = "Copied {count} characters",
        ["edit.cut"] = "Cut {text}",
        ["edit.cut_count"] = "Cut {count} characters",
        ["edit.hint_press_enter"] = "press Enter to edit",
        ["edit.hint_type"] = "type text",
        ["edit.pasted"] = "Pasted {text}",
        ["edit.pasted_count"] = "Pasted {count} characters",
        ["edit.redone"] = "Redone",
        ["edit.selected"] = "{text} selected",
        ["edit.selected_count"] = "{count} characters selected",
        ["edit.undone"] = "Undone",
        ["edit.unselected"] = "{text} unselected",
        ["edit.unselected_count"] = "{count} characters unselected",
        ["game_view"] = "Game view",
        ["grid_position"] = "row {row} of {rows}, column {column} of {columns}",
        ["input.activate_button"] = "Activate {label}",
        ["input.button_pressed"] = "{label} pressed",
        ["input.jump"] = "Jump to {label}",
        ["input.open_dropdown"] = "Open {label}",
        ["input.read_focus_path"] = "Read current focus path",
        ["input.select_tab"] = "Switch to {label}",
        ["pagination.page"] = "Page {page} of {pages}",
        ["position"] = "{index} of {total}",
        ["role.button"] = "button",
        ["role.checkbox"] = "checkbox",
        ["role.dialog"] = "dialog",
        ["role.dropdown"] = "dropdown menu",
        ["role.edit"] = "edit",
        ["role.edit_readonly"] = "read-only edit",
        ["role.grid"] = "grid",
        ["role.horizontal_list"] = "horizontal list",
        ["role.list"] = "list",
        ["role.menu_item"] = "menu item",
        ["role.panel"] = "panel",
        ["role.radio"] = "Radio button",
        ["role.slider"] = "slider",
        ["role.submenu"] = "submenu",
        ["role.tab"] = "tab",
        ["role.tab_control"] = "tab control",
        ["role.tab_page"] = "tab page",
        ["role.table"] = "table",
        ["role.table_cell"] = "table cell",
        ["role.text"] = "text",
        ["role.tree"] = "tree view",
        ["tab_strip"] = "Tabs",
        ["role.item"] = "Item",
        ["role.tree_item"] = "tree item",
        ["state.busy"] = "Busy",
        ["state.disabled"] = "disabled",
        ["state.required"] = "Required",
        ["state.selected"] = "Selected",
        ["table.header_position"] = "column {column} of {columns}",
        ["table.sort_help"] = "press Enter or Space to change the sort order",
        ["table.sort_natural"] = "natural order",
        ["tree.item_count"] = "{count} items",
        ["tree.item_count_one"] = "{count} item",
        ["value.checked"] = "checked",
        ["value.collapsed"] = "collapsed",
        ["value.expanded"] = "expanded",
        ["value.mixed"] = "Mixed",
        ["value.selected"] = "selected",
        ["value.unchecked"] = "not checked",
    };

    internal static string Format(string key, (string Name,object? Value)[] args)
    {
        if (!Text.TryGetValue(key, out var text)) return key;
        foreach (var (name,value) in args) text = text.Replace("{" + name + "}", value?.ToString() ?? "");
        return text;
    }
}
