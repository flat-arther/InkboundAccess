namespace NodeUI;

internal sealed partial class KeyboardScope
{
    public bool ClaimsInput(KeyboardInput e) =>
        owner is Widgets.EditBox { IsEditing: true } && e.Phase == InputPhase.Press &&
        !e.Gui && e.Ctrl == e.Alt && IsCharacterKey(e.Key);

    private static bool IsCharacterKey(Key key) =>
            key == Key.Space
            || (key >= Key.Backquote && key <= Key.Digit0)
            || (key >= Key.NumpadDivide && key <= Key.Numpad9)
            || (key >= Key.OEM1 && key <= Key.OEM5);
}
