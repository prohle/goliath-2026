// GOLIATH brief 22: the bestiary creatures carry their palette in the glb's COLOR_0 (vertex colour,
// crease occlusion baked in). URP/Lit ignores vertex colour, so creature lit slots use this instead:
// albedo = _BaseColor x vertex colour, emission = _EmissionColor x vertex colour, transparent alpha,
// main light + spherical-harmonics ambient. GhostFactory drives _BaseColor/_EmissionColor per slot.
// Brief 23 ("not crisp"): a depth-only pass first (URP draws SRPDefaultUnlit before UniversalForward
// per object), so only the nearest surface shades; before it, ZWrite Off let the limbs under the
// garments and the far side of the torso blend through each other. _GlowColor is the grab indicator:
// a rim plus a flat lift, not multiplied by the vertex colour, so it reads on dark flesh too.
// Brief 31 ("i still see through them"): the body is OPAQUE (Geometry queue, ZWrite On, no blending,
// alpha 1 out). The transparent queue's alpha blending let the passthrough underlay through; the
// depth prepass is gone (an opaque pass writes its own depth). Fades are a dither clip on _BaseColor.a.
// Brief 26: _ClipY cuts everything below a world height (default -1000 = off), so a riser climbs out
// of the floor line and a dismissed ghost sinks under it instead of popping.
// Brief 35: _ClipPlane cuts everything behind a world plane (default normal 0 = off), so a crack riser
// pulls itself out of the wall.
// Brief 38: both faces drawn (inside-out glb parts no longer vanish), matte lit flesh under the camera's
// head-lamp (wrapped lambert, rim darkening, a theme sheen through _Skin), no emission on living flesh.
Shader "GOLIATH/Ghost Vertex Colour"
{
    Properties
    {
        _BaseColor("Base Colour", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 1)
        _GlowColor("Grab Glow", Color) = (0, 0, 0, 1)
        _ClipY("Clip Below World Y", Float) = -1000
        _ClipPlane("Clip Behind World Plane (xyz normal, w offset)", Vector) = (0, 0, 0, -1)
        _Skin("Skin (x sheen, y sheen power, z light wrap, w rim darkening)", Vector) = (0.03, 8, 0.35, 0.45)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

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
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend Off
            ZWrite On
            ZTest LEqual
            // Brief 38: both faces. 94 of the 100 glbs carry inside-out parts (up to 12% of a body's area on
            // 037) and a few open edges; with back faces culled those parts vanished and the room showed
            // through the creature from the angles a lifted ghost is seen at. The back face shades with its
            // normal flipped, so an inside-out part reads as flesh too.
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Shaders/GoliathGrade.hlsl"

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
                float3 positionWS : TEXCOORD1;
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
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(i.positionWS.y - _ClipY); // brief 26: a riser below the floor line is not drawn
                clip(dot(i.positionWS, _ClipPlane.xyz) - _ClipPlane.w); // brief 35: a crack riser behind the wall is not drawn
                // Brief 31: opaque flesh. The fade (death, mound) is a screen-door dither, never blending,
                // so a living body writes alpha 1 and fully occludes the passthrough behind it.
                float2 px = floor(i.positionCS.xy);
                half dither = frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715))));
                clip(_BaseColor.a - 0.999h * dither - 0.0005h);
                half3 n = normalize(i.normalWS);
                n = front ? n : -n;
                half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light light = GetMainLight();
                half3 albedo = _BaseColor.rgb * i.color.rgb;
                // Brief 38, "look like real": matte, lit flesh. A wrapped lambert from the main light (the
                // head-lamp on the eye, so the body answers as you move) over the room's ambient, floored so
                // the shadow side is dark flesh, not a hole; the silhouette darkens as the surface curves
                // away (flesh rolls into shadow; a bright rim is what read as glass); a small, tight sheen
                // only where the theme asks (drowned wet, frozen rime), none on charred skin.
                half wrap = _Skin.z;
                half ndl = dot(n, light.direction);
                half diff = saturate((ndl + wrap) / (1.0h + wrap));
                // brief 53: a key + cool fill (the head-lamp dims to the key; the fill is cold and low, so the shadow side
                // is shadow), plus the ghost world's candle pools
                half3 amb = _GoliathFill.a > 0.5h ? _GoliathFill.rgb * (0.65h + 0.35h * saturate(n.y * 0.5h + 0.5h))
                                                   : max(SampleSH(n), half3(0.16h, 0.16h, 0.17h));
                amb += GoliathPools(i.positionWS, n);
                half ndv = saturate(dot(n, view));
                half edge = 1.0h - ndv;
                half rimK = smoothstep(0.35h, 1.0h, edge); // brief 41: crisp, only the last third toward the silhouette darkens
                half rimDark = 1.0h - _Skin.w * rimK;
                half3 c = albedo * (amb + light.color * diff) * rimDark;
                half3 h = normalize(light.direction + view);
                half spec = _Skin.x * pow(saturate(dot(n, h)), max(_Skin.y, 1.0h)) * saturate(ndl * 4.0h);
                c += spec * light.color;
                c += _EmissionColor.rgb * i.color.rgb; // brief 38: only the hit flash on living flesh
                half rim = pow(edge, 2.0h);
                c += _GlowColor.rgb * (0.35h + 1.2h * rim); // the grab indicator (off while held)
                c = GoliathGrade(c); // brief 53: the world's cinematic grade (off in the real room)
                return half4(c, 1.0h); // brief 31: the eye buffer alpha is the passthrough mask: always 1
            }
            ENDHLSL
        }
    }
}
