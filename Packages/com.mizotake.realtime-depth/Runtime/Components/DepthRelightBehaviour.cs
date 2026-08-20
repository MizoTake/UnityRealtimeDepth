using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MizoTake.RealtimeDepth
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class DepthRelightBehaviour : MonoBehaviour
    {
        private static readonly int SourceTextureId = Shader.PropertyToID("_SourceTexture");
        private static readonly int DepthReadTextureId = Shader.PropertyToID("_DepthReadTexture");
        private static readonly int NormalReadTextureId = Shader.PropertyToID("_NormalReadTexture");
        private static readonly int RelitTextureId = Shader.PropertyToID("_RelitTexture");
        private static readonly int OutputSizeId = Shader.PropertyToID("_OutputSize");
        private static readonly int SourceUvId = Shader.PropertyToID("_SourceUv");
        private static readonly int LightViewportPositionId = Shader.PropertyToID("_LightViewportPosition");
        private static readonly int LightColorId = Shader.PropertyToID("_LightColor");
        private static readonly int LightIntensityId = Shader.PropertyToID("_LightIntensity");
        private static readonly int LightRadiusId = Shader.PropertyToID("_LightRadius");
        private static readonly int LightWrapId = Shader.PropertyToID("_LightWrap");
        private static readonly int AmbientId = Shader.PropertyToID("_Ambient");
        private static readonly int DepthScaleId = Shader.PropertyToID("_DepthScale");

        [SerializeField] private DepthEstimatorBehaviour _depthEstimator;
        [SerializeField] private Texture _colorSource;
        [SerializeField] private Color _lightColor = new Color(1.0f, 0.32f, 0.08f, 1.0f);
        [SerializeField, Range(0.0f, 8.0f)] private float _lightIntensity = 4.2f;
        [SerializeField, Range(0.01f, 2.0f)] private float _lightRadius = 0.72f;
        [SerializeField, Range(0.0f, 1.0f)] private float _lightWrap = 0.28f;
        [SerializeField, Range(0.0f, 1.5f)] private float _ambient = 0.72f;
        [SerializeField, Range(0.0f, 2.0f)] private float _depthScale = 0.45f;
        [SerializeField, Range(0.0f, 1.0f)] private float _lightDepth = 0.12f;
        [SerializeField, Min(0.0f)] private float _sceneIntensityScale = 0.00255f;
        [SerializeField, Min(0.0f)] private float _sceneRangeScale = 0.085f;
        [SerializeField] private bool _relightingEnabled = true;
        private CommandBuffer _commandBuffer;
        private RenderTexture _outputTexture;
        private Vector3 _lightViewportPosition = new Vector3(0.5f, 0.5f, 0.12f);
        private int _relightKernel = -1;
        private bool _sceneLightEnabled = true;
        private ulong _lastRelitFrameId;

        public DepthEstimatorBehaviour DepthEstimator { get => _depthEstimator; set => _depthEstimator = value; }
        public Texture ColorSource { get => _colorSource; set => _colorSource = value; }
        public RenderTexture OutputTexture => _outputTexture;
        public Color LightColor { get => _lightColor; set => _lightColor = value; }
        public float LightIntensity { get => _lightIntensity; set => _lightIntensity = Mathf.Max(0.0f, value); }
        public float LightRadius { get => _lightRadius; set => _lightRadius = Mathf.Max(0.01f, value); }
        public float LightWrap { get => _lightWrap; set => _lightWrap = Mathf.Clamp01(value); }
        public float Ambient { get => _ambient; set => _ambient = Mathf.Clamp(value, 0.0f, 1.5f); }
        public bool RelightingEnabled { get => _relightingEnabled; set => _relightingEnabled = value; }
        public bool SceneLightEnabled => _sceneLightEnabled;
        public Vector3 LightViewportPosition => _lightViewportPosition;
        public ulong LastRelitFrameId => _lastRelitFrameId;

        private void OnEnable()
        {
            _commandBuffer = new CommandBuffer { name = "MizoTake Live Action Relighting" };
        }

        private void LateUpdate()
        {
            var source = _colorSource != null ? _colorSource : _depthEstimator != null ? _depthEstimator.CurrentSourceTexture : null;
            var session = _depthEstimator != null ? _depthEstimator.Session : null;
            if (source == null || session == null || session.DepthTexture == null || session.NormalTexture == null)
            {
                return;
            }

            if (!session.TryGetLatestFrame(out var depthFrame) || depthFrame.FrameId == _lastRelitFrameId)
            {
                return;
            }

            var computeShader = session.Processor;
            if (_relightKernel < 0)
            {
                _relightKernel = computeShader.FindKernel("KRelight");
            }

            EnsureOutput(source.width, source.height);
            var groupsX = Mathf.CeilToInt(source.width / 8.0f);
            var groupsY = Mathf.CeilToInt(source.height / 8.0f);
            _commandBuffer.Clear();
            _commandBuffer.SetComputeTextureParam(computeShader, _relightKernel, SourceTextureId, source);
            _commandBuffer.SetComputeTextureParam(computeShader, _relightKernel, DepthReadTextureId, session.DepthTexture);
            _commandBuffer.SetComputeTextureParam(computeShader, _relightKernel, NormalReadTextureId, session.NormalTexture);
            _commandBuffer.SetComputeTextureParam(computeShader, _relightKernel, RelitTextureId, _outputTexture);
            _commandBuffer.SetComputeVectorParam(computeShader, OutputSizeId, new Vector4(source.width, source.height, 1.0f / source.width, 1.0f / source.height));
            _commandBuffer.SetComputeVectorParam(computeShader, SourceUvId, new Vector4(0, 0, 1, 1));
            _commandBuffer.SetComputeVectorParam(computeShader, LightViewportPositionId, new Vector4(_lightViewportPosition.x, _lightViewportPosition.y, _lightViewportPosition.z, 1.0f));
            _commandBuffer.SetComputeVectorParam(computeShader, LightColorId, _lightColor.linear);
            _commandBuffer.SetComputeFloatParam(computeShader, LightIntensityId, _relightingEnabled && _sceneLightEnabled ? _lightIntensity : 0.0f);
            _commandBuffer.SetComputeFloatParam(computeShader, LightRadiusId, _lightRadius);
            _commandBuffer.SetComputeFloatParam(computeShader, LightWrapId, _lightWrap);
            _commandBuffer.SetComputeFloatParam(computeShader, AmbientId, _relightingEnabled && _sceneLightEnabled ? _ambient : 1.0f);
            _commandBuffer.SetComputeFloatParam(computeShader, DepthScaleId, _depthScale);
            _commandBuffer.DispatchCompute(computeShader, _relightKernel, groupsX, groupsY, 1);
            Graphics.ExecuteCommandBuffer(_commandBuffer);
            _lastRelitFrameId = depthFrame.FrameId;
        }

        public void SetLightFromScene(Camera camera, Light sourceLight)
        {
            if (camera == null || sourceLight == null)
            {
                return;
            }

            var viewport = camera.WorldToViewportPoint(sourceLight.transform.position);
            _lightViewportPosition = new Vector3(viewport.x, viewport.y, _lightDepth);
            _lightColor = sourceLight.color;
            _lightIntensity = Mathf.Max(0.0f, sourceLight.intensity * _sceneIntensityScale);
            _lightRadius = Mathf.Max(0.01f, sourceLight.range * _sceneRangeScale);
            _sceneLightEnabled = sourceLight.enabled && sourceLight.gameObject.activeInHierarchy;
        }

        private void EnsureOutput(int width, int height)
        {
            if (_outputTexture != null && _outputTexture.width == width && _outputTexture.height == height)
            {
                return;
            }

            ReleaseOutput();
#if UNITY_6000_0_OR_NEWER
            var format = SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore) ? GraphicsFormat.R16G16B16A16_SFloat : GraphicsFormat.R32G32B32A32_SFloat;
#else
            var format = SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, FormatUsage.LoadStore) ? GraphicsFormat.R16G16B16A16_SFloat : GraphicsFormat.R32G32B32A32_SFloat;
#endif
            var descriptor = new RenderTextureDescriptor(width, height, format, 0) { enableRandomWrite = true, msaaSamples = 1, useMipMap = false, autoGenerateMips = false };
            _outputTexture = new RenderTexture(descriptor) { name = "Relit Live Action", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _outputTexture.Create();
        }

        private void OnDisable()
        {
            _commandBuffer?.Dispose();
            _commandBuffer = null;
            _relightKernel = -1;
            _lastRelitFrameId = 0;
            ReleaseOutput();
        }

        private void ReleaseOutput()
        {
            if (_outputTexture == null)
            {
                return;
            }

            _outputTexture.Release();
            if (Application.isPlaying)
            {
                Destroy(_outputTexture);
            }
            else
            {
                DestroyImmediate(_outputTexture);
            }

            _outputTexture = null;
        }
    }
}
