using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.Tutorials;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine.Networking;

namespace InkboundAccess.Screens
{
    internal sealed class ThanksScreen
    {
        private const string Source = "https://raw.githubusercontent.com/flat-arther/ModCredits/main/credits.json";
        private static ConfigEntry<bool> _acknowledged;
        private static ThanksScreen _automatic;
        private string[] _credits;
        private Action _ready;
        private UnityWebRequest _request;
        private readonly Widget _owner;

        internal ThanksScreen(Widget owner)
        {
            _owner = owner;
            owner?.Own(CancelRead);
        }

        private void CancelRead()
        {
            var request = _request;
            _request = null;
            request?.Dispose();
        }

        internal static void Initialize(ConfigFile config)
        {
            _acknowledged = config.Bind("Tutorial progress", "ThanksAcknowledged", false,
                "Whether the Inkbound Access thanks dialog has been dismissed.");
            Prepare();
        }

        private static void Prepare()
        {
            if (_acknowledged.Value || _automatic != null) return;
            var reader = _automatic = new ThanksScreen(null);
            reader.Read(result =>
            {
                if (result == null && reader._ready != null)
                {
                    Shutdown();
                    return;
                }
                reader._credits = result;
                if (result != null) reader._ready?.Invoke();
            });
        }

        internal static void Shutdown()
        {
            _automatic?.CancelRead();
            _automatic = null;
        }

        internal static void TrackStartupDialogs(MainMenuScreenVisual visual, Widget menu)
        {
            var manager = UIManager.Instance;
            Prepare();
            bool visited = false;
            ScreenLifecycle.Track(visual, menu, () =>
            {
                UpdateScreen.ShowWhenReady(visual, menu);
                if (!visited || visual == null || visual.IsVisible()) return;
                visited = false;
                Prepare();
            });
            menu.Listen(manager.OnFocusChanged, e =>
            {
                if (!visited && e.FocusedWidget?.Root == menu) ScreenLifecycle.Schedule(Visit);
            });
            menu.Own(() =>
            {
                if (_automatic?._ready != null && _automatic._credits == null) Shutdown();
                else if (_automatic != null) _automatic._ready = null;
            });

            void Visit()
            {
                if (visited || menu.Manager != manager || manager.ActiveRoot != menu || menu.IsHidden()) return;
                visited = true;
                WelcomeScreen.ShowWhenReady(visual, menu);
                if (_acknowledged.Value || _automatic == null) return;
                if (_automatic._request == null) Present();
                else _automatic._ready = () =>
                {
                    // Late results may go beneath Welcome, never over a menu already in use.
                    if (manager.Get(TutorialCatalog.Welcome) != null) Present();
                };
            }

            void Present()
            {
                if (menu.Manager != manager || menu.IsHidden() || _acknowledged.Value) return;
                var credits = _automatic._credits;
                Shutdown();
                if (credits != null) Show(menu, credits, visual);
            }
        }

        internal void Open()
        {
            Read(credits =>
            {
                if (_owner.Manager?.ActiveRoot != _owner) return;
                if (credits == null) ScreenReader.Say(Loc.T("thanks.unavailable"));
                else Show(_owner, credits);
            });
        }

        private void Read(Action<string[]> done)
        {
            if (_request != null) return;
            try
            {
                // Inkbound strips UnityWebRequest.Get. Use the same constructor as UnityHttpRequest.
                var request = _request = new UnityWebRequest(Source, "GET");
                request.downloadHandler = new DownloadHandlerBuffer();
                request.disposeDownloadHandlerOnDispose = true;
                request.timeout = 8;
                request.SendWebRequest().completed += _ =>
                {
                    if (_request != request) return;
                    string[] result = null;
                    try
                    {
                        if (request.result != UnityWebRequest.Result.Success) throw new FormatException(request.error);
                        result = Parse(request.downloadHandler.text);
                    }
                    catch (Exception ex) { Plugin.Log.LogWarning($"[Thanks] {ex.Message}"); }
                    ScreenLifecycle.Schedule(() =>
                    {
                        if (_request != request) return;
                        CancelRead();
                        done(result);
                    });
                };
            }
            catch (Exception ex)
            {
                CancelRead();
                Plugin.Log.LogWarning($"[Thanks] {ex.Message}");
                done(null);
            }
        }

        internal static string[] Parse(string json)
        {
            var data = (Dictionary<string, object>)Json.Parse(json);
            var games = (Dictionary<string, object>)data["games"];
            var game = (Dictionary<string, object>)games["inkbound"];
            string Lines(object value) => Message.Join("\n", ((List<object>)value)
                .Cast<string>().Select(s => Message.Raw(s.Trim())).ToArray()).Resolve();
            var special = Lines(game["specialThanks"]);
            if (string.IsNullOrWhiteSpace(special)) throw new FormatException("Missing Inkbound credits");
            return new[] { special, Lines(data["patreon"]) };
        }

        private static void Show(Widget owner, string[] credits, MainMenuScreenVisual visual = null)
        {
            var manager = UIManager.Instance;
            if (manager.Get("thanks") != null) return;
            var rows = new List<Widget>
            {
                new StaticText("thanks:special") { Label = Loc.T("thanks.special", new { credits = credits[0] }) }
            };
            if (credits[1].Length > 0)
                rows.Add(new StaticText("thanks:supporters") { Label = Loc.T("thanks.supporters", new { names = credits[1] }) });
            rows.Add(new StaticText("thanks:reopen") { Label = Loc.T("thanks.reopen") });
            Dialog dialog = null;
            void Dismiss()
            {
                if (manager.ActiveRoot != dialog) return;
                _acknowledged.Value = true;
                dialog.RemoveFromParent(destroy: true);
            }
            dialog = Dialog.Make("thanks", Loc.T("thanks.title"), rows, new[]
            {
                new Button("thanks:patreon", () => ExternalLinks.OpenBrowser(ExternalLinks.Patreon)) { Label = Loc.T("thanks.patreon") },
                new Button("thanks:discord", () => ExternalLinks.OpenBrowser(ExternalLinks.Discord)) { Label = Loc.T("thanks.discord") },
                new Button("thanks:continue", Dismiss) { Label = Loc.T("tutorial.continue") }
            }, defaultButton: 2);
            dialog.Layer = owner.GetLayer() + 1;
            dialog.Hidden = new Dynamic<bool>(() => owner.Manager != manager || owner.IsHidden());
            dialog.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Dismiss();
            });
            owner.Own(() => dialog.RemoveFromParent(destroy: true));
            if (visual != null) ScreenLifecycle.Track(visual, dialog);
            manager.Add(dialog, focusTarget: rows[0]);
        }
    }
}
