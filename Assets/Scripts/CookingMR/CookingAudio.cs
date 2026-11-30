using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    public enum Sfx { Spawn, Crack, Shake, Ding, Mistake, Burnt, Splash, Trash, Perfect, TimePenalty, Igniter, Ignite, KnobOff, Slosh }

    // Sound effects. Every slot starts with a PLACEHOLDER sound made in code, so the game has audio with zero setup.
    // Drop your own AudioClips into the fields on this component (on the MissionManager object) to replace them.
    public class CookingAudio : MonoBehaviour
    {
        public static CookingAudio Instance { get; private set; }

        [Range(0, 1)] public float volume = 0.8f;
        [Header("Your sounds (empty = code-made placeholder)")]
        public AudioClip spawn;
        public AudioClip crack;
        public AudioClip shake;
        public AudioClip stepDone;
        public AudioClip mistake;
        public AudioClip burnt;
        public AudioClip splash;
        public AudioClip trash;
        public AudioClip perfect;
        public AudioClip timePenalty;
        [Tooltip("Stove igniter click (tick)")]
        public AudioClip igniterClick;
        [Tooltip("Gas catching fire (whoosh)")]
        public AudioClip ignite;
        [Tooltip("Knob turned / heat level changed")]
        public AudioClip knob;
        [Tooltip("Looping gas flame hiss while a burner is lit")]
        public AudioClip gasLoop;
        [Tooltip("Looping sound while food is on the burner")]
        public AudioClip sizzleLoop;
        [Tooltip("Looping gentle bubbling while WATER (rice, boiling) is on the burner. Empty = soft code-made bubbles, not the oil sizzle")]
        public AudioClip boilLoop;
        [Tooltip("Looping ROLLING boil (big, fast bubbles) for a pot of water at 100 °C. Empty = code-made placeholder. Boil Loop above is used for the gentle simmer")]
        public AudioClip rollingBoilLoop;
        [Tooltip("Liquid sloshing in a container you move and then stop (one-shot)")]
        public AudioClip slosh;

        readonly Dictionary<Sfx, AudioClip> placeholders = new Dictionary<Sfx, AudioClip>();
        AudioClip sizzlePlaceholder, boilPlaceholder, rollingPlaceholder;
        readonly List<AudioSource> pool = new List<AudioSource>();
        AudioSource loop;
        const int Rate = 22050;

        void Awake() { Instance = this; }

        public static void Play(Sfx s, Vector3 pos, float vol = 1f) { if (Instance != null) Instance.PlayAt(s, pos, vol); }

        AudioClip ClipFor(Sfx s)
        {
            AudioClip user = null;
            switch (s)
            {
                case Sfx.Spawn: user = spawn; break; case Sfx.Crack: user = crack; break; case Sfx.Shake: user = shake; break;
                case Sfx.Ding: user = stepDone; break; case Sfx.Mistake: user = mistake; break; case Sfx.Burnt: user = burnt; break;
                case Sfx.Splash: user = splash; break; case Sfx.Trash: user = trash; break; case Sfx.Perfect: user = perfect; break;
                case Sfx.TimePenalty: user = timePenalty; break;
                case Sfx.Slosh: user = slosh; break;
                case Sfx.Igniter: user = igniterClick; break; case Sfx.Ignite: user = ignite; break; case Sfx.KnobOff: user = knob; break;
            }
            if (user != null) return user;
            if (!placeholders.TryGetValue(s, out var c)) { c = Make(s); placeholders[s] = c; }
            return c;
        }

        void PlayAt(Sfx s, Vector3 pos, float vol)
        {
            var clip = ClipFor(s);
            if (clip == null) return;
            AudioSource src = null;
            foreach (var p in pool) if (!p.isPlaying) { src = p; break; }
            if (src == null)
            {
                if (pool.Count >= 16) src = pool[0];
                else { src = NewSource("Sfx"); pool.Add(src); }
            }
            src.transform.position = pos;
            src.pitch = Random.Range(0.94f, 1.06f);
            src.PlayOneShot(clip, volume * vol);
        }

        AudioSource NewSource(string n)
        {
            var go = new GameObject(n); go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = 1f; a.minDistance = 0.4f; a.maxDistance = 8f; a.rolloffMode = AudioRolloffMode.Linear;
            return a;
        }

        // Sizzle while cooking. on=false stops it.
        public static void Sizzle(bool on, Vector3 pos) => Sizzle(on, pos, false);

        // water = true: soft bubbling (pot of water / rice) instead of the crackling oil sizzle
        public static void Sizzle(bool on, Vector3 pos, bool water)
        {
            var i = Instance; if (i == null) return;
            if (i.loop == null) { i.loop = i.NewSource("SizzleLoop"); i.loop.loop = true; }
            if (on)
            {
                i.loop.transform.position = pos;
                AudioClip clip = water
                    ? (i.boilLoop != null ? i.boilLoop : (i.boilPlaceholder != null ? i.boilPlaceholder : (i.boilPlaceholder = i.MakeBoil())))
                    : (i.sizzleLoop != null ? i.sizzleLoop : (i.sizzlePlaceholder != null ? i.sizzlePlaceholder : (i.sizzlePlaceholder = i.MakeSizzle())));
                if (i.loop.clip != clip) { i.loop.clip = clip; if (i.loop.isPlaying) i.loop.Play(); }
                i.loop.volume = i.volume * (water ? 0.45f : 0.6f);
                if (!i.loop.isPlaying) i.loop.Play();
            }
            else if (i.loop.isPlaying) i.loop.Stop();
        }

        // ---------------- Placeholder synthesis ----------------
        static float Noise() => Random.value * 2f - 1f;

        AudioClip Build(string name, float seconds, System.Func<float, float> f)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var c = AudioClip.Create("Placeholder_" + name, n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        AudioClip Make(Sfx s)
        {
            float lp = 0;
            switch (s)
            {
                case Sfx.Spawn: return Build("spawn", 0.15f, t => Mathf.Sin(2 * Mathf.PI * (400f + 3000f * t) * t) * Mathf.Exp(-t * 18f) * 0.5f);
                case Sfx.Crack: return Build("crack", 0.12f, t => Noise() * (Mathf.Exp(-t * 90f) + 0.6f * Mathf.Exp(-Mathf.Abs(t - 0.05f) * 160f)) * 0.8f);
                case Sfx.Shake: return Build("shake", 0.1f, t => { lp = lp * 0.3f + Noise() * 0.7f; return (Noise() - lp) * Mathf.Exp(-t * 40f) * 0.4f; });
                case Sfx.Ding: return Build("ding", 0.7f, t => (Mathf.Sin(2 * Mathf.PI * 880f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 1320f * t)) * Mathf.Exp(-t * 5f) * 0.35f);
                case Sfx.Perfect: return Build("perfect", 0.6f, t => Mathf.Sin(2 * Mathf.PI * (t < 0.12f ? 660f : t < 0.24f ? 880f : 1320f) * t) * Mathf.Exp(-t * 4f) * 0.35f);
                case Sfx.Mistake: return Build("mistake", 0.35f, t => Mathf.Sign(Mathf.Sin(2 * Mathf.PI * (150f - 40f * t) * t)) * Mathf.Exp(-t * 6f) * 0.25f);
                case Sfx.TimePenalty: return Build("penalty", 0.45f, t => Mathf.Sin(2 * Mathf.PI * (t < 0.2f ? 520f : 390f) * t) * Mathf.Exp(-(t % 0.2f) * 10f) * 0.35f);
                case Sfx.Burnt: return Build("burnt", 0.9f, t => { lp = lp * 0.85f + Noise() * 0.15f; return (lp * 2f + Mathf.Sin(2 * Mathf.PI * 70f * t) * 0.4f) * Mathf.Exp(-t * 2.5f) * 0.6f; });
                // Water drop 'plip': a short rising sine (no noise, so it never sounds like crackling fire)
                case Sfx.Splash: return Build("splash", 0.09f, t => Mathf.Sin(2 * Mathf.PI * (380f + 2600f * t) * t) * Mathf.Min(1f, t * 400f) * Mathf.Exp(-t * 45f) * 0.3f);
                // Slosh: heavily low-passed noise with a slow swell + a couple of soft bubbles
                case Sfx.Slosh: return Build("slosh", 0.45f, t =>
                {
                    lp = lp * 0.97f + Noise() * 0.03f;
                    float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.45f));
                    float bub = Mathf.Sin(2 * Mathf.PI * (220f + 500f * ((t * 7f) % 1f)) * t) * Mathf.Exp(-((t * 7f) % 1f) * 9f) * 0.15f;
                    return (lp * 5f + bub) * env * 0.5f;
                });
                case Sfx.Igniter: return Build("igniter", 0.05f, t => (Noise() * 0.7f + Mathf.Sin(2 * Mathf.PI * 3200f * t) * 0.5f) * Mathf.Exp(-t * 160f));
                case Sfx.Ignite: return Build("ignite", 0.6f, t => { lp = lp * 0.9f + Noise() * 0.1f; float env = Mathf.Min(1f, t * 25f) * Mathf.Exp(-t * 4f); return (lp * 3f + Mathf.Sin(2 * Mathf.PI * 55f * t) * 0.3f) * env * 0.7f; });
                case Sfx.KnobOff: return Build("knob", 0.06f, t => (Noise() * 0.4f + Mathf.Sin(2 * Mathf.PI * 1800f * t) * 0.3f) * Mathf.Exp(-t * 90f));
                case Sfx.Trash: return Build("trash", 0.3f, t => (Mathf.Sin(2 * Mathf.PI * 75f * t) * 0.8f + Noise() * 0.3f) * Mathf.Exp(-t * 14f) * 0.7f);
            }
            return null;
        }

        AudioClip gasPlaceholder;
        // Looping hiss used by lit burners
        public AudioClip GasClip()
        {
            if (gasLoop != null) return gasLoop;
            if (gasPlaceholder != null) return gasPlaceholder;
            float lp = 0;
            return gasPlaceholder = Build("gas", 2f, t =>
            {
                lp = lp * 0.75f + Noise() * 0.25f;
                float edge = Mathf.Min(1f, Mathf.Min(t, 2f - t) * 50f);
                return lp * 0.5f * edge;
            });
        }

        // Used by PotBoil: gentle simmer layer and rolling-boil layer (your clips if assigned, else placeholders)
        public AudioClip SimmerClip() => boilLoop != null ? boilLoop : (boilPlaceholder != null ? boilPlaceholder : (boilPlaceholder = MakeBoil()));
        public AudioClip RollingBoilClip() => rollingBoilLoop != null ? rollingBoilLoop
            : (rollingPlaceholder != null ? rollingPlaceholder : (rollingPlaceholder = MakeBubbles("rollingBoil", 3f, 38f, 120f, 420f, 0.9f)));

        // Many overlapping bubble 'blups' over a low rumble. Bubbles near the loop end wrap around, so it loops seamlessly.
        AudioClip MakeBubbles(string name, float seconds, float bubblesPerSec, float fMin, float fMax, float rumble)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            var data = new float[n];
            int count = Mathf.RoundToInt(seconds * bubblesPerSec);
            for (int b = 0; b < count; b++)
            {
                int start = Random.Range(0, n);
                float f = Random.Range(fMin, fMax);
                float amp = Random.Range(0.08f, 0.22f);
                float decay = Random.Range(25f, 55f);
                int len = Mathf.Min(n, Mathf.RoundToInt(Rate * 5f / decay));
                for (int k = 0; k < len; k++)
                {
                    float u = k / (float)Rate;
                    float env = Mathf.Min(1f, u * 600f) * Mathf.Exp(-u * decay);
                    data[(start + k) % n] += Mathf.Sin(2 * Mathf.PI * (f + f * 2.5f * u) * u) * env * amp;
                }
            }
            // low rumble: filtered noise, run twice so the filter state matches at the loop seam
            float lp = 0, lp2 = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    lp = lp * 0.97f + Noise() * 0.03f; lp2 = lp2 * 0.9f + lp * 0.1f;
                    if (pass == 1) data[i] += lp2 * 6f * rumble;
                }
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            var c = AudioClip.Create("Placeholder_" + name, n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        // Soft random bubbles for boiling water (loops cleanly)
        AudioClip MakeBoil()
        {
            float lp = 0, f = 300f, start = -1f;
            return Build("boil", 3f, t =>
            {
                lp = lp * 0.985f + Noise() * 0.015f;
                if (Random.value > 0.9993f) { start = t; f = Random.Range(180f, 520f); }
                float b = 0f;
                if (start >= 0f) { float u = t - start; b = Mathf.Sin(2 * Mathf.PI * (f + 900f * u) * u) * Mathf.Exp(-u * 35f) * 0.35f; }
                float edge = Mathf.Min(1f, Mathf.Min(t, 3f - t) * 30f);
                return (lp * 2.5f + b) * edge;
            });
        }

        AudioClip MakeSizzle()
        {
            float lp = 0;
            return Build("sizzle", 2f, t =>
            {
                lp = lp * 0.2f + Noise() * 0.8f;
                float crackle = Random.value > 0.9985f ? Noise() * 4f : 0f;
                float edge = Mathf.Min(1f, Mathf.Min(t, 2f - t) * 50f); // fade the loop ends to avoid clicks
                return ((Noise() - lp) * 0.18f + crackle * 0.3f) * edge;
            });
        }
    }
}
