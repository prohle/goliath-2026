// GOLIATH brief 27: the enchanted things - the trap spell's trail, its motes and seal, the bubble shell,
// the wards' auras. Transparent, no depth write, colour = vertex colour x _BaseColor x _MainTex.
// _Fresnel 1 turns it into a glass shell: nearly clear face-on, a bright rim, a thin-film iridescence
// sliding with the view and time (_Iri), and one fake specular glint. The alpha blend keeps the eye
// buffer alpha honest for the passthrough mask (One OneMinusSrcAlpha on alpha). In Resources so the
// build includes it for Shader.Find (no material asset to wire).
Shader "GOLIATH/Arcane"
{
    Properties
    {
        _BaseColor("Base Colour", Color) = (1, 1, 1, 1)
        _MainTex("Texture", 2D) = "white" {}
        _Fresnel("Glass Shell", Float) = 0
        _Iri("Iridescence", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Arcane"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _MainTex_ST;
                half _Fresnel;
                half _Iri;
                half _Cull;
            CBUFFER_END
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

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
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half4 color : COLOR;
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
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c = i.color * _BaseColor * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                if (_Fresnel > 0.5h)
                {
                    half3 n = normalize(i.normalWS);
                    half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                    half rim = 1.0h - saturate(abs(dot(n, view)));
                    float hue = rim * 1.7 + _Time.y * 0.08 + dot(i.positionWS, float3(1.3, 2.1, 0.7));
                    half3 film = 0.5h + 0.5h * cos(6.2831853 * (hue + float3(0.0, 0.33, 0.67)));
                    half3 tint = lerp(half3(1.0h, 1.0h, 1.0h), film, _Iri);
                    half spec = pow(saturate(dot(n, normalize(view + half3(0.3h, 0.8h, 0.2h)))), 80.0h) * 1.5h;
                    half a = lerp(0.05h, 0.75h, pow(rim, 2.2h));
                    c.rgb = c.rgb * tint * (0.55h + rim) + spec;
                    c.a = saturate(c.a * (a + spec));
                }
                return c;
            }
            ENDHLSL
        }
    }
}
