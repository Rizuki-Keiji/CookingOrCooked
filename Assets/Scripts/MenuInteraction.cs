using UnityEngine;

// Shared state so the menu does not move or close while the player is touching it.
public static class MenuInteraction
{
    static float lastTouchTime = -10f;
    static int hoverCount;

    public static void Touch() { lastTouchTime = Time.unscaledTime; }
    public static void HoverEnter() { hoverCount++; Touch(); }
    public static void HoverExit() { hoverCount = Mathf.Max(0, hoverCount - 1); Touch(); }
    public static void ResetHover() { hoverCount = 0; }

    // FIX: called every frame by MenuSensor while a fingertip is close to the menu panel,
    // so ANY poke (background, scroll list, sub menus) keeps the menu still, not only the 3 main buttons.
    public static void HandNear() { Touch(); }

    // True while a finger/ray is on the menu, and for a short time after.
    public static bool IsBusy(float grace = 0.6f) => hoverCount > 0 || Time.unscaledTime - lastTouchTime < grace;
}
