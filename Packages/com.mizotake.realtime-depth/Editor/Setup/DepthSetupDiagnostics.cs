using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MizoTake.RealtimeDepth.Editor
{
    internal readonly struct DepthSetupDiagnosticResult
    {
        public readonly bool IsWindows64;
        public readonly bool IsDirect3D11;
        public readonly bool IsNvidia;
        public readonly bool SupportsCompute;
        public readonly bool HasUrp;
        public readonly bool HasInferencePackage;
        public readonly bool HasBundledModel;
        public readonly string GraphicsDevice;

        public bool AiBackendSupported => SupportsCompute && HasInferencePackage && HasBundledModel;
        public bool NativeTargetSupported => IsWindows64 && IsDirect3D11 && IsNvidia && SupportsCompute;

        public DepthSetupDiagnosticResult(bool isWindows64, bool isDirect3D11, bool isNvidia, bool supportsCompute, bool hasUrp, bool hasInferencePackage, bool hasBundledModel, string graphicsDevice)
        {
            IsWindows64 = isWindows64;
            IsDirect3D11 = isDirect3D11;
            IsNvidia = isNvidia;
            SupportsCompute = supportsCompute;
            HasUrp = hasUrp;
            HasInferencePackage = hasInferencePackage;
            HasBundledModel = hasBundledModel;
            GraphicsDevice = graphicsDevice;
        }
    }

    internal static class DepthSetupDiagnostics
    {
        public static DepthSetupDiagnosticResult Inspect()
        {
            var isWindows64 = Application.platform == RuntimePlatform.WindowsEditor && System.Environment.Is64BitProcess;
            var isDirect3D11 = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11;
            var graphicsDevice = SystemInfo.graphicsDeviceName ?? string.Empty;
            var isNvidia = graphicsDevice.IndexOf("NVIDIA", System.StringComparison.OrdinalIgnoreCase) >= 0;
            var hasUrp = UnityEditor.PackageManager.PackageInfo.FindForPackageName("com.unity.render-pipelines.universal") != null;
            var hasInferencePackage = UnityEditor.PackageManager.PackageInfo.FindForPackageName("com.unity.ai.inference") != null;
            var hasBundledModel = Resources.Load("DepthAnythingV2Small448x252") != null;
            return new DepthSetupDiagnosticResult(isWindows64, isDirect3D11, isNvidia, SystemInfo.supportsComputeShaders, hasUrp, hasInferencePackage, hasBundledModel, graphicsDevice);
        }

        public static void Draw()
        {
            var result = Inspect();
            EditorGUILayout.LabelField("Environment", EditorStyles.boldLabel);
            DrawState("Windows Editor x64", result.IsWindows64);
            DrawState("Direct3D 11", result.IsDirect3D11);
            DrawState("NVIDIA GPU", result.IsNvidia);
            DrawState("ComputeShader", result.SupportsCompute);
            DrawState("Unity AI Inference 2.6.1", result.HasInferencePackage);
            DrawState("Depth Anything V2 Small 448x252", result.HasBundledModel);
            DrawState("Universal Render Pipeline sample support", result.HasUrp);
            EditorGUILayout.LabelField("GPU", string.IsNullOrEmpty(result.GraphicsDevice) ? "Unknown" : result.GraphicsDevice);
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("The WebCam sample uses Depth Anything V2 Small through Unity AI Inference and keeps color, depth, relighting, and virtual-light occlusion on the GPU.", result.AiBackendSupported ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.HelpBox("The bundled model is relative depth. Its per-frame normalized values support the sample's virtual light, but they are not meters and must not be compared directly with arbitrary Unity world-space depth. TensorRT and native Media Foundation capture remain optional future backends.", MessageType.Warning);
        }

        private static void DrawState(string label, bool passed)
        {
            EditorGUILayout.LabelField(passed ? $"✓ {label}" : $"× {label}", passed ? EditorStyles.label : EditorStyles.boldLabel);
        }
    }
}
