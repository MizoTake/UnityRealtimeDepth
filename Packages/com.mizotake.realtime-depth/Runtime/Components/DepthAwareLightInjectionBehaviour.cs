using System;
using System.Diagnostics;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace MizoTake.RealtimeDepth
{
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class DepthAwareLightInjectionBehaviour : MonoBehaviour
    {
        private const string BundledModelResourceName = "DepthAnythingV2Small448x252";
        private const string RefinementResourceName = "MizoTakeDepthRefinement";
        private const int ModelWidth = 448;
        private const int ModelHeight = 252;

        [FormerlySerializedAs("_frameSource")]
        [SerializeField] private MonoBehaviour _frameSourceBehaviour;
        [SerializeField] private ModelAsset _modelAsset;
        [SerializeField] private Vector2 _lightViewportPosition = new Vector2(0.58f, 0.52f);
        [SerializeField, Range(0.0f, 1.0f)] private float _lightRelativeDepth = 0.58f;
        [SerializeField] private Color _lightColor = new Color(1.0f, 0.42f, 0.12f, 1.0f);
        [SerializeField, Range(0.0f, 5.0f)] private float _lightIntensity = 1.25f;
        [SerializeField, Range(0.005f, 0.25f)] private float _lightRadius = 0.032f;
        [SerializeField, Range(0.0f, 0.25f)] private float _lightDepthRadius = 0.04f;
        [SerializeField, Range(0.0f, 0.1f)] private float _occlusionBias = 0.018f;
        [SerializeField, Range(0.001f, 0.1f)] private float _occlusionSoftness = 0.018f;
        [SerializeField, Range(0.0f, 8.0f)] private float _depthGeometryScale = 1.35f;
        [SerializeField, Range(1, 16)] private int _raySteps = 6;
        [SerializeField, Range(1, 16)] private int _temporalAccumulationFrames = 4;
        [SerializeField, Range(0, 3)] private int _temporalOutlierHoldFrames = 1;
        [SerializeField, Min(0.05f)] private float _temporalHistoryResetGapSeconds = 0.2f;
        [SerializeField, Range(0.0f, 64.0f)] private float _refinementColorSigma = 20.0f;
        [SerializeField, Range(0.0f, 128.0f)] private float _refinementDepthSigma = 52.0f;
        [SerializeField, Range(0.001f, 0.5f)] private float _historyColorThreshold = 0.08f;
        [SerializeField, Range(0.001f, 0.5f)] private float _historyDepthThreshold = 0.065f;
        [SerializeField, Range(0, 3)] private int _debugMode;
        private Worker _worker;
        private Tensor<float> _inputTensor;
        private Tensor<float> _inferenceOutput;
        private CommandBuffer _inferenceCommandBuffer;
        private Texture _recordedProcessingTexture;
        private RenderTexture _modelInputTexture;
        private RenderTexture _rawDepthTexture;
        private RenderTexture _refinedDepthTexture;
        private RenderTexture _historyDepthTexture;
        private RenderTexture _historyColorTexture;
        private RenderTexture _historyStateTexture;
        private RenderTexture _accumulationStateTexture;
        private RenderTexture _synchronizedColorTexture;
        private RenderTexture _outputTexture;
        private ComputeShader _refinementShader;
        private int _refinementKernel;
        private Material _aspectFitMaterial;
        private Material _compositeMaterial;
        private Vector4 _depthUvScaleOffset = new Vector4(1.0f, 1.0f, 0.0f, 0.0f);
        private SynchronizedDepthFrame _latestFrame;
        private string _failureReason;
        private double _lastScheduleCpuMilliseconds;
        private bool _historyValid;

        public WebCamTextureFrameSourceBehaviour FrameSource { get => _frameSourceBehaviour as WebCamTextureFrameSourceBehaviour; set => FrameSourceBehaviour = value; }
        public MonoBehaviour FrameSourceBehaviour { get => _frameSourceBehaviour; set { ValidateFrameSource(value); if (_frameSourceBehaviour == value) { return; } _frameSourceBehaviour = value; ResetRecordedPipeline(); } }
        public ModelAsset ModelAsset { get => _modelAsset; set => _modelAsset = value; }
        public Texture DisplayTexture => _latestFrame.FrameId > 0 && _outputTexture != null ? _outputTexture : TextureSource?.DisplayTexture;
        public Texture RawWebCamTexture => TextureSource?.DisplayTexture;
        public Texture ProcessingTexture => TextureSource?.ProcessingTexture;
        public RenderTexture ModelInputTexture => _modelInputTexture;
        public string SourceDescription => TextureSource?.SourceDescription ?? "Frame source is not configured";
        public RenderTexture RawRelativeDepthTexture => _rawDepthTexture;
        public RenderTexture RelativeDepthTexture => _refinedDepthTexture != null ? _refinedDepthTexture : _rawDepthTexture;
        public RenderTexture SynchronizedColorTexture => _synchronizedColorTexture;
        public RenderTexture OutputTexture => _outputTexture;
        public SynchronizedDepthFrame LatestFrame => _latestFrame;
        public bool IsReady => _worker != null && _compositeMaterial != null && _refinementShader != null;
        public string FailureReason => _failureReason;
        public double LastScheduleCpuMilliseconds => _lastScheduleCpuMilliseconds;
        public bool UsesReusableInferenceCommandBuffer => _inferenceCommandBuffer != null;
        public Vector2 LightViewportPosition { get => _lightViewportPosition; set => _lightViewportPosition = new Vector2(Mathf.Clamp01(value.x), Mathf.Clamp01(value.y)); }
        public float LightRelativeDepth { get => _lightRelativeDepth; set => _lightRelativeDepth = Mathf.Clamp01(value); }
        public Color LightColor { get => _lightColor; set => _lightColor = value; }
        public float LightIntensity { get => _lightIntensity; set => _lightIntensity = Mathf.Max(0.0f, value); }
        public float LightRadius { get => _lightRadius; set => _lightRadius = Mathf.Clamp(value, 0.005f, 0.25f); }
        public int TemporalAccumulationFrames { get => _temporalAccumulationFrames; set { var clampedValue = Mathf.Clamp(value, 1, 16); if (_temporalAccumulationFrames == clampedValue) { return; } _temporalAccumulationFrames = clampedValue; ResetTemporalAccumulation(); } }
        public int TemporalOutlierHoldFrames { get => _temporalOutlierHoldFrames; set { var clampedValue = Mathf.Clamp(value, 0, 3); if (_temporalOutlierHoldFrames == clampedValue) { return; } _temporalOutlierHoldFrames = clampedValue; ResetTemporalAccumulation(); } }
        public float TemporalHistoryResetGapSeconds { get => _temporalHistoryResetGapSeconds; set => _temporalHistoryResetGapSeconds = Mathf.Max(0.05f, value); }
        public int DebugMode { get => _debugMode; set => _debugMode = Mathf.Clamp(value, 0, 3); }
        private ITextureFrameSourceTextures TextureSource => _frameSourceBehaviour as ITextureFrameSourceTextures;

        private void OnEnable()
        {
            InitializeInference();
        }

        private void InitializeInference()
        {
            try
            {
                var shader = Resources.Load<Shader>("MizoTakeDepthAwareLightInjection");
                if (shader == null)
                {
                    throw new InvalidOperationException("Depth-aware light injection shader was not found.");
                }

                _refinementShader = Resources.Load<ComputeShader>(RefinementResourceName);
                if (_refinementShader == null)
                {
                    throw new InvalidOperationException("Depth refinement compute shader was not found.");
                }

                _refinementKernel = _refinementShader.FindKernel("KRefine");
                var aspectFitShader = Resources.Load<Shader>("MizoTakeAspectFit");
                if (aspectFitShader == null)
                {
                    throw new InvalidOperationException("Aspect fit shader was not found.");
                }

                _aspectFitMaterial = new Material(aspectFitShader) { name = "Depth Model Aspect Fit" };
                _compositeMaterial = new Material(shader) { name = "Depth Aware Light Injection" };
                var selectedModelAsset = _modelAsset != null ? _modelAsset : Resources.Load<ModelAsset>(BundledModelResourceName);
                if (selectedModelAsset == null)
                {
                    throw new InvalidOperationException($"Bundled model resource '{BundledModelResourceName}' was not found.");
                }

                var importedModel = ModelLoader.Load(selectedModelAsset);
                var graph = new FunctionalGraph();
                var inputs = graph.AddInputs(importedModel);
                var rawOutput = Functional.Forward(importedModel, inputs)[0];
                var minimum = Functional.ReduceMin(rawOutput, new[] { 1, 2 }, false);
                var maximum = Functional.ReduceMax(rawOutput, new[] { 1, 2 }, false);
                var normalizedOutput = (rawOutput - minimum) / (maximum - minimum + 1e-6f);
                var runtimeModel = graph.Compile(normalizedOutput);
                _worker = new Worker(runtimeModel, BackendType.GPUCompute);
                _inputTensor = new Tensor<float>(new TensorShape(1, 3, ModelHeight, ModelWidth));
                EnsureRawDepthTexture();
                EnsureModelInputTexture();
                _failureReason = string.Empty;
            }
            catch (Exception exception)
            {
                _failureReason = exception.Message;
                UnityEngine.Debug.LogError($"Realtime depth model initialization failed: {exception}", this);
                ReleaseInference();
            }
        }

        private void Update()
        {
            if (_worker == null || _inputTensor == null || !(TextureSource is ITextureFrameSource frameSource) || !frameSource.TryGetFrame(out var frame) || frame.Texture == null)
            {
                return;
            }

            var fullResolutionColor = TextureSource.DisplayTexture;
            if (fullResolutionColor == null || fullResolutionColor.width <= 0 || fullResolutionColor.height <= 0)
            {
                return;
            }

            if (IsTemporalHistoryDiscontinuous(frame.FrameId, frame.TimestampSeconds, _latestFrame, _temporalHistoryResetGapSeconds))
            {
                ResetTemporalAccumulation();
            }

            EnsureColorOutputs(fullResolutionColor.width, fullResolutionColor.height);
            var startTimestamp = Stopwatch.GetTimestamp();
            Graphics.Blit(fullResolutionColor, _synchronizedColorTexture);
            EnsureInferenceCommandBuffer(frame.Texture);
            Graphics.ExecuteCommandBuffer(_inferenceCommandBuffer);
            DispatchDepthRefinement();
            ConfigureCompositeMaterial(fullResolutionColor.width, fullResolutionColor.height);
            Graphics.Blit(_synchronizedColorTexture, _outputTexture, _compositeMaterial);
            _lastScheduleCpuMilliseconds = (Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency;
            _latestFrame = new SynchronizedDepthFrame(frame.FrameId, frame.FrameId, frame.TimestampSeconds);
        }

        private void EnsureInferenceCommandBuffer(Texture processingTexture)
        {
            if (_inferenceCommandBuffer != null && _recordedProcessingTexture == processingTexture)
            {
                return;
            }

            ReleaseInferenceCommandBuffer();
            _inferenceCommandBuffer = new CommandBuffer { name = "MizoTake Realtime Depth Inference" };
            _depthUvScaleOffset = CalculateAspectFitUvTransform(processingTexture.width, processingTexture.height, ModelWidth, ModelHeight);
            _aspectFitMaterial.SetVector("_ContentScaleOffset", _depthUvScaleOffset);
            _inferenceCommandBuffer.Blit(processingTexture, _modelInputTexture, _aspectFitMaterial);
            _inferenceCommandBuffer.ToTensor(_modelInputTexture, _inputTensor, new TextureTransform().SetTensorLayout(TensorLayout.NCHW).SetCoordOrigin(CoordOrigin.BottomLeft));
            _inferenceCommandBuffer.ScheduleWorker(_worker, _inputTensor);
            _inferenceOutput = _worker.PeekOutput() as Tensor<float>;
            if (_inferenceOutput == null)
            {
                throw new InvalidOperationException("The depth model did not produce a float tensor.");
            }

            if (_inferenceOutput.shape.rank == 3)
            {
                _inferenceOutput.Reshape(_inferenceOutput.shape.Unsqueeze(0));
            }

            _inferenceCommandBuffer.RenderToTexture(_inferenceOutput, _rawDepthTexture, new TextureTransform().SetCoordOrigin(CoordOrigin.BottomLeft));
            _recordedProcessingTexture = processingTexture;
        }

        private void DispatchDepthRefinement()
        {
            _refinementShader.SetTexture(_refinementKernel, "_InputDepth", _rawDepthTexture);
            _refinementShader.SetTexture(_refinementKernel, "_CurrentColor", _synchronizedColorTexture);
            _refinementShader.SetTexture(_refinementKernel, "_HistoryDepth", _historyDepthTexture);
            _refinementShader.SetTexture(_refinementKernel, "_HistoryColor", _historyColorTexture);
            _refinementShader.SetTexture(_refinementKernel, "_HistoryState", _historyStateTexture);
            _refinementShader.SetTexture(_refinementKernel, "_OutputDepth", _refinedDepthTexture);
            _refinementShader.SetTexture(_refinementKernel, "_OutputState", _accumulationStateTexture);
            _refinementShader.SetInt("_OutputWidth", _refinedDepthTexture.width);
            _refinementShader.SetInt("_OutputHeight", _refinedDepthTexture.height);
            _refinementShader.SetInt("_HistoryValid", _historyValid ? 1 : 0);
            _refinementShader.SetInt("_MaximumAccumulationFrames", _temporalAccumulationFrames);
            _refinementShader.SetInt("_OutlierHoldFrames", _temporalOutlierHoldFrames);
            _refinementShader.SetVector("_InputDepthTexelSize", new Vector4(1.0f / _rawDepthTexture.width, 1.0f / _rawDepthTexture.height, 0.0f, 0.0f));
            _refinementShader.SetVector("_DepthUvScaleOffset", _depthUvScaleOffset);
            _refinementShader.SetFloat("_SpatialSigma", 0.65f);
            _refinementShader.SetFloat("_ColorSigma", _refinementColorSigma);
            _refinementShader.SetFloat("_DepthSigma", _refinementDepthSigma);
            _refinementShader.SetFloat("_HistoryColorThreshold", _historyColorThreshold);
            _refinementShader.SetFloat("_HistoryDepthThreshold", _historyDepthThreshold);
            _refinementShader.Dispatch(_refinementKernel, Mathf.CeilToInt(_refinedDepthTexture.width / 8.0f), Mathf.CeilToInt(_refinedDepthTexture.height / 8.0f), 1);
            Graphics.CopyTexture(_refinedDepthTexture, _historyDepthTexture);
            Graphics.CopyTexture(_synchronizedColorTexture, _historyColorTexture);
            Graphics.CopyTexture(_accumulationStateTexture, _historyStateTexture);
            _historyValid = true;
        }

        private void ConfigureCompositeMaterial(int width, int height)
        {
            _compositeMaterial.SetTexture("_DepthTex", RelativeDepthTexture);
            _compositeMaterial.SetVector("_LightViewportDepth", new Vector4(_lightViewportPosition.x, _lightViewportPosition.y, _lightRelativeDepth, 1.0f));
            _compositeMaterial.SetColor("_LightColor", _lightColor.linear);
            _compositeMaterial.SetFloat("_LightIntensity", _lightIntensity);
            _compositeMaterial.SetFloat("_LightRadius", _lightRadius);
            _compositeMaterial.SetFloat("_LightDepthRadius", _lightDepthRadius);
            _compositeMaterial.SetFloat("_OcclusionBias", _occlusionBias);
            _compositeMaterial.SetFloat("_OcclusionSoftness", _occlusionSoftness);
            _compositeMaterial.SetFloat("_DepthGeometryScale", _depthGeometryScale);
            _compositeMaterial.SetFloat("_Aspect", (float)width / height);
            _compositeMaterial.SetInt("_RaySteps", _raySteps);
            _compositeMaterial.SetInt("_DebugMode", _debugMode);
        }

        private void EnsureRawDepthTexture()
        {
            if (_rawDepthTexture != null)
            {
                return;
            }

            var descriptor = new RenderTextureDescriptor(ModelWidth, ModelHeight, GraphicsFormat.R32_SFloat, 0) { msaaSamples = 1, useMipMap = false, autoGenerateMips = false };
            _rawDepthTexture = new RenderTexture(descriptor) { name = "Depth Anything V2 Raw Relative Depth", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _rawDepthTexture.Create();
        }

        private void EnsureModelInputTexture()
        {
            if (_modelInputTexture != null)
            {
                return;
            }

            _modelInputTexture = new RenderTexture(ModelWidth, ModelHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { name = "Aspect Preserved Depth Model Input", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _modelInputTexture.Create();
        }

        public static Vector4 CalculateAspectFitUvTransform(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
        {
            if (sourceWidth <= 0 || sourceHeight <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceWidth));
            }

            if (targetWidth <= 0 || targetHeight <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetWidth));
            }

            var sourceAspect = (float)sourceWidth / sourceHeight;
            var targetAspect = (float)targetWidth / targetHeight;
            if (sourceAspect < targetAspect)
            {
                var scaleX = sourceAspect / targetAspect;
                return new Vector4(scaleX, 1.0f, (1.0f - scaleX) * 0.5f, 0.0f);
            }

            var scaleY = targetAspect / sourceAspect;
            return new Vector4(1.0f, scaleY, 0.0f, (1.0f - scaleY) * 0.5f);
        }

        internal static GraphicsFormat SelectAccumulationStateFormat()
        {
            if (SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_SFloat, GraphicsFormatUsage.LoadStore) && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_SFloat, GraphicsFormatUsage.Sample))
            {
                return GraphicsFormat.R16G16_SFloat;
            }

            if (SystemInfo.IsFormatSupported(GraphicsFormat.R32G32_SFloat, GraphicsFormatUsage.LoadStore) && SystemInfo.IsFormatSupported(GraphicsFormat.R32G32_SFloat, GraphicsFormatUsage.Sample))
            {
                return GraphicsFormat.R32G32_SFloat;
            }

            throw new NotSupportedException("The active graphics device does not support a two-channel floating-point accumulation state texture.");
        }

        internal static bool IsTemporalHistoryDiscontinuous(ulong frameId, double timestampSeconds, SynchronizedDepthFrame latestFrame, double maximumGapSeconds)
        {
            if (latestFrame.FrameId == 0)
            {
                return false;
            }

            var frameIdIsDiscontinuous = frameId != latestFrame.FrameId + 1;
            var elapsedSeconds = timestampSeconds - latestFrame.TimestampSeconds;
            return frameIdIsDiscontinuous || elapsedSeconds <= 0.0 || elapsedSeconds > maximumGapSeconds;
        }

        private void EnsureColorOutputs(int width, int height)
        {
            if (_synchronizedColorTexture != null && _synchronizedColorTexture.width == width && _synchronizedColorTexture.height == height)
            {
                return;
            }

            ReleaseTexture(ref _synchronizedColorTexture);
            ReleaseTexture(ref _outputTexture);
            ReleaseTexture(ref _refinedDepthTexture);
            ReleaseTexture(ref _historyDepthTexture);
            ReleaseTexture(ref _historyColorTexture);
            ReleaseTexture(ref _historyStateTexture);
            ReleaseTexture(ref _accumulationStateTexture);
            _synchronizedColorTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { name = "Synchronized Full Resolution Color", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _synchronizedColorTexture.Create();
            var outputDescriptor = new RenderTextureDescriptor(width, height, GraphicsFormat.R16G16B16A16_SFloat, 0) { msaaSamples = 1, useMipMap = false, autoGenerateMips = false };
            _outputTexture = new RenderTexture(outputDescriptor) { name = "Depth Aware Light Injection Output", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _outputTexture.Create();
            var depthDescriptor = new RenderTextureDescriptor(width, height, GraphicsFormat.R32_SFloat, 0) { enableRandomWrite = true, msaaSamples = 1, useMipMap = false, autoGenerateMips = false };
            _refinedDepthTexture = new RenderTexture(depthDescriptor) { name = "RGB Guided Stable Relative Depth", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _refinedDepthTexture.Create();
            _historyDepthTexture = new RenderTexture(depthDescriptor) { name = "Relative Depth History", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _historyDepthTexture.Create();
            _historyColorTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { name = "Color History", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _historyColorTexture.Create();
            var stateDescriptor = new RenderTextureDescriptor(width, height, SelectAccumulationStateFormat(), 0) { enableRandomWrite = true, msaaSamples = 1, useMipMap = false, autoGenerateMips = false };
            _historyStateTexture = new RenderTexture(stateDescriptor) { name = "Depth Accumulation History State", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _historyStateTexture.Create();
            _accumulationStateTexture = new RenderTexture(stateDescriptor) { name = "Depth Accumulation Output State", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _accumulationStateTexture.Create();
            _historyValid = false;
        }

        public void ResetTemporalAccumulation()
        {
            _historyValid = false;
        }

        private void OnValidate()
        {
            if (_frameSourceBehaviour != null && !(_frameSourceBehaviour is ITextureFrameSourceTextures))
            {
                UnityEngine.Debug.LogError($"{_frameSourceBehaviour.GetType().Name} does not implement {nameof(ITextureFrameSourceTextures)}.", this);
                _frameSourceBehaviour = null;
            }
        }

        private static void ValidateFrameSource(MonoBehaviour value)
        {
            if (value != null && !(value is ITextureFrameSourceTextures))
            {
                throw new ArgumentException($"Frame source must implement {nameof(ITextureFrameSourceTextures)}.", nameof(value));
            }
        }

        private void ResetRecordedPipeline()
        {
            ReleaseInferenceCommandBuffer();
            _historyValid = false;
            _latestFrame = default;
        }

        private void OnDisable()
        {
            ReleaseInference();
        }

        private void ReleaseInference()
        {
            ReleaseInferenceCommandBuffer();
            _worker?.Dispose();
            _worker = null;
            _inputTensor?.Dispose();
            _inputTensor = null;
            _inferenceOutput = null;
            _refinementShader = null;
            if (_aspectFitMaterial != null)
            {
                DestroyUnityObject(_aspectFitMaterial);
                _aspectFitMaterial = null;
            }

            if (_compositeMaterial != null)
            {
                DestroyUnityObject(_compositeMaterial);
                _compositeMaterial = null;
            }

            ReleaseTexture(ref _rawDepthTexture);
            ReleaseTexture(ref _modelInputTexture);
            ReleaseTexture(ref _refinedDepthTexture);
            ReleaseTexture(ref _historyDepthTexture);
            ReleaseTexture(ref _historyColorTexture);
            ReleaseTexture(ref _historyStateTexture);
            ReleaseTexture(ref _accumulationStateTexture);
            ReleaseTexture(ref _synchronizedColorTexture);
            ReleaseTexture(ref _outputTexture);
            _latestFrame = default;
            _historyValid = false;
        }

        private void ReleaseInferenceCommandBuffer()
        {
            _inferenceCommandBuffer?.Dispose();
            _inferenceCommandBuffer = null;
            _recordedProcessingTexture = null;
            _inferenceOutput = null;
        }

        private static void ReleaseTexture(ref RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            texture.Release();
            DestroyUnityObject(texture);
            texture = null;
        }

        private static void DestroyUnityObject(UnityEngine.Object target)
        {
            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }
    }
}
