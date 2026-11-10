using System;
using InkboundAccess.Exploration;
using InkboundAccess.Screens;
using InkboundAccess.UI;

static class Program
{
    static int checks, submits;
    static Widget root;
    static UIManager manager;
    static bool current;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static void Setup(bool waiting = true)
    {
        DraftSubmission.Shutdown(); submits = 0; current = true;
        manager = new UIManager(); root = new Widget { Manager = manager }; manager.ActiveRoot = root;
        WorldModel.Application = new Application();
        WorldModel.Application.GamepadUIContextSystem.WaitForTransition = waiting;
    }
    static void Request() => DraftSubmission.Submit(root, () => current, () => submits++);
    static void Ready() { WorldModel.Application.GamepadUIContextSystem.WaitForTransition = false; DraftSubmission.Tick(); }
    static void Main()
    {
        Setup(false); Request(); Check(submits == 1, "Ready native submit delayed");
        DraftSubmission.Tick(); Check(submits == 1, "Completed action repeated");
        Setup(); Request(); DraftSubmission.Tick(); Check(submits == 0, "Transition swallowed an early submit");
        DraftSubmission.Submit(root, () => true, () => submits += 100);
        Ready(); Check(submits == 1, "Pending activation was duplicated or replaced");
        Ready(); Check(submits == 1, "Queued submit repeated");
        Setup(); Request(); manager.ActiveRoot = new Widget(); DraftSubmission.Tick(); manager.ActiveRoot = root;
        Ready(); Check(submits == 0, "Action survived a modal/root change");
        Request(); Check(submits == 1, "Canceled modal action prevented a fresh activation");
        Setup(); Request(); current = false; Ready(); current = true; DraftSubmission.Tick();
        Check(submits == 0, "Action survived replacement data/generation or loss of eligibility");
        Request(); Check(submits == 1, "Stale action prevented a fresh activation");
        Setup(); Request(); root.Destroyed = true; Ready(); Check(submits == 0, "Destroyed root submitted");
        Setup(); Request(); root.Manager = null; Ready(); Check(submits == 0, "Unmounted root submitted");
        Setup(); Request(); root.Manager = new UIManager(); Ready(); Check(submits == 0, "Different manager inherited submit");
        Setup(); Request(); DraftSubmission.Shutdown(); Ready(); Check(submits == 0, "Shutdown retained submit");
        Setup(false); current = false; Request(); Check(submits == 0, "Invalid initial selection submitted");
        Setup(false); manager.ActiveRoot = null; Request(); Check(submits == 0, "Inactive root submitted");
        Setup(false);
        try { DraftSubmission.Submit(root, () => true, () => { throw new InvalidOperationException(); }); }
        catch (InvalidOperationException) { }
        Request(); Check(submits == 1, "Failed submission retained pending state");
        Setup(); Request(); WorldModel.Application = null; DraftSubmission.Tick();
        Check(submits == 1, "Absent gamepad service blocked fixture/native submit");
        Console.WriteLine($"PASS: {checks} production draft submission checks; no game, input or speech.");
    }
}
namespace InkboundAccess.UI
{
    public class Widget { public UIManager Manager; public bool Destroyed; }
    public class UIManager { public Widget ActiveRoot; }
}
namespace InkboundAccess.Exploration
{
    static class WorldModel { internal static Application Application; }
    class Application { internal readonly GamepadState GamepadUIContextSystem = new GamepadState(); }
    class GamepadState { internal bool WaitForTransition; }
}
