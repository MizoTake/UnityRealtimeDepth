Shader "Hidden/MizoTake/Realtime Depth/WebCam Composite"
{
    Properties
    {
        _MainTex ("WebCam", 2D) = "black" {}
        _DepthMap ("Relative Depth", 2D) = "black" {}
        _OcclusionMask ("Occlusion Mask", 2D) = "black" {}
        _OcclusionThreshold ("Occlusion Threshold", Range(0, 1)) = 0.5
        _OcclusionFeather ("Occlusion Feather", Range(0.001, 0.25)) = 0.04
        _UseOcclusion ("Use Occlusion", Float) = 0
        _NearIsGreater ("Near Is Greater", Float) = 1
        _UsePrecomputedMask ("Use Precomputed Mask", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            sampler2D _DepthMap;
            sampler2D _OcclusionMask;
            float _OcclusionThreshold;
            float _OcclusionFeather;
            int _RotationQuarterTurns;
            int _VerticallyMirrored;
            int _UseOcclusion;
            int _NearIsGreater;
            int _UsePrecomputedMask;

            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }

            float2 GetWebCamUv(float2 outputUv)
            {
                float2 uv = outputUv;
                if (_RotationQuarterTurns == 1)
                {
                    uv = float2(1.0 - outputUv.y, outputUv.x);
                }
                else if (_RotationQuarterTurns == 2)
                {
                    uv = 1.0 - outputUv;
                }
                else if (_RotationQuarterTurns == 3)
                {
                    uv = float2(outputUv.y, 1.0 - outputUv.x);
                }

                if (_VerticallyMirrored != 0)
                {
                    uv.y = 1.0 - uv.y;
                }

                return uv;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, GetWebCamUv(input.uv));
                if (_UseOcclusion != 0)
                {
                    if (_UsePrecomputedMask != 0)
                    {
                        color.a = tex2D(_OcclusionMask, input.uv).r;
                    }
                    else
                    {
                        float depth = tex2D(_DepthMap, input.uv).r;
                        float edge0 = _OcclusionThreshold - _OcclusionFeather;
                        float edge1 = _OcclusionThreshold + _OcclusionFeather;
                        float greaterMask = smoothstep(edge0, edge1, depth);
                        color.a = _NearIsGreater != 0 ? greaterMask : 1.0 - greaterMask;
                    }
                }
                else
                {
                    color.a = 1.0;
                }

                return color;
            }
            ENDCG
        }
    }
}
