using System;
using HarmonyLib;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using TMPro;

namespace InkboundAccess.Screens
{
    /// <summary>The native startup scene's legal text, for its visible lifetime.</summary>
    [HarmonyPatch]
    internal static class StartupNotice
    {
        private static TMP_Text _text;
        private static StaticText _root;

        internal static void Tick()
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            if (_text == null || !_text.isActiveAndEnabled)
            {
                Remove();
                return;
            }
            if (_root != null || string.IsNullOrWhiteSpace(GameText.Of(_text))) return;
            _root = new StaticText("startup:legal")
            {
                Label = new Dynamic<string>(() => GameText.Of(_text)),
                Layer = 80,
            };
            manager.Add(_root);
        }

        private static void Remove()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
        }

        internal static void Shutdown()
        {
            Remove();
            _text = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameStartup), "Start")]
        private static void Started(GameStartup __instance)
        {
            try
            {
                Shutdown();
                var legal = __instance.loadingScreenImage.Find(
                    "FakeLoadingScreen/First Load Legal Information/Legalese");
                _text = legal != null ? legal.GetComponent<TMP_Text>() : null;
            }
            catch (Exception error) { Plugin.Log.LogError($"[StartupNotice] {error}"); }
        }
    }
}
