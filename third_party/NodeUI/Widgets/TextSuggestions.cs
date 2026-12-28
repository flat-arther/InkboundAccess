#nullable enable annotations
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NodeUI.Widgets;

public enum SuggestionMatch { Prefix, Substring, Fuzzy }

public enum CompletionMode { Suggest, Append, SuggestAppend }
public enum SuggestionAnnouncement { Count, First, Both, None }
public sealed class TextSuggestion(string text, string? label = null, string? description = null, object? value = null)
{
    public string Text { get; } = text;
    public string Label { get; } = label ?? text;
    public string? Description { get; } = description;
    public object? Value { get; } = value;
}

public sealed class TextSuggestions
{
    public IEnumerable<string> Items { get; set; } = Array.Empty<string>();
    public Func<string,IEnumerable<string>>? Provider { get; set; }
    public Func<string,CancellationToken,Task<IEnumerable<string>>>? AsyncProvider { get; set; }
    public Func<string,IEnumerable<TextSuggestion>>? Choices { get; set; }
    public CompletionMode Mode { get; set; }
    public SuggestionAnnouncement Announcement { get; set; }
    public bool CompleteWord { get; set; }
    public bool FirstWordOnly { get; set; }
    public bool IncludeHistory { get; set; } = true;
    public int ResultLimit { get; set; }
    public int MinimumLength { get; set; } = 1;
    public int DelayMilliseconds { get; set; }
    public int HistoryLimit { get; set; }
    public SuggestionMatch Match { get; set; }
    internal readonly List<string> History = new();
    internal bool Matches(string text, string query)
    {
        if (Match == SuggestionMatch.Prefix) return text.StartsWith(query, StringComparison.OrdinalIgnoreCase);
        if (Match == SuggestionMatch.Substring) return text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        int i = 0;
        foreach (char c in text)
            if (i < query.Length && char.ToUpperInvariant(c) == char.ToUpperInvariant(query[i])) i++;
        return i == query.Length;
    }
}

public partial class EditBox
{
    private TextSuggestions? options;
    public TextSuggestions? Suggestions
    {
        get => options;
        set { DismissSuggestions(); ResetRecall(); options = value; }
    }
    private CancellationTokenSource? lookup;
    private TextSuggestion[] matches = Array.Empty<TextSuggestion>();
    private int choice, start, end, historyIndex = -1;
    private string? draft;
    private bool replacing;
    public IReadOnlyList<string> SuggestionItems => matches.Select(m => m.Text).ToArray();
    public TextSuggestion? CurrentSuggestion => SuggestionsOpen ? matches[choice] : null;
    /// <summary>The focused popup while suggestions are open. Its rows belong to the editor.</summary>
    public ListWidget? SuggestionList { get; private set; }
    public bool SuggestionsOpen { get; private set; }
    public event EventHandler<OperationEvent>? SuggestionsOpening, SuggestionsOpened, SuggestionChanging,
        SuggestionChanged, SuggestionAccepting, SuggestionAccepted, SuggestionsDismissed;

    public void DismissSuggestions()
    {
        var old = lookup;
        lookup = null;
        old?.Cancel();
        old?.Dispose();
        bool open = SuggestionsOpen;
        SuggestionsOpen = false;
        var list = SuggestionList;
        SuggestionList = null;
        if (list != null && list.Parent == this && !Destroying)
        {
            if (list.HasFocus) Manager?.SetFocus(this, announce: false, exact: true);
            RemoveChild(list, destroy: true);
        }
        matches = Array.Empty<TextSuggestion>();
        choice = 0;
        if (open) NotifyEdit("DismissSuggestions", false, SuggestionsDismissed);
    }

    private void ResetRecall() { historyIndex = -1; draft = null; }

    private void RememberInput(string text)
    {
        ResetRecall();
        DismissSuggestions();
        if (Sensitive || options == null || options.HistoryLimit <= 0 || string.IsNullOrWhiteSpace(text)) return;
        var history = options.History;
        history.Remove(text);
        history.Insert(0,text);
        if (history.Count > options.HistoryLimit) history.RemoveRange(options.HistoryLimit, history.Count-options.HistoryLimit);
    }

    private bool CanRecall() => CanCompose && !Sensitive && options?.HistoryLimit > 0 && options.History.Count > 0;
    public bool RecallInput(bool older)
    {
        if (!CanRecall() || options == null) return false;
        int next = historyIndex + (older ? 1 : -1);
        if (next < -1 || next >= options.History.Count) { Feedback.BoundaryCue?.Invoke(); return false; }
        if (historyIndex == -1) draft = Buffer;
        string text = next == -1 ? draft ?? "" : options.History[next];
        DismissSuggestions();
        if (!ReplaceCompletion(0, Buffer.Length, text)) return false;
        historyIndex = next;
        Say(Buffer.Length == 0 ? Services.T("edit.empty_draft") : Buffer);
        return true;
    }

