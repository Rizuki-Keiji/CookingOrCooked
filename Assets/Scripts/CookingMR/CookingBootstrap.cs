using UnityEngine;

namespace CookingMR
{
    // Makes the game work without any scene setup: if no MissionManager exists, one is created at runtime.
    // (Tools > Cooking MR > Setup Scene creates a permanent, editable one instead.)
    public static class CookingBootstrap
    {
        public static bool Enabled = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled) return;
            if (Object.FindFirstObjectByType<MissionManager>(FindObjectsInactive.Include) != null) return;
            new GameObject("CookingGame (auto)").AddComponent<MissionManager>();
        }
    }
}
