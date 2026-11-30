using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// EDITOR DEBUG: lets the mouse hover, click, drag and scroll the world-space menus
// (main menu buttons, mission list, sub menus, Exit Yes/No) in the Game view.
// It sends the same pointer events a poke or ray would, so PhysicalMenuButton, MissionMenuButton,
// BodyLockedUI and normal UI Buttons all react exactly like in VR.
// Creates itself automatically in Play mode inside the editor. Never runs in the Quest build.
// Turn it on/off in Tools > Cooking MR > Debug Panel.
[DefaultExecutionOrder(100)]
public class DebugMouseUI : BaseRaycaster
{
    public enum MouseButtonChoice { Left, Middle, Right }

    [Tooltip("Which mouse button presses the menu. Pick Middle if the Meta XR Simulator already uses Left.")]
    public MouseButtonChoice clickButton = MouseButtonChoice.Left;
    [Tooltip("Empty = Camera.main (the headset camera)")]
    public Camera cameraOverride;
    [Tooltip("Pixels the mouse must move while held before it counts as a drag (scrolls the mission list)")]
    public float dragThresholdPixels = 10f;
    [Tooltip("Mouse wheel over the mission list jumps to the next/previous mission")]
    public bool wheelScrollsMissionList = true;

    const int PointerId = -4242; // unique id so it never mixes with poke/ray pointers

    Camera cam;
    PointerEventData data;
    bool pressing;

    public override Camera eventCamera => cam;

