using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

// Lazy body-locked menu.
// FIX (menu jumping away when poked):
//  * Any pointer (poke or ray) on ANY part of the canvas now freezes the menu. Before, only the 3 main
//    buttons counted, so poking the panel, mission list or sub menus let the menu re-center mid-poke.
//  * A move that is already gliding stops immediately when you touch the menu.
//  * Leaning in to poke no longer counts as "turned away": when your head is above/close to the menu the
//    direction to it is unstable, so the angle check is skipped there.
//  * Walk/turn must last a moment (dwell) before the menu follows, so a quick glance or lean does nothing.
//  * Spawn position and follow distance are now the same, so the first re-center no longer jumps.
public class BodyLockedUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("Tracking References")]
    public Transform playerCamera;

    [Header("Body Positioning")]
    [Tooltip("Negative value drops it from eye-level to chest-level")]
    public float heightOffset = -0.35f;

    [Header("Lazy follow")]
    [Tooltip("Re-center when the player walks further than this (meters)")]
    public float moveThreshold = 0.45f;
    [Tooltip("Re-center when the menu is this many degrees outside your view direction")]
    public float angleThreshold = 55f;
    [Tooltip("How quickly the menu glides to its new spot")]
    public float followSpeed = 4.0f;
    [Tooltip("Walk/turn condition must hold this long before the menu follows (seconds)")]
    public float dwellTime = 0.5f;
    [Tooltip("Ignore the turn check when your head is horizontally closer than this to the menu (leaning in)")]
    public float minTurnCheckDistance = 0.25f;
    [Tooltip("Menu distance from the head (meters)")]
    public float minDistance = 0.4f, maxDistance = 0.7f;

    Vector3 lockedOffset;
    float distance = 0.5f;
    Vector3 anchorHeadPos;
    Vector3 targetPos;
    Quaternion targetRot;
    bool isInitialized, moving;
    float conditionSince = -1f;
    readonly HashSet<int> pointersOnMenu = new HashSet<int>();

    // --- pointer tracking for the whole canvas (enter/exit bubble up from every child graphic) ---
    public void OnPointerEnter(PointerEventData e) { pointersOnMenu.Add(e.pointerId); MenuInteraction.Touch(); }
    public void OnPointerExit(PointerEventData e)  { pointersOnMenu.Remove(e.pointerId); MenuInteraction.Touch(); }
    public void OnPointerDown(PointerEventData e)  { MenuInteraction.Touch(); }
    public void OnPointerUp(PointerEventData e)    { MenuInteraction.Touch(); }

    bool Busy => pointersOnMenu.Count > 0 || MenuInteraction.IsBusy();

    void OnDisable() { pointersOnMenu.Clear(); moving = false; conditionSince = -1f; }

    public void SetSpawnPosition(Vector3 targetSpawnLocation)
    {
        if (playerCamera == null) return;
        Vector3 head = playerCamera.position;
        Vector3 look = targetSpawnLocation - head; look.y = 0;
        if (look.sqrMagnitude < 0.01f)
        {
            look = Vector3.ProjectOnPlane(playerCamera.forward, Vector3.up);
            if (look.sqrMagnitude < 0.0001f) look = Vector3.forward;
        }
        distance = Mathf.Clamp(look.magnitude, minDistance, maxDistance);
        lockedOffset = look.normalized * distance;

        // FIX: actually place it at the clamped distance (before, position and stored distance disagreed)
        Vector3 p = head + lockedOffset; p.y = head.y + heightOffset;
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(lockedOffset));
        anchorHeadPos = head;
        targetPos = p; targetRot = transform.rotation;
        moving = false;
        conditionSince = -1f;
        pointersOnMenu.Clear();
        MenuInteraction.ResetHover();
        isInitialized = true;
    }

    void Update()
    {
        if (playerCamera == null || !isInitialized) return;

        if (Busy)
        {
            // FIX: freeze immediately, even in the middle of a glide
            moving = false;
            conditionSince = -1f;
            anchorHeadPos = playerCamera.position; // leaning in to poke must not count as walking
            return;
        }

        if (!moving)
        {
            Vector3 head = playerCamera.position;
            Vector3 walked = head - anchorHeadPos; walked.y = 0;
            Vector3 flatFwd = Vector3.ProjectOnPlane(playerCamera.forward, Vector3.up);
            Vector3 toMenu = transform.position - head; toMenu.y = 0;

            bool canCheckTurn = flatFwd.sqrMagnitude > 0.01f && toMenu.magnitude > minTurnCheckDistance;
            bool turnedAway = canCheckTurn && Vector3.Angle(flatFwd, toMenu) > angleThreshold;
            bool walkedAway = walked.magnitude > moveThreshold;

            if (walkedAway || turnedAway)
            {
                if (conditionSince < 0f) conditionSince = Time.unscaledTime;
                if (Time.unscaledTime - conditionSince >= dwellTime)
                {
                    Vector3 dir = turnedAway ? flatFwd.normalized : lockedOffset.normalized;
                    lockedOffset = dir * distance;
                    anchorHeadPos = head;
                    targetPos = head + lockedOffset; targetPos.y = head.y + heightOffset;
                    targetRot = Quaternion.LookRotation(lockedOffset);
                    moving = true;
                    conditionSince = -1f;
                }
            }
            else conditionSince = -1f;
        }

        if (moving)
        {
            float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, k);
            if ((transform.position - targetPos).sqrMagnitude < 0.0001f) { transform.SetPositionAndRotation(targetPos, targetRot); moving = false; }
        }
    }
}
