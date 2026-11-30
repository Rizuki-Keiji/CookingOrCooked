// CookingMR/Liquid: cheap, single-pass transparent liquid for URP (Quest friendly, no depth/opaque texture needed).
//  - Depth absorption: thickness is measured analytically to the container floor, so shallow water is clear and deep
//    liquid (or egg) gets denser and more saturated.
//  - Fresnel reflection + edge glow, procedural ripples (sped up by _Agitation), meniscus band at the wall (uv.x),
//    procedural boiling bubbles (_Boil).
// Per-renderer values come from MaterialPropertyBlocks set by FluidBody / LiquidStream.
// Lives in a Resources folder so Shader.Find() also works in player builds.
Shader "CookingMR/Liquid"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.55, 0.75, 1, 1)
        _Absorb ("Absorption (per cm of depth)", Float) = 0.15
        _MinAlpha ("Minimum opacity", Range(0, 1)) = 0.06
        _Smoothness ("Smoothness", Range(0, 1)) = 0.92
        _ReflectStrength ("Reflection strength", Range(0, 1)) = 0.6
        _EdgePower ("Edge glow power", Range(1, 8)) = 3.5
        _EdgeGlow ("Edge glow", Range(0, 2)) = 0.45
        _RimColor ("Meniscus color", Color) = (1, 1, 1, 1)
        _RimWidth ("Meniscus width", Range(0, 0.5)) = 0.1
        _RippleScale ("Ripple scale (waves per m)", Float) = 70
        _RippleStrength ("Ripple strength", Range(0, 1)) = 0.12
        _Agitation ("Agitation (set by code)", Range(0, 3)) = 0
        _Boil ("Boil (set by code)", Range(0, 1)) = 0
        _FloorY ("Floor height, object space (set by code)", Float) = 0
        _Mode ("0 = volume/puddle, 1 = stream tube", Float) = 0
        _TubeThickness ("Stream thickness (m)", Float) = 0.008
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            // Premultiplied colour; alpha accumulates correctly over passthrough (dst alpha 0)
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Absorb;
                half _MinAlpha;
                half _Smoothness;
                half _ReflectStrength;
                half _EdgePower;
                half _EdgeGlow;
                half4 _RimColor;
                half _RimWidth;
                float _RippleScale;
                half _RippleStrength;
                half _Agitation;
                half _Boil;
                float _FloorY;
                float _Mode;
                float _TubeThickness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0; // x = 1 at the wall/edge, y = 1 on the top surface
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Slope (d height / d xz) of one travelling sine wave
            float2 WaveSlope(float2 p, float2 dir, float freq, float speed, float t)
            {
                float ph = dot(p, dir) * freq + t * speed;
                return dir * (freq * cos(ph));
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 N = normalize(i.normalWS);
                half top = saturate(i.uv.y);
                half edge = saturate(i.uv.x);
                float t = _Time.y;

                // ---- Ripples (top surface only); calm water still breathes a little ----
                half agit = saturate(_Agitation * 0.6 + _Boil * 0.8);
                float2 p = i.positionWS.xz * _RippleScale;
                float speed = lerp(0.8, 4.0, agit);
                float2 g = WaveSlope(p, float2(0.96, 0.28), 1.00, 1.7 * speed, t)
                         + WaveSlope(p, float2(-0.45, 0.89), 1.37, 2.3 * speed, t)
                         + WaveSlope(p, float2(-0.80, -0.60), 0.71, 1.3 * speed, t)
                         + WaveSlope(p, float2(0.20, -0.98), 2.11, 3.1 * speed, t) * 0.5;
                half amp = _RippleStrength * lerp(0.15, 1.0, agit) * top;

                // ---- Boiling bubbles: cells that grow and pop ----
                half bubble = 0;
                float2 gb = 0;
                if (_Boil > 0.01)
                {
                    float2 c = i.positionWS.xz / 0.011;
                    float2 id = floor(c);
                    float h = Hash12(id);
                    float2 off = float2(Hash12(id + 17.1), Hash12(id + 41.7)) - 0.5;
                    float2 f = frac(c) - 0.5 - off * 0.5;
                    float phase = frac(t * (0.7 + h * 1.6) + h * 9.0);
                    float r = 0.06 + phase * 0.3;
                    float d = length(f);
                    float active = step(h, _Boil * 0.85);
                    bubble = active * top * (1.0 - phase) * smoothstep(r, r * 0.6, d);
                    gb = f / max(d, 1e-3) * bubble;
                }

                float3 Np = normalize(N - float3(g.x, 0, g.y) * amp - float3(gb.x, 0, gb.y) * 0.6);
                half NdotV = saturate(dot(Np, V));

                // ---- How much liquid the eye looks through ----
                float thick;
                if (_Mode < 0.5)
                {
                    float3 floorP = TransformObjectToWorld(float3(0, _FloorY, 0));
                    float3 floorN = normalize(TransformObjectToWorldDir(float3(0, 1, 0)));
                    float h = max(0, dot(i.positionWS - floorP, floorN));
                    thick = min(h / max(dot(V, floorN), 0.12), 0.25);
                }
                else thick = _TubeThickness * (0.35 + 0.65 * saturate(dot(N, V)));
                float transmit = exp(-_Absorb * thick * 100.0);
                half bodyA = lerp(_MinAlpha, 1.0, 1.0 - transmit);

                // ---- Lighting ----
                Light light = GetMainLight();
                half3 ambient = SampleSH(Np);
                half ndl = saturate(dot(Np, light.direction));
                half3 deep = _BaseColor.rgb * lerp(1.1, 0.65, 1.0 - transmit); // deeper = darker, more saturated
                half3 body = deep * (ambient + light.color * (ndl * 0.6 + 0.25));

                half rough = 1.0 - _Smoothness;
                float3 R = reflect(-V, Np);
                half4 enc = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, R, rough * 6.0);
                half3 env = DecodeHDREnvironment(enc, unity_SpecCube0_HDR) * _ReflectStrength;

                half fres = 0.03 + 0.97 * pow(1.0 - NdotV, 5.0);
                float3 H = normalize(light.direction + V);
                half specPow = exp2(10.0 * _Smoothness + 1.0);
                half3 spec = light.color * pow(saturate(dot(Np, H)), specPow) * (specPow + 8.0) / 25.0 * 0.12;

                half glow = pow(1.0 - NdotV, _EdgePower) * _EdgeGlow;
                half rim = smoothstep(1.0 - _RimWidth, 1.0, edge) * top;
                half3 light2 = lerp(_BaseColor.rgb, 1.0, 0.6) * (ambient + light.color * 0.5);

                half3 col = body * bodyA * (1.0 - fres)
                          + env * fres
                          + spec
                          + light2 * (glow * 0.5 + rim * 0.35 + bubble * 0.4) * _RimColor.rgb;
                half a = saturate(bodyA * (1.0 - fres) + fres * 0.6 + glow * 0.35 + rim * 0.3 + bubble * 0.3 + Luminance(spec));
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
