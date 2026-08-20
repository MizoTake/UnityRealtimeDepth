Shader "Hidden/MizoTake/Realtime Depth/Depth Aware Light Injection"
{
    Properties
    {
        _MainTex ("Synchronized WebCam Color", 2D) = "black" {}
        _DepthTex ("Synchronized Relative Depth", 2D) = "black" {}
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
            sampler2D _DepthTex;
            float4 _DepthTex_TexelSize;
            float4 _LightViewportDepth;
            float4 _LightColor;
            float _LightIntensity;
            float _LightRadius;
            float _LightDepthRadius;
            float _OcclusionBias;
            float _OcclusionSoftness;
            float _DepthGeometryScale;
            float _Aspect;
            int _RaySteps;
            int _DebugMode;

            float SampleDepth(float2 uv)
            {
                return tex2D(_DepthTex, saturate(uv)).r;
            }

            float3 Reconstruct(float2 uv, float depth)
            {
                float z = lerp(2.2, 0.35, depth);
                return float3((uv.x - 0.5) * _Aspect * z, (uv.y - 0.5) * z, z);
            }

            float CalculateVisibility(float2 surfaceUv, float surfaceDepth)
            {
                float visibility = 1.0;
                [loop]
                for (int step = 1; step <= 16; step++)
                {
                    if (step > _RaySteps)
                    {
                        break;
                    }

                    float t = (float)step / ((float)_RaySteps + 1.0);
                    float2 rayUv = lerp(surfaceUv, _LightViewportDepth.xy, t);
                    float rayDepth = lerp(surfaceDepth, _LightViewportDepth.z, t);
                    float blockerDepth = SampleDepth(rayUv);
                    float blocker = smoothstep(_OcclusionBias, _OcclusionBias + _OcclusionSoftness, blockerDepth - rayDepth);
                    visibility *= 1.0 - blocker;
                    if (visibility < 0.01)
                    {
                        break;
                    }
                }

                return visibility;
            }

            float4 frag(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float4 source = tex2D(_MainTex, uv);
                float depth = SampleDepth(uv);
                float depthLeft = SampleDepth(uv - float2(_DepthTex_TexelSize.x, 0.0));
                float depthRight = SampleDepth(uv + float2(_DepthTex_TexelSize.x, 0.0));
                float depthDown = SampleDepth(uv - float2(0.0, _DepthTex_TexelSize.y));
                float depthUp = SampleDepth(uv + float2(0.0, _DepthTex_TexelSize.y));
                float3 position = Reconstruct(uv, depth);
                float depthGradientX = abs(depthRight - depth) < abs(depth - depthLeft) ? depthRight - depth : depth - depthLeft;
                float depthGradientY = abs(depthUp - depth) < abs(depth - depthDown) ? depthUp - depth : depth - depthDown;
                float3 normal = normalize(float3(depthGradientX * _DepthGeometryScale * 12.0, depthGradientY * _DepthGeometryScale * 12.0, -1.0));
                float3 lightPosition = Reconstruct(_LightViewportDepth.xy, _LightViewportDepth.z);
                float3 toLight = lightPosition - position;
                float distanceSquared = max(dot(toLight, toLight), 0.0001);
                float3 lightDirection = toLight * rsqrt(distanceSquared);
                float diffuse = saturate(dot(normal, lightDirection) * 0.75 + 0.25);
                float screenDistance = length((uv - _LightViewportDepth.xy) * float2(_Aspect, 1.0));
                float attenuation = saturate(1.0 - screenDistance / max(_LightRadius * 10.0, 0.001));
                attenuation *= attenuation;
                float visibility = CalculateVisibility(uv, depth);
                float3 albedoProxy = lerp(source.rgb, 1.0.xxx, 0.18);
                float3 injected = albedoProxy * _LightColor.rgb * (_LightIntensity * diffuse * attenuation * visibility);
                float3 relit = source.rgb + injected;

                float sphereDistance = screenDistance / max(_LightRadius, 0.001);
                float sphereShape = sqrt(saturate(1.0 - sphereDistance * sphereDistance));
                float sphereDepth = _LightViewportDepth.z + sphereShape * _LightDepthRadius;
                float realInFront = smoothstep(_OcclusionBias, _OcclusionBias + _OcclusionSoftness, depth - sphereDepth);
                float sphereCoverage = (1.0 - smoothstep(0.78, 1.0, sphereDistance)) * (1.0 - realInFront);
                float whiteCore = pow(sphereShape, 4.0);
                float3 emitterColor = lerp(_LightColor.rgb, 1.0.xxx, whiteCore);
                float3 emitter = emitterColor * lerp(3.0, 12.0, whiteCore);
                float analyticHalo = exp2(-sphereDistance * sphereDistance * 1.8) * 0.45 * (1.0 - realInFront);
                relit += emitter * sphereCoverage;
                relit += _LightColor.rgb * analyticHalo * _LightIntensity;

                if (_DebugMode == 1)
                {
                    return float4(depth.xxx, 1.0);
                }

                if (_DebugMode == 2)
                {
                    return float4(visibility.xxx, 1.0);
                }

                if (_DebugMode == 3)
                {
                    return float4(realInFront.xxx, 1.0);
                }

                return float4(relit, source.a);
            }
            ENDCG
        }
    }
}
