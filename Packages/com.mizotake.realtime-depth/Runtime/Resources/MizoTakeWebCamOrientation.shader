Shader "Hidden/MizoTake/Realtime Depth/WebCam Orientation"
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
            int _RotationQuarterTurns;
            int _VerticallyMirrored;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                if (_RotationQuarterTurns == 1)
                {
                    uv = float2(1.0 - input.uv.y, input.uv.x);
                }
                else if (_RotationQuarterTurns == 2)
                {
                    uv = 1.0 - input.uv;
                }
                else if (_RotationQuarterTurns == 3)
                {
                    uv = float2(input.uv.y, 1.0 - input.uv.x);
                }

                if (_VerticallyMirrored != 0)
                {
                    uv.y = 1.0 - uv.y;
                }

                return tex2D(_MainTex, uv);
            }
            ENDCG
        }
    }
}
