#nullable disable warnings
using NodeUI.Widgets;

namespace NodeUI;

internal sealed partial class KeyboardScope
{
    private void ActionRemoved(string id)
    {
        _bindings.RemoveAll(b => b.Source?.Id == id);
        if (owner is UIManager manager) UnbindGesture(id);
    }

    private static readonly Key[] Keys = System.Array.ConvertAll(
        (KeyboardProfile.Key[])System.Enum.GetValues(typeof(KeyboardProfile.Key)),
        key => (Key)System.Enum.Parse(typeof(Key), key.ToString()));

    private void ActionRegistered(UIAction action)
    {
        void Map(KeyboardProfile.Key chord, bool shift = false, bool ctrl = false, bool alt = false, string id = null)
        {
            var key = Keys[(int)chord];
            var binding = new InputBinding
            {
                Source = action, Id = id ?? action.Id, Key = key, Shift = shift, Ctrl = ctrl, Alt = alt,
                Phase = action.Phase == ActionPhase.Released ? InputPhase.Release : InputPhase.Press,
                Description = action.Description, Group = action.Group, HelpText = action.HelpText,
                AllowRepeat = action.AllowRepeat, AllowDisabled = action.AllowDisabled,
                Unusual = action.Unusual, PassThrough = action.PassThrough,
                Available = () => action.Available?.Invoke() ?? true,
                When = e => KeyboardProfile.MatchesContext(owner, action, chord)
                    && (action.When?.Invoke(e) ?? true),
                Action = e => action.Action(e)
            };
            if (owner is UIManager manager && action.Id == "UI.ReadPath") BindGesture(binding);
            else Bind(binding);
        }

        KeyboardProfile.Apply(owner, action, Map);
    }
}