    private bool ReplaceCompletion(int from, int to, string value)
    {
        replacing = true;
        try { return ReplaceRange(from, to, value); }
        finally { replacing = false; }
    }

    public void RefreshSuggestions() => Lookup(false);
    public void OpenSuggestions() => Lookup(true);
    private void Lookup(bool open)
    {
        if (replacing) return;
        if (!open) ResetRecall();
        var previous = matches;
        DismissSuggestions();
        if (options == null || Manager == null || Sensitive || !CanCompose) return;
        var text = Buffer;
        int caret = Cursor;
        int queryEnd = open && Selection.Length > 0 && options.Mode != CompletionMode.Suggest
            ? Math.Min(Selection.Anchor, caret) : text.Length;
        start = 0;
        end = text.Length;
        if (options.CompleteWord || options.FirstWordOnly)
        {
            start = end = caret;
            while (start > 0 && !char.IsWhiteSpace(text[start-1])) start--;
            while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
            if (options.FirstWordOnly && start != 0)
            {
                if (open) Say(Services.T("edit.no_suggestions"));
                return;
            }
        }
        string query = text.Substring(start, Math.Max(0, Math.Min(end, queryEnd)-start));
        if (!open && (options.CompleteWord || options.FirstWordOnly ? new System.Globalization.StringInfo(query).LengthInTextElements : CharacterCount) < options.MinimumLength)
            return;
        if (options.AsyncProvider == null && (open || options.DelayMilliseconds <= 0))
            ShowSuggestions(query, Array.Empty<string>(), previous, open);
        else
        {
            lookup = new CancellationTokenSource();
            _ = Fetch(Manager, options, text, caret, query, lookup.Token, previous, open);
        }
    }

