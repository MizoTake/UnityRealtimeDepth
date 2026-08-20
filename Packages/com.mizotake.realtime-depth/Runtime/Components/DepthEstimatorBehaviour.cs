using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace MizoTake.RealtimeDepth
{
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class DepthEstimatorBehaviour : MonoBehaviour
    {
        [SerializeField] private Texture _sourceTexture;
        [SerializeField] private MonoBehaviour _textureFrameSource;
        [SerializeField] private DepthSessionOptions _options = new DepthSessionOptions();
        private CommandBuffer _commandBuffer;
        private DepthSession _session;
        private Task _initialization;
        private ulong _generatedFrameId;
        private Texture _currentSourceTexture;
        private bool _sourceWasAvailable;

        public Texture SourceTexture { get => _sourceTexture; set => _sourceTexture = value; }
        public MonoBehaviour TextureFrameSource { get => _textureFrameSource; set => _textureFrameSource = value is ITextureFrameSource ? value : null; }
        public Texture CurrentSourceTexture => _currentSourceTexture;
        public RenderTexture RawDepthTexture => _session?.RawDepthTexture;
        public RenderTexture DepthTexture => _session?.DepthTexture;
        public RenderTexture NormalTexture => _session?.NormalTexture;
        public DepthFrameInfo LatestFrame => _session?.LatestFrame ?? default;
        public DepthRuntimeStats Stats => _session?.Stats ?? default;
        public DepthRuntimeStatus RuntimeStatus => DepthRuntime.Status;
        public string BackendDescription => DepthRuntime.ActiveBackendName;
        internal DepthSession Session => _session;

        private void OnEnable()
        {
            _commandBuffer = new CommandBuffer { name = "MizoTake Realtime Depth" };
            _initialization = DepthRuntime.InitializeAsync();
        }

        private void Update()
        {
            if (_initialization == null || !_initialization.IsCompleted || _initialization.IsFaulted)
            {
                return;
            }

            if (_session == null)
            {
                if (DepthRuntime.Status != DepthRuntimeStatus.PreviewReady && DepthRuntime.Status != DepthRuntimeStatus.Ready)
                {
                    return;
                }

                _session = DepthRuntime.CreateSession(_options);
            }

            var source = _sourceTexture;
            var frameInput = new DepthFrameInput(++_generatedFrameId, Time.realtimeSinceStartupAsDouble, new Rect(0, 0, 1, 1));
            if (_textureFrameSource is ITextureFrameSourceStatus frameSourceStatus && !frameSourceStatus.HasActiveTexture)
            {
                if (_sourceWasAvailable)
                {
                    _session.ResetHistory();
                }

                _sourceWasAvailable = false;
                _currentSourceTexture = null;
                return;
            }

            if (_textureFrameSource is ITextureFrameSource frameSource)
            {
                if (frameSource.TryGetFrame(out var frame) && frame.Texture != null)
                {
                    source = frame.Texture;
                    frameInput = new DepthFrameInput(frame.FrameId, frame.TimestampSeconds, new Rect(0, 0, 1, 1));
                }
                else if (source == null)
                {
                    return;
                }
            }

            if (source == null)
            {
                _sourceWasAvailable = false;
                _currentSourceTexture = null;
                return;
            }

            _sourceWasAvailable = true;
            _currentSourceTexture = source;
            _commandBuffer.Clear();
            if (_session.Enqueue(_commandBuffer, source, frameInput) == DepthSubmitResult.Submitted)
            {
                Graphics.ExecuteCommandBuffer(_commandBuffer);
            }
        }

        private void OnDisable()
        {
            _session?.Dispose();
            _session = null;
            _commandBuffer?.Dispose();
            _commandBuffer = null;
            _initialization = null;
            _currentSourceTexture = null;
            _sourceWasAvailable = false;
        }
    }
}
