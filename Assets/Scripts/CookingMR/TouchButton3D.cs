using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // A 3D button pressed by touching it with an index fingertip (see HandTouchInput),
    // or clicked with the mouse in the editor.
    public class TouchButton3D : MonoBehaviour
    {
        public static readonly List<TouchButton3D> All = new List<TouchButton3D>();
        static float s_GlobalLastPress = -10f;
        public static float GlobalCooldown = 0.35f;
        [Tooltip("The finger must stay off the button this long before the next touch counts as a new press (filters hand-tracking jitter)")]
        public static float RearmTime = 0.12f;

        public BoxCollider Collider { get; private set; }
        public TextMeshPro Label { get; private set; }

        Action onPress;
        Renderer bg;
        Color baseColor;
        bool touching;
        float pulse;
        float enabledAt;
        float releasedAt = -10f;
        public bool IsTouching => touching;

        public void Init(Renderer background, Color color, Action onPressed, TextMeshPro label)
        {
            bg = background; baseColor = color; onPress = onPressed; Label = label;
            Collider = GetComponent<BoxCollider>();
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); enabledAt = Time.unscaledTime; }
        void OnDisable() { All.Remove(this); touching = false; pulse = 0; ApplyColor(baseColor); transform.localScale = Vector3.one; }

        public void SetTouching(bool t)
        {
            // A finger that is already inside when the button appears must leave and re-enter first
            if (Time.unscaledTime - enabledAt < 0.3f) { touching = t; return; }
            if (t && !touching)
            {
                touching = true;
                bool rearmed = Time.unscaledTime - releasedAt >= RearmTime;
                if (rearmed && Time.unscaledTime - s_GlobalLastPress > GlobalCooldown) Press();
            }
            else if (!t && touching)
            {
                touching = false;
                releasedAt = Time.unscaledTime;
            }
        }

        public void Press()
        {
            s_GlobalLastPress = Time.unscaledTime;
            pulse = 1f;
            onPress?.Invoke();
        }

        void Update()
        {
            if (pulse > 0f)
            {
                pulse = Mathf.Max(0f, pulse - Time.unscaledDeltaTime * 5f);
                transform.localScale = Vector3.one * (1f - 0.08f * pulse);
                ApplyColor(Color.Lerp(baseColor, Color.white, pulse * 0.6f));
            }
            else if (touching) ApplyColor(Color.Lerp(baseColor, Color.white, 0.25f));
            else ApplyColor(baseColor);
        }

        void ApplyColor(Color c)
        {
            if (bg != null && bg.sharedMaterial != null) bg.sharedMaterial.color = c;
        }
    }
}