    private async Task Fetch(UIManager manager, TextSuggestions source, string text, int caret, string query,
        CancellationToken token, TextSuggestion[] previous, bool open)
    {
        IEnumerable<string> items = Array.Empty<string>();
        try
        {
            if (!open && source.DelayMilliseconds > 0) await Task.Delay(source.DelayMilliseconds, token).ConfigureAwait(false);
            if (source.AsyncProvider != null) items = await source.AsyncProvider(query, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch { items = Array.Empty<string>(); }
        if (!token.IsCancellationRequested) manager.PostEdit(() =>
        {
            if (!token.IsCancellationRequested && Manager == manager && source == options && Buffer == text &&
                Cursor == caret && CanCompose && !Sensitive) ShowSuggestions(query, items, previous, open);
        });
    }

    private void ShowSuggestions(string query, IEnumerable<string> remote, TextSuggestion[] previous, bool open)
    {
        if (options == null) return;
        var strings = (options.IncludeHistory ? options.History.AsEnumerable() : Enumerable.Empty<string>())
            .Concat(options.Items).Concat(options.Provider?.Invoke(query) ?? Array.Empty<string>())
            .Concat(remote ?? Array.Empty<string>());
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = strings.Select(t => new TextSuggestion(t)).Concat(options.Choices?.Invoke(query) ?? Array.Empty<TextSuggestion>())
            .Where(t => t != null && !string.IsNullOrEmpty(t.Text) && t.Text != query && options.Matches(t.Text, query) && seen.Add(t.Text))
            .OrderBy(t => t.Text.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 :
                t.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 2);
        matches = results.Take(options.ResultLimit > 0 ? options.ResultLimit : int.MaxValue).ToArray();
        if (open)
        {
            if (matches.Length == 0) { Say(Services.T("edit.no_suggestions")); return; }
            var first = matches[0];
            if (!NotifyEdit("OpenSuggestions", true, SuggestionsOpening, first) || matches.FirstOrDefault() != first) return;
            SuggestionsOpen = true;
            if (!MountChoices()) { DismissSuggestions(); return; }
            NotifyEdit("OpenSuggestions", false, SuggestionsOpened, first);
            return;
        }
        if (!open && options.Mode != CompletionMode.Suggest && matches.Length > 0 && query.Length > 0 &&
            Cursor == end && Selection.Length == 0 && matches[0].Text.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            int anchor = Cursor;
            if (ReplaceCompletion(anchor, anchor, matches[0].Text.Substring(query.Length)))
            {
                end = Cursor;
                replacing = true;
                try { SetSelection(anchor, end); }
                finally { replacing = false; }
            }
        }
        if (options == null || Sensitive || options.Mode == CompletionMode.Append || previous.Select(t => t.Text).SequenceEqual(matches.Select(t => t.Text))) return;
        if (options.Announcement is SuggestionAnnouncement.Count or SuggestionAnnouncement.Both)
            Say(Services.T(matches.Length == 1 ? "edit.one_suggestion" : "edit.suggestion_count", ("count", matches.Length)));
        if (matches.Length > 0 && options.Announcement is SuggestionAnnouncement.First or SuggestionAnnouncement.Both)
            ReadSuggestion();
    }

    private sealed class ChoiceList(string id) : ListWidget(id)
    {
        internal override bool ParticipatesInExpansion => false;
        // Text input belongs to the draft only after the popup closes.
        public override bool OnCharInput(string text) => true;
    }

    public override bool IsChildVisible(Widget child) =>
        child == SuggestionList ? SuggestionsOpen : base.IsChildVisible(child);

    private bool MountChoices()
    {
        var list = new ChoiceList(Id + ":suggestions")
        {
            TrapInput = true, TypeToFindEnabled = false, ChildExpansion = ExpansionMode.None,
            Label = Services.T(matches.Length == 1 ? "edit.one_suggestion" : "edit.suggestion_count", ("count", matches.Length))
        };
        foreach (var id in new[] { UIActions.NextSuggestion, UIActions.PreviousSuggestion,
            UIActions.AcceptSuggestion, UIActions.DismissSuggestions })
            list.RegisterAction(GetAction(id)!);
        for (int i = 0; i < matches.Length; i++)
        {
            int index = i;
            var item = matches[i];
            var row = list.Add(new StaticText(list.Id + ":" + i)
            {
                Label = item.Label, Description = item.Description ?? ""
            });
            row.FocusChanging += (_, e) =>
            {
                if (list.HasFocus && !NotifyEdit("ChangeSuggestion", true, SuggestionChanging, item)) e.Cancel();
            };
            row.OnFocus.Subscribe(e =>
            {
                if (e.Direction != FocusDirection.Enter || e.When != EventWhen.Before || SuggestionList != list) return;
                bool moved = choice != index;
                choice = index;
                if (moved) NotifyEdit("ChangeSuggestion", false, SuggestionChanged, item);
            });
        }
        SuggestionList = list;
        AddChild(list);
        return Manager?.SetFocus(list.Children[0]) == true && list.HasFocus;
    }

    private void ReadSuggestion()
    {
        var item = matches[choice];
        Say(Services.T("edit.suggestion", ("text", item.Label), ("index", choice+1), ("total", matches.Length)));
        if (item.Description is { Length: > 0 } description) Say(description);
    }

    public bool AcceptSuggestion()
    {
        var item = CurrentSuggestion;
        if (item == null || !CanCompose || Sensitive ||
            !NotifyEdit("AcceptSuggestion", true, SuggestionAccepting, item) || CurrentSuggestion != item ||
            !ReplaceCompletion(start, end, item.Text)) return false;
        ResetRecall();
        DismissSuggestions();
        Say(item.Text);
        NotifyEdit("AcceptSuggestion", false, SuggestionAccepted, item);
        return true;
    }

    private void BindSuggestions()
    {
        void BindChoice(string id, string action, Action run, Func<bool> available, bool repeat = false) =>
            RegisterAction(new UIAction {
                Id = id, Group = ActionGroups.Editing, Description = action, AllowRepeat = repeat,
                Available = available, When = _ => available(), Action = e => { e.Prevent(); run(); }
            });
        void Move(int delta) => SuggestionList?.Navigate(delta);
        bool Open() => SuggestionsOpen;
        BindChoice("OpenSuggestions", "action.open_suggestions", OpenSuggestions, () => Suggestions != null && CanCompose && !Sensitive);
        BindChoice("NextSuggestion", "action.next_suggestion", () => Move(1), Open, true);
        BindChoice("PreviousSuggestion", "action.previous_suggestion", () => Move(-1), Open, true);
        BindChoice("AcceptSuggestion", "action.accept_suggestion", () => AcceptSuggestion(), Open);
        BindChoice("DismissSuggestions", "action.dismiss_suggestions", DismissSuggestions, Open);
        BindChoice("PreviousInput", "action.previous_input", () => RecallInput(true), CanRecall, true);
        BindChoice("NextInput", "action.next_input", () => RecallInput(false), CanRecall, true);
    }
}
