using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Attached to every spawned ingredient/tool. A slightly larger trigger sphere ("CombineZone")
    // detects when two items are brought together and asks CookingManager to open the action popup.
    public class CookingItem : MonoBehaviour
    {
        public ItemDefinition Definition { get; private set; }
        public string Id => Definition != null ? Definition.id : "";
        public string DisplayName => Definition != null ? Definition.displayName : name;
        public float SpawnTime { get; private set; }
        public bool IsFixture { get; set; }
        public FluidBody Fluid { get; set; }
        public Renderer FoodRenderer { get; set; }
        // Inside of the container (floor/rim) of the code-made model, used by real plating (FoodDrop)
        public ContainerShape Shape { get; set; }

        // Gradual cooking colour on the food/liquid (k: 0 = as spawned, 1 = fully 'c')
        public void SetCookTint(Color c, float k)
        {
            if (Fluid != null) Fluid.SetTint(c, k);
            if (FoodRenderer != null && Definition != null)
            {
                var b = new MaterialPropertyBlock();
                FoodRenderer.GetPropertyBlock(b, 0);
                Color col = Color.Lerp(Definition.foodColor, c, Mathf.Clamp01(k));
                b.SetColor("_BaseColor", col); b.SetColor("_Color", col);
                FoodRenderer.SetPropertyBlock(b, 0);
            }
        }

        // Visible doneness. cooked: 0 = raw (runny, glossy egg white) .. 1 = set (opaque white). burnt: 0 .. 1 = black.
        // Liquids/droplets (raw egg in the pan) change colour per droplet (hot zones first); solid food (fried egg,
        // omelette) browns on the side that touches the pan, edges first (see FoodDoneness).
        public void SetDoneness(float cooked, float burnt)
        {
            if (Fluid != null) Fluid.SetDoneness(cooked, burnt);
            var fd = FoodDoneness.For(this);
            if (fd != null) fd.Drive(cooked, burnt);
        }

        TextMeshPro label;
        GameObject zoneGo;
        float labelHeight;

        public void Init(ItemDefinition def)
        {
            Definition = def;
            SpawnTime = Time.time;
            if (!IsFixture) name = "Item_" + def.id;
            // Safe to call again (fixtures are re-bound every mission, filled/emptied items are re-initialised in place).
            // The CombineZone collider and the label are REUSED, never destroyed: the Meta grab components cache the
            // item's colliders when they start, and destroying one of them caused
            // "MissingReferenceException: SphereCollider has been destroyed" while the item was hovered or held.

            // Bounds of all renderers (world space)
            var rends = GetComponentsInChildren<Renderer>();
            Bounds b = new Bounds(transform.position, Vector3.one * 0.05f);
            bool first = true;
            foreach (var r in rends)
            {
                if (r.GetComponent<TMP_Text>() != null || r.name == "Food") continue;
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }

            // Trigger zone used for "bring two items together"
            if (zoneGo == null)
            {
                var existing = transform.Find("CombineZone");
                zoneGo = existing != null ? existing.gameObject : new GameObject("CombineZone");
                zoneGo.layer = gameObject.layer;
                zoneGo.transform.SetParent(transform, false);
            }
            zoneGo.transform.position = b.center;
            var zone = zoneGo.GetComponent<SphereCollider>();
            if (zone == null) zone = zoneGo.AddComponent<SphereCollider>();
            zone.isTrigger = true;
            float lossy = Mathf.Max(transform.lossyScale.x, transform.lossyScale.y, transform.lossyScale.z, 0.0001f);
            zone.radius = (b.extents.magnitude * 0.9f + 0.01f) / lossy;

            // Floating name tag
            labelHeight = b.extents.y + 0.035f;
            if (label == null)
            {
                var lgo = new GameObject("Label_" + def.id);
                label = lgo.AddComponent<TextMeshPro>();
                lgo.transform.localScale = Vector3.one * 0.01f;
            }
            label.gameObject.name = "Label_" + def.id;
            label.rectTransform.sizeDelta = new Vector2(20, 4);
            label.fontSize = 11;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.outlineWidth = 0.25f;
            label.outlineColor = Color.black;
            label.text = def.displayName;
        }

        // Drops destroyed colliders from any cached collider lists (Meta grab components) before they are used.
        ColliderCacheGuard guard;
        void Awake() { guard = RuntimeUI.GetOrAdd<ColliderCacheGuard>(gameObject); }

        void LateUpdate()
        {
            if (label == null) return;
            var head = RuntimeUI.Head();
            label.transform.position = transform.position + Vector3.up * labelHeight;
            if (head != null) label.transform.rotation = Quaternion.LookRotation(label.transform.position - head.position, Vector3.up);
        }

        void OnDestroy() { if (label != null) Destroy(label.gameObject); }

        void OnTriggerEnter(Collider other)
        {
            var o = other.GetComponentInParent<CookingItem>();
            if (o == null || o == this) return;
            // Both items may report; CookingManager de-duplicates the pair.
            // (Fixtures have no moving rigidbody, so the spawned item's report is the one that arrives.)
            if (CookingManager.Instance != null)
                CookingManager.Instance.OnItemsTouched(this, o);
        }
    }
}
