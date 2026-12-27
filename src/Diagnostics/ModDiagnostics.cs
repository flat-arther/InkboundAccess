using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Speech;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace InkboundAccess.Diagnostics
{
    internal static class ModDiagnostics
    {
        internal static Dictionary<string, object> Snapshot(bool includeTree)
        {
            var ui = UIManager.Instance;
            var data = DevContext.Object("frame", Time.frameCount, "scene", SceneManager.GetActiveScene().name,
                "gameState", DevContext.App?.GetGameFsmRo().GetGameState().ToString(),
                "runInBackground", Application.runInBackground,
                "windowFocused", Application.isFocused,
                "focused", WidgetData(ui?.FocusedWidget), "path", ui?.CurrentPath.Select(w => w.Id).ToArray(),
                "roots", ui?.GetQueue().Select(WidgetData).ToArray(), "reader", ScreenReader.ActiveReader);
            if (includeTree && ui != null)
            {
                var nodes = ui.GetQueue().SelectMany(w => w.Walk()).Take(2001).ToArray();
                data["truncated"] = nodes.Length > 2000;
                data["widgets"] = nodes.Take(2000).Select(WidgetData).ToArray();
            }
            return data;
        }

        internal static object NativeFocus()
        {
            var current = EventSystem.current?.currentSelectedGameObject;
            return current == null ? null : Describe(current.transform);
        }

        internal static object InspectGui()
        {
            var nodes = UnityEngine.Object.FindObjectsOfType<Canvas>()
                .Where(canvas => canvas.isRootCanvas && canvas.isActiveAndEnabled)
                .SelectMany(canvas => canvas.GetComponentsInChildren<RectTransform>())
                .Take(1001).ToArray();
            return DevContext.Object("truncated", nodes.Length > 1000, "nodes", nodes.Take(1000).Select(Describe).ToArray());
        }

        private static object Describe(Transform transform)
        {
            var path = new Stack<string>();
            for (var node = transform; node != null; node = node.parent) path.Push(node.name);
            var group = transform.GetComponent<CanvasGroup>();
            var text = transform.GetComponent<TMP_Text>()?.text ?? transform.GetComponent<Text>()?.text;
            if (text?.Length > 512) text = text.Substring(0, 512);
            return DevContext.Object("path", string.Join("/", path), "text", text, "alpha", group?.alpha,
                "components", transform.GetComponents<Component>().Where(component => component != null)
                    .Select(component => component.GetType().Name).ToArray());
        }

        private static object WidgetData(Widget widget)
        {
            if (widget == null) return null;
            var data = DevContext.Object("id", widget.Id, "parent", widget.Parent?.Id, "type", widget.GetType().Name);
            try
            {
                data["label"] = widget.GetLabel();
                data["value"] = widget.GetValue();
                data["description"] = widget.GetDescription();
                data["state"] = widget.GetState();
                data["role"] = widget.Role;
                var state = widget.GetAccessibilityState();
                data["hidden"] = !state.Visible;
                data["enabled"] = state.Enabled;
                data["checked"] = state.Checked?.ToString();
                data["expanded"] = state.Expanded;
                data["selected"] = state.Selected;
                data["busy"] = state.Busy;
                data["focusKey"] = widget.EffectiveFocusKey;
                data["focusable"] = widget.Focusable;
            }
            catch (Exception e) { data["error"] = e.Message; }
            return data;
        }

    }
}
