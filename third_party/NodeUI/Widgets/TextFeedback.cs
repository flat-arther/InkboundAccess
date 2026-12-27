#nullable enable
using System;
using System.Linq;

namespace NodeUI.Widgets;

public enum TextEcho { Characters, Words, Both, None }
public enum PunctuationEcho { All, None, Some }

public sealed class TextFeedback
{
    public TextEcho Echo { get; set; }
    public PunctuationEcho Punctuation { get; set; }
    public bool Capitals { get; set; }
    public bool SpeakDeletion { get; set; } = true;
    public bool SpeakPaste { get; set; } = true;
    public bool SpeakNavigation { get; set; } = true;
    public bool SpeakIndentation { get; set; }
    public int[] RemainingThresholds { get; set; } = Array.Empty<int>();
    public Action? RejectionCue { get; set; }
    public Action? BoundaryCue { get; set; }
    public Action? SensitiveCue { get; set; }
}

public partial class EditBox
{
    public TextFeedback Feedback { get; } = new();
    public string Placeholder { get; set; } = "";
    public char MaskCharacter { get; set; } = '*';
    public bool AnnouncePasswordLength { get; set; }
    public bool Revealed { get; private set; }
    public bool CanReveal { get; set; }
    private bool sensitive;
    private int previousLimit;
    public bool Sensitive
    {
        get => sensitive;
        set
        {
            if (sensitive == value) return;
            DismissSuggestions();
            ResetRecall();
            sensitive = value;
            Revealed = false;
            if (value) { previousLimit = HistoryLimit; HistoryLimit = 0; search = ""; Suggestions?.History.Clear(); }
            else HistoryLimit = previousLimit;
            ClearHistory();
        }
    }
    public void UsePassword(bool pin = false)
    {
        Sensitive = true;
        Multiline = false;
        Mode = pin ? EditMode.Digits : EditMode.Normal;
    }
    public bool Reveal()
    {
        if (!CanReveal || !Sensitive || !HasFocus || !Route("Reveal", true)) return false;
        Revealed = true;
        Route("Reveal", false);
        return true;
    }
    public void Conceal() => Revealed = false;
    public string DisplayText => Sensitive ? Revealed ? Buffer : Mask(Buffer) : FormattedText;

    public void ReadCounts()
    {
        if (Sensitive && !AnnouncePasswordLength) return;
        Say(Services.T("edit.counts", ("characters", CharacterCount), ("words", WordCount)));
        if (Remaining.HasValue) Say(Services.T("edit.remaining", ("count", Remaining.Value)));
    }
    public void ReadPosition()
    {
        if (Sensitive && !AnnouncePasswordLength) return;
        Say(Services.T("edit.location", ("line", CurrentLine + 1), ("column", Layout.Column(CurrentLine,Cursor) + 1),
            ("selected", Measure(GetSelectedText()))));
    }

    private void EchoInput(string accepted)
    {
        if (Feedback.Echo == TextEcho.None || accepted.Length == 0) return;
        if (Sensitive)
        {
            if (Feedback.SensitiveCue != null) Feedback.SensitiveCue();
            else Say(MaskCharacter.ToString());
            return;
        }
        if (Feedback.Echo is TextEcho.Words or TextEcho.Both && char.IsWhiteSpace(accepted[0]) && Cursor > accepted.Length)
        {
            int end = Cursor - accepted.Length;
            int start = Layout.WordLeft(end);
            if (end > start) Say(Buffer.Substring(start,end-start));
        }
        if (Feedback.Echo == TextEcho.Words) return;
        if (char.IsPunctuation(accepted,0) && (Feedback.Punctuation == PunctuationEcho.None ||
            Feedback.Punctuation == PunctuationEcho.Some && !".,!?".Contains(accepted))) return;
        Say(Feedback.Capitals && char.IsUpper(accepted,0)
            ? Services.T("edit.capital", ("letter", accepted)) : SpeakableChar(accepted));
    }

    private void CheckRemaining(string previous)
    {
        if (!MaxLength.HasValue || Feedback.RemainingThresholds.Length == 0 || Sensitive && !AnnouncePasswordLength) return;
        int left = MaxLength.Value - CharacterCount;
        int old = MaxLength.Value - Measure(previous);
        if (Feedback.RemainingThresholds.Any(n => old > n && left <= n))
            Say(Services.T("edit.remaining", ("count", left)));
    }
}
