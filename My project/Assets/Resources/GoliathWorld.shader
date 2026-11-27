// GOLIATH brief 48: the ghost world's one cheap shader (WorldMode, RealHands). Unlit, no lights, no shadows, no
// textures: the cathedral's lighting is baked into the vertex colours (rgb) and the share of that light that comes
// from candles rides in alpha, so one global flicker value breathes every candle-lit vertex at once. Fog is computed
// per vertex (distance and height), so it costs nothing per pixel. Lives in Resources so Shader.Find works in a player.
//   _Mode 0 stone   : vertex colour, candle flicker by alpha, fog
//   _Mode 1 flame   : unlit warm colour, alpha = height weight (the tip sways and breathes), fog
//   _Mode 2 shaft   : additive fog shaft, rgb premultiplied by the baked edge falloff
//   _Mode 3 mote    : additive drifting dust speck, camera-facing quad (uv = corner, alpha = phase)
//   _Mode 4 hand    : the realistic hand skin (matte, one key light, a cold rim), clipped around a held ghost
Shader "GOLIATH/World"
{
    Properties
    {
        _Mode("Mode", Float) = 0
        _FogColor("Fog Colour", Color) = (0.13, 0.15, 0.2, 1)
        _FogParams("Fog (x density, y height falloff, z floor y, w max amount)", Vector) = (0.085, 0.6, 0, 0.93)
        _Flicker("Candle Flicker", Float) = 1
        _SkinColor("Skin", Color) = (0.74, 0.52, 0.43, 1)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst Blend", Float) = 0
        _ZWrite("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "World"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                half4 _FogColor;
                float4 _FogParams;
                float _Flicker;
                half4 _SkinColor;
            CBUFFER_END

            // GhostGrab sets these per hand (the held ghost's world box): the hand yields to what it holds.
            float4 _GoliathHoldMin0;
            float4 _GoliathHoldMax0;
            float4 _GoliathHoldMin1;
            float4 _GoliathHoldMax1;

            float BoxDist(float3 p, float3 lo, float3 hi)
            {
                float3 q = max(max(lo - p, p - hi), 0.0);
                return length(q);
            }

            float HoldDist(float3 p)
            {
                float d = 1000.0;
                if (_GoliathHoldMin0.w > 0.5) d = min(d, BoxDist(p, _GoliathHoldMin0.xyz, _GoliathHoldMax0.xyz));
                if (_GoliathHoldMin1.w > 0.5) d = min(d, BoxDist(p, _GoliathHoldMin1.xyz, _GoliathHoldMax1.xyz));
                return d;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half3 FogMix(half3 c, float3 wp)
            {
                float d = distance(wp, _WorldSpaceCameraPos);
                float h = exp(-max(wp.y - _FogParams.z, 0.0) * _FogParams.y);
                float f = saturate((1.0 - exp(-d * _FogParams.x)) * lerp(0.5, 1.0, h));
                return lerp(c, _FogColor.rgb, min(f, _FogParams.w));
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t = _Time.y;
                float3 wp = TransformObjectToWorld(v.positionOS.xyz);
                half4 col = v.color;
                half3 nws = TransformObjectToWorldNormal(v.normalOS);

                if (_Mode < 0.5)
                {
                    float f = 1.0 + (_Flicker - 1.0) * (0.55 + 0.45 * sin(dot(wp, float3(1.7, 0.4, 2.3)) + t * 0.7));
                    col.rgb *= lerp(1.0, f, col.a);
                    col.rgb = FogMix(col.rgb, wp);
                    col.a = 1.0;
                }
                else if (_Mode < 1.5)
                {
                    float w = col.a;
                    wp.x += sin(t * 9.0 + wp.z * 41.0 + wp.x * 29.0) * 0.0035 * w;
                    wp.z += cos(t * 7.3 + wp.x * 37.0) * 0.0035 * w;
                    wp.y += (_Flicker - 1.0) * 0.05 * w;
                    col.rgb *= 0.85 + 0.35 * _Flicker * (0.8 + 0.2 * sin(t * 13.0 + wp.x * 50.0));
                    col.rgb = FogMix(col.rgb, wp);
                    col.a = 1.0;
                }
                else if (_Mode < 2.5)
                {
                    col.rgb *= 0.82 + 0.18 * sin(t * 0.35 + wp.x * 0.9 + wp.z * 0.6);
                    col.a = 1.0;
                }
                else if (_Mode < 3.5)
                {
                    float ph = col.a * 6.2831;
                    float3 c = v.positionOS.xyz;
                    c += float3(sin(t * 0.21 + ph), sin(t * 0.17 + ph * 1.7) * 0.5 + t * 0.0, cos(t * 0.19 + ph * 0.6)) * 0.45;
                    wp = TransformObjectToWorld(c);
                    wp += (UNITY_MATRIX_V[0].xyz * v.uv.x + UNITY_MATRIX_V[1].xyz * v.uv.y) * 0.011;
                    col.rgb *= 0.35 + 0.65 * (0.5 + 0.5 * sin(t * 1.7 + ph * 5.0));
                    col.a = 1.0;
                }
                o.positionWS = wp;
                o.positionCS = TransformWorldToHClip(wp);
                o.color = col;
                o.normalWS = nws;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_Mode > 3.5)
                {
                    clip(HoldDist(i.positionWS) - 0.02);
                    half3 n = normalize(i.normalWS);
                    half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                    half3 key = normalize(half3(0.35, 0.85, 0.4));
                    half diff = saturate(dot(n, key) * 0.5 + 0.5);
                    half rim = pow(1.0 - saturate(dot(n, view)), 3.0);
                    half3 c = _SkinColor.rgb * (0.3 + 0.8 * diff * diff) + half3(0.05, 0.07, 0.11) * rim;
                    return half4(c, 1.0);
                }
                return half4(i.color.rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
