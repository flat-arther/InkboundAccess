using System;
using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Compiled with a unique assembly name for each invocation. Run executes on Unity's game thread.
public static class InkboundProbe
{
    public static string Run()
    {
        var ui = UIManager.Instance;
        return "Scene: " + SceneManager.GetActiveScene().name + Environment.NewLine +
            "Frame: " + Time.frameCount + Environment.NewLine +
            "Focus: " + ui?.FocusedWidget?.Id + Environment.NewLine +
            "Roots: " + string.Join(", ", ui.GetQueue().Select(root => root.Id)) + Environment.NewLine +
            "Held keys: " + string.Join(", ", Enum.GetValues(typeof(Key)).Cast<Key>().Where(ModInput.IsPressed));
    }
}
