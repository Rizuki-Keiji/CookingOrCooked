using UnityEngine;

namespace CookingMR
{
    // Small flying drops thrown out of a liquid (a hand slapping the water, a stream hitting a hand).
    // They fall under gravity, vanish when they hit something, and wet the lens if they reach your face.
    public class LiquidSplash : MonoBehaviour
    {
        static Material s_Mat;
        Color color; float born;

        public static void Spawn(Vector3 pos, Vector3 vel, Color c, int count, float spread)
        {
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Splash";
                float s = Random.Range(0.004f, 0.008f);
                go.transform.position = pos + Random.insideUnitSphere * 0.01f;
                go.transform.localScale = Vector3.one * s;
                var r = go.GetComponent<Renderer>();
                if (s_Mat == null) s_Mat = RuntimeUI.MakeMaterial(Color.white);
                r.sharedMaterial = s_Mat;
                var mpb = new MaterialPropertyBlock(); Color cc = c; cc.a = Mathf.Max(0.45f, c.a * 0.6f); mpb.SetColor("_Color", cc); r.SetPropertyBlock(mpb);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.001f; rb.linearDamping = 0.2f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.linearVelocity = vel + Random.insideUnitSphere * vel.magnitude * spread;
                var sp = go.AddComponent<LiquidSplash>(); sp.color = c; sp.born = Time.time;
            }
        }

        void Update()
        {
            if (LensWetness.InHead(transform.position, 0.01f))
            {
                LensWetness.Ensure().AddAt(transform.position, 0.18f, color);
                Destroy(gameObject); return;
            }
            if (Time.time - born > 2.5f || transform.position.y < -20f) Destroy(gameObject);
        }

        void OnCollisionEnter(Collision c)
        {
            if (c.collider.GetComponent<LiquidSplash>() != null) return;
            if (Time.time - born > 0.05f) Destroy(gameObject);
        }
    }
}
