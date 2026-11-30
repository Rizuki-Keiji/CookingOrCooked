using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CookingMR
{
    // Safety net for "MissingReferenceException: The object of type 'SphereCollider' has been destroyed".
    // Grab/hand-interaction components (Meta Interaction SDK Grabbable, HandGrabInteractable, ...) collect the
    // item's colliders once when they start and keep using that list (ClosestPoint / hover checks).
    // If any of those colliders is destroyed later, the cached list holds a dead reference and Unity throws every frame.
    // This runs before them each frame and removes destroyed colliders from such cached lists (Collider[] and List<Collider>
    // fields on components of this item). It never adds or changes colliders, it only drops dead entries.
    [DefaultExecutionOrder(-32000)]
    public class ColliderCacheGuard : MonoBehaviour
    {
        struct Slot { public Component owner; public FieldInfo field; }
        static readonly Dictionary<Type, FieldInfo[]> s_Fields = new Dictionary<Type, FieldInfo[]>();
        readonly List<Slot> slots = new List<Slot>();
        bool scanned;
        int componentCount = -1;

        public static void PruneNow(GameObject root)
        {
            if (root == null) return;
            var g = root.GetComponentInParent<ColliderCacheGuard>();
            if (g != null) { g.scanned = false; g.Prune(); }
        }

        void Update() { Prune(); }
        void FixedUpdate() { Prune(); }

        void Scan()
        {
            slots.Clear();
            var comps = GetComponentsInChildren<MonoBehaviour>(true);
            componentCount = comps.Length;
            foreach (var mb in comps)
            {
                if (mb == null || mb == this) continue;
                foreach (var f in FieldsOf(mb.GetType())) slots.Add(new Slot { owner = mb, field = f });
            }
            scanned = true;
        }

        static FieldInfo[] FieldsOf(Type t)
        {
            if (s_Fields.TryGetValue(t, out var cached)) return cached;
            var list = new List<FieldInfo>();
            for (var tt = t; tt != null && tt != typeof(MonoBehaviour); tt = tt.BaseType)
                foreach (var f in tt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (f.FieldType == typeof(Collider[]) || f.FieldType == typeof(List<Collider>)) list.Add(f);
            var arr = list.ToArray();
            s_Fields[t] = arr;
            return arr;
        }

        void Prune()
        {
            // re-scan when components were added/removed (grab components may be added after spawn)
            if (!scanned || (Time.frameCount & 31) == 0 && GetComponentsInChildren<MonoBehaviour>(true).Length != componentCount) Scan();
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s.owner == null) continue;
                object v;
                try { v = s.field.GetValue(s.owner); } catch { continue; }
                if (v is Collider[] arr)
                {
                    int dead = 0;
                    foreach (var c in arr) if (c == null) dead++;
                    if (dead == 0) continue;
                    var keep = new List<Collider>(arr.Length - dead);
                    foreach (var c in arr) if (c != null) keep.Add(c);
                    try { s.field.SetValue(s.owner, keep.ToArray()); } catch { }
                }
                else if (v is List<Collider> list)
                    list.RemoveAll(c => c == null);
            }
        }
    }
}
