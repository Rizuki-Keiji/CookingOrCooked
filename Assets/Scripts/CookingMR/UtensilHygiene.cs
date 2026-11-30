using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Utensils get dirty when you use them on food. A dirty utensil can't be used on a DIFFERENT ingredient
    // until it is washed: turn on the sink tap and hold it under the running water.
    public static class UtensilHygiene
    {
        public static bool Enabled = true;
        // Item ids that count as utensils (reusable tools that are not used up by a recipe)
        public static readonly HashSet<string> Utensils = new HashSet<string> { "knife", "whisk", "centong", "ulekan", "strainer", "spatula" };

        public static bool IsUtensil(CookingItem it) => it != null && !it.IsFixture && Utensils.Contains(it.Id);

        // Ingredient "family": a utensil can keep working on the same family without washing
        public static string Family(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string s = id.ToLowerInvariant();
            if (s.StartsWith("wok")) return "nasi goreng";
            if (s.Contains("shallot")) return "bawang merah";
            if (s.Contains("garlic")) return "bawang putih";
            if (s.Contains("chili") || s.Contains("rawit")) return "cabai";
            if (s.Contains("tomato")) return "tomat";
            if (s.Contains("egg") || s.Contains("omelette")) return "egg";
            if (s.Contains("rice") || s.Contains("nasi")) return "rice";
            if (s.Contains("cobek") || s.Contains("sambal")) return "sambal";
            if (s.Contains("terasi")) return "terasi";
            return s;
        }

        static CookingItem ToolOf(CookingItem a, CookingItem b, RecipeDefinition r, out CookingItem other)
        {
            CookingItem itemA = r.itemA == a.Id ? a : b;
            CookingItem itemB = itemA == a ? b : a;
            other = null;
            if (!r.consumeA && IsUtensil(itemA)) { other = itemB; return itemA; }
            if (!r.consumeB && IsUtensil(itemB)) { other = itemA; return itemB; }
            return null;
        }

        // Called before the action popup. True = blocked because the utensil is dirty from another ingredient.
        public static bool Blocks(CookingItem a, CookingItem b, List<RecipeDefinition> matches)
        {
            if (!Enabled || matches == null || matches.Count == 0 || a == null || b == null) return false;
            var tool = ToolOf(a, b, matches[0], out var other);
            if (tool == null || other == null) return false;
            var d = tool.GetComponent<DirtyUtensil>();
            if (d == null || d.family == Family(other.Id)) return false;
            var mm = MissionManager.Instance;
            if (mm != null && mm.Hud != null)
                mm.Hud.Flash($"The {tool.DisplayName} is dirty from {d.foodName}. Wash it first: turn on the sink tap and hold it under the water.", new Color(1f, 0.75f, 0.35f), 5f);
            CookingAudio.Play(Sfx.Mistake, tool.transform.position, 0.35f);
            return true;
        }

        // Called after a recipe completed. Ids are captured before consumed items were destroyed.
        public static void AfterRecipe(CookingItem keptA, CookingItem keptB, string idA, string idB)
        {
            if (!Enabled) return;
            if (IsUtensil(keptA)) MarkDirty(keptA, idB);
            if (IsUtensil(keptB)) MarkDirty(keptB, idA);
        }

        public static void MarkDirty(CookingItem tool, string foodId)
        {
            if (!Enabled || !IsUtensil(tool) || string.IsNullOrEmpty(foodId)) return;
            var d = RuntimeUI.GetOrAdd<DirtyUtensil>(tool.gameObject);
            d.family = Family(foodId);
            var def = CookingManager.Instance != null ? CookingManager.Instance.GetItem(foodId) : null;
            d.foodName = def != null ? def.displayName : foodId;
        }
    }

    public class DirtyUtensil : MonoBehaviour
    {
        public string family, foodName;
        public float washSeconds = 1.5f;
        public float streamRadius = 0.1f, streamLength = 0.45f;
        float washed;
        TextMeshPro tag;
        CookingItem item;

        void Start()
        {
            item = GetComponent<CookingItem>();
            tag = RuntimeUI.Text(null, "DirtyTag", transform.position, new Vector2(0.18f, 0.02f), 6f, TextAlignmentOptions.Center, 30);
            tag.outlineWidth = 0.25f; tag.outlineColor = Color.black;
        }

        void OnDestroy() { if (tag != null) Destroy(tag.gameObject); }

        void Update()
        {
            if (tag == null) return;
            var sink = KitchenSink.Instance;
            bool under = false;
            if (sink != null && sink.IsOn)
            {
                Vector3 s = sink.SpoutPosition, p = transform.position;
                float horiz = new Vector2(p.x - s.x, p.z - s.z).magnitude;
                under = horiz < streamRadius && p.y < s.y + 0.02f && p.y > s.y - streamLength;
            }
            if (under) washed += Time.deltaTime; else washed = Mathf.Max(0f, washed - Time.deltaTime * 0.5f);

            float k = washed / Mathf.Max(0.1f, washSeconds);
            tag.text = under ? $"<color=#7FD6FF>Washing... {Mathf.Clamp01(k) * 100f:0}%</color>" : $"<color=#FFB45A>Dirty ({foodName})</color>";
            var head = RuntimeUI.Head();
            tag.transform.position = transform.position + Vector3.up * 0.03f;
            if (head != null) tag.transform.rotation = Quaternion.LookRotation(tag.transform.position - head.position, Vector3.up);

            if (k >= 1f)
            {
                var mm = MissionManager.Instance;
                if (mm != null && mm.Hud != null) mm.Hud.Flash($"{(item != null ? item.DisplayName : "Utensil")} is clean!", new Color(0.5f, 0.9f, 1f), 3f);
                CookingAudio.Play(Sfx.Ding, transform.position, 0.4f);
                Destroy(this);
            }
        }
    }
}
