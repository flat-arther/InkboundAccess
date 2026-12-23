using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine.Networking;

namespace InkboundAccess.Screens
{
    internal static class UpdateScreen
    {
        private const string Repository = "flat-arther/InkboundAccess";
        private static UnityWebRequest _request;
        private static string _pending;

        internal static void Check()
        {
            try
            {
                var request = _request = new UnityWebRequest(
                    "https://api.github.com/repos/" + Repository + "/releases/latest", "GET");
                request.downloadHandler = new DownloadHandlerBuffer();
                request.disposeDownloadHandlerOnDispose = true;
                request.timeout = 8;
                request.SendWebRequest().completed += _ => ScreenLifecycle.Schedule(() =>
                {
                    if (_request != request) return;
                    try
                    {
                        if (request.result == UnityWebRequest.Result.Success)
                            _pending = NewerVersion(request.downloadHandler.text, Plugin.Version);
                    }
                    catch (Exception ex) { Plugin.Log.LogDebug($"[Update] {ex.Message}"); }
                    finally { DisposeRequest(); }
                    if (_pending != null) MainMenuScreen.ShowPendingUpdate();
                });
            }
            catch (Exception ex)
            {
                DisposeRequest();
                Plugin.Log.LogDebug($"[Update] {ex.Message}");
            }
        }

        private static void DisposeRequest()
        {
            var request = _request;
            _request = null;
            request?.Dispose();
        }

        internal static void Shutdown()
        {
            _pending = null;
            DisposeRequest();
        }

        internal static string NewerVersion(string json, string current)
        {
            if (!(Json.Parse(json) is Dictionary<string, object> release) ||
                !release.TryGetValue("draft", out var draft) || !Equals(draft, false) ||
                !release.TryGetValue("prerelease", out var preview) || !Equals(preview, false) ||
                !release.TryGetValue("tag_name", out var name) || !(name is string tag) ||
                !Regex.IsMatch(tag, @"^v(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}\z")) return null;
            var number = tag.Substring(1);
            return Version.TryParse(number, out var latest) && Version.TryParse(current, out var installed)
                && latest > installed ? number : null;
        }

        internal static void ShowWhenReady(MainMenuScreenVisual visual, Widget menu)
        {
            if (_pending == null || menu?.Manager == null || menu.IsHidden()) return;
            var manager = menu.Manager;
            var latest = _pending;
            _pending = null;
            Dialog dialog = null;
            void Dismiss() => dialog.RemoveFromParent(destroy: true);
            dialog = Dialog.Make("update", Loc.T("update.title"), new[]
            {
                new StaticText("update:message") { Label = Loc.T("update.message", new { current = Plugin.Version, latest }) }
            }, new[]
            {
                new Button("update:changes", () => ExternalLinks.OpenBrowser(
                    "https://github.com/" + Repository + "/releases/tag/v" + latest)) { Label = Loc.T("update.changes") },
                new Button("update:continue", Dismiss) { Label = Loc.T("tutorial.continue") }
            }, defaultButton: 1);
            dialog.Layer = float.MaxValue;
            dialog.Hidden = new Dynamic<bool>(() => menu.Manager != manager || menu.IsHidden());
            dialog.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Dismiss();
            });
            menu.Own(() => dialog.RemoveFromParent(destroy: true));
            ScreenLifecycle.Track(visual, dialog);
            manager.Add(dialog);
        }
    }
}
