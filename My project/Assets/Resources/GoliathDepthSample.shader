// Brief 42 (DepthRoom): the left eye's environment depth (Meta XR Core's global _EnvironmentDepthTexture, a
// 2-slice texture array) point-sampled into a small float target, so the CPU can read it back and rebuild the
// room's walls, ceiling and furniture tops from the headset's own sensors. Raw depth in 0..1 (NDC * 0.5 + 0.5).
Shader "Hidden/Goliath/DepthSample"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #include "UnityCG.cginc"

            UNITY_DECLARE_TEX2DARRAY(_EnvironmentDepthTexture);

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata_img v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float d = UNITY_SAMPLE_TEX2DARRAY_LOD(_EnvironmentDepthTexture, float3(i.uv, 0), 0).r;
                return float4(d, 0, 0, 1);
            }
            ENDCG
        }
    }
}
