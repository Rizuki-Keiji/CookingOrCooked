using System;
using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    [Serializable]
    public class StepResult
    {
        public string instruction;
        public bool completed;
        public float completedAt; // seconds since mission start
    }

    [Serializable]
    public class MissionResult
    {
        public string missionName;
        public int missionIndex;
        public bool success;
        public string reason;
        public float timeTaken;
        public float timeLimit;
        public int mistakes;
        public int stars;
        [Tooltip("Points from scored actions (chopping)")] public int score;
        [Tooltip("Average accuracy % of scored actions, -1 = none in this mission")] public float accuracy = -1f;
        [Tooltip("Points from scored actions before the mess penalty")] public int cookingScore;
        [Header("Mess")]
        [Tooltip("Points taken off for mess (final score = cooking score - mess penalty)")] public int messPenalty;
        [Tooltip("100 = spotless, 0 = disaster")] public float cleanliness = 100f;
        public string messBreakdown;
        public float spilledTableMl, spilledFloorMl;
        public int splashes, droppedFood, ruinedFood, wastedItems, leftoverPuddles;
        public int oilSpatters;
        public float cleanedMl;
        [Header("Taste & plating")]
        public string tasteLabel = "-";
        public int tasteScore;
        public float saltDoses;
        public string dishName;
        public int donenessScore, arrangementScore, hotnessScore, platingScore;
        public float servedTempC;
        public string playerName;
        public string dateTime;
        public List<StepResult> steps = new List<StepResult>();
        public List<string> log = new List<string>();
    }

    [Serializable]
    class ResultHistory { public List<MissionResult> results = new List<MissionResult>(); }

    // Saves every finished/failed mission to PlayerPrefs (survives app restarts).
    public static class ResultStore
    {
        const string Key = "CookingMR_Results";
        const int MaxEntries = 50;

        public static List<MissionResult> LoadAll()
        {
            string json = PlayerPrefs.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return new List<MissionResult>();
            try { return JsonUtility.FromJson<ResultHistory>(json)?.results ?? new List<MissionResult>(); }
            catch { return new List<MissionResult>(); }
        }

        public static void Save(MissionResult r)
        {
            var all = LoadAll();
            all.Add(r);
            while (all.Count > MaxEntries) all.RemoveAt(0);
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(new ResultHistory { results = all }));
            PlayerPrefs.Save();
        }

        public static MissionResult BestFor(int missionIndex)
        {
            MissionResult best = null;
            foreach (var r in LoadAll())
            {
                if (r.missionIndex != missionIndex || !r.success) continue;
                if (best == null || r.stars > best.stars || (r.stars == best.stars && r.timeTaken < best.timeTaken)) best = r;
            }
            return best;
        }

        public static void ClearAll() { PlayerPrefs.DeleteKey(Key); }
    }
}
