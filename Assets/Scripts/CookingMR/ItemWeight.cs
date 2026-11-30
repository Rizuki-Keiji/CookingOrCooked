using UnityEngine;

namespace CookingMR
{
    // Weight & inertia for spawned items.
    //  - Realistic mass per item (heavy stone cobek, light shallot...) plus the weight of any liquid inside.
    //  - Low centre of mass for containers/boards so they don't tip over, and a larger inertia so they don't spin easily.
    //  - When the item is let go, very fast spins / throws from hand tracking are tamed (heavier items more so).
    //  - Resting on a surface, round food gets rolling resistance so it doesn't roll off the counter.
    // Added automatically by CookingManager to every spawned item.
    [DisallowMultipleComponent]
    public class ItemWeight : MonoBehaviour
    {
        [Tooltip("Max spin (rad/s) right after release for a 0.1 kg item; heavier items get less")]
        public float releaseSpinLimit = 6f;
        [Tooltip("Max speed (m/s) right after release (stops hand-tracking 'teleports' flinging items)")]
        public float releaseSpeedLimit = 2.5f;
        [Tooltip("How fast rolling/spinning dies out while touching a surface (1/s)")]
        public float rollResistance = 4f;
        [Tooltip("Below these speeds a resting item is put to sleep, so it can't creep or slowly roll away")]
        public float restSpeed = 0.03f, restSpin = 0.35f;

        Rigidbody rb;
        bool wasKinematic;
        float lastContact = -1f, released = -1f;
        float massKg = 0.1f;
        bool round;

        public float Mass => massKg;

        // Called by CookingManager after the colliders exist
        public void Setup(Rigidbody body, ItemDefinition def, ContainerShape cs, bool customPrefab)
        {
            rb = body;
            if (rb == null || def == null) return;
            massKg = def.massKg > 0f ? def.massKg : AutoMass(def);
            if (def.fluid != null && def.fluid.Enabled && cs.isContainer) massKg += LiquidMass(cs);
            round = def.shape == ItemShape.Sphere || def.shape == ItemShape.Bulb || def.shape == ItemShape.Log || def.shape == ItemShape.Egg;

            rb.mass = massKg;
            rb.ResetCenterOfMass();
            rb.ResetInertiaTensor();
            Vector3 com = rb.centerOfMass;
            if (def.lowCenterOfMass)
            {
                bool flat = def.shape == ItemShape.Board || def.shape == ItemShape.Plate;
                if (cs.isContainer) com.y = Mathf.Min(com.y, cs.floorY + 0.004f);          // weight sits in the floor of the container
                else if (flat) com.y -= def.size.y * 0.3f;
                else if (def.shape == ItemShape.Bulb) com.y -= def.size.y * 0.18f;        // onions sit on their root end
                else if (def.shape == ItemShape.Stick && def.id != null && def.id.Contains("ulekan")) com.y -= def.size.y * 0.2f; // heavy pestle head
                rb.centerOfMass = com;
            }
            float k = def.inertiaScale > 0f ? def.inertiaScale : AutoInertia(def, cs);
            rb.inertiaTensor = rb.inertiaTensor * k;
            rb.angularDamping = round ? 1.5f : Mathf.Lerp(0.6f, 2f, Mathf.InverseLerp(0.2f, 3f, massKg));
            rb.linearDamping = 0.05f;
            rb.maxAngularVelocity = round ? 12f : 9f;
            rb.solverIterations = Mathf.Max(rb.solverIterations, 10);
            rb.solverVelocityIterations = Mathf.Max(rb.solverVelocityIterations, 4);
            rb.sleepThreshold = 0.01f;
            wasKinematic = rb.isKinematic;
        }

