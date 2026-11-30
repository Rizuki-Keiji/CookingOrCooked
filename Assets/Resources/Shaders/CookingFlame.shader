// CookingMR/Flame: gas burner flame tongues for URP (Quest friendly, one cheap transparent pass, no textures).
//  - Each tongue is two crossed quads (uv.y = 0 at the jet, 1 at the tip). The teardrop shape, the bright blue
//    inner cone, the soft outer envelope and the flicker are all procedural.
//  - _Yellow (set per tongue by StoveBurner) adds the yellow-orange tips you get when the flame is squashed
//    against a pan bottom or on a high flame.
//  - Additive colour; writes a little alpha so it also shows over passthrough.
// Lives in a Resources folder so Shader.Find() also works in player builds.
Shader "CookingMR/Flame"
{
    Properties
    {
        _CoreColor ("Inner cone", Color) = (0.55, 0.75, 1, 1)
        _OuterColor ("Outer flame", Color) = (0.15, 0.3, 1, 1)
        _TipColor ("Yellow tip", Color) = (1, 0.55, 0.15, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1.6
        _Yellow ("Yellow tips (set by code)", Range(0, 1)) = 0
        _Seed ("Seed (set by code)", Float) = 0
        _FlickerSpeed ("Flicker speed", Float) = 9
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Flame"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One, One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor, _OuterColor, _TipColor;
                half _Intensity, _Yellow, _FlickerSpeed;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            float hash11(float p) { p = frac(p * 0.1031); p *= p + 33.33; p *= p + p; return frac(p); }
            float noise1(float x) { float i = floor(x); float f = frac(x); float u = f * f * (3.0 - 2.0 * f); return lerp(hash11(i), hash11(i + 1.0), u) * 2.0 - 1.0; }

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float y = saturate(i.uv.y);
                float t = _Time.y * _FlickerSpeed + _Seed * 17.0;
                // The tip waves more than the base
                float wob = (noise1(y * 3.0 - t) * 0.6 + noise1(y * 7.0 - t * 1.7) * 0.25) * y * y;
                float x = (i.uv.x - 0.5) * 2.0 + wob;
                // Teardrop: wide near the jet, pointed tip; the tip length itself flickers a little
                float tipLen = 1.0 - 0.18 * (noise1(t * 0.7) * 0.5 + 0.5);
                float yy = saturate(y / tipLen);
                float w = max(1e-3, pow(saturate(yy * 6.0), 0.5) * pow(1.0 - yy, 0.7));
                float outer = saturate(1.0 - abs(x) / w);
                outer = outer * outer * (1.0 - smoothstep(0.85, 1.0, yy));
                // Bright inner cone: short, sharp, sits on the jet
                float cy = saturate(y / 0.42);
                float cw = max(1e-3, 0.55 * pow(saturate(cy * 8.0), 0.5) * (1.0 - cy));
                float core = saturate(1.0 - abs(x) / cw) * step(y, 0.42);
                core *= core;
                half3 col = _OuterColor.rgb * outer * 0.8 + _CoreColor.rgb * core * 1.4;
                // Yellow/orange tips (squashed flame, high flame)
                half tip = smoothstep(0.35, 0.95, yy) * _Yellow * outer;
                col = lerp(col, _TipColor.rgb * outer * 1.3, tip);
                col *= _Intensity;
                half a = saturate(max(outer * 0.35, core * 0.6)) * 0.6;
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
