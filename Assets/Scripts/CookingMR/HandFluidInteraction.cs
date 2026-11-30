using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Your tracked hands touch liquids:
    //  - dip a finger/hand into water, oil or beaten egg: the surface piles up in front of the moving hand and sloshes,
    //    ripples and a slosh sound follow; slap or flick fast at the surface and liquid splashes out (and can hit your face)
    //  - raw egg droplets are pushed and dragged along by the hand
    //  - a spilled puddle on the counter is smeared along when you sweep through it
    //  - a pour stream or the tap is stopped by your hand (it splashes off it) instead of passing through
    // Uses the joints from HandTouchInput (XR Hands). Created automatically.
    public class HandFluidInteraction : MonoBehaviour
    {
        public static HandFluidInteraction Instance { get; private set; }
        [Tooltip("Touch radius of a fingertip / palm (m)")]
        public float fingerRadius = 0.012f, palmRadius = 0.035f;

        struct HP { public Vector3 pos, vel; public float r; }
        readonly List<HP> points = new List<HP>(20);
        readonly Dictionary<int, Vector3> prev = new Dictionary<int, Vector3>();
        float lastStreamSplash;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance == null && Object.FindFirstObjectByType<HandFluidInteraction>() == null)
                new GameObject("HandFluidInteraction (auto)").AddComponent<HandFluidInteraction>();
        }

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Update()
        {
            points.Clear();
            var hti = HandTouchInput.Instance;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (hti != null)
                for (int hand = 0; hand < 2; hand++)
                {
                    var pts = hti.HandPoints(hand == 0);
                    for (int i = 0; i < pts.Count; i++)
                    {
                        int key = hand * 32 + i;
                        Vector3 v = prev.TryGetValue(key, out var pp) ? (pts[i] - pp) / dt : Vector3.zero;
                        if (v.magnitude > 6f) v = Vector3.zero; // tracking jump
                        prev[key] = pts[i];
                        bool palm = i == pts.Count - 1; // HandTouchInput lists the palm last
                        points.Add(new HP { pos = pts[i], vel = v, r = palm ? palmRadius : fingerRadius });
                    }
                    if (pts.Count == 0) for (int i = 0; i < 12; i++) prev.Remove(hand * 32 + i);
                }
            if (points.Count == 0) return;
            var bodies = FluidBody.All;
            for (int b = bodies.Count - 1; b >= 0; b--)
            {
                var fb = bodies[b];
                if (fb == null || !fb.isActiveAndEnabled) continue;
                foreach (var p in points) fb.HandTouch(p.pos, p.vel, p.r);
            }
        }

        // Stream segment a->b against any hand point
        public static bool SegmentHitsHand(Vector3 a, Vector3 b, out Vector3 point, out Vector3 vel)
        {
            point = default; vel = default;
            var inst = Instance;
            if (inst == null || inst.points.Count == 0) return false;
            float best = float.MaxValue; bool found = false;
            Vector3 d = b - a; float len2 = d.sqrMagnitude; if (len2 < 1e-10f) return false;
            foreach (var p in inst.points)
            {
                float t = Mathf.Clamp01(Vector3.Dot(p.pos - a, d) / len2);
                Vector3 c = a + d * t;
                float rr = p.r + 0.006f;
                if ((c - p.pos).sqrMagnitude < rr * rr && t < best) { best = t; point = c; vel = p.vel; found = true; }
            }
            return found;
        }

        // A stream hitting a hand splashes off it
        public static void StreamOnHand(Vector3 point, Vector3 streamVel, float flow, Color c)
        {
            var inst = Instance; if (inst == null) return;
            if (Time.time - inst.lastStreamSplash < 0.08f) return;
            inst.lastStreamSplash = Time.time;
            Vector3 deflect = Vector3.Reflect(streamVel, Vector3.up) * 0.25f + Vector3.ProjectOnPlane(Random.onUnitSphere, Vector3.up) * 0.5f;
            LiquidSplash.Spawn(point, deflect, c, Mathf.Clamp(Mathf.RoundToInt(flow * 4e4f), 1, 4), 0.6f);
        }
    }
}
