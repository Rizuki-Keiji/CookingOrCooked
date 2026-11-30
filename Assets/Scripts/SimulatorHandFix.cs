using UnityEngine;

// FIX: This class used to live in "GameManager.cs". Unity needs the file name to match
// the class name, otherwise the component shows as "Missing Script" and never runs.
// The .meta file was renamed too, so the existing scene reference keeps working.
public class SimulatorHandFix : MonoBehaviour
{
    // FIX: the Exit > Yes button still calls QuitGame on this component (it was lost in the rename).
    public void QuitGame()
    {
        #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
        #else
        Application.Quit();
        #endif
    }

    void Start()
    {
        // Editor only. Ignored in the Quest build.
        #if UNITY_EDITOR
        StartCoroutine(WakeUpRightHand());
        #endif
    }

    #if UNITY_EDITOR
    private System.Collections.IEnumerator WakeUpRightHand()
    {
        yield return new WaitForSeconds(0.5f);
        OVRInput.SetControllerVibration(0.01f, 0.01f, OVRInput.Controller.RTouch);
        yield return new WaitForSeconds(0.1f);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
    }
    #endif
}
