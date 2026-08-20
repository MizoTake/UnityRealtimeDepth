Shader "Hidden/MizoTake/Realtime Depth/Aspect Fit"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _ContentScaleOffset;

            float4 frag(v2f_img input) : SV_Target
            {
                float2 contentUv = (input.uv - _ContentScaleOffset.zw) / max(_ContentScaleOffset.xy, 0.00001.xx);
                float inside = step(0.0, contentUv.x) * step(0.0, contentUv.y) * step(contentUv.x, 1.0) * step(contentUv.y, 1.0);
                return tex2D(_MainTex, saturate(contentUv)) * inside;
            }
            ENDCG
        }
    }
}
