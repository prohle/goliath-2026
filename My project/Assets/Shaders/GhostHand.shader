// GOLIATH brief 23: the tracked hand as a ghost over the real hand. Brief 30 ("bring back the transparent
// ghost hand with boundary"): a cold pale glove at about half opacity, so the real hand shows through
// passthrough, with a brighter Fresnel edge on the silhouette (the boundary) so the hand shape reads at a
// glance. Unlit, low emission. A depth-only pass first so overlapping fingers do not stack.
// Drawn after the ghosts (Transparent+100). Brief 38: a ghost behind the hand is hidden by it (the real
// hand shows through the glove exactly as it does over the empty room); a ghost in front stays whole.
// Brief 39: the glove yields to a held ghost (GoliathHoldDist below). Brief 70 (the founder: "make the hand appears
// at all time... especially when hold on to a ghost"): the yield shrank from 2 cm to 6 mm (fading to 2 cm) — only
// fingertips literally on the ghost clip; the rest of the hand stays drawn around the hold.
// Brief 43 (the founder: "the ghost hand should be transparent with rim in dark premium so user can see their real
// hand mostly go through"): the body is all but clear (the real hand dominates) and the silhouette carries a crisp
// dark outline: a smoothstep band of the Fresnel term (_RimEdge, _RimSoft) instead of a soft power falloff, dark,
// no glow.
// Brief 44 (the founder: "remove the dark rim... make it very faint nearly none existent... replace the dark rim around
// the hand to be white and it should wrap around the hand accurately"): the body is near-invisible (1.5%), the rim a very
// faint WHITE band (32%, soft), on the OVRHand skinned mesh itself (the tracked hand's own skin: the wrap is exact).
Shader "GOLIATH/Ghost Hand"
{
    Properties
    {
        _Color("Glove Colour", Color) = (0.92, 0.95, 1, 1)
        _RimColor("Boundary Colour", Color) = (1, 1, 1, 1)
        _CentreAlpha("Centre Opacity", Range(0, 1)) = 0.015
        _RimAlpha("Boundary Opacity", Range(0, 1)) = 0.32
        _RimPower("Boundary Width (power, legacy)", Range(0.5, 8)) = 2.2
        _RimEdge("Boundary Start (1 - N.V)", Range(0, 1)) = 0.55
        _RimSoft("Boundary Softness", Range(0.01, 0.5)) = 0.3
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
            half _RimEdge;
            half _RimSoft;
        CBUFFER_END
        // Brief 39 ("still transparent when i pick them up"): the glove yields to what it holds. GhostGrab sets,
        // per hand, the world box of the held ghost (or the whole handful): Min.xyz, Max.xyz, Min.w = 1 when
        // holding. Within 2 cm of that box the glove does not exist (both passes clip), so the held body is
        // never covered by the glove: fingers behind it are hidden by its depth, fingers at it are gone, and
        // the real hand shows through passthrough around it. From 2 to 4.5 cm the glove fades back in.
        float4 _GoliathHoldMin0;
        float4 _GoliathHoldMax0;
        float4 _GoliathHoldMin1;
        float4 _GoliathHoldMax1;

        float GoliathBoxDist(float3 p, float3 lo, float3 hi)
        {
            float3 q = max(max(lo - p, p - hi), 0.0);
            return length(q);
        }

        float GoliathHoldDist(float3 p)
        {
            float d = 1000.0;
            if (_GoliathHoldMin0.w > 0.5) d = min(d, GoliathBoxDist(p, _GoliathHoldMin0.xyz, _GoliathHoldMax0.xyz));
            if (_GoliathHoldMin1.w > 0.5) d = min(d, GoliathBoxDist(p, _GoliathHoldMin1.xyz, _GoliathHoldMax1.xyz));
            return d;
        }
        // brief 80: a tighter lip (was 0.006/0.02) — the glove yields only at the pinch, never the whole hand
        #define GOLIATH_YIELD_IN 0.004
        #define GOLIATH_YIELD_OUT 0.012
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
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(GoliathHoldDist(i.positionWS) - GOLIATH_YIELD_IN); // brief 39: no glove depth at a hold
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Glove"
            Tags { "LightMode" = "UniversalForward" }
            // Brief 35: the eye buffer's alpha is the passthrough mask.
            // Brief 38 (root cause of "transparent when I lift it"): with SrcAlpha/OneMinusSrcAlpha the glove
            // only TINTED what was under it. A held ghost hangs behind the fingers; the eye buffer there held
            // the ghost at alpha 1 (the passthrough of the real hand hidden) with the glove's pale film and
            // bright outline drawn across it: your hand's outline seen through the body = a body of glass.
            // Now the glove REPLACES what is behind it (One Zero, colour and alpha) with exactly what it
            // writes over the empty room (colour x a, mask a x a, the old look): where the hand is in front
            // of a ghost the real hand occludes it, solid; where the ghost is in front, the depth test drops
            // the glove and the ghost stays whole.
            Blend One Zero, One Zero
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
                // Brief 39: never over a held monster. Inside the yield band the glove is clipped (a clip, not a
                // fade: with One Zero a faded glove pixel would replace the body with passthrough).
                float hd = GoliathHoldDist(i.positionWS);
                clip(hd - GOLIATH_YIELD_IN);
                half yield = lerp(0.08h, 1.0h, smoothstep(GOLIATH_YIELD_IN, GOLIATH_YIELD_OUT, hd));
                half3 n = normalize(i.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half rim = smoothstep(_RimEdge, saturate(_RimEdge + _RimSoft), 1.0h - saturate(abs(dot(n, view)))); // brief 43: a crisp band
                half3 c = lerp(_Color.rgb, _RimColor.rgb, rim);
                half a = lerp(_CentreAlpha, _RimAlpha, rim) * yield;
                return half4(c * a, a * a);
            }
            ENDHLSL
        }
    }
}
