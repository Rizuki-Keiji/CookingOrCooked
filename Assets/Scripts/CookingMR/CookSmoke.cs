using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Doneness you can only SEE: the cooking steps report how far the food is, and the food smokes.
    //  - nicely cooked: thin, light, almost white wisps
    //  - overcooking: the smoke thickens and goes grey, then dark grey/black as it burns
    // The SteamSmokeSystem (KitchenSystems.cs) draws it on the pan's own smoke emitter.
    public static class CookSmoke
    {
        struct Entry { public float amount, dark, time; }
        static readonly Dictionary<CookingItem, Entry> s = new Dictionary<CookingItem, Entry>();

        // amount 0..1 = how much smoke, dark 0..1 = 0 light/white .. 1 black
        public static void Report(CookingItem it, float amount, float dark)
        {
            if (it == null) return;
            s[it] = new Entry { amount = Mathf.Clamp01(amount), dark = Mathf.Clamp01(dark), time = Time.time };
        }

        public static bool Get(CookingItem it, out float amount, out float dark)
        {
            amount = 0f; dark = 0f;
            if (it == null || !s.TryGetValue(it, out var e) || Time.time - e.time > 0.4f) return false;
            amount = e.amount; dark = e.dark; return true;
        }

        public static readonly Color Light = new Color(0.96f, 0.96f, 0.95f, 0.28f);
        public static readonly Color Grey = new Color(0.45f, 0.44f, 0.43f, 0.5f);
        public static readonly Color Black = new Color(0.1f, 0.09f, 0.08f, 0.75f);
        public static Color ColorFor(float dark) => dark < 0.5f ? Color.Lerp(Light, Grey, dark / 0.5f) : Color.Lerp(Grey, Black, (dark - 0.5f) / 0.5f);

        // Heat timeline of a Cook step -> smoke. Light wisps from just before done through the perfect window,
        // then darker and thicker over the burn window.
        public static void FromHeat(CookingItem it, float heat, float cookS, float perfS, float burnS, bool onHeat)
        {
            if (it == null) return;
            float a = 0f, d = 0f;
            if (heat >= cookS * 0.9f)
            {
                float over = Mathf.Clamp01((heat - cookS - perfS) / Mathf.Max(0.1f, burnS));
                a = heat < cookS + perfS ? 0.18f : Mathf.Lerp(0.3f, 1f, over);
                d = over;
            }
            if (!onHeat) a *= 0.35f; // fades once it is off the flame
            Report(it, a, d);
        }
    }
}
