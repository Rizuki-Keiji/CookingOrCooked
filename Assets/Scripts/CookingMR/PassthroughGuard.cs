using UnityEngine;
using UnityEngine.SceneManagement;

namespace CookingMR
{
    /// <summary>
    /// Keeps Mixed Reality (passthrough) working: the real world is shown behind the game.
    /// Created automatically when the game starts, no scene setup needed.
    ///
    /// Passthrough on Quest only shows where the game draws "nothing" (transparent black).
    /// This makes sure that is true every time a scene loads:
    ///   - OVRManager has passthrough turned on
    ///   - one OVRPassthroughLayer exists, is an Underlay, visible, fully opaque
    ///   - the VR cameras clear to transparent black (not skybox / blue), HDR off
    /// It also logs a clear message if the headset refuses to start passthrough.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class PassthroughGuard : MonoBehaviour
    {
        public static PassthroughGuard Instance { get; private set; }

        [Tooltip("Turn off to see the plain virtual background (useful for comparing).")]
        public bool passthroughOn = true;

        bool _reported;
        float _startTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("[PassthroughGuard]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PassthroughGuard>();
        }

        void Awake()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        void OnSceneLoaded(Scene s, LoadSceneMode m)
        {
            _reported = false;
            Apply();
        }

        /// <summary>Show or hide the real world at runtime.</summary>
        public static void SetPassthrough(bool on)
        {
            if (Instance == null) Boot();
            Instance.passthroughOn = on;
            Instance.Apply();
        }

        public void Apply()
        {
            _startTime = Time.unscaledTime;

            // 1) OVRManager must request passthrough from the headset.
            var mgr = OVRManager.instance != null ? OVRManager.instance : FindFirstObjectByType<OVRManager>();
            if (mgr != null)
            {
                if (!mgr.isInsightPassthroughEnabled)
                    Debug.Log("[Passthrough] OVRManager had passthrough off; turning it on.");
                mgr.isInsightPassthroughEnabled = true;
            }
            else
            {
                Debug.LogWarning("[Passthrough] No OVRManager (Camera Rig building block) found in the scene. Passthrough cannot start.");
            }

            // 2) One visible underlay passthrough layer.
            var layers = FindObjectsByType<OVRPassthroughLayer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            OVRPassthroughLayer underlay = null;
            foreach (var l in layers)
                if (l.overlayType == OVROverlay.OverlayType.Underlay) { underlay = l; break; }

            if (underlay == null && layers.Length > 0)
            {
                underlay = layers[0];
                underlay.overlayType = OVROverlay.OverlayType.Underlay;
                Debug.Log("[Passthrough] Passthrough layer was not an Underlay; fixed.");
            }
            if (underlay == null)
            {
                var host = mgr != null ? mgr.gameObject : new GameObject("Passthrough");
                underlay = host.AddComponent<OVRPassthroughLayer>();
                underlay.overlayType = OVROverlay.OverlayType.Underlay;
                Debug.Log("[Passthrough] No passthrough layer in the scene; added one.");
            }

            if (!underlay.gameObject.activeSelf) underlay.gameObject.SetActive(true);
            underlay.enabled = true;
            underlay.textureOpacity = 1f;
            underlay.hidden = !passthroughOn;

            // 3) Cameras must leave the background transparent so passthrough shows through.
            foreach (var cam in Camera.allCameras) FixCamera(cam);
        }

        void FixCamera(Camera cam)
        {
            if (cam == null || cam.targetTexture != null) return;          // skip render-to-texture cameras
            if (cam.GetComponentInParent<OVRCameraRig>() == null && !cam.CompareTag("MainCamera")) return;

            if (passthroughOn)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
            else
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.12f, 0.14f, 0.18f, 1f);
            }
            cam.allowHDR = false;   // HDR breaks the alpha passthrough needs on Quest
        }

        void Update()
        {
            if (_reported) return;
            if (OVRManager.IsInsightPassthroughInitialized())
            {
                _reported = true;
                Debug.Log("[Passthrough] Running: the real world is visible behind the game.");
            }
            else if (OVRManager.HasInsightPassthroughInitFailed())
            {
                _reported = true;
                Debug.LogError("[Passthrough] The headset refused to start passthrough. Check: " +
                               "Meta XR project setting 'Passthrough Support' = Required, OpenXR feature 'Meta XR Feature' enabled for Android, " +
                               "and when playing over Link: Meta Quest Link app > Settings > Beta > 'Passthrough over Meta Quest Link' ON.");
            }
            else if (Time.unscaledTime - _startTime > 10f)
            {
                _reported = true;
                Debug.LogWarning("[Passthrough] Still not running after 10 s. In the Editor this is normal without Link or the Meta XR Simulator.");
            }
        }
    }
}
