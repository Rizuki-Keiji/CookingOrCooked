using System.Text;
using UnityEngine;

namespace CookingMR
{
    // Counts how messy the player is during a mission. Becomes a penalty on the result screen:
    //  - liquid spilled on the table/counter (mL) and on the floor (mL, costs more)
    //  - splashes (hand slaps, flicks, liquid thrown out)
    //  - food that was lost (flipped out of the pan, missed the plate)
    //  - ruined food (burnt, turned into sludge) and items thrown in the bin (waste)
    //  - every mistake, and puddles still left on the table/floor when the mission ends
    // Tune the weights below (points of penalty per unit).
    public static class MessTracker
    {
        // ---- penalty weights (points) ----
        public static float PerMlTable = 0.25f;
        public static float PerMlFloor = 0.6f;
        public static float PerSplash = 1.5f;
        public static float MaxSplashPenalty = 20f;
        public static float PerDroppedFood = 8f;
        public static float PerRuined = 8f;
        public static float PerWastedItem = 3f;
        public static float PerMistake = 5f;
        public static float PerLeftoverPuddle = 4f;
        public static float PerSpatter = 2f;
        public static float MaxSpatterPenalty = 20f;
        public static float CleanBackFactor = 1.1f; // wiping up 1 mL gives back this x the table cost
        // How far below the counter top a spill counts as "on the floor" (m)
        public static float FloorBelowCounter = 0.25f;

        public static float TableMl { get; private set; }
        public static float FloorMl { get; private set; }
        public static int Splashes { get; private set; }
        public static int DroppedFood { get; private set; }
        public static int Ruined { get; private set; }
        public static int Wasted { get; private set; }
        public static int Spatters { get; private set; }
        public static float CleanedMl { get; private set; }
        static float cleanCredit;

        static float flashedMl;

        static bool Tracking => MissionManager.Instance != null && MissionManager.Instance.InMission && !MissionManager.Instance.IsFreePlay;

        public static void Reset()
        {
            TableMl = FloorMl = 0f; Splashes = DroppedFood = Ruined = Wasted = Spatters = 0; flashedMl = 0f; CleanedMl = 0f; cleanCredit = 0f;
        }

        static bool IsFloor(Vector3 p)
        {
            var ka = KitchenAnchor.Instance;
            if (ka != null) return p.y < ka.transform.position.y - FloorBelowCounter; // the anchor sits at counter-top height
            var head = RuntimeUI.Head();
            return head != null && p.y < head.position.y - 1.1f;
        }

        // Liquid (m³) that landed outside any container at 'point'
        public static void AddSpill(Vector3 point, float volumeM3)
        {
            if (!Tracking || volumeM3 <= 0f) return;
            float ml = volumeM3 * 1e6f;
            if (IsFloor(point)) FloorMl += ml; else TableMl += ml;
            float total = TableMl + FloorMl;
            if (total - flashedMl >= 40f) // short heads-up every ~40 mL so the player notices the mess growing
            {
                flashedMl = total;
                var mm = MissionManager.Instance;
                if (mm != null && mm.Hud != null) mm.Hud.Flash($"Messy! {total:0} mL spilled so far (costs points)", new Color(1f, 0.75f, 0.45f), 2.5f);
            }
        }

        // Liquid that fell where no surface was found (off the counter): counted as floor
        public static void AddLostLiquid(float volumeM3) { if (Tracking && volumeM3 > 0f) FloorMl += volumeM3 * 1e6f; }
        public static void AddSplash() { if (Tracking) Splashes++; }
        public static void AddDroppedFood() { if (Tracking) DroppedFood++; }
        public static void AddRuined() { if (Tracking) Ruined++; }
        public static void AddWaste() { if (Tracking) Wasted++; }
        public static void AddSpatter() { if (Tracking) Spatters++; }
        // Wiped up with the mop/sponge: gives points back (never more than the spills cost)
        public static void AddCleaned(float ml)
        {
            if (!Tracking || ml <= 0f) return;
            CleanedMl += ml;
            cleanCredit += ml * PerMlTable * CleanBackFactor;
        }

        // Live 0..100 cleanliness for the HUD mess meter
        public static float LiveCleanliness(int mistakes, int puddles) => Mathf.Clamp(100f - Penalty(mistakes, puddles, out _), 0f, 100f);

        // Final penalty for the result. 'mistakes' comes from MissionManager.
        public static float Penalty(int mistakes, int leftoverPuddles, out string breakdown)
        {
            float pTable = TableMl * PerMlTable, pFloor = FloorMl * PerMlFloor, pSplash = Mathf.Min(Splashes * PerSplash, MaxSplashPenalty);
            float pDrop = DroppedFood * PerDroppedFood, pRuin = Ruined * PerRuined, pWaste = Wasted * PerWastedItem;
            float pMist = mistakes * PerMistake, pLeft = leftoverPuddles * PerLeftoverPuddle;
            float pSpat = Mathf.Min(Spatters * PerSpatter, MaxSpatterPenalty);
            float pClean = Mathf.Min(cleanCredit, pTable + pFloor);
            float total = Mathf.Max(0f, pTable + pFloor + pSplash + pDrop + pRuin + pWaste + pMist + pLeft + pSpat - pClean);
            var sb = new StringBuilder();
            void Add(string what, float pts) { if (pts >= 0.5f) { if (sb.Length > 0) sb.Append(", "); sb.Append(what).Append(" -").Append(Mathf.RoundToInt(pts)); } }
            Add($"{TableMl:0} mL on table", pTable);
            Add($"{FloorMl:0} mL on floor", pFloor);
            Add($"{Splashes} splashes", pSplash);
            Add($"{DroppedFood} food dropped", pDrop);
            Add($"{Ruined} ruined", pRuin);
            Add($"{Wasted} binned", pWaste);
            Add($"{mistakes} mistakes", pMist);
            Add($"{leftoverPuddles} puddles left", pLeft);
            Add($"{Spatters} oil spatters", pSpat);
            if (pClean >= 0.5f) { if (sb.Length > 0) sb.Append(", "); sb.Append($"{CleanedMl:0} mL wiped up +").Append(Mathf.RoundToInt(pClean)); }
            breakdown = sb.Length > 0 ? sb.ToString() : "Spotless!";
            return total;
        }
    }
}
