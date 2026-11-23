// GOLIATH brief 22: the bestiary creatures carry their palette in the glb's COLOR_0 (vertex colour,
// crease occlusion baked in). URP/Lit ignores vertex colour, so creature lit slots use this instead:
// albedo = _BaseColor x vertex colour, emission = _EmissionColor x vertex colour, transparent alpha,
// main light + spherical-harmonics ambient. GhostFactory drives _BaseColor/_EmissionColor per slot.
Shader "GOLIATH/Ghost Vertex Colour"
{
    Properties
    {
        _BaseColor("Base Colour", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.normalWS);
                Light light = GetMainLight();
                half3 albedo = _BaseColor.rgb * i.color.rgb;
                half3 c = albedo * (SampleSH(n) + light.color * saturate(dot(n, light.direction)));
                c += _EmissionColor.rgb * i.color.rgb;
                return half4(c, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
