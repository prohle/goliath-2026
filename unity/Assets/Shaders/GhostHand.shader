// GOLIATH brief 23: the tracked hand as a ghost over the real hand. Brief 30 ("bring back the transparent
// ghost hand with boundary"): a cold pale glove at about half opacity, so the real hand shows through
// passthrough, with a brighter Fresnel edge on the silhouette (the boundary) so the hand shape reads at a
// glance. Unlit, low emission. A depth-only pass first so overlapping fingers do not stack.
// Drawn after the ghosts (Transparent+100): a ghost behind the hand still shows through it.
Shader "GOLIATH/Ghost Hand"
{
    Properties
    {
        _Color("Glove Colour", Color) = (0.62, 0.78, 0.92, 1)
        _RimColor("Boundary Colour", Color) = (0.86, 0.96, 1, 1)
        _CentreAlpha("Centre Opacity", Range(0, 1)) = 0.42
        _RimAlpha("Boundary Opacity", Range(0, 1)) = 0.95
        _RimPower("Boundary Width (power)", Range(0.5, 8)) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _RimColor;
            half _CentreAlpha;
            half _RimAlpha;
            half _RimPower;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "DepthPrepass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Glove"
            Tags { "LightMode" = "UniversalForward" }
            // Brief 35: the eye buffer's alpha is the passthrough mask. Plain SrcAlpha/OneMinusSrcAlpha on alpha
            // multiplied a held ghost's alpha 1 down to 0.76 under the glove (the room showed through the
            // ghost in the hand). Alpha SrcAlpha/One: over the room the glove keeps exactly its old mask
            // (a^2, as before), over an opaque body the mask stays 1 (clamped), so a held ghost never thins.
            Blend SrcAlpha OneMinusSrcAlpha, SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half rim = pow(1.0h - saturate(abs(dot(n, view))), _RimPower);
                half3 c = lerp(_Color.rgb, _RimColor.rgb, rim);
                return half4(c, lerp(_CentreAlpha, _RimAlpha, rim));
            }
            ENDHLSL
        }
    }
}
