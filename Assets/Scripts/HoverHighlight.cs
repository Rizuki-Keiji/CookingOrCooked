using UnityEngine;

public class HoverHighlight : MonoBehaviour
{
    [Tooltip("The MeshRenderer of the egg")]
    public MeshRenderer targetRenderer;
    
    [Tooltip("The color to change to when hovered")]
    public Color hoverColor = new Color(1.2f, 1.2f, 1.2f);
    
    private Color originalColor;

    void Start()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<MeshRenderer>();
        if (targetRenderer != null) originalColor = targetRenderer.material.color;
    }

    // We will call this from the Inspector
    public void TurnOnHighlight()
    {
        if (targetRenderer != null) 
        {
            targetRenderer.material.SetColor("_BaseColor", hoverColor); // URP Support
            targetRenderer.material.color = hoverColor; // Standard Support
        }
    }

    // We will call this from the Inspector
    public void TurnOffHighlight()
    {
        if (targetRenderer != null) 
        {
            targetRenderer.material.SetColor("_BaseColor", originalColor);
            targetRenderer.material.color = originalColor;
        }
    }
}