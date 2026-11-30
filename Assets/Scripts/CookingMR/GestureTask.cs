using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CookingMR
{
    // Runs the hand-movement part of an action (stir / flick / hold / tilt) and shows a progress ring.
    // Tracks the *items* (which follow the grabbing hand), so it works with any grab system.
    public class GestureTask : MonoBehaviour
    {
        [Header("Stir")]
        public float stirRadius = 0.25f;
        [Header("Flick")]
        [Tooltip("Downward speed (m/s) that counts as a flick")]
        public float flickSpeed = 0.8f;
        public float flickRearmSpeed = 0.3f;
        public float flickRadius = 0.25f;
        [Header("Hold")]
        public float holdRadius = 0.16f;
        public float holdMaxHeight = 0.3f;
        [Header("Tilt")]
        public float tiltAngle = 65f;
        public float tiltRadius = 0.25f;
        [Header("Grind (ulek)")]
        public float grindRadius = 0.12f;
        public float grindMaxHeight = 0.12f;
        [Header("Peel")]
        [Tooltip("How far from the bulb surface the knife may be while peeling")]
        public float peelReach = 0.035f;
        public float peelStrokeLength = 0.04f;
        [Header("Chop")]
        [Tooltip("Fingertip of the guiding hand closer than this to the blade = mistake")]
        public float knifeSafetyDistance = 0.03f;
        [Header("Plating (real)")]
        [Tooltip("Serving food onto a plate is real: the food slides out when you tilt far enough and falls under gravity. It only counts if it lands on the plate")]
        public bool realPlating = true;
        [Tooltip("Fried egg / omelette in an oiled pan: tan(angle) where it starts to slide (0.45 = ~24 degrees)")]
        public float slipperyFoodFriction = 0.45f;
        [Tooltip("Sticky food (rice on the centong): needs a steeper tilt or a little shake")]
        public float stickyFoodFriction = 0.95f;

        [Header("General")]
        public float timeout = 45f;
        public float separationCancel = 0.8f;
        public float separationGrace = 4f;
        [Tooltip("Editor/simulator: hold this key to perform the gesture (tap it for flicks)")]
        public Key simulateKey = Key.G;

        [Header("Cook (stove timing)")]
        [Tooltip("Seconds the pan must be off the burner before it counts as 'taken off'")]
        public float takeOffDelay = 0.6f;
        public Color overcookColor = new Color(0.5f, 0.3f, 0.12f);

        public bool IsActive { get; private set; }
        public CookingItem Tool => tool;
        public CookingItem Target => target;
        // Set just before onDone fires for a Cook gesture: true = it was overcooked (still edible, counts as a mistake)
        public bool LastOvercooked { get; private set; }
        float heat, offTime, lastTemp = -1f;
        bool warnedOff, warnedStove, stoveOff;
        Color cookedColor = Color.white;

        CookingItem tool, target;
        RecipeDefinition recipe;
        Action onDone;
        Action<string> onFail;
        float amountScale = 1f;
        float progress, signedAngle, startedAt, apartTime;
        Vector3 prevPos, vel;
        Vector2 prevDir;
        bool hasPrevDir, flickArmed = true;

        // Chop / grind / peel / swirl / scoop state
        ChopSession chop;
        bool chopKept, tiltSpilled, scoopDipped, strokeCounted;
        float strokeLen, grindSound;
        Vector3 swirlCentre;
        Color peelFrom, peelTo;
        public ChopSession Chop => chop;
        // Set just before onDone fires for a Chop gesture: the cut pieces (move them onto the result) and the score
        public GameObject LastChopPieces { get; private set; }

        // Real plating state
        FoodDrop drop;
        public bool LastDropValid { get; private set; }
        public Vector3 LastDropPosition { get; private set; }
        public Quaternion LastDropRotation { get; private set; }

        GameObject root;
        Renderer[] segs;
        TextMeshPro pctText;
        const int SegCount = 24;
        static readonly Color SegOff = new Color(1f, 1f, 1f, 0.2f);
        static readonly Color SegOn = new Color(0.35f, 0.9f, 0.45f, 0.95f);
        static readonly Color SegLive = new Color(1f, 0.8f, 0.3f, 0.95f);

        public static string DefaultHint(RecipeDefinition r, float scale = 1f)
        {
            float amt = r.gestureAmount * scale;
            if (!string.IsNullOrEmpty(r.gestureHint)) return r.gestureHint;
            switch (r.gesture)
            {
                case CookGesture.Stir: return $"Stir in circles ({amt:0.#} turns)";
                case CookGesture.Flick: return $"Flick down {Mathf.Max(1, Mathf.RoundToInt(amt))} times";
                case CookGesture.Hold: return $"Hold it there for {amt:0.#}s";
                case CookGesture.Tilt: return "Tilt it over to pour";
                case CookGesture.Cook: return "Light the stove, keep the pan on it. Take it off when it looks golden and gives off light smoke (dark smoke = overcooking)";
                case CookGesture.Chop: return $"On the board, cut straight down {Mathf.Max(1, Mathf.RoundToInt(amt))} times, {r.cutSize * 1000f:0.#} mm apart. Keep your other hand's fingers curled";
                case CookGesture.Grind: return "Rub the ulekan around inside the cobek";
                case CookGesture.Peel: return $"Scrape the knife along it {Mathf.Max(1, Mathf.RoundToInt(amt))} times to peel the skin";
                case CookGesture.Swirl: return $"Swirl it in small circles ({amt:0.#} times)";
                case CookGesture.Scoop: return $"Dip in and lift out {Mathf.Max(1, Mathf.RoundToInt(amt))} times";
            }
            return r.action;
        }

        float Required
        {
            get
            {
                switch (recipe.gesture)
                {
                    case CookGesture.Stir:
                    case CookGesture.Swirl: return Mathf.Max(0.5f, recipe.gestureAmount * amountScale) * 360f;
                    case CookGesture.Flick:
                    case CookGesture.Peel:
                    case CookGesture.Scoop:
                    case CookGesture.Chop: return Mathf.Max(1, Mathf.RoundToInt(recipe.gestureAmount * amountScale));
                    default: return Mathf.Max(0.2f, recipe.gestureAmount * amountScale);
                }
            }
        }

        // failed: called when the player runs out of time on the gesture (used for 'food becomes sludge')
        public void Begin(CookingItem toolItem, CookingItem targetItem, RecipeDefinition r, Action done, Action<string> failed = null, float scale = 1f)
        {
            Cancel(false);
            tool = toolItem; target = targetItem; recipe = r; onDone = done; onFail = failed; amountScale = Mathf.Max(0.1f, scale);
            IsActive = true;
            startedAt = Time.time;
            progress = 0; signedAngle = 0; apartTime = 0;
            hasPrevDir = false; flickArmed = true;
            prevPos = tool.transform.position; vel = Vector3.zero;
            heat = 0; offTime = 0; warnedOff = false; warnedStove = false; LastOvercooked = false;
            var resDef = CookingManager.Instance != null ? CookingManager.Instance.GetItem(r.resultItem) : null;
            cookedColor = resDef != null && resDef.food != FoodLook.None ? resDef.foodColor : new Color(1f, 0.97f, 0.9f);
            if (r.gesture == CookGesture.Tilt && tool.Fluid != null) tool.Fluid.Pouring = true;
            LastDropValid = false;
            drop = null;
            if (realPlating && r.gesture == CookGesture.Tilt && tool.FoodRenderer != null && (tool.FoodRenderer.enabled || FoodDrop.ActiveFor(tool))
                && resDef != null && resDef.shape == ItemShape.Plate && (tool.Fluid == null || !tool.Fluid.IsContinuous))
            {
                bool sticky = tool.Definition != null && (tool.Definition.shape == ItemShape.Paddle || tool.Definition.food == FoodLook.Blob || tool.Definition.food == FoodLook.Rice);
                drop = FoodDrop.Begin(tool, target, sticky ? stickyFoodFriction : slipperyFoodFriction, sticky ? 0.55f : 0.22f);
            }
            chopKept = false; tiltSpilled = false; scoopDipped = false; strokeCounted = false; strokeLen = 0; grindSound = 0;
            LastChopPieces = null;
            swirlCentre = tool.transform.position;
            if (r.gesture == CookGesture.Peel)
            {
                peelFrom = target.Definition.color;
                peelTo = resDef != null ? resDef.color : Color.Lerp(peelFrom, Color.white, 0.5f);
            }
            if (r.gesture == CookGesture.Chop)
            {
                chop = new ChopSession { safetyDistance = knifeSafetyDistance };
                if (!chop.Begin(tool, target, r))
                {
                    chop = null;
                    Debug.LogWarning($"[CookingMR] Chop: '{target.DisplayName}' has no sliceable mesh. Completing without cutting.");
                    var cb = onDone; IsActive = false; tool = null; target = null; onDone = null; onFail = null;
                    cb?.Invoke();
                    return;
                }
            }
            BuildUI();
            var mm = MissionManager.Instance;
            if (mm != null && mm.Hud != null) mm.Hud.Flash($"{r.action}: {DefaultHint(r, amountScale)}", new Color(1f, 0.85f, 0.45f), 6f);
        }

        public void Cancel(bool notify, string reason = null)
        {
            if (!IsActive) return;
            string action = recipe != null ? recipe.action : "Action";
            Cleanup();
            var mm = MissionManager.Instance;
            if (notify && mm != null && mm.Hud != null)
                mm.Hud.Flash($"{action} cancelled ({reason}). Touch the items together to try again.", new Color(1f, 0.6f, 0.35f), 4f);
        }

        void Cleanup()
        {
            IsActive = false;
            if (chop != null && !chopKept) chop.Restore();
            chop = null;
            if (recipe != null && recipe.gesture == CookGesture.Peel && target != null && progress < Required) SetBaseTint(target, peelFrom);
            CookingAudio.Sizzle(false, Vector3.zero);
            if (tool != null && tool.Fluid != null) tool.Fluid.Pouring = false;
            if (drop != null)
            {
                if (drop.Phase == FoodDrop.State.InTool) drop.ReturnToTool();      // cancelled: food back in the pan
                else if (drop.Phase == FoodDrop.State.Landed && !drop.OnTarget) Destroy(drop.gameObject, 4f); // dropped food lies there a moment
                else Destroy(drop.gameObject);                                     // served: the plate item shows it now
                drop = null;
            }
            if (root != null) Destroy(root);
            root = null; segs = null; tool = null; target = null; onDone = null; onFail = null;
        }

        void Update()
        {
            if (!IsActive) return;
            if (tool == null || target == null) { Cancel(true, "item gone"); return; }
            var mm = MissionManager.Instance;
            if (mm == null || !mm.InMission) { Cancel(false); return; }

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            // Cooking follows the heat, not the burner that was first touched: move the pan to another burner
            // and that burner becomes the one cooking it.
            if (recipe.gesture == CookGesture.Cook && target.IsFixture && target.GetComponent<StoveBurner>() != null)
            {
                var actual = StoveBurner.Under(tool.transform.position);
                if (actual != null && actual.gameObject != target.gameObject)
                {
                    var ai = actual.GetComponent<CookingItem>();
                    if (ai != null) { target = ai; warnedStove = false; }
                }
            }
            Vector3 tp = tool.transform.position, gp = target.transform.position;
            vel = Vector3.Lerp(vel, (tp - prevPos) / dt, 0.5f);
            prevPos = tp;
            Vector3 d = tp - gp;
            Vector2 flat = new Vector2(d.x, d.z);
            float hDist = flat.magnitude;

            var kb = DebugShortcuts.Keyboard;
            bool sim = (kb != null && kb[simulateKey].isPressed) || DebugShortcuts.SimulateGestureHeld;
            bool simDown = (kb != null && kb[simulateKey].wasPressedThisFrame) || DebugShortcuts.ConsumeGesturePress();
            bool live = false;

            if (recipe.gesture == CookGesture.Cook) { UpdateCook(tp, gp, hDist, sim, dt); return; }

            switch (recipe.gesture)
            {
                case CookGesture.Stir:
                    if (hDist < stirRadius && hDist > 0.004f)
                    {
                        if (hasPrevDir)
                        {
                            float a = Vector2.SignedAngle(prevDir, flat);
                            if (Mathf.Abs(a) < 90f) { signedAngle += a; live = Mathf.Abs(a) > 0.3f; }
                        }
                        prevDir = flat; hasPrevDir = true;
                    }
                    else hasPrevDir = false;
                    if (sim) { signedAngle += (signedAngle < 0 ? -1f : 1f) * 240f * dt; live = true; }
                    progress = Mathf.Abs(signedAngle);
                    break;

                case CookGesture.Flick:
                    if (flickArmed && hDist < flickRadius && -vel.y > flickSpeed) { progress += 1; flickArmed = false; live = true; FlickSound(tp); }
                    else if (!flickArmed && vel.magnitude < flickRearmSpeed) flickArmed = true;
                    if (simDown) { progress += 1; live = true; FlickSound(tp); }
                    break;

                case CookGesture.Hold:
                {
                    float dy = tp.y - gp.y;
                    if ((hDist < holdRadius && dy > -0.05f && dy < holdMaxHeight) || sim) { progress += dt; live = true; }
                    break;
                }

                case CookGesture.Tilt:
                {
                    if (drop != null)
                    {
                        // Real plating: nothing happens on a timer, the food has to actually fall onto the plate
                        drop.Simulate = sim;
                        live = drop.Sliding || drop.Phase != FoodDrop.State.InTool;
                        progress = drop.SlideProgress * Required * 0.95f;
                        if (drop.Phase == FoodDrop.State.Landed)
                        {
                            if (drop.OnTarget)
                            {
                                LastDropValid = true; LastDropPosition = drop.transform.position; LastDropRotation = drop.transform.rotation;
                                progress = Required;
                                CookingAudio.Play(Sfx.Perfect, gp, 0.6f);
                            }
                            else
                            {
                                var t = tool; var g = target; var rc = recipe;
                                Cleanup();
                                if (CookingManager.Instance != null) CookingManager.Instance.FoodDropped(t, g, rc);
                                return;
                            }
                        }
                        break;
                    }
                    float ang = Vector3.Angle(tool.transform.up, Vector3.up);
                    var fl = tool.Fluid;
                    if (fl != null && fl.IsContinuous && fl.InitialVolume > 1e-6f && !sim)
                    {
                        // Real pouring: only counts while the stream actually lands in the target.
                        // Poured most of it in = done; the rest of the time it's just the pour.
                        if (fl.LandingOn == target) { progress += dt; live = true; }
                        if (fl.PouredInto(target) >= fl.InitialVolume * 0.6f || (fl.Volume <= fl.Capacity * 0.03f && fl.PouredInto(target) > 0f)) progress = Mathf.Max(progress, Required);
                    }
                    else if ((hDist < tiltRadius && tp.y > gp.y - 0.02f && ang > tiltAngle) || sim) { progress += dt; live = true; }
                    if (recipe.maxTiltAngle > 0f && ang > recipe.maxTiltAngle && !tiltSpilled && !sim)
                    {
                        tiltSpilled = true;
                        mm.ReportMistake($"Tipped too far, some of the {tool.DisplayName} fell out. Tilt gently");
                    }
                    break;
                }

                case CookGesture.Chop:
                    live = chop != null && chop.Update(dt, simDown);
                    progress = chop != null ? chop.Cuts : progress;
                    break;

                case CookGesture.Grind:
                {
                    float dy = tp.y - gp.y;
                    float hs = new Vector2(vel.x, vel.z).magnitude;
                    if (hDist < grindRadius && dy < grindMaxHeight && hs > 0.04f && hs < 4f)
                    {
                        progress += hs * dt; live = true; grindSound += hs * dt;
                        if (grindSound > 0.35f) { grindSound = 0; CookingAudio.Play(Sfx.Shake, gp, 0.5f); }
                    }
                    if (sim) { progress += 0.6f * dt; live = true; }
                    target.SetCookTint(cookedColor, progress / Required);
                    break;
                }

                case CookGesture.Peel:
                {
                    Vector3 sp = ToolPoint();
                    float rad = Mathf.Max(target.Definition.size.x, target.Definition.size.y) * 0.5f;
                    float speed = vel.magnitude;
                    if (Vector3.Distance(sp, gp) < rad + peelReach && speed > 0.08f)
                    {
                        strokeLen += speed * dt; live = true;
                        if (strokeLen >= peelStrokeLength && !strokeCounted) { strokeCounted = true; progress += 1; CookingAudio.Play(Sfx.Shake, gp, 0.4f); }
                    }
                    else if (speed < 0.03f || Vector3.Distance(sp, gp) > rad + peelReach * 2f) { strokeLen = 0; strokeCounted = false; }
                    if (simDown) { progress += 1; live = true; }
                    SetBaseTint(target, Color.Lerp(peelFrom, peelTo, progress / Required));
                    break;
                }

                case CookGesture.Swirl:
                {
                    swirlCentre = Vector3.Lerp(swirlCentre, tp, Mathf.Clamp01(1.5f * dt));
                    Vector3 o = tp - swirlCentre;
                    Vector2 f2 = new Vector2(o.x, o.z);
                    if (f2.magnitude > 0.006f)
                    {
                        if (hasPrevDir)
                        {
                            float a = Vector2.SignedAngle(prevDir, f2);
                            if (Mathf.Abs(a) < 90f) { signedAngle += a; live = Mathf.Abs(a) > 0.3f; }
                        }
                        prevDir = f2; hasPrevDir = true;
                    }
                    else hasPrevDir = false;
                    if (sim) { signedAngle += (signedAngle < 0 ? -1f : 1f) * 240f * dt; live = true; }
                    progress = Mathf.Abs(signedAngle);
                    if (tool.Fluid != null) tool.Fluid.SetCloudiness(Mathf.Max(tool.Fluid.Cloudiness, Mathf.Clamp01(progress / Required) * 0.9f)); // starch clouds the water as you swirl
                    break;
                }

                case CookGesture.Scoop:
                {
                    Vector3 sp = ToolPoint();
                    float rimY = gp.y + target.Definition.size.y * 0.5f;
                    float inR = target.Definition.size.x * 0.5f;
                    float hd = new Vector2(sp.x - gp.x, sp.z - gp.z).magnitude;
                    if (!scoopDipped && hd < inR && sp.y < rimY - 0.01f) { scoopDipped = true; live = true; }
                    else if (scoopDipped && sp.y > rimY + 0.05f) { scoopDipped = false; progress += 1; live = true; CookingAudio.Play(Sfx.Shake, gp, 0.4f); }
                    if (simDown) { progress += 1; live = true; }
                    break;
                }
            }

            bool falling = drop != null && drop.Phase != FoodDrop.State.InTool; // can't cancel food that is already in the air
            if (falling) { apartTime = 0; startedAt = Mathf.Max(startedAt, Time.time - 1f); }
            if (Vector3.Distance(tp, gp) > separationCancel)
            {
                apartTime += dt;
                if (apartTime > separationGrace) { Cancel(true, "moved too far apart"); return; }
            }
            else apartTime = 0;
            float limit = recipe.gesture == CookGesture.Chop || recipe.gesture == CookGesture.Grind ? timeout * 2f : timeout;
            if (Time.time - startedAt > limit) { var f = onFail; Cancel(f == null, "took too long"); f?.Invoke("took too long"); return; }

            UpdateUI(live);
            if (progress >= Required)
            {
                var cb = onDone;
                if (recipe.gesture == CookGesture.Chop && chop != null)
                {
                    chop.Score(out float acc, out int pts, out string detail);
                    LastChopPieces = chop.Detach();
                    chopKept = true;
                    string act = recipe.action;
                    Cleanup();
                    if (mm != null) mm.ReportScore(act, pts, acc, detail);
                    cb?.Invoke();
                    if (mm != null && mm.InMission) mm.RepeatScoreFlash();
                    return;
                }
                Cleanup();
                cb?.Invoke();
            }
        }

        // Working point of the tool: middle of the knife edge, head of a centong, otherwise the item centre
        Vector3 ToolPoint()
        {
            if (tool == null) return Vector3.zero;
            var def = tool.Definition;
            if (def != null && def.shape == ItemShape.Knife)
            {
                float L = def.size.z, hl = Mathf.Min(L * 0.38f, 0.12f);
                return tool.transform.TransformPoint(new Vector3(0, -def.size.y * 0.5f, -L * 0.5f + hl + (L - hl) * 0.5f));
            }
            return tool.transform.position;
        }

        // Main colour of the code-made model (e.g. skin -> peeled flesh)
        static void SetBaseTint(CookingItem item, Color c)
        {
            if (item == null) return;
            var mr = item.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled) return;
            var b = new MaterialPropertyBlock();
            mr.GetPropertyBlock(b, 0);
            b.SetColor("_BaseColor", c); b.SetColor("_Color", c);
            mr.SetPropertyBlock(b, 0);
        }

        void FlickSound(Vector3 p) => CookingAudio.Play(tool != null && tool.Id.Contains("egg") ? Sfx.Crack : Sfx.Shake, p);

        // ---------------- Cook: real stove timing ----------------
        // heat 0..cook = raw/undercooked, cook..cook+perfect = GREEN (perfect), then overcooked, then burnt.
        void UpdateCook(Vector3 tp, Vector3 gp, float hDist, bool sim, float dt)
        {
            float cookS = Mathf.Max(0.5f, recipe.cookSeconds * amountScale);
            float perfS = Mathf.Max(0.5f, recipe.perfectSeconds);
            float burnS = Mathf.Max(0.5f, recipe.burnSeconds);
            float dy = tp.y - gp.y;
            bool onHeat = (hDist < holdRadius && dy > -0.05f && dy < holdMaxHeight) || sim;
            if (!onHeat && StoveBurner.Under(tp) != null) onHeat = true; // sitting on any burner counts

            // Real heat: cooking speed follows the pan's temperature under the food (flame level, zones, carry-over heat).
            // Without a StoveBurner/PanHeat (custom setups) it falls back to "on the burner = normal speed".
            var burner = target != null ? target.GetComponent<StoveBurner>() : null;
            var pan = tool != null ? tool.GetComponent<PanHeat>() : null;
            float rate;
            if (burner != null && pan != null)
            {
                rate = pan.FoodCookRate;
                if (sim && !burner.IsUnder(tp)) // debug gesture: pretend the pan is on the lit burner
                {
                    if (!burner.IsLit && !burner.IsIgniting) burner.Ignite();
                    rate = Mathf.Max(rate, burner.Output / Mathf.Max(0.05f, burner.mediumOutput));
                }
                lastTemp = pan.FoodTemp;
                stoveOff = !burner.IsLit && !burner.IsIgniting;
                if (onHeat && stoveOff && !warnedStove && Time.time - startedAt > 1f)
                {
                    warnedStove = true;
                    var m = MissionManager.Instance;
                    if (m != null && m.Hud != null) m.Hud.Flash("The stove is OFF. Poke the knob to light it", new Color(0.5f, 0.75f, 1f), 4f);
                }
                if (!stoveOff) warnedStove = false;
            }
            else { rate = onHeat ? 1f : 0f; lastTemp = -1f; stoveOff = false; }
            heat += dt * rate;
            if (onHeat) { offTime = 0; warnedOff = false; } else offTime += dt;
            // Water: the pot's own PotBoil plays the simmer/boil sound (by temperature), so only oil/food sizzles here
            bool potBoils = pan != null && pan.HasWater && pan.GetComponent<PotBoil>() != null;
            CookingAudio.Sizzle(!potBoils && (pan != null ? pan.FoodTemp > (pan.HasWater ? 85f : 100f) && rate > 0.05f : onHeat), tp, pan != null && pan.HasWater);

            if (heat < cookS) tool.SetCookTint(cookedColor, heat / cookS);
            else if (heat < cookS + perfS) tool.SetCookTint(cookedColor, 1f);
            else tool.SetCookTint(Color.Lerp(cookedColor, overcookColor, (heat - cookS - perfS) / burnS), 1f);
            // Visible doneness: egg white sets while cooking, then the food browns and blackens over the burn window
            tool.SetDoneness(Mathf.Clamp01(heat / cookS), Mathf.Clamp01((heat - cookS - perfS) / burnS));

            var mm = MissionManager.Instance;
            if (heat >= cookS + perfS + burnS)
            {
                CookingAudio.Play(Sfx.Burnt, tp);
                var f = onFail; var d = onDone;
                LastOvercooked = true;
                Cleanup();
                if (f != null) f("burnt"); else d?.Invoke();
                return;
            }

            if (!onHeat && offTime > takeOffDelay)
            {
                if (heat >= cookS)
                {
                    LastOvercooked = heat > cookS + perfS;
                    if (!LastOvercooked) CookingAudio.Play(Sfx.Perfect, tp);
                    var d = onDone;
                    Cleanup();
                    d?.Invoke();
                    return;
                }
                if (!warnedOff && heat > 0.1f)
                {
                    warnedOff = true;
                    if (mm != null && mm.Hud != null) mm.Hud.Flash($"Still undercooked! Put it back on the burner within {recipe.offHeatGrace:0}s", new Color(1f, 0.75f, 0.35f), 4f);
                }
                if (offTime > Mathf.Max(1f, recipe.offHeatGrace))
                {
                    bool penalise = heat > cookS * 0.25f;
                    string a = recipe.action;
                    Cancel(!penalise, "taken off the burner");
                    if (penalise && mm != null) mm.ReportMistake($"{a}: taken off undercooked. Put it back on the burner and cook it fully");
                    return;
                }
            }

            CookSmoke.FromHeat(tool, heat, cookS, perfS, burnS, onHeat);
            UpdateCookUI(onHeat, cookS, perfS, burnS);
        }

        [Tooltip("Show the doneness ring and 'TAKE IT OFF!' text while cooking. Off = the player has to judge by the food's colour and its smoke")]
        public bool showCookMeter = false;

        void UpdateCookUI(bool onHeat, float cookS, float perfS, float burnS)
        {
            if (root == null) return;
            PlaceUI();
            if (!showCookMeter)
            {
                // Hidden doneness: no ring, no "perfect" cue. Only practical hints (stove off / off the heat) and the pan temperature
                for (int i = 0; i < SegCount; i++) if (segs[i] != null && segs[i].gameObject.activeSelf) segs[i].gameObject.SetActive(false);
                string h = !onHeat ? "<color=#BBBBBB>Off heat</color>" : stoveOff ? "<color=#80B0FF>Stove OFF</color>" : "<color=#FFE6B0>Cooking...</color>";
                h += "\n<size=70%><color=#CCCCCC>Watch the colour and the smoke</color></size>";
                if (lastTemp >= 0f) h += $"\n<size=80%>{lastTemp:0}°C</size>";
                pctText.text = h;
                return;
            }
            float total = cookS + perfS + burnS;
            int filled = Mathf.FloorToInt(Mathf.Clamp01(heat / total) * SegCount);
            for (int i = 0; i < SegCount; i++)
            {
                float t = (i + 0.5f) / SegCount * total;
                Color zone = t < cookS ? new Color(0.75f, 0.8f, 0.9f) : t < cookS + perfS ? new Color(0.3f, 0.95f, 0.4f) : t < cookS + perfS + burnS * 0.6f ? new Color(1f, 0.6f, 0.2f) : new Color(0.95f, 0.2f, 0.15f);
                zone.a = i < filled ? 0.95f : 0.22f;
                if (i == filled && onHeat) zone = Color.white;
                if (segs[i] != null) segs[i].sharedMaterial.color = zone;
            }
            string st = heat < cookS * 0.6f ? "Raw" : heat < cookS ? "Almost..." : heat < cookS + perfS ? "<color=#5CFF6E>TAKE IT OFF!</color>" : heat < cookS + perfS + burnS * 0.6f ? "<color=#FFA040>Overcooking</color>" : "<color=#FF4030>BURNING!</color>";
            if (!onHeat) st = "<color=#BBBBBB>Off heat</color>";
            else if (stoveOff) st = "<color=#80B0FF>Stove OFF</color>";
            if (lastTemp >= 0f) st += $"\n<size=80%>{lastTemp:0}°C</size>";
            pctText.text = st;
        }

        // ---------------- UI ----------------
        void BuildUI()
        {
            root = new GameObject("GestureRing");
            float r = 0.045f;
            segs = new Renderer[SegCount];
            for (int i = 0; i < SegCount; i++)
            {
                float deg = 90f - i * 360f / SegCount; // clockwise from 12 o'clock (as seen by the player)
                float rad = deg * Mathf.Deg2Rad;
                var q = RuntimeUI.Quad(root.transform, "Seg" + i, new Vector3(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r, 0), new Vector2(0.0075f, 0.014f), SegOff, 40);
                q.transform.localRotation = Quaternion.Euler(0, 0, deg - 90f);
                segs[i] = q.GetComponent<Renderer>();
            }
            var title = RuntimeUI.Text(root.transform, "Hint", new Vector3(0, r + 0.03f, 0), new Vector2(0.22f, 0.03f), 10, TextAlignmentOptions.Center, 41);
            title.text = $"<b>{recipe.action}</b>\n{DefaultHint(recipe)}";
            title.outlineWidth = 0.2f; title.outlineColor = Color.black;
            pctText = RuntimeUI.Text(root.transform, "Pct", Vector3.zero, new Vector2(0.12f, 0.03f), 12, TextAlignmentOptions.Center, 41);
            pctText.outlineWidth = 0.2f; pctText.outlineColor = Color.black;
            RuntimeUI.Button(root.transform, "Cancel", new Vector3(0, -r - 0.03f, 0), new Vector2(0.08f, 0.03f), RuntimeUI.NeutralColor, () => Cancel(true, "cancelled"), 10, 42);
            PlaceUI();
        }

        void PlaceUI()
        {
            if (root == null || target == null) return;
            var head = RuntimeUI.Head();
            Vector3 pos = target.transform.position + Vector3.up * 0.22f;
            if (head != null)
            {
                Vector3 toHead = head.position - pos; toHead.y = 0;
                if (toHead.sqrMagnitude > 1e-4f) pos += toHead.normalized * 0.06f;
                root.transform.rotation = RuntimeUI.FaceViewerFlat(pos, head.position);
            }
            root.transform.position = Vector3.Lerp(root.transform.position == Vector3.zero ? pos : root.transform.position, pos, 0.3f);
        }

        void UpdateUI(bool live)
        {
            if (root == null) return;
            PlaceUI();
            float f = Mathf.Clamp01(progress / Required);
            int filled = Mathf.FloorToInt(f * SegCount);
            for (int i = 0; i < SegCount; i++)
            {
                Color c = i < filled ? SegOn : (i == filled && live ? SegLive : SegOff);
                if (segs[i] != null) segs[i].sharedMaterial.color = c;
            }
            if (drop != null)
            {
                if (drop.Phase == FoodDrop.State.InTool && !drop.Sliding) pctText.text = $"Tilt more\n<size=70%>{drop.TiltDegrees:0}° / ~{drop.NeededDegrees:0}°</size>";
                else if (drop.Phase == FoodDrop.State.InTool) pctText.text = "<color=#FFD050>Sliding...</color>";
                else pctText.text = "<color=#FFD050>Falling!</color>";
            }
            else if (recipe.gesture == CookGesture.Flick) pctText.text = $"{Mathf.RoundToInt(progress)}/{Mathf.RoundToInt(Required)}";
            else if (recipe.gesture == CookGesture.Chop)
            {
                string t = $"{Mathf.RoundToInt(progress)}/{Mathf.RoundToInt(Required)} cuts";
                if (chop != null && !chop.OnSurface) t += "\n<size=70%><color=#FFA040>Put it on the board</color></size>";
                else if (chop != null && chop.FingersClose) t += "\n<size=70%><color=#FF6040>FINGERS!</color></size>";
                pctText.text = t;
            }
            else if (recipe.gesture == CookGesture.Peel || recipe.gesture == CookGesture.Scoop) pctText.text = $"{Mathf.RoundToInt(progress)}/{Mathf.RoundToInt(Required)}";
            else if (recipe.gesture == CookGesture.Stir || recipe.gesture == CookGesture.Swirl) pctText.text = $"{progress / 360f:0.0}/{Required / 360f:0}";
            else pctText.text = $"{f * 100f:0}%";
        }

        void OnDestroy() { if (root != null) Destroy(root); }
    }
}
