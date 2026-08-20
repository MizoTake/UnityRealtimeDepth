using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MizoTake.RealtimeDepth
{
    public sealed class DepthSession : IDisposable
    {
        private static readonly int SourceTextureId = Shader.PropertyToID("_SourceTexture");
        private static readonly int RawDepthTextureId = Shader.PropertyToID("_RawDepthTexture");
        private static readonly int RawDepthReadTextureId = Shader.PropertyToID("_RawDepthReadTexture");
        private static readonly int HistoryDepthTextureId = Shader.PropertyToID("_HistoryDepthTexture");
        private static readonly int DepthTextureId = Shader.PropertyToID("_DepthTexture");
        private static readonly int NormalTextureId = Shader.PropertyToID("_NormalTexture");
        private static readonly int DepthReadTextureId = Shader.PropertyToID("_DepthReadTexture");
        private static readonly int OutputSizeId = Shader.PropertyToID("_OutputSize");
        private static readonly int SourceUvId = Shader.PropertyToID("_SourceUv");
        private static readonly int HistoryValidId = Shader.PropertyToID("_HistoryValid");
        private static readonly int TemporalResponseId = Shader.PropertyToID("_TemporalResponse");
        private static readonly int NormalStrengthId = Shader.PropertyToID("_NormalStrength");

        private readonly DepthSessionOptions _options;
        private readonly ComputeShader _computeShader;
        private readonly DepthFrameScheduler _scheduler;
        private readonly int _estimateKernel;
        private readonly int _stabilizeKernel;
        private readonly int _normalKernel;
        private readonly int _runtimeGeneration;
        private RenderTexture _rawDepthTexture;
        private RenderTexture _depthTexture;
        private RenderTexture _historyDepthTexture;
        private RenderTexture _normalTexture;
        private bool _historyValid;
        private ulong _submittedFrames;
        private ulong _completedFrames;
        private ulong _busyDroppedFrames;
        private bool _disposed;
        private long _deviceMemoryBytes;
        private GraphicsFence _pendingFence;
        private bool _hasPendingFrame;
        private DepthFrameInfo _pendingFrame;
        private DepthFrameInfo _latestFrame;
        private DepthRuntimeStats _stats;

        public DepthSessionState State { get; private set; }
        public DepthBackendKind Backend => _options.Backend;
        public RenderTexture RawDepthTexture => _rawDepthTexture;
        public RenderTexture DepthTexture => _depthTexture;
        public RenderTexture NormalTexture => _normalTexture;
        public DepthFrameInfo LatestFrame { get { PromoteCompletedFrame(); return _latestFrame; } }
        public DepthRuntimeStats Stats { get { PromoteCompletedFrame(); return _stats; } }
        internal ComputeShader Processor => _computeShader;

        internal DepthSession(DepthSessionOptions options, ComputeShader computeShader, int runtimeGeneration)
        {
            _options = options;
            _computeShader = computeShader != null ? computeShader : throw new ArgumentNullException(nameof(computeShader));
            _scheduler = new DepthFrameScheduler(options.ScheduleMode, options.TargetInferenceRate);
            _runtimeGeneration = runtimeGeneration;
            _estimateKernel = _computeShader.FindKernel("KEstimateDepth");
            _stabilizeKernel = _computeShader.FindKernel("KStabilizeDepth");
            _normalKernel = _computeShader.FindKernel("KGenerateNormals");
            State = DepthSessionState.Created;
        }

        public DepthSubmitResult Enqueue(CommandBuffer commandBuffer, Texture source, in DepthFrameInput frameInput)
        {
            if (_disposed)
            {
                return DepthSubmitResult.Disposed;
            }

            if (!DepthRuntime.IsGenerationActive(_runtimeGeneration))
            {
                State = DepthSessionState.Faulted;
                return DepthSubmitResult.BackendUnavailable;
            }

            if (commandBuffer == null || source == null || source.width <= 0 || source.height <= 0)
            {
                return DepthSubmitResult.InvalidInput;
            }

            PromoteCompletedFrame();
            if (_hasPendingFrame)
            {
                _busyDroppedFrames++;
                UpdateStats(frameInput.TimestampSeconds);
                return DepthSubmitResult.SkippedBySchedule;
            }

            if (!_scheduler.ShouldSubmit(frameInput.TimestampSeconds))
            {
                UpdateStats(frameInput.TimestampSeconds);
                return DepthSubmitResult.SkippedBySchedule;
            }

            var width = _options.OutputWidth > 0 ? _options.OutputWidth : source.width;
            var height = _options.OutputHeight > 0 ? _options.OutputHeight : source.height;
            EnsureOutputs(width, height);
            var groupsX = Mathf.CeilToInt(width / 8.0f);
            var groupsY = Mathf.CeilToInt(height / 8.0f);

            commandBuffer.SetComputeTextureParam(_computeShader, _estimateKernel, SourceTextureId, source);
            commandBuffer.SetComputeTextureParam(_computeShader, _estimateKernel, RawDepthTextureId, _rawDepthTexture);
            commandBuffer.SetComputeVectorParam(_computeShader, OutputSizeId, new Vector4(width, height, 1.0f / width, 1.0f / height));
            commandBuffer.SetComputeVectorParam(_computeShader, SourceUvId, new Vector4(frameInput.SourceUv.x, frameInput.SourceUv.y, frameInput.SourceUv.width, frameInput.SourceUv.height));
            commandBuffer.DispatchCompute(_computeShader, _estimateKernel, groupsX, groupsY, 1);

            commandBuffer.SetComputeTextureParam(_computeShader, _stabilizeKernel, RawDepthReadTextureId, _rawDepthTexture);
            commandBuffer.SetComputeTextureParam(_computeShader, _stabilizeKernel, HistoryDepthTextureId, _historyDepthTexture);
            commandBuffer.SetComputeTextureParam(_computeShader, _stabilizeKernel, DepthTextureId, _depthTexture);
            commandBuffer.SetComputeTextureParam(_computeShader, _stabilizeKernel, NormalTextureId, _normalTexture);
            commandBuffer.SetComputeIntParam(_computeShader, HistoryValidId, _historyValid ? 1 : 0);
            commandBuffer.SetComputeFloatParam(_computeShader, TemporalResponseId, _options.Temporal.Response);
            commandBuffer.SetComputeFloatParam(_computeShader, NormalStrengthId, _options.Temporal.NormalStrength);
            commandBuffer.DispatchCompute(_computeShader, _stabilizeKernel, groupsX, groupsY, 1);

            commandBuffer.SetComputeTextureParam(_computeShader, _normalKernel, DepthReadTextureId, _depthTexture);
            commandBuffer.SetComputeTextureParam(_computeShader, _normalKernel, NormalTextureId, _normalTexture);
            commandBuffer.SetComputeFloatParam(_computeShader, NormalStrengthId, _options.Temporal.NormalStrength);
            commandBuffer.DispatchCompute(_computeShader, _normalKernel, groupsX, groupsY, 1);
            commandBuffer.CopyTexture(_depthTexture, _historyDepthTexture);

            if (SystemInfo.supportsGraphicsFence)
            {
                _pendingFence = commandBuffer.CreateGraphicsFence(GraphicsFenceType.CPUSynchronisation, SynchronisationStageFlags.AllGPUOperations);
            }

            _historyValid = true;
            _submittedFrames++;
            State = DepthSessionState.Running;
            _pendingFrame = new DepthFrameInfo(frameInput.FrameId, frameInput.TimestampSeconds, 0.0, width, height, _options.Backend);
            _hasPendingFrame = true;
            if (!SystemInfo.supportsGraphicsFence)
            {
                CompletePendingFrame();
            }

            UpdateStats(frameInput.TimestampSeconds);
            return DepthSubmitResult.Submitted;
        }

        public bool TryGetLatestFrame(out DepthFrameInfo frame)
        {
            PromoteCompletedFrame();
            frame = _latestFrame;
            return _completedFrames > 0;
        }

        public void ResetHistory()
        {
            if (_disposed)
            {
                return;
            }

            _historyValid = false;
            _scheduler.Reset();
            ClearTexture(_historyDepthTexture);
            UpdateStats(LatestFrame.TimestampSeconds);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _hasPendingFrame = false;
            ReleaseTexture(ref _rawDepthTexture);
            ReleaseTexture(ref _depthTexture);
            ReleaseTexture(ref _historyDepthTexture);
            ReleaseTexture(ref _normalTexture);
            _deviceMemoryBytes = 0;
            State = DepthSessionState.Disposed;
        }

        private void EnsureOutputs(int width, int height)
        {
            if (_rawDepthTexture != null && _rawDepthTexture.width == width && _rawDepthTexture.height == height)
            {
                return;
            }

            ReleaseTexture(ref _rawDepthTexture);
            ReleaseTexture(ref _depthTexture);
            ReleaseTexture(ref _historyDepthTexture);
            ReleaseTexture(ref _normalTexture);
#if UNITY_6000_0_OR_NEWER
            var depthFormat = SystemInfo.IsFormatSupported(GraphicsFormat.R16_SFloat, GraphicsFormatUsage.LoadStore) ? GraphicsFormat.R16_SFloat : GraphicsFormat.R32_SFloat;
            var colorFormat = SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore) ? GraphicsFormat.R16G16B16A16_SFloat : GraphicsFormat.R32G32B32A32_SFloat;
#else
            var depthFormat = SystemInfo.IsFormatSupported(GraphicsFormat.R16_SFloat, FormatUsage.LoadStore) ? GraphicsFormat.R16_SFloat : GraphicsFormat.R32_SFloat;
            var colorFormat = SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, FormatUsage.LoadStore) ? GraphicsFormat.R16G16B16A16_SFloat : GraphicsFormat.R32G32B32A32_SFloat;
#endif
            _rawDepthTexture = CreateTexture("Raw Relative Depth", width, height, depthFormat);
            _depthTexture = CreateTexture("Stabilized Relative Depth", width, height, depthFormat);
            _historyDepthTexture = CreateTexture("Depth History", width, height, depthFormat);
            _normalTexture = CreateTexture("Estimated Normal", width, height, colorFormat);
            _deviceMemoryBytes = (long)width * height * (GraphicsFormatUtility.GetBlockSize(depthFormat) * 3L + GraphicsFormatUtility.GetBlockSize(colorFormat));
            _historyValid = false;
        }

        private static RenderTexture CreateTexture(string name, int width, int height, GraphicsFormat format)
        {
            var descriptor = new RenderTextureDescriptor(width, height, format, 0) { enableRandomWrite = true, msaaSamples = 1, useMipMap = false, autoGenerateMips = false };
            var texture = new RenderTexture(descriptor) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.Create();
            return texture;
        }

        private void UpdateStats(double inputTimestampSeconds)
        {
            var frameAgeMs = Math.Max(0.0, (Time.realtimeSinceStartupAsDouble - inputTimestampSeconds) * 1000.0);
            _stats = new DepthRuntimeStats(frameAgeMs, _submittedFrames, _completedFrames, _scheduler.DroppedFrames + _busyDroppedFrames, _deviceMemoryBytes);
        }

        private void PromoteCompletedFrame()
        {
            if (!_hasPendingFrame || SystemInfo.supportsGraphicsFence && !_pendingFence.passed)
            {
                return;
            }

            CompletePendingFrame();
        }

        private void CompletePendingFrame()
        {
            var completedTimestamp = Time.realtimeSinceStartupAsDouble;
            _latestFrame = new DepthFrameInfo(_pendingFrame.FrameId, _pendingFrame.TimestampSeconds, completedTimestamp, _pendingFrame.Width, _pendingFrame.Height, _pendingFrame.Backend);
            _completedFrames++;
            _hasPendingFrame = false;
            UpdateStats(_latestFrame.TimestampSeconds);
        }

        private static void ClearTexture(RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            var previous = RenderTexture.active;
            RenderTexture.active = texture;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = previous;
        }

        private static void ReleaseTexture(ref RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            texture.Release();
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(texture);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            texture = null;
        }
    }
}
