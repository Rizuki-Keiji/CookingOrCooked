using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    [Serializable]
    public class GhostFrame
    {
        public float t;
        public int step;
        public int[] h, l, r;   // head, left palm, right palm: position (mm) + rotation (x1000), relative to the kitchen
        public string items;    // ids of the items near the hands, separated by '|'
        public int[] ip;        // 7 values per item
    }

    [Serializable]
    public class GhostRun
    {
        public string player, missionName, date;
        public int missionIndex, score, stars, steps;
        public bool success;
        public float timeTaken;
        public List<GhostFrame> frames = new List<GhostFrame>();
    }

    // Records every mission run (head, hands and the items in your hands). The best run per mission is saved to
    // <persistentDataPath>/ghosts/mission_<n>_best.json and replays as a see-through "ghost chef" with the player's
    // name, score and current step while you play that mission (Settings > Ghost replay).
    public class GhostReplay : MonoBehaviour
    {
        public static GhostReplay Instance { get; private set; }
        public float sampleRate = 6f;
        public int maxItems = 3;
        public float itemReach = 0.22f;
        public int maxFrames = 9000;
        public Color ghostColor = new Color(0.55f, 0.85f, 1f, 0.35f);

        GhostRun rec, play;
        float t0, nextSample;
        bool recording, wantVisuals;
        int playIdx, objCount;

        GameObject root;
        Transform head, lh, rh;
        TextMeshPro tag;
        readonly List<Transform> itemGhosts = new List<Transform>();
        readonly List<TextMeshPro> itemTags = new List<TextMeshPro>();

        void Awake() { Instance = this; }
        void OnDestroy() { DestroyVisuals(); }

        static string Dir => Path.Combine(Application.persistentDataPath, "ghosts");
        public static string FileFor(int missionIndex) => Path.Combine(Dir, $"mission_{missionIndex}_best.json");

        public static GhostRun Load(int missionIndex)
        {
            try
            {
                string p = FileFor(missionIndex);
                if (File.Exists(p)) return JsonUtility.FromJson<GhostRun>(File.ReadAllText(p));
            }
            catch (Exception e) { Debug.LogWarning("[CookingMR] Ghost read failed: " + e.Message); }
            return null;
        }

        public static void DeleteAll()
        {
            try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch (Exception e) { Debug.LogWarning("[CookingMR] Ghost delete failed: " + e.Message); }
        }

        public GhostRun Playing => play;

        // ---------- Recording ----------
        public void BeginMission(MissionDefinition m, int missionIndex)
        {
            StopAll();
            if (m == null || m.freePlay || missionIndex < 0) return;
            objCount = m.objectives != null ? m.objectives.Count : 0;
            rec = new GhostRun { player = LeaderboardStore.PlayerName, missionName = m.missionName, missionIndex = missionIndex, steps = objCount };
            recording = true;
            t0 = Time.time; nextSample = 0f;
            if (GameSettings.Ghost)
            {
                play = Load(missionIndex);
                if (play != null && play.frames != null && play.frames.Count > 1) { wantVisuals = true; playIdx = 0; }
                else play = null;
            }
        }

        // Returns true when this run became the new best ghost of the mission
        public bool EndMission(MissionResult r)
        {
            bool saved = false;
            if (recording && rec != null && r != null && rec.frames.Count > 2)
            {
                rec.score = r.score; rec.stars = r.stars; rec.success = r.success; rec.timeTaken = r.timeTaken;
                rec.player = string.IsNullOrEmpty(r.playerName) ? rec.player : r.playerName;
                rec.date = DateTime.UtcNow.ToString("o");
                var best = Load(rec.missionIndex);
                bool better = best == null || (r.success && !best.success) ||
                              (r.success == best.success && (r.score > best.score || (r.score == best.score && r.timeTaken < best.timeTaken)));
                if (better)
                {
                    try
                    {
                        Directory.CreateDirectory(Dir);
                        File.WriteAllText(FileFor(rec.missionIndex), JsonUtility.ToJson(rec));
                        saved = true;
                        Debug.Log("[CookingMR] New best ghost saved: " + FileFor(rec.missionIndex));
                    }
                    catch (Exception e) { Debug.LogWarning("[CookingMR] Ghost write failed: " + e.Message); }
                }
            }
            StopAll();
            return saved;
        }

        public void StopAll()
        {
            recording = false; rec = null; play = null; wantVisuals = false;
            DestroyVisuals();
        }

        static Transform Frame => KitchenAnchor.Instance != null ? KitchenAnchor.Instance.transform : null;

        static int[] Enc(Vector3 p, Quaternion q)
        {
            var f = Frame;
            if (f != null) { p = f.InverseTransformPoint(p); q = Quaternion.Inverse(f.rotation) * q; }
            return new[] { Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f),
                           Mathf.RoundToInt(q.x * 1000f), Mathf.RoundToInt(q.y * 1000f), Mathf.RoundToInt(q.z * 1000f), Mathf.RoundToInt(q.w * 1000f) };
        }

        static bool Dec(int[] a, int o, out Vector3 p, out Quaternion q)
        {
            p = Vector3.zero; q = Quaternion.identity;
            if (a == null || a.Length < o + 7) return false;
            p = new Vector3(a[o], a[o + 1], a[o + 2]) * 0.001f;
            q = new Quaternion(a[o + 3] * 0.001f, a[o + 4] * 0.001f, a[o + 5] * 0.001f, a[o + 6] * 0.001f);
            q = (q.x == 0 && q.y == 0 && q.z == 0 && q.w == 0) ? Quaternion.identity : Quaternion.Normalize(q);
            var f = Frame;
            if (f != null) { p = f.TransformPoint(p); q = f.rotation * q; }
            return true;
        }

        void Sample()
        {
            var mm = MissionManager.Instance; var hd = RuntimeUI.Head();
            if (hd == null || rec.frames.Count >= maxFrames) return;
            var f = new GhostFrame { t = Time.time - t0, step = mm != null ? mm.ObjectiveIndex : 0, h = Enc(hd.position, hd.rotation) };
            var hti = HandTouchInput.Instance;
            Vector3 lp = new Vector3(9999, 9999, 9999), rp = lp;
            if (hti != null && hti.TryGetPalm(true, out Pose l)) { f.l = Enc(l.position, l.rotation); lp = l.position; } else f.l = new int[0];
            if (hti != null && hti.TryGetPalm(false, out Pose r)) { f.r = Enc(r.position, r.rotation); rp = r.position; } else f.r = new int[0];

            var near = new List<KeyValuePair<float, CookingItem>>();
            var cm = CookingManager.Instance;
            if (cm != null)
                foreach (var it in cm.LiveItems)
                {
                    if (it == null || it.IsFixture) continue;
                    float d = Mathf.Min(Vector3.Distance(it.transform.position, lp), Vector3.Distance(it.transform.position, rp));
                    if (d < itemReach) near.Add(new KeyValuePair<float, CookingItem>(d, it));
                }
            near.Sort((x, y) => x.Key.CompareTo(y.Key));
            var ids = new List<string>(); var ip = new List<int>();
            for (int i = 0; i < near.Count && i < maxItems; i++)
            {
                ids.Add(near[i].Value.DisplayName.Replace("|", "/"));
                ip.AddRange(Enc(near[i].Value.transform.position, near[i].Value.transform.rotation));
            }
            f.items = string.Join("|", ids); f.ip = ip.ToArray();
            rec.frames.Add(f);
        }

        void Update()
        {
            var mm = MissionManager.Instance;
            if (recording && rec != null && mm != null && mm.InMission && Time.time >= nextSample)
            {
                nextSample = Time.time + 1f / Mathf.Max(1f, sampleRate);
                Sample();
            }
            if (wantVisuals && root == null && play != null) BuildVisuals();
            if (root != null)
            {
                bool show = GameSettings.Ghost && play != null && mm != null && mm.InMission;
                if (root.activeSelf != show) root.SetActive(show);
                if (show) Drive(Time.time - t0);
            }
        }

        // ---------- Playback ----------
        Transform Shape(PrimitiveType type, string name, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>(); if (col != null) DestroyImmediate(col);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        void BuildVisuals()
        {
            root = new GameObject("GhostChef");
            var mat = RuntimeUI.MakeMaterial(ghostColor);
            mat.renderQueue = 3000;
            head = Shape(PrimitiveType.Sphere, "GhostHead", new Vector3(0.16f, 0.2f, 0.17f), mat);
            lh = Shape(PrimitiveType.Sphere, "GhostLeftHand", new Vector3(0.085f, 0.03f, 0.11f), mat);
            rh = Shape(PrimitiveType.Sphere, "GhostRightHand", new Vector3(0.085f, 0.03f, 0.11f), mat);
            tag = RuntimeUI.Text(root.transform, "GhostTag", Vector3.zero, new Vector2(0.3f, 0.06f), 6.5f, TextAlignmentOptions.Center, 30);
            tag.outlineWidth = 0.25f; tag.outlineColor = Color.black;
            for (int i = 0; i < maxItems; i++)
            {
                itemGhosts.Add(Shape(PrimitiveType.Cube, "GhostItem" + i, Vector3.one * 0.06f, mat));
                var t = RuntimeUI.Text(root.transform, "GhostItemTag" + i, Vector3.zero, new Vector2(0.16f, 0.02f), 5f, TextAlignmentOptions.Center, 30);
                t.color = new Color(0.7f, 0.9f, 1f, 0.9f);
                itemTags.Add(t);
            }
        }

        void DestroyVisuals()
        {
            if (root != null) Destroy(root);
            root = null; head = lh = rh = null; tag = null;
            itemGhosts.Clear(); itemTags.Clear();
        }

        static void Place(Transform tr, int[] a, int[] b, float k)
        {
            bool okA = Dec(a, 0, out var pa, out var qa);
            bool okB = Dec(b, 0, out var pb, out var qb);
            tr.gameObject.SetActive(okA);
            if (!okA) return;
            if (okB) { pa = Vector3.Lerp(pa, pb, k); qa = Quaternion.Slerp(qa, qb, k); }
            tr.SetPositionAndRotation(pa, qa);
        }

        void Drive(float t)
        {
            var frames = play.frames;
            while (playIdx < frames.Count - 2 && frames[playIdx + 1].t <= t) playIdx++;
            var a = frames[playIdx]; var b = frames[Mathf.Min(playIdx + 1, frames.Count - 1)];
            bool finished = t >= frames[frames.Count - 1].t;
            float k = finished ? 1f : Mathf.InverseLerp(a.t, b.t, t);
            if (finished) a = b;

            Place(head, a.h, b.h, k);
            Place(lh, a.l, b.l, k);
            Place(rh, a.r, b.r, k);

            string[] names = string.IsNullOrEmpty(a.items) ? new string[0] : a.items.Split('|');
            for (int i = 0; i < itemGhosts.Count; i++)
            {
                bool on = i < names.Length && Dec(a.ip, i * 7, out var p, out var q);
                itemGhosts[i].gameObject.SetActive(on);
                itemTags[i].gameObject.SetActive(on);
                if (!on) continue;
                Dec(a.ip, i * 7, out var p2, out var q2);
                itemGhosts[i].SetPositionAndRotation(p2, q2);
                itemTags[i].text = names[i];
                itemTags[i].transform.position = p2 + Vector3.up * 0.06f;
            }

            var viewer = RuntimeUI.Head();
            int steps = Mathf.Max(1, play.steps > 0 ? play.steps : objCount);
            string state = finished ? (play.success ? "finished!" : "ran out / gave up") : $"step {Mathf.Min(a.step + 1, steps)}/{steps}";
            tag.text = $"<b>{play.player}</b>'s ghost\n<size=75%>{(play.success ? "Best run" : "Failed run")}: {play.score} pts, {play.stars} stars, {RuntimeUI.FormatTime(play.timeTaken)}\nNow: {state}  ({RuntimeUI.FormatTime(t)})</size>";
            if (head.gameObject.activeSelf) tag.transform.position = head.position + Vector3.up * 0.2f;
            if (viewer != null)
            {
                tag.transform.rotation = Quaternion.LookRotation(tag.transform.position - viewer.position, Vector3.up);
                foreach (var it in itemTags) if (it.gameObject.activeSelf) it.transform.rotation = Quaternion.LookRotation(it.transform.position - viewer.position, Vector3.up);
            }
        }
    }
}
