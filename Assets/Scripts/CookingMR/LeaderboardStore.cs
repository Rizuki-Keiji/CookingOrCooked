using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace CookingMR
{
    [Serializable]
    public class LeaderboardEntry
    {
        public string id, player, missionName, date, status, reason, tasteLabel, dishName, photo;
        public int missionIndex, stars, score, mistakes, platingScore, donenessScore, arrangementScore, hotnessScore, tasteScore, oilSpatters;
        public float timeTaken, timeLimit, cleanliness, servedTempC, accuracy;
    }

    [Serializable] public class LeaderboardFile { public string game = "CookingMR"; public int version = 1; public List<LeaderboardEntry> entries = new List<LeaderboardEntry>(); }

    // Every finished mission (success AND failed) is written to <persistentDataPath>/cookingmr_leaderboard.json,
    // which the leaderboard web page reads. Optionally POSTs each entry to a server (set UploadUrl).
    public static class LeaderboardStore
    {
        public const int MaxEntries = 300;
        public static string FilePath => Path.Combine(Application.persistentDataPath, "cookingmr_leaderboard.json");
        public static string UploadUrl
        {
            get => PlayerPrefs.GetString("CookingMR_LeaderboardUrl", "");
            set { PlayerPrefs.SetString("CookingMR_LeaderboardUrl", value ?? ""); PlayerPrefs.Save(); }
        }
        public static string PlayerName
        {
            get
            {
                string n = PlayerPrefs.GetString("CookingMR_PlayerName", "");
                if (string.IsNullOrEmpty(n)) { n = "Chef-" + UnityEngine.Random.Range(1000, 9999); PlayerName = n; }
                return n;
            }
            set { PlayerPrefs.SetString("CookingMR_PlayerName", value); PlayerPrefs.Save(); }
        }

        public static LeaderboardFile Load()
        {
            try { if (File.Exists(FilePath)) return JsonUtility.FromJson<LeaderboardFile>(File.ReadAllText(FilePath)) ?? new LeaderboardFile(); }
            catch (Exception e) { Debug.LogWarning("[CookingMR] Leaderboard read failed: " + e.Message); }
            return new LeaderboardFile();
        }

        public static LeaderboardEntry Add(MissionResult r, Texture2D photo)
        {
            var e = new LeaderboardEntry
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 12), player = r.playerName, missionName = r.missionName, missionIndex = r.missionIndex,
                date = DateTime.UtcNow.ToString("o"), status = r.success ? "success" : "failed", reason = r.reason,
                stars = r.stars, score = r.score, mistakes = r.mistakes, timeTaken = r.timeTaken, timeLimit = r.timeLimit,
                cleanliness = r.cleanliness, accuracy = r.accuracy, oilSpatters = r.oilSpatters,
                tasteLabel = r.tasteLabel, tasteScore = r.tasteScore, dishName = r.dishName,
                platingScore = r.platingScore, donenessScore = r.donenessScore, arrangementScore = r.arrangementScore, hotnessScore = r.hotnessScore, servedTempC = r.servedTempC,
            };
            if (photo != null)
            {
                try { e.photo = "data:image/jpeg;base64," + Convert.ToBase64String(photo.EncodeToJPG(60)); } catch { }
            }
            var f = Load();
            f.entries.Add(e);
            while (f.entries.Count > MaxEntries) f.entries.RemoveAt(0);
            try { File.WriteAllText(FilePath, JsonUtility.ToJson(f)); Debug.Log("[CookingMR] Leaderboard saved: " + FilePath); }
            catch (Exception ex) { Debug.LogWarning("[CookingMR] Leaderboard write failed: " + ex.Message); }
            return e;
        }

        public static IEnumerator Upload(LeaderboardEntry e)
        {
            string url = UploadUrl; if (string.IsNullOrEmpty(url) || e == null) yield break;
            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(e)));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) Debug.LogWarning("[CookingMR] Leaderboard upload failed: " + req.error);
            }
        }
    }
}