        static float AutoMass(ItemDefinition d)
        {
            string id = d.id ?? "";
            if (id.Contains("cobek") || id == "sambal" || id.StartsWith("sambal")) return 2.5f; // volcanic stone mortar
            if (id.Contains("ulekan")) return 0.5f;
            Vector3 s = d.size;
            float vol = Mathf.Max(1e-6f, s.x * s.y * s.z);
            switch (d.shape)
            {
                case ItemShape.Knife: return 0.18f;
                case ItemShape.Board: return Mathf.Clamp(vol * 700f, 0.4f, 2f);      // wood
                case ItemShape.Pan: return 0.9f;
                case ItemShape.Pot: return 1.1f;
                case ItemShape.Bowl: return 0.35f;
                case ItemShape.Plate: return 0.45f;
                case ItemShape.Cup: return 0.25f;
                case ItemShape.Shaker: return 0.12f;
                case ItemShape.Whisk: return 0.1f;
                case ItemShape.Stick: return 0.12f;
                case ItemShape.Paddle: return 0.06f;
                case ItemShape.Egg: return 0.06f;
                case ItemShape.Bulb: return Mathf.Clamp(vol * 450f, 0.01f, 0.2f);
                case ItemShape.Log: return Mathf.Clamp(vol * 600f, 0.005f, 0.4f);
                case ItemShape.Sphere: return Mathf.Clamp(vol * 520f, 0.02f, 0.4f);   // tomato ~0.1 kg
                default: return Mathf.Clamp(vol * 600f, 0.01f, 1f);
            }
        }

        static float LiquidMass(ContainerShape cs)
        {
            float depth = Mathf.Max(0.005f, cs.rimY - cs.floorY);
            float r = (cs.floorRadius + cs.rimRadius) * 0.5f;
            return Mathf.Clamp(Mathf.PI * r * r * depth * 0.45f * 1000f, 0.03f, 2.5f); // ~45% full of water
        }

        static float AutoInertia(ItemDefinition d, ContainerShape cs)
        {
            if (d.id != null && d.id.Contains("cobek")) return 3f;
            if (cs.isContainer) return 2f;
            switch (d.shape)
            {
                case ItemShape.Board: case ItemShape.Plate: return 2.5f;
                case ItemShape.Knife: case ItemShape.Paddle: case ItemShape.Stick: return 1.6f;
                case ItemShape.Bulb: case ItemShape.Sphere: case ItemShape.Log: case ItemShape.Egg: return 1.5f;
                default: return 1.3f;
            }
        }

        void OnCollisionStay(Collision c) { if (c.collider.GetComponent<FluidDrop>() == null) lastContact = Time.time; }
        void OnCollisionEnter(Collision c) { if (c.collider.GetComponent<FluidDrop>() == null) lastContact = Time.time; }

        void FixedUpdate()
        {
            if (rb == null) return;
            if (rb.isKinematic) { wasKinematic = true; return; }
            float dt = Time.fixedDeltaTime;

            // Just let go (or the grab system switched it back to dynamic): tame the throw
            if (wasKinematic) { wasKinematic = false; released = Time.time; }
            if (released >= 0f && Time.time - released < 0.25f)
            {
                float heavy = Mathf.Sqrt(Mathf.Max(0.1f, massKg) / 0.1f);
                float spin = releaseSpinLimit / heavy;
                if (rb.angularVelocity.magnitude > spin) rb.angularVelocity = rb.angularVelocity.normalized * spin;
                if (rb.linearVelocity.magnitude > releaseSpeedLimit) rb.linearVelocity = rb.linearVelocity.normalized * releaseSpeedLimit;
            }

            // Touching something: rolling resistance + come to a real stop
            if (Time.time - lastContact < 0.1f)
            {
                float rr = round ? rollResistance * 1.5f : rollResistance;
                rb.angularVelocity *= Mathf.Exp(-rr * dt);
                bool settledAfterRelease = released < 0f || Time.time - released > 0.5f;
                if (settledAfterRelease && rb.linearVelocity.magnitude < restSpeed && rb.angularVelocity.magnitude < restSpin)
                {
                    rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                }
            }
        }
    }
}
