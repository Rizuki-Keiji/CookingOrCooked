using UnityEngine;

namespace CookingMR
{
    // Steam + boiling sound for a pot or pan, driven by its real temperature (PanHeat).
    //  - Water: faint wisps from ~60 °C, a simmer around 85 °C, a full rolling boil with thick steam at 100 °C.
    //    Take the pot off the flame and it keeps steaming for a while as it cools (carry-over heat).
    //  - Oil / dry pan: grey smoke above 'smokeTemp', a warning that the food is about to burn.
    //  - Sound: two looping layers (gentle simmer, rolling boil) crossfaded by temperature, on this pot's own
    //    3D AudioSource, so several pots can boil at once. Drop your own clips into CookingAudio (Boil Loop /
    //    Rolling Boil Loop) to replace the code-made placeholders.
    // Added automatically to Pan and Pot items, next to PanHeat. No scene setup needed.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PanHeat))]
    public class PotBoil : MonoBehaviour
    {
        [Header("Water (°C)")]
        [Tooltip("First faint wisps of steam")]
        public float steamStartTemp = 60f;
        [Tooltip("Small bubbles and a gentle simmer sound")]
        public float simmerTemp = 85f;
        [Tooltip("Full rolling boil")]
        public float boilTemp = 99f;
        [Header("Oil / dry pan (°C)")]
        public bool smokeWhenOverheated = true;
        [Tooltip("Above this, hot oil or a dry pan starts to smoke")]
        public float smokeTemp = 210f;
        public float heavySmokeTemp = 270f;
        [Header("Look")]
        [Tooltip("Steam particles per second at a full boil")]
        public float maxSteamRate = 22f;
        public Color steamColor = new Color(1f, 1f, 1f, 0.32f);
        public Color smokeColor = new Color(0.55f, 0.55f, 0.58f, 0.45f);
        [Header("Sound")]
        [Range(0, 1)] public float boilVolume = 0.55f;

        // 0 = cold, ~0.6 = simmer, 1 = rolling boil (water only). Read by other scripts if needed.
        public float Intensity { get; private set; }
        public float SmokeAmount { get; private set; }
        public bool IsBoiling => Intensity > 0.95f;

        PanHeat heat;
        CookingItem item;
        ContainerShape shape;
        bool hasShape;
        ParticleSystem steam;
        ParticleSystem.EmissionModule emission;
        ParticleSystem.MainModule main;
        ParticleSystem.ShapeModule emitShape;
        AudioSource simmerSrc, rollSrc;
        float smoothI, smoothSmoke;
        static Texture2D s_Puff;
        static Material s_Mat;

        public void Setup(CookingItem owner, ContainerShape cs)
        {
            item = owner;
            shape = cs;
            hasShape = cs.isContainer;
        }

        void Start()
        {
            heat = GetComponent<PanHeat>();
            if (item == null) item = GetComponent<CookingItem>();
            if (!hasShape) { shape = new ContainerShape { isContainer = true, floorY = 0.005f, rimY = 0.04f, floorRadius = 0.08f, rimRadius = 0.09f }; hasShape = true; }
            BuildSteam();
            simmerSrc = NewLoop("BoilSimmer");
            rollSrc = NewLoop("BoilRolling");
        }

        void Update()
        {
            if (heat == null || heat.Temps == null) return;
            var fluid = item != null ? item.Fluid : null;
            bool water = heat.HasWater && fluid != null && fluid.Preset == FluidPreset.Water && fluid.FillFraction > 0.03f;
            bool upright = Vector3.Dot(transform.up, Vector3.up) > 0.5f;
            float t = heat.FoodTemp;

            // ---- target amounts ----
            float targetI = 0f;
            if (water)
            {
                if (t >= simmerTemp) targetI = Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(simmerTemp, boilTemp, t));
                else targetI = 0.6f * Mathf.InverseLerp(steamStartTemp, simmerTemp, t);
            }
            float targetSmoke = (!water && smokeWhenOverheated) ? Mathf.InverseLerp(smokeTemp, heavySmokeTemp, heat.MaxZoneTemp) : 0f;

            // ease so steam/sound swell and fade instead of popping
            smoothI = Mathf.MoveTowards(smoothI, targetI, Time.deltaTime * (targetI > smoothI ? 0.5f : 0.25f));
            smoothSmoke = Mathf.MoveTowards(smoothSmoke, targetSmoke, Time.deltaTime * 0.4f);
            Intensity = smoothI; SmokeAmount = smoothSmoke;

            UpdateSteam(fluid, upright);
            UpdateSound(water && upright);
        }

        // ---------------- Steam / smoke particles ----------------
        void BuildSteam()
        {
            var go = new GameObject("Steam");
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, shape.rimY, 0f);
            steam = go.AddComponent<ParticleSystem>();
            steam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            main = steam.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // steam stays behind when you move the pot
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.07f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = steamColor;
            main.gravityModifier = -0.012f; // warm air rises a little faster over time
            main.maxParticles = 90;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            emission = steam.emission;
            emission.rateOverTime = 0f;

