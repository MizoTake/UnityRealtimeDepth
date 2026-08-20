Shader "Hidden/MizoTake/Realtime Depth/Depth Occlusion Mask"
{
    Properties
    {
        _MainTex ("Stabilized Relative Depth", 2D) = "black" {}
        _Threshold ("Threshold", Range(0, 1)) = 0.36
        _Feather ("Feather", Range(0.001, 0.25)) = 0.02
        _NearIsGreater ("Near Is Greater", Float) = 1
        _DilationPixels ("Dilation Pixels", Range(0, 2)) = 2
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
            float4 _MainTex_TexelSize;
            float _Threshold;
            float _Feather;
            int _NearIsGreater;
            int _DilationPixels;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float selectedDepth = tex2D(_MainTex, input.uv).r;
                [unroll]
                for (int y = -2; y <= 2; y++)
                {
                    [unroll]
                    for (int x = -2; x <= 2; x++)
                    {
                        if (abs(x) > _DilationPixels || abs(y) > _DilationPixels)
                        {
                            continue;
                        }

                        float2 uv = saturate(input.uv + float2(x, y) * _MainTex_TexelSize.xy);
                        float candidate = tex2D(_MainTex, uv).r;
                        selectedDepth = _NearIsGreater != 0 ? max(selectedDepth, candidate) : min(selectedDepth, candidate);
                    }
                }

                float edge0 = _Threshold - _Feather;
                float edge1 = _Threshold + _Feather;
                float greaterMask = smoothstep(edge0, edge1, selectedDepth);
                float mask = _NearIsGreater != 0 ? greaterMask : 1.0 - greaterMask;
                return fixed4(mask, mask, mask, 1.0);
            }
            ENDCG
        }
    }
}
