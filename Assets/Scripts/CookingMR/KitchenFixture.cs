using UnityEngine;

namespace CookingMR
{
    // A built-in, non-grabbable part of the kitchen that acts like an item in recipes (e.g. the stove burner = "stove").
    // While a fixture with an id exists, that id is removed from the Spawn Menu.
    public class KitchenFixture : MonoBehaviour
    {
        public string itemId = "stove";
        [Tooltip("Add a solid collider so items can rest on this fixture (e.g. a pan on the burner)")]
        public bool solidSurface = true;
        [Tooltip("World-space thickness of the solid collider, extending DOWN from the fixture's top surface")]
        public float surfaceThickness = 0.04f;
        public CookingItem Item { get; private set; }

        public void Bind(ItemDefinition def)
        {
            if (def == null) return;
            var rb = RuntimeUI.GetOrAdd<Rigidbody>(gameObject);
            rb.isKinematic = true; rb.useGravity = false;
            if (solidSurface) EnsureSolidSurface();
            Item = RuntimeUI.GetOrAdd<CookingItem>(gameObject);
            Item.IsFixture = true;
            if (itemId == "stove") RuntimeUI.GetOrAdd<StoveBurner>(gameObject); // igniter, flame and heat source
            Item.Init(def);
        }

        void EnsureSolidSurface()
        {
            foreach (var c in GetComponents<Collider>()) if (!c.isTrigger) return;
            var mf = GetComponent<MeshFilter>();
            Bounds mb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            var bc = gameObject.AddComponent<BoxCollider>();
            float sy = Mathf.Max(1e-5f, Mathf.Abs(transform.lossyScale.y));
            float top = mb.max.y;
            float h = Mathf.Max(mb.size.y, surfaceThickness / sy);
            // Slightly smaller than the disc so it doesn't stick out of a round burner much
            bc.size = new Vector3(mb.size.x * 0.9f, h, mb.size.z * 0.9f);
            bc.center = new Vector3(mb.center.x, top - h * 0.5f, mb.center.z);
            bc.isTrigger = false;
        }
    }
}
