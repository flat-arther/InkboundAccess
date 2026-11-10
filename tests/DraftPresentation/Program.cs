using System;
using System.Reflection;
using InkboundAccess.Screens;
using ShinyShoe;

// Runs the production readiness/lifecycle helper with controlled native visual stand-ins.
static class Program
{
    static int checks;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static void Main()
    {
        var draft = new UpgradeDraftScreenVisual { IsVideoPlaying = true, draftLockTimeRemaining = 5,
            tryLoadNextUpdate = true, WaiterActive = true };
        int completions = 0;
        draft.OnIntroAnimationCompleted = () => completions++;
        Check(DraftPresentation.CanBrowse(draft), "Intro/video/timer blocked initialized draft data");
        Check(completions == 0 && draft.WaiterActive && draft.tryLoadNextUpdate, "Browsing altered the visual intro");
        draft.IsAnyEntryLoading = true;
        Check(DraftPresentation.CanBrowse(draft), "Loading card graphics blocked prepared draft data");
        draft.IsAnyEntryLoading = false; draft.isLocked = true;
        Check(!DraftPresentation.CanBrowse(draft), "Transaction lock bypassed");
        draft.isLocked = false; draft.Interactable = false;
        Check(!DraftPresentation.CanBrowse(draft), "Modal ownership bypassed");
        draft.Interactable = true; draft.IsOutroVideoPlaying = true;
        Check(!DraftPresentation.CanBrowse(draft), "Outro accepted draft interaction");
        draft.IsOutroVideoPlaying = false; draft.Visible = false;
        Check(!DraftPresentation.CanBrowse(draft), "Invisible draft accepted interaction");
        draft.Visible = true; draft.IsTweenableActive = false;
        Check(!DraftPresentation.CanBrowse(draft), "Inactive draft accepted interaction");
        draft.IsTweenableActive = true;
        DraftPresentation.PrepareForAction(draft);
        Check(!draft.WaiterActive && !draft.tryLoadNextUpdate, "Early selection left an intro waiter or scheduled intro");
        Check(draft.IsDraftDoneOpening && draft.draftLockTimeRemaining == 0 && completions == 1,
            "Early selection did not complete required native bookkeeping");
        Check(draft.IsVideoPlaying, "Early interaction unnecessarily stopped the visual intro");
        DraftPresentation.PrepareForAction(draft);
        Check(completions == 1, "Repeated preparation duplicated native completion");
        draft.IsDraftDoneOpening = false; draft.WaiterActive = true; draft.tryLoadNextUpdate = true;
        typeof(DraftPresentation).GetMethod("Closing", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { draft, false });
        draft.FinishIntro();
        Check(!draft.WaiterActive && !draft.tryLoadNextUpdate && !draft.IsDraftDoneOpening && completions == 1,
            "Late intro callback reopened/completed a closing draft");
        draft.WaiterActive = true; draft.tryLoadNextUpdate = true; draft.ForceCheckMouseOverCards = true;
        typeof(DraftPresentation).GetMethod("ReplacingData", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { draft });
        Check(!draft.WaiterActive && !draft.tryLoadNextUpdate && !draft.ForceCheckMouseOverCards,
            "Reroll/new data retained callbacks from the old draft");
        draft.OnIntroAnimationCompleted = () => { completions++; DraftPresentation.PrepareForAction(draft); };
        DraftPresentation.PrepareForAction(draft);
        Check(completions == 2, "Reentrant completion ran more than once");
        draft.WaiterActive = true;
        typeof(DraftPresentation).GetMethod("Closing", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { draft, true });
        Check(draft.WaiterActive, "Opening hook canceled its own visual intro");

        var swap = new SwapScreenVisual { IsVideoPlaying = true, IsScreenOpening = true };
        var card = new CardUI { AbilityData = new object() };
        Check(DraftPresentation.CanBrowse(swap, card), "Replacement intro blocked ready incoming data");
        card.IsLoading = true;
        Check(DraftPresentation.CanBrowse(swap, card), "Replacement waited for graphics despite ready binding data");
        card.AbilityData = null;
        Check(!DraftPresentation.CanBrowse(swap, card), "Replacement accepted a card without binding/item data");
        card.ItemData = new object();
        Check(!DraftPresentation.CanBrowse(swap, null), "Replacement accepted missing incoming card");
        Check(DraftPresentation.CanBrowse(swap, null, true), "Modification incorrectly requires an incoming card");
        swap.isLocked = true;
        Check(!DraftPresentation.CanBrowse(swap, null, true), "Modification bypassed transaction lock");
        swap.isLocked = false; swap.IsOutroVideoPlaying = true; card.IsLoading = false;
        Check(!DraftPresentation.CanBrowse(swap, card), "Replacement outro accepted interaction");
        swap.IsOutroVideoPlaying = false; swap.Interactable = false;
        Check(!DraftPresentation.CanBrowse(swap, card), "Replacement bypassed modal ownership");
        swap.Interactable = true;
        DraftPresentation.PrepareForAction(swap);
        Check(!swap.IsScreenOpening && swap.IsVideoPlaying, "Replacement preparation disturbed playback or retained opening state");
        Check(!DraftPresentation.CanBrowse((UpgradeDraftScreenVisual)null) && !DraftPresentation.CanBrowse(null, card),
            "Missing native visual accepted interaction");
        Console.WriteLine($"PASS: {checks} production draft/replacement readiness and intro-lifecycle checks; no Unity, input or speech.");
    }
}
namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class HarmonyPatch : Attribute { public HarmonyPatch() {} public HarmonyPatch(Type type, string name) {} }
    public class HarmonyPrefix : Attribute {}
}
namespace InkboundAccess
{
    static class Plugin { internal static readonly Logger Log = new Logger(); }
    sealed class Logger { public void LogError(string text) { throw new Exception(text); } }
}
namespace ShinyShoe
{
    public class CardUI { public bool IsLoading; public object AbilityData, ItemData; }
    public class UpgradeDraftScreenVisual
    {
        public bool Visible = true, Interactable = true, IsTweenableActive = true;
        public bool IsOutroVideoPlaying, isLocked, IsAnyEntryLoading, tryLoadNextUpdate, IsDraftDoneOpening;
        public bool ForceCheckMouseOverCards, IsVideoPlaying, WaiterActive;
        public float draftLockTimeRemaining;
        public Action OnIntroAnimationCompleted;
        public bool IsVisible() => Visible;
        public bool IsInteractable() => Interactable;
        public void KillCoroutine() => WaiterActive = false;
        public void FinishIntro() { if (!WaiterActive) return; IsDraftDoneOpening = true; OnIntroAnimationCompleted?.Invoke(); }
        public void Set() {} public void SetContainerActive(bool setActive) {}
    }
    public class SwapScreenVisual
    {
        public bool Visible = true, Interactable = true, IsTweenableActive = true;
        public bool IsOutroVideoPlaying, isLocked, IsScreenOpening, IsVideoPlaying;
        public bool IsVisible() => Visible;
        public bool IsInteractable() => Interactable;
    }
}
