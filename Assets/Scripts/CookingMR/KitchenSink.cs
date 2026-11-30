using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CookingMR
{
    // Kitchen sink (wastafel) with a tap (keran). Built in code on the counter if the scene has none.
    //  - Touch the "Keran" button on the faucet (or press F in the editor) to open / close the tap.
    //    The valve opens and closes over a moment, so the stream grows and thins like a real tap.
    //  - Hold any container under the stream: a glass, cup, bowl, the pot... it fills up for real, and overflows when full.
    //  - Water that lands in the basin goes down the drain. Pour unwanted water into the sink too.
    // Move it with KitchenAnchor > Sink Local Position (or turn it off with 'Add Sink').
    public class KitchenSink : MonoBehaviour
    {
        public static KitchenSink Instance { get; private set; }

        [Header("Basin")]
        [Tooltip("Outer size of the basin tub (width, height, depth)")]
        public Vector3 basinSize = new Vector3(0.36f, 0.13f, 0.3f);
        public float wallThickness = 0.014f;
        public float faucetHeight = 0.34f;

        [Header("Water")]
        [Tooltip("Full-open tap flow in liters per second (a kitchen tap is about 0.1 - 0.15)")]
        public float maxFlowLitersPerSecond = 0.12f;
        [Tooltip("Seconds for the valve to fully open / close")]
        public float valveTime = 0.4f;
        public Key toggleKey = Key.F;

        public bool IsOn { get; private set; }
        Transform spout, faucetRoot;
        LiquidStream stream;
        float valve;
        readonly HashSet<Collider> basin = new HashSet<Collider>();
        FluidSettings water;
        TouchButton3D tapButton;

        public Vector3 SpoutPosition => spout != null ? spout.position : transform.position;
        public void SetOn(bool on) { if (IsOn != on) Toggle(); }

        public bool IsBasin(Collider c) => c != null && basin.Contains(c);

        public static KitchenSink EnsureInKitchen(KitchenAnchor k)
        {
            if (Instance != null) return Instance;
            var existing = FindFirstObjectByType<KitchenSink>(FindObjectsInactive.Include);
            if (existing != null) { existing.Build(); return existing; }
            if (k == null) return null;
            var parent = k.station != null ? k.station.transform : k.transform;
            var go = new GameObject("KitchenSink");
            go.transform.SetParent(parent, false);
            // the station child may be offset; place relative to the anchor (counter-top origin)
            go.transform.position = k.transform.TransformPoint(k.sinkLocalPosition);
            go.transform.rotation = k.transform.rotation;
            var s = go.AddComponent<KitchenSink>();
            s.Build();
            return s;
        }

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; if (stream != null) Destroy(stream.gameObject); }

        bool built;
        public void Build()
        {
            if (built) return; built = true;
            Instance = this;
            water = new FluidSettings { preset = FluidPreset.Water }.Resolved();
            Color steel = new Color(0.78f, 0.8f, 0.83f), dark = new Color(0.2f, 0.2f, 0.22f);
            float w = basinSize.x, h = basinSize.y, d = basinSize.z, t = wallThickness;

            // Basin: floor + 4 walls, all solid (items can stand in the sink)
            Part("Floor", new Vector3(0, t * 0.5f, 0), new Vector3(w, t, d), steel, true);
            Part("WallL", new Vector3(-w / 2 + t / 2, h / 2, 0), new Vector3(t, h, d), steel, true);
            Part("WallR", new Vector3(w / 2 - t / 2, h / 2, 0), new Vector3(t, h, d), steel, true);
            Part("WallF", new Vector3(0, h / 2, -d / 2 + t / 2), new Vector3(w, h, t), steel, true);
            Part("WallB", new Vector3(0, h / 2, d / 2 - t / 2), new Vector3(w, h, t), steel, true);
            var drain = Part("Drain", new Vector3(0, t + 0.0008f, 0.02f), new Vector3(0.045f, 0.0015f, 0.045f), dark, false, PrimitiveType.Cylinder);
            drain.transform.localScale = new Vector3(0.045f, 0.0008f, 0.045f);

            // Faucet: column at the back, arm reaching over the basin, spout pointing down
            faucetRoot = new GameObject("Faucet").transform;
            faucetRoot.SetParent(transform, false);
            float colZ = d / 2 + 0.035f;
            var col = Part("Column", new Vector3(0, faucetHeight / 2, colZ), new Vector3(0.03f, faucetHeight / 2, 0.03f), steel, true, PrimitiveType.Cylinder, faucetRoot);
            col.transform.localScale = new Vector3(0.03f, faucetHeight / 2f, 0.03f);
            float armLen = colZ - 0.02f;
            Part("Arm", new Vector3(0, faucetHeight - 0.012f, colZ - armLen / 2), new Vector3(0.024f, 0.024f, armLen), steel, true, PrimitiveType.Cube, faucetRoot);
            var tip = Part("Spout", new Vector3(0, faucetHeight - 0.035f, 0.02f), new Vector3(0.022f, 0.02f, 0.022f), steel, false, PrimitiveType.Cylinder, faucetRoot);
            tip.transform.localScale = new Vector3(0.022f, 0.02f, 0.022f);
            spout = new GameObject("SpoutOutlet").transform;
            spout.SetParent(faucetRoot, false);
            spout.localPosition = new Vector3(0, faucetHeight - 0.058f, 0.02f);

            // Tap button on the front of the column
            tapButton = RuntimeUI.Button(faucetRoot, "Keran\n<size=70%>Tap</size>", new Vector3(0, faucetHeight * 0.55f, colZ - 0.02f), new Vector2(0.07f, 0.045f), RuntimeUI.ButtonColor, Toggle, 10);
            tapButton.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            UpdateLabel();
        }

        GameObject Part(string n, Vector3 lp, Vector3 size, Color c, bool solid, PrimitiveType type = PrimitiveType.Cube, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = n;
            go.transform.SetParent(parent != null ? parent : transform, false);
            go.transform.localPosition = lp;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            var lit = CookingManager.Instance != null ? CookingManager.Instance.LiquidMaterial : null;
            if (r != null)
            {
                if (lit != null)
                {
                    r.sharedMaterial = lit;
                    var b = new MaterialPropertyBlock();
                    b.SetColor("_BaseColor", c); b.SetColor("_Color", c);
                    b.SetFloat("_Smoothness", 0.75f); b.SetFloat("_Glossiness", 0.75f); b.SetFloat("_Metallic", 0.6f);
                    r.SetPropertyBlock(b);
                }
                else r.sharedMaterial = RuntimeUI.MakeMaterial(c);
            }
            var cl = go.GetComponent<Collider>();
            if (!solid) { if (cl != null) Destroy(cl); }
            else if (cl != null && parent == null) basin.Add(cl);
            return go;
        }

        public void Toggle()
        {
            IsOn = !IsOn;
            CookingAudio.Play(Sfx.KnobOff, spout != null ? spout.position : transform.position, 0.6f);
            UpdateLabel();
        }

        void UpdateLabel()
        {
            if (tapButton == null) return;
            var label = tapButton.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (label != null) label.text = IsOn ? "Keran: ON\n<size=70%>touch to close</size>" : "Keran: OFF\n<size=70%>touch to open</size>";
        }

        void Update()
        {
            var kb = DebugShortcuts.Keyboard;
            if (kb != null && kb[toggleKey].wasPressedThisFrame && gameObject.activeInHierarchy) Toggle();
        }

        void FixedUpdate()
        {
            if (!built || spout == null) return;
            float dt = Time.fixedDeltaTime;
            valve = Mathf.MoveTowards(valve, IsOn ? 1f : 0f, dt / Mathf.Max(0.05f, valveTime));
            if (valve <= 0.001f) return;
            float flow = maxFlowLitersPerSecond * 0.001f * valve * valve; // m³/s
            if (stream == null)
            {
                Material mat = CookingManager.Instance != null ? CookingManager.Instance.LiquidSurfaceMaterial : null;
                stream = LiquidStream.Create("TapStream", mat);
                stream.absorb = FluidBody.AbsorbFor(FluidPreset.Water);
                stream.maxFallTime = 0.6f;
            }
            var land = stream.Emit(spout.position, Vector3.down * 0.4f, flow, water.color, null, out var item, out var hit, FillOf, faucetRoot);
            if (land == LiquidStream.Landing.Container && item != null) FluidBody.Deliver(item, flow * dt, water, water.color);
        }

        static float FillOf(CookingItem it) => it != null && it.Fluid != null ? it.Fluid.FillFraction : 0f;
    }
}
