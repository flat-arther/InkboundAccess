#nullable enable annotations
#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NodeUI.Widgets;

public enum SuggestionMatch { Prefix, Substring, Fuzzy }

public sealed class TextSuggestions
{
    public IEnumerable<string> Items { get; set; } = Array.Empty<string>();
    public Func<string,IEnumerable<string>> Provider { get; set; }
    public Func<string,CancellationToken,Task<IEnumerable<string>>> AsyncProvider { get; set; }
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
    public TextSuggestions? Suggestions { get; set; }
    private CancellationTokenSource lookup;
    private string[] matches = Array.Empty<string>();
    private int choice;
    public IReadOnlyList<string> SuggestionItems => matches;
    public bool SuggestionsOpen => matches.Length > 0;
    public void DismissSuggestions()
    {
        var old = lookup;
        lookup = null;
        old?.Cancel();
        old?.Dispose();
        matches = Array.Empty<string>();
        choice = 0;
    }

    private void RememberInput(string text)
    {
        DismissSuggestions();
        var options = Suggestions;
        if (Sensitive || options == null || options.HistoryLimit <= 0 || text.Length == 0) return;
        options.History.Remove(text);
        options.History.Insert(0,text);
        if (options.History.Count > options.HistoryLimit) options.History.RemoveAt(options.History.Count-1);
    }

    public void RefreshSuggestions()
    {
        DismissSuggestions();
        var options = Suggestions;
        if (options == null || Sensitive || !CanCompose || CharacterCount < options.MinimumLength) return;
        if (options.AsyncProvider == null && options.DelayMilliseconds <= 0)
            ShowSuggestions(options, Buffer, Array.Empty<string>());
        else
        {
            lookup = new CancellationTokenSource();
            _ = Fetch(Manager, options, Buffer, lookup.Token);
        }
    }

    private async Task Fetch(UIManager manager, TextSuggestions options, string query, CancellationToken token)
    {
        IEnumerable<string> items = Array.Empty<string>();
        try
        {
            if (options.DelayMilliseconds > 0) await Task.Delay(options.DelayMilliseconds, token).ConfigureAwait(false);
            if (options.AsyncProvider != null) items = await options.AsyncProvider(query, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch { items = Array.Empty<string>(); }
        if (!token.IsCancellationRequested) manager.PostEdit(() =>
        {
            if (!token.IsCancellationRequested && Manager == manager && options == Suggestions && Buffer == query && CanCompose && !Sensitive)
                ShowSuggestions(options, query, items);
        });
    }

    private void ShowSuggestions(TextSuggestions options, string query, IEnumerable<string> remote)
    {
        matches = options.History.Concat(options.Items).Concat(options.Provider?.Invoke(query) ?? Array.Empty<string>())
            .Concat(remote ?? Array.Empty<string>()).Where(t => !string.IsNullOrEmpty(t) && t != query && options.Matches(t, query))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (SuggestionsOpen) ReadSuggestion();
    }
    private void ReadSuggestion() => Say(Host.T("edit.suggestion", ("text", matches[choice]), ("index", choice+1), ("total", matches.Length)));
    public bool AcceptSuggestion()
    {
        if (!SuggestionsOpen || !CanCompose || Sensitive) return false;
        string value = matches[choice];
        if (!ReplaceRange(0,Buffer.Length,value)) return false;
        DismissSuggestions();
        return true;
    }

    private void BindSuggestions()
    {
        void BindChoice(string id, string action, Action run) => RegisterAction(new UIAction {
            Id = id, Group = ActionGroups.Editing, Description = action,
            Available = () => SuggestionsOpen, When = _ => SuggestionsOpen,
            Action = e => { e.Prevent(); run(); }
        });
        void Move(int delta) { choice = (choice + delta + matches.Length) % matches.Length; ReadSuggestion(); }
        BindChoice("NextSuggestion", "action.next_suggestion", () => Move(1));
        BindChoice("PreviousSuggestion", "action.previous_suggestion", () => Move(-1));
        BindChoice("AcceptSuggestion", "action.accept_suggestion", () => AcceptSuggestion());
        BindChoice("DismissSuggestions", "action.dismiss_suggestions", DismissSuggestions);
    }
}
