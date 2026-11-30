using UnityEngine;

namespace CookingMR
{
    // Trigger volume at the mouth of the bin: drop an item in to remove it (counts as a small 'waste' mess penalty in missions).
    [RequireComponent(typeof(Collider))]
    public class KitchenTrash : MonoBehaviour
    {
        Collider zone;

        void Awake()
        {
            zone = GetComponent<Collider>();
            zone.isTrigger = true;
            var rb = RuntimeUI.GetOrAdd<Rigidbody>(gameObject);
            rb.isKinematic = true; rb.useGravity = false;
        }

        void OnTriggerStay(Collider other)
        {
            var item = other.GetComponentInParent<CookingItem>();
            if (item == null || item.IsFixture || CookingManager.Instance == null) return;
            if (!zone.bounds.Contains(item.transform.position)) return; // item centre must be inside the bin mouth
            string n = item.DisplayName;
            CookingAudio.Play(Sfx.Trash, item.transform.position);
            MessTracker.AddWaste();
            CookingManager.Instance.DestroyItem(item);
            var mm = MissionManager.Instance;
            if (mm != null && mm.Hud != null) mm.Hud.Flash($"Threw away {n}", new Color(0.8f, 0.8f, 0.8f), 2f);
        }
    }
}
