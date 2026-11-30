using UnityEngine;

// FIX: uses a MaterialPropertyBlock instead of renderer.material, so the 22 eggs
// no longer each create their own material copy (better for Quest performance and batching).
// NOTE: HDR is off on Quest (required for passthrough), so colors above 1 are clamped.
// Pick a visible TINT in the Inspector (e.g. warm yellow) instead of 1.2 white.
public class HoverHighlight : MonoBehaviour
{
    [Tooltip("The MeshRenderer of the egg")]
    public MeshRenderer targetRenderer;

    [Tooltip("The color to change to when hovered. Keep values at or below 1 (no HDR on Quest).")]
    public Color hoverColor = new Color(1f, 0.85f, 0.35f, 1f);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color");         // Built-in / legacy

    private MaterialPropertyBlock block;
    private Color originalColor = Color.white;
    private bool hasBaseColor;
    private bool hasColor;

    void Awake()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<MeshRenderer>();
        block = new MaterialPropertyBlock();

        if (targetRenderer != null && targetRenderer.sharedMaterial != null)
        {
            var mat = targetRenderer.sharedMaterial;
            hasBaseColor = mat.HasProperty(BaseColorId);
            hasColor = mat.HasProperty(ColorId);
            if (hasBaseColor) originalColor = mat.GetColor(BaseColorId);
            else if (hasColor) originalColor = mat.GetColor(ColorId);
        }
    }

    public void TurnOnHighlight()  { ApplyColor(hoverColor); }
    public void TurnOffHighlight() { ApplyColor(originalColor); }

    void OnDisable() { if (block != null) ApplyColor(originalColor); }

    private void ApplyColor(Color c)
    {
        if (targetRenderer == null) return;
        targetRenderer.GetPropertyBlock(block);
        if (hasBaseColor) block.SetColor(BaseColorId, c);
        if (hasColor) block.SetColor(ColorId, c);
        targetRenderer.SetPropertyBlock(block);
    }
}
