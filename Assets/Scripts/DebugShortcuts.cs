using UnityEngine;
using UnityEngine.InputSystem;

// One switch for every keyboard debug shortcut (B, Z/X, T, M, 1-9, R, gesture key).
// Turn it off from Tools > Cooking MR > Debug Panel when the Meta XR Simulator uses the same keys.
public static class DebugShortcuts
{
    const string KeyboardPref = "CookingMR.Debug.KeyboardShortcuts";
    const string MousePref = "CookingMR.Debug.MouseUI";

    static int keyboardCache = -1, mouseCache = -1;

    public static bool KeyboardEnabled
    {
        get { if (keyboardCache < 0) keyboardCache = PlayerPrefs.GetInt(KeyboardPref, 1); return keyboardCache == 1; }
        set { keyboardCache = value ? 1 : 0; PlayerPrefs.SetInt(KeyboardPref, keyboardCache); PlayerPrefs.Save(); }
    }

    // Mouse clicks on the world-space menus (see DebugMouseUI). Editor only.
    public static bool MouseUIEnabled
    {
        get { if (mouseCache < 0) mouseCache = PlayerPrefs.GetInt(MousePref, 1); return mouseCache == 1; }
        set { mouseCache = value ? 1 : 0; PlayerPrefs.SetInt(MousePref, mouseCache); PlayerPrefs.Save(); }
    }

    // Use this instead of Keyboard.current in gameplay scripts: it is null while shortcuts are off.
    public static Keyboard Keyboard => KeyboardEnabled ? Keyboard.current : null;

    // "Simulate cooking gesture" button in the Debug Panel (replaces holding the gesture key).
    public static bool SimulateGestureHeld;
    static bool gesturePressPending;
    public static void SetSimulateGesture(bool held)
    {
        if (held && !SimulateGestureHeld) gesturePressPending = true;
        SimulateGestureHeld = held;
    }
    public static bool ConsumeGesturePress()
    {
        if (!gesturePressPending) return false;
        gesturePressPending = false;
        return true;
    }
}
