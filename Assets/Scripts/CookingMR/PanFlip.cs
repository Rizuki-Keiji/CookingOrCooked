using UnityEngine;

namespace CookingMR
{
    // Physical flipping of food in a pan (fried egg, omelette). No button and no animation:
    // jerk the pan up and stop it sharply (a wrist flick). The moment the pan decelerates faster than gravity
    // the food really separates from it (zero contact force), keeps the pan's velocity, picks up spin from the
    // flick and flies as a rigid body. It lands back in the pan (flipped if it turned over, browned side up)
    // or, if you missed, wherever physics puts it. Added automatically to pans that hold solid food.
    [DisallowMultipleComponent]
    public class PanFlip : MonoBehaviour
    {
        [Tooltip("Upward speed (m/s) the pan needs just before the stop. Filters hand-tracking jitter")]
        public float minUpSpeed = 0.7f;
        [Tooltip("How far past 'weightless' the pan must decelerate (in g) for the food to lift off")]
        public float liftMargin = 0.15f;
        [Tooltip("Extra spin from the lip of the pan pushing the near edge of the food (rad/s per m/s)")]
        public float lipSpin = 9f;
        public float cooldown = 0.8f;

        CookingItem item;
        Vector3 prevP, vel, acc, angVel; Quaternion prevR;
        bool has, wasSliding; float peakUp, peakAt, lastToss;

        void Awake() { item = GetComponent<CookingItem>(); }

        [Header("Free sliding (always on, not only when plating)")]
        [Tooltip("Food slides when you tilt the pan, even with no plating step: it rides up the wall and can tip out over the rim")]
        public bool freeSliding = true;
        [Tooltip("Friction of a single piece (egg, omelette) on the pan: slides at about atan(value) degrees of tilt")]
        public float slideStaticFriction = 0.45f, slideKineticFriction = 0.22f;
        [Tooltip("Friction of a rice / blob pile: stickier, slides at about atan(value) degrees of tilt (0.6 = ~31 degrees)")]
        public float pileStaticFriction = 0.6f, pileKineticFriction = 0.4f;
        int slideFrames;

        // Same test FoodDrop uses: gravity (minus the pan's acceleration) along the pan floor beats friction.
        // Piles (rice, blobs) and wok tossing are left to their own systems.
        void TryStartSlide(Transform T)
        {
            if (!freeSliding || item == null || item.Definition == null || item.Fluid != null) { slideFrames = 0; return; }
            var food = item.Definition.food;
            // The wok during the toss step has its own spill rule (WokToss); everything else slides, piles included
            if (food == FoodLook.None || WokToss.TossIds.Contains(item.Id)) { slideFrames = 0; return; }
            if (Time.time - lastToss < cooldown) { slideFrames = 0; return; }
            bool pile = food == FoodLook.Rice || food == FoodLook.Blob;
            float sf = pile ? pileStaticFriction : slideStaticFriction, kf = pile ? pileKineticFriction : slideKineticFriction;
            Vector3 gL = T.InverseTransformDirection(Physics.gravity - Vector3.ClampMagnitude(acc, 25f) * 0.8f);
            float pull = new Vector2(gL.x, gL.z).magnitude, hold = sf * -gL.y;
            bool tilted = Vector3.Angle(T.up, Vector3.up) > 10f;
            slideFrames = pull > hold && -gL.y > 0f && tilted ? slideFrames + 1 : 0;
            if (slideFrames >= 3) { slideFrames = 0; FoodDrop.BeginFree(item, sf, kf, pile); }
        }

        void LateUpdate()
        {
            if (item == null) item = GetComponent<CookingItem>();
            var fr = item != null ? item.FoodRenderer : null;
            // Food that is sliding out for plating can be flicked too (flip it on the way to the plate, or back into the pan)
            var slide = FoodDrop.Get(item);
            bool sliding = slide != null && slide.Phase == FoodDrop.State.InTool;
            if (slide != null && (!sliding || slide.Carried)) { has = false; return; } // already in the air, or on the spatula
            if (!sliding && (fr == null || !fr.enabled || item.Fluid != null)) { has = false; return; }
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Transform T = transform;
            // Track the pan under the food (not the food's own slide), so sliding doesn't look like a flick
            Vector3 pnt = sliding || fr == null ? T.position : fr.transform.position;
            if (sliding != wasSliding) { wasSliding = sliding; has = false; } // tracked point changed: restart the estimate
            if (has)
            {
                Vector3 nv = (pnt - prevP) / dt;
                if ((nv - vel).magnitude > 12f) { prevP = pnt; prevR = T.rotation; return; } // tracking jump
                acc = Vector3.Lerp(acc, (nv - vel) / dt, 0.4f);
                vel = nv;
                (T.rotation * Quaternion.Inverse(prevR)).ToAngleAxis(out float ang, out Vector3 ax);
                if (ang > 180f) ang -= 360f;
                if (!float.IsNaN(ax.x) && !float.IsInfinity(ax.x)) angVel = Vector3.Lerp(angVel, ax * ang * Mathf.Deg2Rad / dt, 0.5f);
            }
            prevP = pnt; prevR = T.rotation;
            if (!has) { has = true; vel = Vector3.zero; acc = Vector3.zero; return; }

            if (vel.y > peakUp || Time.time - peakAt > 0.25f) { peakUp = vel.y; peakAt = Time.time; }
            if (!sliding) TryStartSlide(T);
            if (Time.time - lastToss < cooldown) return;
            if (Vector3.Angle(T.up, Vector3.up) > 55f) return;

            // Contact force on the food along the pan's normal (per unit mass): g + pan acceleration
            float g = Physics.gravity.magnitude;
            float normal = Vector3.Dot(-Physics.gravity + Vector3.ClampMagnitude(acc, 60f), T.up);
            if (normal < -liftMargin * g && peakUp > minUpSpeed)
            {
                lastToss = Time.time;
                // spin: the wrist flick + the lip throwing the far edge over (axis = horizontal, across the throw)
                Vector3 hv = Vector3.ProjectOnPlane(vel, Vector3.up);
                Vector3 spin = angVel;
                if (hv.sqrMagnitude > 1e-4f) spin += Vector3.Cross(Vector3.up, hv.normalized) * hv.magnitude * lipSpin;
                Vector3 launch = vel + Vector3.Cross(angVel, pnt - T.position);
                bool flew = sliding ? slide.Flick(launch, spin) : FoodDrop.Toss(item, launch, spin) != null;
                if (flew) CookingAudio.Play(Sfx.Slosh, pnt, 0.35f);
            }
        }
    }
}
