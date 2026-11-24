// GOLIATH brief 39 ("we need solid monsters, not transparent, no alpha"): the eye, glow and void slots of a
// living monster. They were URP/Unlit in the transparent queue (3000, SrcAlpha/OneMinusSrcAlpha, no depth
// write, _SURFACE_TYPE_TRANSPARENT): a blend on every eye pixel. This is the opaque path: Geometry queue
// (drawn after the bodies), Blend Off, ZWrite On, both faces, the colour out at alpha 1 (the eye buffer's
// alpha is the passthrough mask). Unlit: _BaseColor is the slot's own light, exactly what URP/Unlit drew.
// The only fade is death's (and a riser's eyes switching on): a screen-door clip on _BaseColor.a, never a
// blend. _ClipY / _ClipPlane cut it like the body (rising out of the floor, out of a wall crack).
// In Resources so Shader.Find finds it in the player build.
Shader "GOLIATH/Monster Glow"
{
    Properties
    {
        _BaseColor("Base Colour", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission (unused, set by the factory's block)", Color) = (0, 0, 0, 1)
        _GlowColor("Grab Glow (unused)", Color) = (0, 0, 0, 1)
        _ClipY("Clip Below World Y", Float) = -1000
        _ClipPlane("Clip Behind World Plane (xyz normal, w offset)", Vector) = (0, 0, 0, -1)
        _Skin("Skin (unused)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+1" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _GlowColor;
            float _ClipY;
            float4 _ClipPlane;
            half4 _Skin;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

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
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(i.positionWS.y - _ClipY);
                clip(dot(i.positionWS, _ClipPlane.xyz) - _ClipPlane.w);
                float2 px = floor(i.positionCS.xy);
                half dither = frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715))));
                clip(_BaseColor.a - 0.999h * dither - 0.0005h); // alpha 1: never clipped; dying: screen door
                return half4(_BaseColor.rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