    // This component only provides the camera for drag math. It never adds hits to the real EventSystem.
    public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList) { }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (!Application.isEditor) return;
        if (FindFirstObjectByType<DebugMouseUI>(FindObjectsInactive.Include) != null) return;
        var go = new GameObject("[Debug] Mouse UI");
        DontDestroyOnLoad(go);
        go.AddComponent<DebugMouseUI>();
    }

    protected override void Awake()
    {
        base.Awake();
        if (!Application.isEditor) { enabled = false; return; }
    }

    protected override void OnDisable()
    {
        ReleaseAll();
        base.OnDisable();
    }

    UnityEngine.InputSystem.Controls.ButtonControl ClickControl(Mouse m)
    {
        switch (clickButton)
        {
            case MouseButtonChoice.Middle: return m.middleButton;
            case MouseButtonChoice.Right: return m.rightButton;
            default: return m.leftButton;
        }
    }

    void Update()
    {
        var mouse = Mouse.current;
        if (!DebugShortcuts.MouseUIEnabled || mouse == null) { ReleaseAll(); return; }

        cam = cameraOverride != null ? cameraOverride : Camera.main;
        if (cam == null) { ReleaseAll(); return; }

        if (data == null) data = new PointerEventData(EventSystem.current) { pointerId = PointerId };

        Vector2 pos = mouse.position.ReadValue();
        bool inside = pos.x >= 0 && pos.y >= 0 && pos.x <= Screen.width && pos.y <= Screen.height;

        data.Reset();
        data.button = PointerEventData.InputButton.Left; // menus listen for "left" clicks
        data.delta = pos - data.position;
        data.position = pos;

        RaycastResult hit = default;
        GameObject over = inside ? RaycastMenus(pos, out hit) : null;
        data.pointerCurrentRaycast = hit;

        HandleEnterExit(over);

        var btn = ClickControl(mouse);
        if (btn.wasPressedThisFrame && over != null) Press(over, pos);
        if (pressing && btn.isPressed) Drag(pos);
        if (pressing && btn.wasReleasedThisFrame) Release(over);

        float wheel = mouse.scroll.ReadValue().y;
        if (wheelScrollsMissionList && over != null && Mathf.Abs(wheel) > 0.01f)
        {
            var snapper = over.GetComponentInParent<LevelSnapScroller>();
            if (snapper != null)
            {
                MenuInteraction.Touch();
                int count = snapper.levelItems != null ? snapper.levelItems.Length : 0;
                int next = snapper.CurrentIndex + (wheel > 0 ? -1 : 1);
                if (count == 0 || (next >= 0 && next < count)) snapper.SnapTo(next);
            }
        }
    }

    // ---------- Raycast every world-space menu canvas ----------
    GameObject RaycastMenus(Vector2 screenPos, out RaycastResult best)
    {
        best = default;
        GameObject bestGo = null;
        float bestDist = float.MaxValue;
        int bestDepth = int.MinValue;

        Ray ray = cam.ScreenPointToRay(screenPos, Camera.MonoOrStereoscopicEye.Mono);

        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.isActiveAndEnabled || canvas.renderMode == RenderMode.ScreenSpaceOverlay) continue;

            var graphics = GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);
            for (int i = 0; i < graphics.Count; i++)
            {
                var g = graphics[i];
                if (g == null || !g.isActiveAndEnabled || !g.raycastTarget || g.depth == -1 || g.canvasRenderer.cull) continue;

                var rt = g.rectTransform;
                var plane = new Plane(rt.forward, rt.position);
                if (!plane.Raycast(ray, out float dist) || dist < cam.nearClipPlane) continue;

                Vector3 world = ray.GetPoint(dist);
                Vector2 local = rt.InverseTransformPoint(world);
                if (!rt.rect.Contains(local)) continue;
                if (!g.Raycast(screenPos, cam)) continue; // masks, CanvasGroup "blocks raycasts", alpha hit test

                // Nearest surface wins; on the same surface, the graphic drawn on top wins.
                bool closer = dist < bestDist - 0.002f;
                bool sameSurfaceOnTop = Mathf.Abs(dist - bestDist) <= 0.002f && g.depth > bestDepth;
                if (!closer && !sameSurfaceOnTop) continue;

                bestDist = dist; bestDepth = g.depth; bestGo = g.gameObject;
                best = new RaycastResult
                {
                    gameObject = g.gameObject,
                    module = this,
                    distance = dist,
                    worldPosition = world,
                    worldNormal = -rt.forward,
                    screenPosition = screenPos,
                    depth = g.depth,
                    sortingLayer = canvas.sortingLayerID,
                    sortingOrder = canvas.sortingOrder,
                };
            }
        }
        return bestGo;
    }

    // ---------- Pointer events (same rules as Unity's input module) ----------
    void HandleEnterExit(GameObject newEnter)
    {
        if (newEnter == null || data.pointerEnter == null)
        {
            for (int i = data.hovered.Count - 1; i >= 0; i--)
                if (data.hovered[i] != null) ExecuteEvents.Execute(data.hovered[i], data, ExecuteEvents.pointerExitHandler);
            data.hovered.Clear();
            if (newEnter == null) { data.pointerEnter = null; return; }
        }
        if (data.pointerEnter == newEnter) return;

        GameObject root = CommonRoot(data.pointerEnter, newEnter);
        if (data.pointerEnter != null)
        {
            Transform t = data.pointerEnter.transform;
            while (t != null && (root == null || t != root.transform))
            {
                ExecuteEvents.Execute(t.gameObject, data, ExecuteEvents.pointerExitHandler);
                data.hovered.Remove(t.gameObject);
                t = t.parent;
            }
        }

        data.pointerEnter = newEnter;
        Transform e = newEnter.transform;
        while (e != null && (root == null || e != root.transform))
        {
            ExecuteEvents.Execute(e.gameObject, data, ExecuteEvents.pointerEnterHandler);
            data.hovered.Add(e.gameObject);
            e = e.parent;
        }
    }

    static GameObject CommonRoot(GameObject a, GameObject b)
    {
        if (a == null || b == null) return null;
        for (Transform x = a.transform; x != null; x = x.parent)
            for (Transform y = b.transform; y != null; y = y.parent)
                if (x == y) return x.gameObject;
        return null;
    }

    void Press(GameObject over, Vector2 pos)
    {
        pressing = true;
        data.eligibleForClick = true;
        data.delta = Vector2.zero;
        data.dragging = false;
        data.useDragThreshold = true;
        data.pressPosition = pos;
        data.pointerPressRaycast = data.pointerCurrentRaycast;

        GameObject pressed = ExecuteEvents.ExecuteHierarchy(over, data, ExecuteEvents.pointerDownHandler);
        GameObject click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(over);
        if (pressed == null) pressed = click;

        data.pointerPress = pressed;
        data.rawPointerPress = over;
        data.pointerClick = click;
        data.clickTime = Time.unscaledTime;
        data.clickCount = 1;

        data.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(over);
        if (data.pointerDrag != null) ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.initializePotentialDrag);
    }

    void Drag(Vector2 pos)
    {
        if (data.pointerDrag == null) return;

        if (!data.dragging && (pos - data.pressPosition).sqrMagnitude >= dragThresholdPixels * dragThresholdPixels)
        {
            ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.beginDragHandler);
            data.dragging = true;
        }
        if (!data.dragging) return;

        if (data.pointerPress != null && data.pointerPress != data.pointerDrag)
        {
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            data.eligibleForClick = false;
            data.pointerPress = null;
            data.rawPointerPress = null;
        }
        ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
    }

    void Release(GameObject over)
    {
        if (data.pointerPress != null) ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);

        GameObject click = over != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(over) : null;
        if (data.eligibleForClick && click != null && data.pointerClick == click)
            ExecuteEvents.Execute(click, data, ExecuteEvents.pointerClickHandler);

        if (data.pointerDrag != null && data.dragging)
            ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);

        pressing = false;
        data.eligibleForClick = false;
        data.pointerPress = null;
        data.rawPointerPress = null;
        data.pointerClick = null;
        data.pointerDrag = null;
        data.dragging = false;
    }

    void ReleaseAll()
    {
        if (data == null) return;
        if (pressing) Release(null);
        HandleEnterExit(null);
    }
}
