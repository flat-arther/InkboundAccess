#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NodeUI.Widgets;

public sealed class Toolbar : HorizontalList
{
    public Toolbar(string? id = null) : base(id) => Role = "toolbar";
}

public sealed class StatusRegion : Widget
{
    public LiveRegion Updates { get; }
    private string message = "";
    public StatusRegion(string? id = null) : base(id)
    {
        Role = "status";
        Updates = new LiveRegion(this) { Priority = LivePriority.Polite };
    }
    public override string GetValue() => message;
    public void Publish(string text)
    {
        message = text ?? "";
        Refresh();
        Updates.Publish(message);
    }
}

public sealed class ProgressBar : Widget
{
    private int? lastReported;
    public int? Percent { get; private set; }
    public int AnnouncementStep { get; set; } = 10;
    public LiveRegion Updates { get; }
    public ProgressBar(string? id = null) : base(id)
    {
        Role = "progress";
        Updates = new LiveRegion(this) { Priority = LivePriority.Polite };
    }
    public override string GetValue() => Percent.HasValue
        ? Services.T("progress.percent", ("value", Percent.Value)) : Services.T("progress.indeterminate");

    /// <summary>Pass null for indeterminate progress.</summary>
    public void Report(int? percent)
    {
        if (percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        Percent = percent;
        Refresh();
        if (percent.HasValue && lastReported.HasValue && percent >= lastReported && percent < 100 &&
            percent - lastReported < AnnouncementStep) return;
        if (Updates.Publish(Join(GetLabel(), GetValue()))) lastReported = percent;
    }
}

public sealed class SpinBox : EditBox
{
    private decimal step = 1;
    public decimal Step
    {
        get => step;
        set => step = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    public SpinBox(string? id = null) : base(id)
    {
        Mode = EditMode.Decimal;
        Multiline = false;
        AlwaysEdit = true;
        Role = "spin";
        SetText("0");
        void AddStep(string id, string description, int direction) => RegisterAction(new UIAction
        {
            Id = id, Description = description, Available = () => !ReadOnly && !Sensitive,
            Action = e => { e.Prevent(); Adjust(direction); }
        });
        AddStep(UIActions.Increase, "action.increase", 1);
        AddStep(UIActions.Decrease, "action.decrease", -1);
    }

    public bool Adjust(int direction)
    {
        if (direction is not (-1 or 1) || ReadOnly || Sensitive || !IsEnabled() || IsHidden() ||
            !decimal.TryParse(Buffer, NumberStyles.Number, Culture, out var value)) return false;
        decimal next;
        try { next = value + direction * Step; }
        catch (OverflowException) { return false; }
        next = Math.Max(Minimum ?? decimal.MinValue, Math.Min(Maximum ?? decimal.MaxValue, next));
        if (next == value || !ReplaceRange(0, Buffer.Length, next.ToString(Culture))) return false;
        Deliver(Buffer);
        return true;
    }
}

/// <summary>Line numbers are one-based. Link handlers belong to the host.</summary>
public sealed class DocumentViewer : EditBox
{
    private int[] headings = Array.Empty<int>();
    private Dictionary<int,Action> links = new();
    public DocumentViewer(string? id = null) : base(id)
    {
        ReadOnly = true;
        AlwaysEdit = true;
        Role = "document";
        void Section(string id, string description, int direction) => RegisterAction(new UIAction
        {
            Id = id, Description = description, Available = () => FindHeading(direction) > 0,
            Action = e => { if (GoToLine(FindHeading(direction))) e.Prevent(); }
        });
        Section(UIActions.NextSection, "action.next_section", 1);
        Section(UIActions.PreviousSection, "action.previous_section", -1);
        RegisterAction(new UIAction
        {
            Id = UIActions.FollowLink, Description = "action.follow_link", AllowRepeat = false,
            Available = () => links.ContainsKey(LineNumber),
            Action = e => { e.Prevent(); links[LineNumber](); }
        });
    }

    private int FindHeading(int direction) => direction > 0
        ? headings.FirstOrDefault(n => n > LineNumber) : headings.LastOrDefault(n => n < LineNumber);

    public void SetDocument(string text, IEnumerable<int>? headingLines = null, IDictionary<int,Action>? linkLines = null)
    {
        int count = text.Replace("\r\n", "\n").Replace('\r', '\n').Count(c => c == '\n') + 1;
        var sections = headingLines?.Distinct().OrderBy(n => n).ToArray() ?? Array.Empty<int>();
        var targets = linkLines == null ? new Dictionary<int,Action>() : new Dictionary<int,Action>(linkLines);
        if (sections.Concat(targets.Keys).Any(n => n < 1 || n > count) || targets.Values.Any(a => a == null))
            throw new ArgumentException("Document heading or link is invalid.");
        headings = sections;
        links = targets;
        SetText(text);
    }
}
