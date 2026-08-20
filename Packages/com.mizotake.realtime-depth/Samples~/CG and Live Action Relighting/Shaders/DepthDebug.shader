Shader "Hidden/MizoTake/Realtime Depth/Depth Debug"
{
    Properties
    {
        _MainTex("Depth", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend One Zero

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float depth = saturate(tex2D(_MainTex, input.uv).r);
                return float4(depth, depth, depth, 1.0);
            }
            ENDCG
        }
    }
}
