using UnityEngine;

public class HoverHighlight : MonoBehaviour
{
    [Tooltip("The MeshRenderer of the egg")]
    public MeshRenderer targetRenderer;
    
    [Tooltip("The color to change to when hovered")]
    public Color hoverColor = new Color(1.2f, 1.2f, 1.2f); // Slightly glowing white/bright by default
    
    private Color originalColor;

    void Start()
    {
        // Auto-assign the renderer if you forget to drag it in
        if (targetRenderer == null) 
        {
            targetRenderer = GetComponent<MeshRenderer>();
        }
        
        // Save the egg's normal color
        if (targetRenderer != null)
        {
            originalColor = targetRenderer.material.color;
        }
    }

    public void TurnOnHighlight()
    {
        if (targetRenderer != null) targetRenderer.material.color = hoverColor;
    }

    public void TurnOffHighlight()
    {
        if (targetRenderer != null) targetRenderer.material.color = originalColor;
    }
}