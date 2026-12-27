#nullable enable
namespace NodeUI;

public enum CheckState { Unchecked, Checked, Mixed }

public partial class Widget
{
    public virtual CheckState? CheckedState => null;
    public virtual bool? ExpandedState => this is IExpandable branch && !branch.IsLeaf() ? branch.Expanded : null;

    public Dynamic<bool> Busy { get; set; }
    public Dynamic<bool> Selected { get; set; }
    public Dynamic<bool> Required { get; set; }
    public Dynamic<string> ValidationError { get; set; }
    public object? DataKey { get; set; }
}
