using UnityEngine;

public class SimulatorHandFix : MonoBehaviour
{
    void Start()
    {
        // This only runs in the Unity Editor, it is ignored in the built Quest APK
        #if UNITY_EDITOR
        StartCoroutine(WakeUpRightHand());
        #endif
    }

    #if UNITY_EDITOR
    private System.Collections.IEnumerator WakeUpRightHand()
    {
        // Wait half a second for the Meta Simulator to finish booting up
        yield return new WaitForSeconds(0.5f);
        
        // Send a microscopic rumble to the right controller to force the simulator to wake it up
        OVRInput.SetControllerVibration(0.01f, 0.01f, OVRInput.Controller.RTouch);
        
        yield return new WaitForSeconds(0.1f);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
    }
    #endif
}