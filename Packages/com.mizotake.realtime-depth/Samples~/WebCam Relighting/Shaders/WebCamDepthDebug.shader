Shader "Hidden/MizoTake/Realtime Depth/WebCam Sample Depth Debug"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float depth = tex2D(_MainTex, input.uv).r;
                return fixed4(depth, depth, depth, 1.0);
            }
            ENDCG
        }
    }
}
