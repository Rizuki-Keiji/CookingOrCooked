using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Real plating: the cooked food (fried egg, omelette, rice on the centong) becomes its own piece. It stays in
    // the pan until YOU tilt it far enough, then slides (friction, plus the pan's own movement, so a little jerk
    // helps), goes over the rim and falls for real under gravity. Where it comes to rest decides the result:
    // on the plate = served, anywhere else = dropped. Created by GestureTask for Tilt recipes whose result is food on a plate.
    public class FoodDrop : MonoBehaviour
    {
        public enum State { InTool, Falling, Landed }

        public State Phase { get; private set; } = State.InTool;
        public bool OnTarget { get; private set; }
        public bool Sliding { get; private set; }
        public float SlideProgress { get; private set; } // 0 = centre of the pan, 1 = over the rim
        public float TiltDegrees { get; private set; }
        public float NeededDegrees => Mathf.Atan(staticFriction) * Mathf.Rad2Deg;
        public bool Simulate { get; set; } // editor / simulator: pretend the pan is tipped towards the target

        // Friction of the food on the pan. tan(angle) = friction: 0.45 starts sliding at ~24 degrees
        public float staticFriction = 0.45f, kineticFriction = 0.25f;
        [Tooltip("How much the pan's own acceleration counts (a quick jerk throws the food out)")]
        public float shakeInfluence = 0.8f;
        public float restSpeed = 0.06f, restTime = 0.25f, maxFallTime = 5f;

        CookingItem tool, target;
        Renderer sourceRenderer;
        Rigidbody rb;
        Vector2 p, v; // tool local floor plane (x, z)
        float rimY, floorR, rimR, foodR, baseLocalY;
        bool container, hasPrev;
        Quaternion localRot;
        Vector3 prevAnchor, anchorVel, anchorAcc;
        float restFor, fallStart;
        PhysicsMaterial pm;
        BoxCollider box;
        bool tossed;                    // flipped/tossed with a flick (PanFlip), not a plating slide
        bool free;                      // started by tilting the pan with no plating step (PanFlip): slides anyway
        float settleFor;
        // Tipping over the lip: the food pivots about the rim under gravity before it falls free
        bool overLip; float lipD, lipV, lipTheta, lipOmega, halfThick, lipStart;
        Vector3 lipLocal, lipOut, lipAxis; Quaternion lipBaseRot; Vector3 prevCenterW; bool hasPrevCenter; Vector3 centerVel;
        Matrix4x4 prevPanM; bool hasPanM;
        Vector3 prevLocal; bool hasPrevLocal;
        readonly List<Collider> ignored = new List<Collider>(); // pan colliders the piece overlapped when it left; re-enabled once clear
        public int Flips { get; private set; }

        static readonly Dictionary<CookingItem, FoodDrop> s_Active = new Dictionary<CookingItem, FoodDrop>();
        public static bool ActiveFor(CookingItem tool) => tool != null && s_Active.TryGetValue(tool, out var f) && f != null;

        // Physical flip: the food leaves the pan with the pan's velocity + spin, flies, and lands back in the pan
        // (flipped if it turned over) or wherever physics puts it.
        public static FoodDrop Toss(CookingItem tool, Vector3 velocity, Vector3 angularVelocity)
        {
            var fd = Begin(tool, null, 0.45f, 0.25f);
            if (fd == null) return null;
            fd.tossed = true;
            fd.Release(Vector3.zero);
            fd.rb.linearVelocity = velocity;
            fd.rb.angularVelocity = Vector3.ClampMagnitude(angularVelocity, 40f);
            return fd;
        }

        // Tilting a pan that holds food, with no plating step running: the food slides anyway (rides up the wall,
        // tips over the lip and falls for real). It settles back into the pan once it stops sliding.
        public static FoodDrop BeginFree(CookingItem tool, float staticFriction, float kineticFriction, bool pile = false)
        {
            if (ActiveFor(tool)) return null;
            var fd = Begin(tool, null, staticFriction, kineticFriction);
            if (fd != null) { fd.free = true; if (pile) fd.MakePile(); }
            return fd;
        }

        // Rice / blob piles: a soft clump, stickier, and it rolls over the lip less than a flat egg
        bool pile;
        public bool IsPile => pile;
        void MakePile()
        {
            pile = true;
            lipTumble = Mathf.Min(lipTumble, 0.45f);
            foodR = Mathf.Min(foodR, floorR * 0.6f);
        }

        // ---------------- Spatula ----------------
        // The spatula slid under the food and lifted it: the piece rides on the blade. It slides off when the blade is
        // tilted (onto the plate), turned over or flicked (a flip: it lands back in the pan turned over).
        Transform carrier; CookingItem carrierItem; Quaternion carryRot; float carryStart;
        Vector3 cPrevP, cVel, cAcc, cAng; Quaternion cPrevR; bool cHas; bool byspatula;
        public bool Carried => carrier != null;

        public static FoodDrop Carry(CookingItem pan, CookingItem spatula)
        {
            if (pan == null || spatula == null) return null;
            var fd = Get(pan);
            if (fd != null && (fd.Phase != State.InTool || fd.Carried)) return null;
            if (fd == null)
            {
                var d = pan.Definition;
                bool pile = d != null && (d.food == FoodLook.Rice || d.food == FoodLook.Blob);
                fd = Begin(pan, null, 0.45f, 0.25f);
                if (fd == null) return null;
                fd.tossed = true;
                if (pile) fd.MakePile();
            }
            else if (fd.free) { fd.free = false; fd.tossed = true; }
            fd.StartCarry(spatula);
            return fd;
        }

        void StartCarry(CookingItem sp)
        {
            carrier = sp.transform; carrierItem = sp; carryStart = Time.time; byspatula = true;
            overLip = false; Sliding = false; v = Vector2.zero; settleFor = 0f; cHas = false; cAcc = Vector3.zero;
            // lie flat on the blade (keep which side is up and the yaw it had in the pan)
            Quaternion rel = Quaternion.Inverse(carrier.rotation) * transform.rotation;
            Vector3 up = rel * Vector3.up;
            Vector3 want = up.y >= 0f ? Vector3.up : Vector3.down;
            carryRot = Quaternion.FromToRotation(up, want) * rel;
            CookingAudio.Play(Sfx.Shake, transform.position, 0.25f);
        }

        void UpdateCarry(float dt)
        {
            if (carrier == null || !carrier.gameObject.activeInHierarchy) { DropFromSpatula(Vector3.zero); return; }
            Vector3 cp = carrier.position;
            if (cHas)
            {
                Vector3 nv = (cp - cPrevP) / dt;
                if ((nv - cVel).magnitude < 15f) { cAcc = Vector3.Lerp(cAcc, (nv - cVel) / dt, 0.35f); cVel = nv; }
                (carrier.rotation * Quaternion.Inverse(cPrevR)).ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) ang -= 360f;
                if (!float.IsNaN(ax.x) && !float.IsInfinity(ax.x)) cAng = Vector3.Lerp(cAng, ax * ang * Mathf.Deg2Rad / dt, 0.5f);
            }
            else { cVel = Vector3.zero; cAng = Vector3.zero; }
            cPrevP = cp; cPrevR = carrier.rotation; cHas = true;

            transform.SetPositionAndRotation(cp + carrier.up * (halfThick + 0.005f), carrier.rotation * carryRot);
            SlideProgress = 0.5f;
            if (Time.time - carryStart < 0.25f) return;

            // Gravity minus the blade's acceleration, in the blade's frame: tilt it, turn it over or flick it and the food goes
            float g = Physics.gravity.magnitude;
            Vector3 gL = carrier.InverseTransformDirection(Physics.gravity - Vector3.ClampMagnitude(cAcc, 30f) * 0.8f);
            float press = -gL.y, pull = new Vector2(gL.x, gL.z).magnitude;
            float mu = pile ? 0.55f : 0.35f; // a thin metal blade is slippery; rice clings a little more
            if (press <= 0.2f * g || pull > mu * press)
            {
                Vector3 slipDir = carrier.TransformDirection(new Vector3(gL.x, 0f, gL.z));
                DropFromSpatula(slipDir.sqrMagnitude > 1e-6f ? slipDir.normalized * 0.2f : Vector3.zero);
            }
        }

        void DropFromSpatula(Vector3 extra)
        {
            var sp = carrierItem;
            carrier = null; carrierItem = null;
            Release(Vector3.zero);
            rb.linearVelocity = cVel + extra;
            rb.angularVelocity = Vector3.ClampMagnitude(cAng, 30f); // a wrist turn carries over: that's the flip
            if (sp != null && box != null)
                foreach (var c in sp.GetComponentsInChildren<Collider>())
                    if (c != null && !c.isTrigger) { Physics.IgnoreCollision(box, c, true); if (!ignored.Contains(c)) ignored.Add(c); }
        }

        // Spatula, no plating step running: the food was slid onto a plate. Serve it like the pan's own plating recipe.
        bool TryServeOnPlate()
        {
            var cm = CookingManager.Instance;
            if (!byspatula || target != null || cm == null || tool == null) return false;
            foreach (var it in cm.LiveItems)
            {
                if (it == null || it.Definition == null || it.Definition.shape != ItemShape.Plate || it.Definition.food != FoodLook.None) continue;
                var def = it.Definition;
                Vector3 lp = it.transform.InverseTransformPoint(transform.position);
                float rad = Mathf.Max(def.size.x, def.size.z) * 0.5f;
                if (new Vector2(lp.x, lp.z).magnitude > rad * 0.92f || lp.y < -def.size.y || lp.y > def.size.y + 0.06f) continue;
                if (Vector3.Angle(it.transform.up, Vector3.up) > 35f) continue;
                var t = tool;
                if (!cm.ServeFromSpatula(t, it, transform.position, transform.rotation)) return false;
                s_Active.Remove(t);
                sourceRenderer = null;
                Destroy(gameObject);
                return true;
            }
            return false;
        }

        public static FoodDrop Begin(CookingItem tool, CookingItem target, float staticFriction, float kineticFriction)
        {
            if (tool == null) return null;
            var existing = Get(tool);
            if (existing != null)
            {
                // Food already sliding freely in the pan: the plating step takes that same piece over
                if (existing.Phase != State.InTool) return null;
                existing.free = false; existing.tossed = false; existing.target = target;
                existing.staticFriction = staticFriction; existing.kineticFriction = kineticFriction;
                return existing;
            }
            if (tool.FoodRenderer == null || !tool.FoodRenderer.enabled) return null;
            var src = tool.FoodRenderer;
            var srcMf = src.GetComponent<MeshFilter>();
            if (srcMf == null || srcMf.sharedMesh == null) return null;

            var go = new GameObject("FoodDrop_" + tool.Id);
            go.layer = tool.gameObject.layer;
            go.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
            go.transform.localScale = src.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = srcMf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = src.sharedMaterials;
            var b = new MaterialPropertyBlock();
            for (int i = 0; i < src.sharedMaterials.Length; i++) { src.GetPropertyBlock(b, i); mr.SetPropertyBlock(b, i); }
            mr.shadowCastingMode = src.shadowCastingMode;
            src.enabled = false; // the food now lives in the piece
            // carry the visible doneness (browning overlay) with the piece
            var don = src.transform.Find("Doneness");
            if (don != null) { var dc = Instantiate(don.gameObject, go.transform); dc.name = "Doneness"; don.gameObject.SetActive(false); }

            var fd = go.AddComponent<FoodDrop>();
            fd.staticFriction = staticFriction; fd.kineticFriction = kineticFriction;
            fd.Init(tool, target, src);
            var fdef = tool.Definition;
            if (fdef != null && (fdef.food == FoodLook.Rice || fdef.food == FoodLook.Blob) && tool.Shape.isContainer) fd.MakePile();
            s_Active[tool] = fd;
            return fd;
        }

        void Init(CookingItem t, CookingItem tg, Renderer src)
        {
            tool = t; target = tg; sourceRenderer = src;
            var def = tool.Definition;
            var cs = tool.Shape;
            Vector3 lp = tool.transform.InverseTransformPoint(src.transform.position);
            baseLocalY = lp.y;
            container = cs.isContainer;
            if (container) { rimY = cs.rimY; floorR = Mathf.Max(0.01f, cs.floorRadius); rimR = Mathf.Max(floorR + 0.002f, cs.rimRadius); }
            else
            {
                // Flat tool (centong head): nothing holds the food in, it slides straight off the edge
                rimY = lp.y;
                floorR = rimR = Mathf.Max(0.02f, def != null ? Mathf.Min(def.size.x, def.size.z) * 0.5f : 0.04f);
            }
            var mf = GetComponent<MeshFilter>();
            foodR = mf.sharedMesh != null ? Mathf.Max(mf.sharedMesh.bounds.extents.x, mf.sharedMesh.bounds.extents.z) * transform.lossyScale.x : floorR * 0.5f;
            foodR = Mathf.Min(foodR, rimR * 0.9f);
            halfThick = mf.sharedMesh != null ? Mathf.Max(0.003f, mf.sharedMesh.bounds.size.y * 0.5f * transform.lossyScale.y) : 0.004f;
            p = new Vector2(lp.x, lp.z); v = Vector2.zero;
            localRot = Quaternion.Inverse(tool.transform.rotation) * transform.rotation;
        }

        void Update()
        {
            if (Phase != State.InTool) { if (Phase == State.Falling) KeepAboveFloor(false, false); return; } // between physics steps too
            if (tool == null) { if (carrier != null) { DropFromSpatula(Vector3.zero); return; } Release(Vector3.zero); return; }
            if (carrier != null) { UpdateCarry(Mathf.Max(Time.deltaTime, 1e-4f)); return; }
            // The pan changed into something else (recipe finished, emptied): its own food object takes over
            if (free && tool.FoodRenderer != sourceRenderer) { sourceRenderer = null; Destroy(gameObject); return; }
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Transform T = tool.transform;
            if (overLip) { UpdateOverLip(T, dt); return; }

            // The hand moving the pan: the food feels gravity minus the pan's acceleration
            Vector3 anchor = T.TransformPoint(new Vector3(p.x, baseLocalY, p.y));
            if (hasPrev)
            {
                Vector3 nv = (anchor - prevAnchor) / dt;
                anchorAcc = Vector3.Lerp(anchorAcc, (nv - anchorVel) / dt, 0.35f);
                anchorVel = nv;
            }
            hasPrev = true; prevAnchor = anchor;
            Vector3 gW = Physics.gravity - Vector3.ClampMagnitude(anchorAcc, 25f) * shakeInfluence;
            if (Simulate && target != null)
            {
                Vector3 toT = target.transform.position - T.position; toT.y = 0;
                if (toT.sqrMagnitude > 1e-6f) gW += toT.normalized * 6f;
            }
            Vector3 gL = T.InverseTransformDirection(gW);
            Vector2 gt = new Vector2(gL.x, gL.z); // pulls along the pan floor
            float gn = -gL.y;                      // presses the food onto the pan (negative = upside down)
            TiltDegrees = Vector3.Angle(T.up, Vector3.up);

            if (gn <= 0.15f * Physics.gravity.magnitude) { Release(T.TransformVector(new Vector3(v.x, 0, v.y))); return; } // upside down: it drops out

            float r = p.magnitude;
            Vector2 radial = r > 1e-5f ? p / r : (gt.sqrMagnitude > 1e-8f ? gt.normalized : Vector2.up);
            // Where the food's CENTRE is when its edge meets the pan wall (wallIn) and when its edge reaches the lip (wallOut).
            // Between the two the food rides up the wall: it can only leave the pan over the lip, never through the side.
            float wallIn = container ? Mathf.Max(0f, floorR - foodR * 0.85f) : floorR;
            float wallOut = container ? Mathf.Max(wallIn + 0.004f, rimR - foodR * 0.3f) : rimR;
            float rise = Mathf.Max(0.002f, rimY - baseLocalY), run = Mathf.Max(0.002f, wallOut - wallIn);
            float len = Mathf.Sqrt(run * run + rise * rise);
            Vector2 a = Vector2.zero;
            float alongOut = 0f;
            if (container && r > wallIn)
            {
                // On the wall: the outward pull has to beat the climb (and friction)
                float gr = Vector2.Dot(gt, radial);
                alongOut = (gr * run - gn * rise) / len;  // + = slides outwards, up the wall
                float normal = Mathf.Max(0f, (gr * rise + gn * run) / len);
                if (!Sliding && Mathf.Abs(alongOut) > staticFriction * normal) Sliding = true;
                if (Sliding)
                {
                    a = radial * alongOut * (run / len) + (gt - radial * gr);
                    a -= (v.sqrMagnitude > 1e-6f ? v.normalized : radial * Mathf.Sign(alongOut)) * kineticFriction * normal;
                }
                if (Sliding && v.sqrMagnitude < 1e-4f && Mathf.Abs(alongOut) <= staticFriction * normal && Vector2.Dot(gt - radial * gr, gt - radial * gr) < (staticFriction * normal) * (staticFriction * normal))
                { Sliding = false; v = Vector2.zero; a = Vector2.zero; }
                // Hitting the wall from the floor: the wall takes the outward speed it can't turn into a climb
                float vr = Vector2.Dot(v, radial);
                if (vr > 0f && r - wallIn < 0.004f) v -= radial * vr * (1f - run / len);
            }
            else
            {
                float pull = gt.magnitude, hold = staticFriction * gn;
                if (!Sliding && pull > hold) Sliding = true;
                if (Sliding)
                {
                    a = gt - (v.sqrMagnitude > 1e-6f ? v.normalized : gt.normalized) * kineticFriction * gn;
                    if (v.sqrMagnitude < 1e-5f && pull < hold) { a = Vector2.zero; v = Vector2.zero; Sliding = false; }
                }
            }
            v += a * dt;
            v *= 1f - Mathf.Clamp01(0.6f * dt);
            p += v * dt;
            r = p.magnitude;
            if (r > 1e-5f) radial = p / r;

            if (!container)
            {
                // Flat tool (centong head): nothing holds the food in, it slides straight off the edge
                if (r > rimR) { ReleaseOverEdge(radial, Vector2.Dot(v, radial)); return; }
            }
            else if (r >= wallOut)
            {
                float vr = Vector2.Dot(v, radial);
                if (vr > 0.02f || alongOut > 0f)
                {
                    // Edge is at the lip and still going: it slides onto the lip and tips over it
                    BeginOverLip(radial, Mathf.Max(vr, 0.05f), run, rise);
                    return;
                }
                // Reached the lip without enough push: the wall stops it (small bounce back)
                p = radial * wallOut;
                if (vr > 0f) v -= radial * vr * 1.25f;
                r = wallOut;
            }

            // Pose: on the floor it lies flat, on the wall it climbs and tilts with the wall
            float s = container ? Mathf.Clamp01((r - wallIn) / run) : 0f;
            float y = baseLocalY + s * rise;
            Quaternion tilt = Quaternion.identity;
            if (s > 0f)
            {
                float wallDeg = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
                Vector3 axis = Vector3.Cross(Vector3.up, new Vector3(radial.x, 0f, radial.y));
                tilt = Quaternion.AngleAxis(-wallDeg * Mathf.Min(1f, s * 1.6f) * 0.6f, axis); // outer edge lifts with the wall
            }
            transform.SetPositionAndRotation(T.TransformPoint(new Vector3(p.x, y, p.y)), T.rotation * tilt * localRot);
            SlideProgress = container ? Mathf.Clamp01(r / wallOut) : Mathf.Clamp01(r / rimR);
            if (free)
            {
                // Stopped sliding: the food settles where it is and becomes the pan's food again
                settleFor = Sliding ? 0f : settleFor + dt;
                if (settleFor > 0.35f) SettleBack();
            }
        }

        void SettleBack()
        {
            if (sourceRenderer != null)
            {
                var st = sourceRenderer.transform;
                st.SetPositionAndRotation(transform.position, transform.rotation);
                sourceRenderer.enabled = true;
            }
            Destroy(gameObject);
        }

        [Tooltip("Tumble over the lip. 1 = physically correct: the food pivots about the rim under gravity as its centre passes the lip, " +
                 "so a slow slide tips over gently and a fast one shoots out flatter. Lower = stickier food that tips less, higher = more flip")]
        [Range(0f, 2f)] public float lipTumble = 1f;
        [Tooltip("How much of the pivot spin it keeps when it falls free (1 = all of it)")]
        public float airSpinKeep = 1f;

        // The food's edge has reached the lip: it slides out onto the lip (still supported), and once its centre is past
        // the lip it pivots about the rim (gravity torque on the overhang) until it falls free.
        void BeginOverLip(Vector2 radial, float outSpeed, float run, float rise)
        {
            Transform T = tool.transform;
            if (!container) { ReleaseOverEdge(radial, outSpeed); return; }
            overLip = true; lipStart = Time.time;
            lipOut = new Vector3(radial.x, 0f, radial.y);
            lipAxis = Vector3.Cross(Vector3.up, lipOut).normalized; // positive angle turns the outer edge DOWN
            lipLocal = lipOut * rimR + Vector3.up * (rimY + 0.002f);
            lipD = p.magnitude - rimR;                            // food centre relative to the lip, along the food (negative = still inside)
            lipV = outSpeed; lipTheta = 0f; lipOmega = 0f;
            // the food arrives tilted up the wall: start the pivot from that pose (outer edge raised)
            float wallDeg = Mathf.Atan2(rise, run) * Mathf.Rad2Deg * 0.6f;
            lipTheta = -wallDeg * Mathf.Deg2Rad;
            lipBaseRot = localRot;
            hasPrevCenter = false;
        }

        void UpdateOverLip(Transform T, float dt)
        {
            // gravity minus the pan's own acceleration, in the pan's frame (a jerk of the pan still counts)
            Vector3 anchor = T.TransformPoint(lipLocal);
            if (hasPrev)
            {
                Vector3 nv = (anchor - prevAnchor) / dt;
                anchorAcc = Vector3.Lerp(anchorAcc, (nv - anchorVel) / dt, 0.35f);
                anchorVel = nv;
            }
            hasPrev = true; prevAnchor = anchor;
            Vector3 gL = T.InverseTransformDirection(Physics.gravity - Vector3.ClampMagnitude(anchorAcc, 25f) * shakeInfluence);
            Quaternion q = Quaternion.AngleAxis(lipTheta * Mathf.Rad2Deg, lipAxis);
            Vector3 dirL = q * lipOut, nL = q * Vector3.up;
            float gAlong = Vector3.Dot(gL, dirL);   // pulls the food further out (+) or back in (-)
            float gNorm = -Vector3.Dot(gL, nL);      // presses the food onto the lip
            if (gNorm <= 0f && lipD > -foodR * 0.2f) { ReleaseFromLip(T); return; } // pan jerked away from under it

            // Sliding across the lip (little friction on a thin edge)
            float fr = kineticFriction * 0.5f * Mathf.Max(0f, gNorm);
            lipV += (gAlong - Mathf.Sign(lipV == 0f ? gAlong : lipV) * fr) * dt;
            lipD += lipV * dt;
            // Pivot: once the centre is past the lip the overhang's weight turns it about the rim.
            // Thin disc radius a about a point d from its centre: I = m(a^2/4 + d^2), torque = m g_n d
            if (lipD > 0f)
            {
                float I = foodR * foodR * 0.25f + lipD * lipD;
                lipOmega += lipTumble * Mathf.Max(0f, gNorm) * lipD / I * dt;
            }
            else if (lipTheta > 0f) lipOmega -= 4f * dt; // still mostly inside: it settles back flat
            lipTheta += lipOmega * dt;
            if (lipD <= 0f && lipTheta < 0f) { lipTheta = Mathf.MoveTowards(lipTheta, 0f, dt * 2f); lipOmega = Mathf.Max(0f, lipOmega); }

            // Slid back inside: back to the normal slide on the wall
            if (lipD < -foodR * 0.5f)
            {
                overLip = false;
                Vector2 rad = new Vector2(lipOut.x, lipOut.z);
                p = rad * (rimR + lipD); v = rad * lipV;
                return;
            }
            q = Quaternion.AngleAxis(lipTheta * Mathf.Rad2Deg, lipAxis);
            Vector3 cL = lipLocal + q * (lipOut * lipD + Vector3.up * halfThick);
            Vector3 cW = T.TransformPoint(cL);
            if (hasPrevCenter) centerVel = Vector3.Lerp(centerVel, (cW - prevCenterW) / dt, 0.5f);
            prevCenterW = cW; hasPrevCenter = true;
            transform.SetPositionAndRotation(cW, T.rotation * q * lipBaseRot);
            SlideProgress = 1f;
            // Off the lip (centre well past it) or turned steeply: it falls free, keeping its spin
            if (lipD > foodR * 0.9f || lipTheta > 75f * Mathf.Deg2Rad || Time.time - lipStart > 2.5f) ReleaseFromLip(T);
        }

        void ReleaseFromLip(Transform T)
        {
            overLip = false;
            Vector3 vel = hasPrevCenter ? centerVel : anchorVel;
            Vector3 axisW = T.TransformDirection(lipAxis);
            Release(Vector3.zero);
            rb.linearVelocity = vel;
            rb.angularVelocity = axisW * Mathf.Max(0f, lipOmega) * airSpinKeep;
        }

        // Flat tool (centong head): nothing to pivot about, it just tips off the edge
        void ReleaseOverEdge(Vector2 radial, float outSpeed)
        {
            Transform T = tool.transform;
            Vector3 outW = T.TransformDirection(new Vector3(radial.x, 0f, radial.y));
            Vector3 slide = T.TransformVector(new Vector3(v.x, 0, v.y));
            Release(slide);
            Vector3 axis = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(outW, Vector3.up).normalized);
            if (axis.sqrMagnitude > 1e-6f)
                rb.angularVelocity += axis.normalized * Mathf.Clamp(outSpeed / Mathf.Max(0.01f, foodR) * lipTumble, 1f, 8f);
        }

        // A wrist flick while the food is sliding (PanFlip): it leaves with the pan's velocity and spin.
        // Landing on the plate = served, landing back in the pan = caught (flipped if it turned over) and it keeps sliding.
        public bool Flick(Vector3 velocity, Vector3 angularVelocity)
        {
            if (Phase != State.InTool || tool == null || carrier != null) return false;
            overLip = false; settleFor = 0f;
            Release(Vector3.zero);
            rb.linearVelocity = velocity;
            rb.angularVelocity = Vector3.ClampMagnitude(angularVelocity, 40f);
            return true;
        }

        public static FoodDrop Get(CookingItem tool) => tool != null && s_Active.TryGetValue(tool, out var f) && f != null ? f : null;

        void Release(Vector3 slideVel)
        {
            Phase = State.Falling;
            fallStart = Time.time;
            SlideProgress = 1f;
            rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.06f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.linearDamping = 0.05f; rb.angularDamping = 0.35f; // low: the tumble it picked up keeps going in the air
            rb.maxDepenetrationVelocity = 1.5f;
            var mf = GetComponent<MeshFilter>();
            box = gameObject.AddComponent<BoxCollider>();
            if (mf.sharedMesh != null)
            {
                Bounds bb = mf.sharedMesh.bounds;
                box.center = bb.center;
                box.size = new Vector3(bb.size.x, Mathf.Max(bb.size.y, 0.008f), bb.size.z);
            }
            pm = new PhysicsMaterial("Food") { dynamicFriction = 0.8f, staticFriction = 0.9f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Maximum, bounceCombine = PhysicsMaterialCombine.Minimum };
            box.sharedMaterial = pm;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // Don't snag on the pan it is just leaving: ignore ONLY the pan colliders it overlaps right now, and switch
            // each one back on as soon as the piece is clear of it. (Ignoring the whole pan let the food fall
            // through the pan's side.)
            // Start clear of the pan floor (never ignore the floor: that is what let tossed food drop through it)
            hasPanM = false;
            KeepAboveFloor(true);
            ignored.Clear();
            if (tool != null)
                foreach (var c in tool.GetComponentsInChildren<Collider>())
                    if (c != null && !c.isTrigger && !c.name.StartsWith("Floor") && Overlaps(c)) { Physics.IgnoreCollision(box, c, true); ignored.Add(c); }
            hasPrevLocal = false;
            rb.linearVelocity = anchorVel * 0.9f + slideVel;
        }

        bool Overlaps(Collider c)
        {
            if (box == null || c == null || !c.enabled) return false;
            return Physics.ComputePenetration(box, transform.position, transform.rotation, c, c.transform.position, c.transform.rotation, out _, out float d) && d > 0.0005f;
        }

        // The pan floor as a hard constraint in the pan's own frame. The hand moves the pan straight to the tracked pose
        // each frame (a teleport, not a push), so a quick catch or flick can jump the floor past the thin food in one step
        // and contacts never see it. Here: if the food's lowest corner is under the floor while its centre is inside the
        // pan, it is lifted onto the floor and takes the pan's velocity along the floor normal (no bounce, no tunnelling).
        void KeepAboveFloor(bool atRelease, bool physicsStep = true)
        {
            if (tool == null || !container || box == null || rb == null) return;
            Transform T = tool.transform;
            float dt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            Matrix4x4 m = T.localToWorldMatrix;
            if (T.up.y < 0.15f) { if (physicsStep) { prevPanM = m; hasPanM = true; } return; }   // pan on its side / upside down: let it fall out
            var cs = tool.Shape;
            Vector3 cW = rb.position;
            Vector3 cL = T.InverseTransformPoint(cW);
            float rC = new Vector2(cL.x, cL.z).magnitude;
            if (rC < cs.RadiusAt(cL.y) - 0.002f && cL.y > cs.floorY - 0.03f && cL.y < cs.rimY + 0.02f)
            {
                Vector3 c = box.center, e = box.size * 0.5f;
                float minY = float.MaxValue;
                Quaternion rot = rb.rotation;
                Vector3 sc = transform.lossyScale;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 k = new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z) + c;
                    Vector3 w = cW + rot * Vector3.Scale(k, sc);
                    minY = Mathf.Min(minY, T.InverseTransformPoint(w).y);
                }
                float pen = cs.floorY + (atRelease ? 0.001f : 0f) - minY;
                if (pen > 0f)
                {
                    Vector3 lift = T.up * pen * T.lossyScale.y;
                    rb.position = cW + lift; transform.position = rb.position;
                    // velocity of the pan floor under the food
                    Vector3 panPtVel = hasPanM && physicsStep ? (m.MultiplyPoint3x4(cL) - prevPanM.MultiplyPoint3x4(cL)) / dt : Vector3.zero;
                    if (!atRelease && physicsStep)
                    {
                        Vector3 vRel = rb.linearVelocity - panPtVel;
                        float vn = Vector3.Dot(vRel, T.up);
                        if (vn < 0f) vRel -= T.up * vn;               // no speed into the floor
                        rb.linearVelocity = panPtVel + vRel * 0.9f;     // a bit of friction from the floor
                    }
                }
            }
            if (physicsStep) { prevPanM = m; hasPanM = true; }
        }

        // Keeps the piece from passing through the pan's wall or floor (the pan is moved by the hand, so contacts alone
        // can miss): crossing the wall below the rim from the outside, or the floor from above, is undone.
        void GuardPanWalls()
        {
            if (tool == null || !container) return;
            var T = tool.transform;
            Vector3 lp = T.InverseTransformPoint(transform.position);
            if (hasPrevLocal)
            {
                var cs = tool.Shape;
                float R(float y) => cs.RadiusAt(Mathf.Clamp(y, cs.floorY, cs.rimY));
                float rNow = new Vector2(lp.x, lp.z).magnitude, rPrev = new Vector2(prevLocal.x, prevLocal.z).magnitude;
                bool insideNow = rNow < R(lp.y) && lp.y > cs.floorY - 0.01f && lp.y < cs.rimY;
                bool wasOutsideBelowRim = rPrev > R(prevLocal.y) + 0.002f && prevLocal.y < cs.rimY;
                bool wasInsideAbove = prevLocal.y > cs.floorY + 0.002f && rPrev < R(prevLocal.y);
                bool belowFloorNow = lp.y < cs.floorY - 0.004f && rNow < R(cs.floorY);
                // Leaving through the SIDE wall (well below the lip) from inside is blocked too; going over the lip is fine
                float lipBand = 0.012f;
                bool wasInsideBelowLip = rPrev < R(prevLocal.y) - 0.001f && prevLocal.y > cs.floorY - 0.01f && prevLocal.y < cs.rimY - lipBand;
                bool outsideNowBelowLip = rNow > R(lp.y) + 0.001f && lp.y < cs.rimY - lipBand && lp.y > cs.floorY - 0.02f;
                bool throughSide = wasInsideBelowLip && outsideNowBelowLip;
                if ((insideNow && wasOutsideBelowRim) || (belowFloorNow && wasInsideAbove) || throughSide)
                {
                    Vector3 back = T.TransformPoint(prevLocal);
                    Vector3 vRel = rb.linearVelocity;
                    Vector3 radialW = T.TransformDirection(new Vector3(prevLocal.x, 0, prevLocal.z).normalized);
                    Vector3 n = belowFloorNow ? T.up : throughSide ? -radialW : radialW; // push back the way it came
                    float vn = Vector3.Dot(vRel, -n);
                    if (vn > 0f) vRel += n * vn * 1.2f;
                    rb.position = back; transform.position = back;
                    rb.linearVelocity = vRel * 0.7f;
                    // the wall/floor it nearly passed through must collide from now on
                    for (int i = ignored.Count - 1; i >= 0; i--) if (ignored[i] != null && !Overlaps(ignored[i])) { Physics.IgnoreCollision(box, ignored[i], false); ignored.RemoveAt(i); }
                    return;
                }
            }
            prevLocal = lp; hasPrevLocal = true;
        }

        void FixedUpdate()
        {
            if (Phase != State.Falling || rb == null) return;
            for (int i = ignored.Count - 1; i >= 0; i--)
            {
                var c = ignored[i];
                if (c == null) { ignored.RemoveAt(i); continue; }
                if (!Overlaps(c)) { Physics.IgnoreCollision(box, c, false); ignored.RemoveAt(i); }
            }
            KeepAboveFloor(false);
            GuardPanWalls();
            if (rb.linearVelocity.magnitude < restSpeed && Time.time - fallStart > 0.2f) restFor += Time.fixedDeltaTime;
            else restFor = 0f;
            if (restFor >= restTime || Time.time - fallStart > maxFallTime || transform.position.y < -5f) Land();
        }

        // Came to rest back inside the pan (after a flip, or a jerk that threw it up): it's caught, not dropped
        bool TryCatch()
        {
            if (tool == null || !container || rb == null) return false;
            var T = tool.transform;
            if (Vector3.Angle(T.up, Vector3.up) > 50f) return false;
            Vector3 lp = T.InverseTransformPoint(transform.position);
            if (new Vector2(lp.x, lp.z).magnitude > rimR || lp.y < -0.02f || lp.y > rimY + 0.03f) return false;
            bool flipped = Vector3.Dot(transform.up, T.up) < 0f;
            Quaternion rel = Quaternion.Inverse(T.rotation) * transform.rotation;
            float yaw = rel.eulerAngles.y;
            var mf = GetComponent<MeshFilter>();
            float hgt = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.max.y * transform.lossyScale.y : 0.006f;
            Vector2 xz = Vector2.ClampMagnitude(new Vector2(lp.x, lp.z), Mathf.Max(0f, floorR - foodR * 0.5f));
            Quaternion snapped = Quaternion.Euler(flipped ? 180f : 0f, flipped ? -yaw : yaw, 0f);
            if (flipped != lastUpsideDown) Flips++;
            CookingAudio.Play(Sfx.Splash, transform.position, 0.3f);

            if (tossed && sourceRenderer != null)
            {
                // Back into the pan: the pan's own food object takes the landed pose
                var st = sourceRenderer.transform;
                float baseY = st.localPosition.y;
                bool srcFlipped = Vector3.Dot(st.up, T.up) < 0f;
                float y0 = srcFlipped ? baseY - hgt : baseY; // un-flipped floor height of the food
                st.localPosition = new Vector3(xz.x, flipped ? y0 + hgt : y0, xz.y);
                st.localRotation = snapped;
                var don = st.Find("Doneness"); if (don != null) don.gameObject.SetActive(true);
                sourceRenderer.enabled = true;
                Destroy(gameObject);
                return true;
            }
            // Plating piece: keep sliding with the pan
            foreach (var c in ignored) if (c != null && box != null) Physics.IgnoreCollision(box, c, false);
            ignored.Clear();
            if (box != null) Destroy(box);
            Destroy(rb); rb = null; box = null;
            Phase = State.InTool; Sliding = false; v = Vector2.zero; p = xz; hasPrev = false; anchorAcc = Vector3.zero;
            bool baseFlipped = Vector3.Dot(T.rotation * localRot * Vector3.up, T.up) < 0f;
            float b0 = baseFlipped ? baseLocalY - hgt : baseLocalY;
            baseLocalY = flipped ? b0 + hgt : b0;
            localRot = snapped;
            restFor = 0f; settleFor = 0f; overLip = false;
            lastUpsideDown = flipped;
            return true;
        }
        bool lastUpsideDown;

        void Land()
        {
            if (TryCatch()) return;
            Phase = State.Landed;
            OnTarget = IsOnTarget();
            if (rb != null) rb.isKinematic = true;
            CookingAudio.Play(Sfx.Splash, transform.position, 0.35f);
            if ((tossed || free) && TryServeOnPlate()) return;
            if (tossed || free)
            {
                // Flipped / slid right out of the pan: it lies where it fell, the pan is empty
                var t = tool; s_Active.Remove(t);
                if (CookingManager.Instance != null) CookingManager.Instance.FoodLostFromPan(t, tossed ? "flipped" : "slid");
                Destroy(gameObject, 20f);
            }
        }

        bool IsOnTarget()
        {
            if (target == null) return false;
            var def = target.Definition;
            Vector3 lp = target.transform.InverseTransformPoint(transform.position);
            float rad = def != null ? Mathf.Max(def.size.x, def.size.z) * 0.5f : 0.1f;
            float h = def != null ? def.size.y : 0.02f;
            bool inside = new Vector2(lp.x, lp.z).magnitude < rad * 0.92f && lp.y > -h && lp.y < h + 0.06f;
            return inside && Vector3.Angle(target.transform.up, Vector3.up) < 35f;
        }

        // Where it actually landed on the target (the served food is placed there)
        public Vector3 LocalOnTarget => target != null ? target.transform.InverseTransformPoint(transform.position) : Vector3.zero;
        public float YawOnTarget => target != null ? (Quaternion.Inverse(target.transform.rotation) * transform.rotation).eulerAngles.y : 0f;

        // Cancelled before it fell: the food goes back into the tool
        public void ReturnToTool()
        {
            if (sourceRenderer != null) sourceRenderer.enabled = true;
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (pm != null) Destroy(pm);
            if (tool != null && s_Active.TryGetValue(tool, out var f) && f == this) s_Active.Remove(tool);
            if (sourceRenderer != null) { var don = sourceRenderer.transform.Find("Doneness"); if (don != null) don.gameObject.SetActive(true); }
        }
    }
}
