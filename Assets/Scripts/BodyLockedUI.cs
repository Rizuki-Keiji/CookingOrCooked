using UnityEngine;

public class BodyLockedUI : MonoBehaviour
{
    [Header("Tracking References")]
    [Tooltip("Drag your Main Camera here")]
    public Transform playerCamera;
    
    [Header("Body Positioning")]
    [Tooltip("Negative value drops it from eye-level to chest-level")]
    public float heightOffset = -0.35f;

    [Header("Smoothness")]
    [Tooltip("How quickly the menu catches up to your body movements")]
    public float followSpeed = 6.0f;

    // Stores the exact distance and direction of the menu relative to the player
    private Vector3 lockedOffset; 
    private bool isInitialized = false;

    // MenuSensor will call this method and pass the correct position (mouse or hand)
    public void SetSpawnPosition(Vector3 targetSpawnLocation)
    {
        if (playerCamera != null)
        {
            // Get horizontal (X, Z) from the passed location, vertical (Y) from Camera + offset
            Vector3 finalSpawnPos = targetSpawnLocation;
            finalSpawnPos.y = playerCamera.position.y + heightOffset;

            // Instantly snap to the location on open
            transform.position = finalSpawnPos;

            // Make the menu perfectly face the player's head
            Vector3 lookDirection = transform.position - playerCamera.position;
            lookDirection.y = 0; // Lock the Y axis so the menu doesn't tilt up/down

            if (lookDirection != Vector3.zero)
            {
                transform.rotation = Quaternion.LookRotation(lookDirection);
            }

            // Save this relative offset so the menu can follow if walk
            lockedOffset = finalSpawnPos - playerCamera.position;
            lockedOffset.y = 0; 
            
            isInitialized = true;
        }
    }

    void Update()
    {
        if (playerCamera == null || !isInitialized) return;

        // Calculate where the menu should be based on where the player walked
        Vector3 targetPosition = playerCamera.position + lockedOffset;
        targetPosition.y = playerCamera.position.y + heightOffset;

        // Smoothly follow the player's body movements
        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * followSpeed);
        
        // Keep the menu facing the original locked direction relative to the player
        if (lockedOffset != Vector3.zero)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lockedOffset), Time.deltaTime * followSpeed);
        }
    }
}