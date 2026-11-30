using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem; 

public class SceneReloader : MonoBehaviour
{
    void Update()
    {
        var kb = DebugShortcuts.Keyboard;
        if (kb != null && kb.rKey.wasPressedThisFrame)
        {
            Scene currentScene = SceneManager.GetActiveScene();
            SceneManager.LoadScene(currentScene.name);
        }
    }
}