            emitShape = steam.shape;
            emitShape.shapeType = ParticleSystemShapeType.Circle;
            emitShape.radius = Mathf.Max(0.01f, shape.rimRadius * 0.75f);
            emitShape.rotation = new Vector3(-90f, 0f, 0f); // circle lies flat on the liquid, particles go up
            emitShape.randomDirectionAmount = 0.15f;

            var size = steam.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3.2f)));

            var col = steam.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0.55f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var rot = steam.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

            var noise = steam.noise;
            noise.enabled = true;
            noise.strength = 0.035f;
            noise.frequency = 1.2f;
            noise.scrollSpeed = 0.4f;
            noise.quality = ParticleSystemNoiseQuality.Low; // cheap on Quest

            var limit = steam.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.08f;
            limit.limit = 0.25f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = PuffMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = -10f; // draw after the liquid surface
            r.maxParticleSize = 0.5f;
        }

        void UpdateSteam(FluidBody fluid, bool upright)
        {
            if (steam == null) return;
            bool smoking = smoothSmoke > 0.01f;
            float rate;
            Color c;
            if (smoking)
            {
                rate = maxSteamRate * 0.7f * smoothSmoke;
                c = smokeColor;
            }
            else
            {
                // few wisps while warming, thick once it boils
                rate = maxSteamRate * Mathf.Pow(smoothI, 1.6f);
                c = steamColor;
                c.a *= Mathf.Lerp(0.55f, 1f, smoothI);
            }
            if (!upright) rate = 0f;
            emission.rateOverTime = rate;
            main.startColor = c;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f + 0.04f * smoothI, 0.08f + 0.08f * smoothI);

            // emit from the liquid surface (or just above the floor for a dry pan)
            float fill = fluid != null ? Mathf.Clamp01(fluid.FillFraction) : 0f;
            float y = Mathf.Lerp(shape.floorY, shape.rimY, fill) + 0.004f;
            steam.transform.localPosition = new Vector3(0f, y, 0f);
            emitShape.radius = Mathf.Max(0.01f, shape.RadiusAt(y) * 0.75f);

            if (rate > 0.01f) { if (!steam.isEmitting) steam.Play(true); }
            else if (steam.isEmitting) steam.Stop(true, ParticleSystemStopBehavior.StopEmitting); // let puffs fade out
        }

        static Material PuffMaterial()
        {
            if (s_Mat != null) return s_Mat;
            // Sprites/Default: always in builds, alpha-blended, uses particle vertex colours
            s_Mat = RuntimeUI.MakeMaterial(Color.white);
            s_Mat.name = "SteamPuff";
            s_Mat.mainTexture = PuffTexture();
            return s_Mat;
        }

        // Soft, slightly lumpy round puff made in code (no texture asset needed)
        static Texture2D PuffTexture()
        {
            if (s_Puff != null) return s_Puff;
            const int N = 64;
            s_Puff = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "SteamPuff", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float lump = Mathf.PerlinNoise(x * 0.11f + 3.1f, y * 0.11f + 7.7f) * 0.5f + 0.75f;
                    float a = Mathf.Clamp01(1f - d) ;
                    a = a * a * (3f - 2f * a) * lump;
                    px[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            s_Puff.SetPixels32(px);
            s_Puff.Apply(false, true);
            return s_Puff;
        }

        // ---------------- Sound ----------------
        AudioSource NewLoop(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.loop = true; a.volume = 0f;
            a.spatialBlend = 1f; a.minDistance = 0.4f; a.maxDistance = 6f; a.rolloffMode = AudioRolloffMode.Linear;
            return a;
        }

        void UpdateSound(bool active)
        {
            var au = CookingAudio.Instance;
            if (au == null || simmerSrc == null) return;
            float master = au.volume * boilVolume;
            float i = active ? smoothI : 0f;
            // simmer layer: fades in while warming, eases off a bit under the rolling boil
            float simmerV = Mathf.InverseLerp(0.1f, 0.6f, i) * Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(0.75f, 1f, i));
            // rolling layer: only near a real boil
            float rollV = Mathf.InverseLerp(0.7f, 1f, i);
            Drive(simmerSrc, au.SimmerClip(), simmerV * master, 0.95f + 0.1f * i);
            Drive(rollSrc, au.RollingBoilClip(), rollV * master, 0.97f + 0.06f * i);
        }

        static void Drive(AudioSource src, AudioClip clip, float vol, float pitch)
        {
            if (src.clip != clip) { src.clip = clip; if (src.isPlaying) src.Play(); }
            src.volume = vol;
            src.pitch = pitch;
            if (vol > 0.001f) { if (!src.isPlaying && clip != null) { src.time = Random.Range(0f, clip.length * 0.9f); src.Play(); } }
            else if (src.isPlaying) src.Stop();
        }
    }
}
