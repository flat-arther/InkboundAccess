#nullable enable
namespace NodeUI;

public enum AnnouncementMode { Auto, Always, Never }
public readonly struct FocusOptions
{
    public AnnouncementMode Announcement { get; }
    public ActionOrigin Origin { get; }
    public bool Exact { get; }
    public FocusOptions(AnnouncementMode announcement, ActionOrigin origin = ActionOrigin.Programmatic, bool exact = false)
        => (Announcement, Origin, Exact) = (announcement, origin, exact);
    public static FocusOptions Search => new(AnnouncementMode.Always, ActionOrigin.Search, true);
    public static FocusOptions Restore => new(AnnouncementMode.Never, ActionOrigin.Restore);
}
