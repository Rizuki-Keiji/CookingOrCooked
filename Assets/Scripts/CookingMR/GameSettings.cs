using System;
using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Player settings (saved in PlayerPrefs). Changed from the in-game Settings panel (menu > Option).
    public static class GameSettings
    {
        const string P = "CookingMR_Set_";
        public static event Action Changed;

        static bool B(string k, bool d) => PlayerPrefs.GetInt(P + k, d ? 1 : 0) == 1;
        static void SB(string k, bool v) { PlayerPrefs.SetInt(P + k, v ? 1 : 0); PlayerPrefs.Save(); Changed?.Invoke(); }

        // Left-handed: the Spawn Menu opens with the RIGHT palm instead of the left
        public static bool LeftHanded { get => B("LeftHanded", false); set => SB("LeftHanded", value); }
        // Seated: the kitchen counter is placed closer to your eyes
        public static bool Seated { get => B("Seated", false); set => SB("Seated", value); }
        // Steam / smoke haze over your view
        public static bool SteamFog { get => B("SteamFog", true); set => SB("SteamFog", value); }
        // A see-through "ghost chef" replays the best run of the mission while you play
        public static bool Ghost { get => B("Ghost", true); set => SB("Ghost", value); }

        public static readonly string[] TextSizeNames = { "Small", "Medium", "Large", "Extra large" };
        static readonly float[] TextScales = { 0.85f, 1f, 1.2f, 1.4f };
        public static int TextSize
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(P + "TextSize", 1), 0, TextScales.Length - 1);
            set { PlayerPrefs.SetInt(P + "TextSize", Mathf.Clamp(value, 0, TextScales.Length - 1)); PlayerPrefs.Save(); ApplyUI(); Changed?.Invoke(); }
        }
        public static float TextScale => TextScales[TextSize];

        public static bool SpawnPalmLeft => !LeftHanded;
        public static string SpawnHandName => LeftHanded ? "RIGHT" : "LEFT";

        // Panels that follow the text size setting (HUD, Spawn Menu, result screen, settings)
        class UiEntry { public Transform t; public Vector3 baseScale; }
        static readonly List<UiEntry> ui = new List<UiEntry>();

        public static void RegisterUI(Transform t)
        {
            if (t == null) return;
            foreach (var e in ui) if (e.t == t) return;
            ui.Add(new UiEntry { t = t, baseScale = t.localScale });
            t.localScale = t.localScale * TextScale;
        }

        public static void ApplyUI()
        {
            ui.RemoveAll(e => e.t == null);
            foreach (var e in ui) e.t.localScale = e.baseScale * TextScale;
        }
    }
}
