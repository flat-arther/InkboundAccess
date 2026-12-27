#nullable enable annotations
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NodeUI.Widgets;

public sealed class ValidationResult(string? message = null, string? code = null)
{
    public string? Message { get; } = message;
    public string? Code { get; } = code;
    public bool Valid => string.IsNullOrEmpty(Message);
}

public sealed class TextEditEvent : EventArgs
{
    public string Previous { get; internal set; } = default!;
    public string Proposed { get; set; } = default!;
    public string Inserted { get; internal set; } = default!;
    public TextSelection Range { get; internal set; }
    public string Origin { get; internal set; } = default!;
    public bool Cancel { get; set; }
}

public partial class EditBox
{
    public event EventHandler<TextEditEvent>? TextChanging, TextChanged;
    public event EventHandler<OperationEvent>? EditingStarting, EditingStarted, Committing, Committed,
        Cancelling, Cancelled, CaretMoving, CaretMoved, SelectionChanging, SelectionChanged,
        Pasting, Pasted, Copying, Copied, Cutting, Cut, Undoing, Undone, Redoing, Redone,
        Validating, Validated, ValidationFailed;

    private void ReleaseEditHandlers()
    {
        TextChanging = TextChanged = null;
        InputRejected = LimitReached = null;
        EditingStarting = EditingStarted = Committing = Committed = Cancelling = Cancelled =
            CaretMoving = CaretMoved = SelectionChanging = SelectionChanged = Pasting = Pasted =
            Copying = Copied = Cutting = Cut = Undoing = Undone = Redoing = Redone =
            Validating = Validated = ValidationFailed = null;
    }

    private bool NotifyEdit(string name, bool before, EventHandler<OperationEvent>? handler, object? detail = null)
    {
        var e = new OperationEvent(this, name, detail, before, Manager?.CurrentOrigin ?? ActionOrigin.Programmatic);
        handler?.Invoke(this, e);
        return !e.Cancelled && !Destroyed;
    }

    public List<Func<string, ValidationResult>> Validators { get; } = new();
    public Func<string,CancellationToken,Task<ValidationResult>>? AsyncValidator { get; set; }
    public bool ValidateWhileTyping { get; set; }
    public bool ValidateOnFocusLeave { get; set; }
    public bool AnnounceValidation { get; set; } = true;
    public ValidationResult LastValidation { get; private set; } = new();
    public bool IsValidating => validation != null;
    private CancellationTokenSource? validation;

    private void StopValidation()
    {
        var old = validation;
        validation = null;
        old?.Cancel();
        old?.Dispose();
    }

    private ValidationResult CheckText(string text)
    {
        ValidationResult Error(string code) => new(Services.T("edit." + code), code);
        if (Required.Get() && string.IsNullOrWhiteSpace(text)) return Error("required");
        if (Measure(text) < MinLength || Words(text) < MinWords) return Error("short");
        if (Measure(text) > MaxLength || MaxWords.HasValue && Words(text) > MaxWords ||
            MaxLines.HasValue && text.Count(c => c == '\n') + 1 > MaxLines) return Error("limit");
        if (text.Length > 0)
        {
            if (InputMask != null && !InputMask.Accepts(text, true)) return Error("invalid");
            if (Numeric && (!ValidSyntax(text) || !decimal.TryParse(text, NumberStyles.AllowLeadingSign |
                NumberStyles.AllowDecimalPoint, Culture, out var number) || number < Minimum || number > Maximum))
                return Error("number");
            if (Mode == EditMode.Email && (text.IndexOf('@') <= 0 || text.EndsWith("@", StringComparison.Ordinal)
                || text.Count(c => c == '@') != 1)) return Error("invalid");
            if (Mode == EditMode.Url && !Uri.TryCreate(text, UriKind.Absolute, out _)) return Error("invalid");
            if (Mode == EditMode.Phone && !text.Any(char.IsDigit)) return Error("invalid");
        }
        foreach (var check in Validators)
        {
            var result = check(text);
            if (result != null && !result.Valid) return result;
        }
        return new ValidationResult(CommitValidator?.Invoke(text));
    }

    public bool Validate() => ValidateText(Buffer, false);

    private bool ValidateText(string text, bool commit)
    {
        StopValidation();
        var snapshot = Buffer;
        if (!NotifyEdit("Validate", true, Validating) || Buffer != snapshot) return false;
        var result = CheckText(text);
        if (Destroyed || Buffer != snapshot) return false;
        if (!result.Valid || AsyncValidator == null) return FinishValidation(text, result, commit);
        var manager = Manager;
        if (manager == null) throw new InvalidOperationException("Async validation requires a mounted editor.");
        validation = new CancellationTokenSource();
        _ = RunValidation(manager, text, commit, validation, validation.Token, manager.CurrentOrigin);
        return false;
    }

    private async Task RunValidation(UIManager manager, string text, bool commit, CancellationTokenSource request, CancellationToken token, ActionOrigin origin)
    {
        ValidationResult? result;
        try { result = await AsyncValidator!(text, token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch { result = null; }
        if (token.IsCancellationRequested) return;
        manager.PostEdit(() =>
        {
            if (validation != request || Manager != manager || Destroyed) return;
            using var scope = new UIManager.OriginScope(manager, origin);
            validation = null;
            request.Dispose();
            FinishValidation(text, result ?? new ValidationResult(Services.T("edit.invalid")), commit);
        });
    }

    private bool FinishValidation(string text, ValidationResult result, bool commit)
    {
        var snapshot = Buffer;
        if (!result.Valid || !LastValidation.Valid) ValidationError = result.Message ?? "";
        LastValidation = result;
        NotifyEdit("Validate", false, Validated, result);
        if (Destroyed || snapshot != Buffer) return false;
        if (!result.Valid)
        {
            NotifyEdit("ValidationFailed", false, ValidationFailed, result);
            if (AnnounceValidation && HasFocus) Say(result.Message ?? Services.T("edit.invalid"));
            return false;
        }
        return !commit || CommitValidated(text);
    }
}
