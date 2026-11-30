// Wet "glasses" lens: drops refract and blur what's behind them and tint it with the liquid's colour.
// Used by LensWetness (Scripts/CookingMR). URP, single-pass instanced stereo safe.
Shader "CookingMR/LensWet"
{
    Properties
    {
        _WetTex ("Wet map (rg normal, b thickness, a coverage)", 2D) = "black" {}
        _Tint ("Liquid tint", Color) = (0.85, 0.92, 1, 1)
        _Amount ("Amount", Float) = 0
        _BlurRadius ("Blur radius", Float) = 0.012
        _UseScene ("Refract scene colour", Float) = 1
        _MaxOpacity ("Max opacity", Float) = 0.85
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Overlay" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "LensWet"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_WetTex); SAMPLER(sampler_WetTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _WetTex_ST;
                half4 _Tint;
                float _Amount;
                float _BlurRadius;
                float _UseScene;
                float _MaxOpacity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 screenPos : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 w = SAMPLE_TEXTURE2D(_WetTex, sampler_WetTex, i.uv);
                float cover = saturate(w.a * _Amount);
                if (cover < 0.004) discard;
                float2 n = (w.rg - 0.5) * 2.0;
                float thick = w.b;
                half3 tint = _Tint.rgb;
                // light catching the top-left rim of each drop, dark refraction edge at the bottom
                float spec = pow(saturate(dot(normalize(n + 1e-4), float2(-0.55, 0.83))), 6.0) * saturate(length(n) * 3.0);
                float edge = saturate(length(n) * 2.5);

                if (_UseScene > 0.5)
                {
                    float2 suv = i.screenPos.xy / i.screenPos.w;
                    float2 ruv = suv - n * 0.04 * cover;      // refraction: the view through a drop is shifted
                    float r = _BlurRadius * (0.4 + thick);
                    half3 s = SampleSceneColor(ruv) * 0.2;
                    s += SampleSceneColor(ruv + float2( r, 0)) * 0.1;
                    s += SampleSceneColor(ruv + float2(-r, 0)) * 0.1;
                    s += SampleSceneColor(ruv + float2(0,  r)) * 0.1;
                    s += SampleSceneColor(ruv + float2(0, -r)) * 0.1;
                    s += SampleSceneColor(ruv + float2( r,  r) * 0.7) * 0.1;
                    s += SampleSceneColor(ruv + float2(-r,  r) * 0.7) * 0.1;
                    s += SampleSceneColor(ruv + float2( r, -r) * 0.7) * 0.1;
                    s += SampleSceneColor(ruv + float2(-r, -r) * 0.7) * 0.1;
                    // see-through: the scene stays visible, only coloured by the liquid and a little darker at drop edges
                    half3 col = s * lerp(half3(1,1,1), tint, 0.55 + 0.35 * thick) * (1.0 - edge * 0.25) + spec * 0.45;
                    return half4(col, cover * _MaxOpacity);
                }
                // Passthrough: the camera feed can't be sampled. Thin tinted film + highlights, mostly transparent.
                half3 film = tint * (0.55 + 0.3 * thick) * (1.0 - edge * 0.35) + spec * 0.6;
                float a = cover * saturate(0.1 + 0.22 * thick + edge * 0.15 + spec * 0.4);
                return half4(film, min(a, _MaxOpacity * 0.45));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
