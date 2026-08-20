using System;
using UnityEngine;

namespace MizoTake.RealtimeDepth
{
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    public sealed class WebCamTextureFrameSourceBehaviour : MonoBehaviour, ITextureFrameSourceTextures
    {
        [SerializeField] private bool _preferWebCam = true;
        [SerializeField] private string _preferredDeviceName;
        [SerializeField] private Texture _fallbackTexture;
        [SerializeField, Min(16)] private int _requestedWidth = 1280;
        [SerializeField, Min(16)] private int _requestedHeight = 720;
        [SerializeField, Min(1)] private int _requestedFps = 30;
        [SerializeField, Min(16)] private int _processingMaximumWidth = 480;
        [SerializeField, Min(16)] private int _processingMaximumHeight = 270;
        [SerializeField, Min(0.1f)] private float _webCamFrameTimeoutSeconds = 1.0f;
        private WebCamTexture _webCamTexture;
        private RenderTexture _orientedDisplayTexture;
        private RenderTexture _orientedWebCamTexture;
        private Material _orientationMaterial;
        private ulong _frameId;
        private bool _hasWebCamFrame;
        private bool _newWebCamFrameAvailable;
        private double _lastWebCamFrameTimestamp;
        private float _measuredFramesPerSecond;

        public Texture FallbackTexture { get => _fallbackTexture; set => _fallbackTexture = value; }
        public bool PreferWebCam { get => _preferWebCam; set { if (_preferWebCam == value) { return; } _preferWebCam = value; if (isActiveAndEnabled) { Restart(); } } }
        public string PreferredDeviceName { get => _preferredDeviceName; set { if (_preferredDeviceName == value) { return; } _preferredDeviceName = value; if (isActiveAndEnabled) { Restart(); } } }
        public Texture DisplayTexture => ActiveSourceKind == WebCamFrameSourceKind.WebCam ? _orientedDisplayTexture : ActiveSourceKind == WebCamFrameSourceKind.Fallback ? _fallbackTexture : null;
        public Texture ActiveTexture => ActiveSourceKind == WebCamFrameSourceKind.WebCam ? _orientedWebCamTexture : ActiveSourceKind == WebCamFrameSourceKind.Fallback ? _fallbackTexture : null;
        public Texture ProcessingTexture => ActiveTexture;
        public WebCamFrameSourceStatus Status { get; private set; } = WebCamFrameSourceStatus.Disabled;
        public WebCamFrameSourceKind ActiveSourceKind => Status == WebCamFrameSourceStatus.Streaming && _orientedWebCamTexture != null ? WebCamFrameSourceKind.WebCam : _fallbackTexture != null ? WebCamFrameSourceKind.Fallback : WebCamFrameSourceKind.None;
        public bool HasActiveTexture => ActiveTexture != null;
        public string ActiveDeviceName => _webCamTexture != null ? _webCamTexture.deviceName : string.Empty;
        public int VideoRotationAngle => _webCamTexture != null ? _webCamTexture.videoRotationAngle : 0;
        public bool VideoVerticallyMirrored => _webCamTexture != null && _webCamTexture.videoVerticallyMirrored;
        public int ProcessingMaximumWidth => _processingMaximumWidth;
        public int ProcessingMaximumHeight => _processingMaximumHeight;
        public int RequestedWidth => _requestedWidth;
        public int RequestedHeight => _requestedHeight;
        public int RequestedFramesPerSecond => _requestedFps;
        public float MeasuredFramesPerSecond => _measuredFramesPerSecond;
        public ulong LatestWebCamFrameId => _frameId;
        public double LatestWebCamFrameTimestamp => _lastWebCamFrameTimestamp;
        public string SourceDescription
        {
            get
            {
                if (ActiveSourceKind == WebCamFrameSourceKind.WebCam)
                {
                    return $"WebCam: {ActiveDeviceName} (display {DisplayTexture.width}x{DisplayTexture.height} at {_measuredFramesPerSecond:0.0} fps, processing {ActiveTexture.width}x{ActiveTexture.height}, {VideoRotationAngle} degrees{(VideoVerticallyMirrored ? ", mirrored" : string.Empty)})";
                }

                if (ActiveSourceKind == WebCamFrameSourceKind.Fallback)
                {
                    return Status == WebCamFrameSourceStatus.NoDevice ? "Fallback texture (no WebCam device)" : Status == WebCamFrameSourceStatus.Stalled ? "Fallback texture (WebCam timed out)" : "Fallback texture (waiting for WebCam)";
                }

                return Status == WebCamFrameSourceStatus.NoDevice ? "No WebCam device" : Status == WebCamFrameSourceStatus.Stalled ? "WebCam frame timed out" : Status == WebCamFrameSourceStatus.Starting ? $"Waiting for WebCam: {ActiveDeviceName}" : "WebCam input disabled";
            }
        }

        private void OnEnable()
        {
            TryStartWebCam();
        }

        private void Update()
        {
            UpdateWebCamState();
        }

        private void TryStartWebCam()
        {
            if (!_preferWebCam)
            {
                Status = WebCamFrameSourceStatus.Disabled;
                return;
            }

            var devices = WebCamTexture.devices;
            if (devices.Length == 0)
            {
                Status = WebCamFrameSourceStatus.NoDevice;
                return;
            }

            var deviceName = SelectDeviceName(devices, _preferredDeviceName);
            _webCamTexture = new WebCamTexture(deviceName, _requestedWidth, _requestedHeight, _requestedFps);
            _webCamTexture.Play();
            Status = WebCamFrameSourceStatus.Starting;
        }

        bool ITextureFrameSource.TryGetFrame(out TextureFrame frame)
        {
            var activeSourceKind = ActiveSourceKind;
            if (activeSourceKind == WebCamFrameSourceKind.WebCam && !_newWebCamFrameAvailable)
            {
                frame = default;
                return false;
            }

            var texture = ActiveTexture;
            if (texture == null)
            {
                frame = default;
                return false;
            }

            if (activeSourceKind == WebCamFrameSourceKind.WebCam)
            {
                _newWebCamFrameAvailable = false;
            }

            var frameId = activeSourceKind == WebCamFrameSourceKind.WebCam ? _frameId : ++_frameId;
            var timestamp = activeSourceKind == WebCamFrameSourceKind.WebCam ? _lastWebCamFrameTimestamp : Time.realtimeSinceStartupAsDouble;
            frame = new TextureFrame(texture, frameId, timestamp, TextureColorEncoding.ProjectDefault);
            return true;
        }

        bool ITextureFrameSourceStatus.HasActiveTexture => HasActiveTexture;

        public void Restart()
        {
            StopWebCam();
            TryStartWebCam();
        }

        public void ConfigureProcessingResolution(int maximumWidth, int maximumHeight)
        {
            if (maximumWidth < 16)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumWidth));
            }

            if (maximumHeight < 16)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumHeight));
            }

            if (_processingMaximumWidth == maximumWidth && _processingMaximumHeight == maximumHeight)
            {
                return;
            }

            _processingMaximumWidth = maximumWidth;
            _processingMaximumHeight = maximumHeight;
            ReleaseProcessingTexture();
        }

        public void ConfigureCapture(int requestedWidth, int requestedHeight, int requestedFramesPerSecond)
        {
            if (requestedWidth < 16)
            {
                throw new ArgumentOutOfRangeException(nameof(requestedWidth));
            }

            if (requestedHeight < 16)
            {
                throw new ArgumentOutOfRangeException(nameof(requestedHeight));
            }

            if (requestedFramesPerSecond < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(requestedFramesPerSecond));
            }

            if (_requestedWidth == requestedWidth && _requestedHeight == requestedHeight && _requestedFps == requestedFramesPerSecond)
            {
                return;
            }

            _requestedWidth = requestedWidth;
            _requestedHeight = requestedHeight;
            _requestedFps = requestedFramesPerSecond;
            if (isActiveAndEnabled)
            {
                Restart();
            }
        }

        public static Vector2Int CalculateProcessingSize(int sourceWidth, int sourceHeight, int maximumWidth, int maximumHeight)
        {
            if (sourceWidth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceWidth));
            }

            if (sourceHeight <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceHeight));
            }

            if (maximumWidth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumWidth));
            }

            if (maximumHeight <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumHeight));
            }

            var scale = Mathf.Min(1.0f, Mathf.Min((float)maximumWidth / sourceWidth, (float)maximumHeight / sourceHeight));
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(sourceWidth * scale)), Mathf.Max(1, Mathf.RoundToInt(sourceHeight * scale)));
        }

        private void UpdateWebCamState()
        {
            if (_webCamTexture != null && _webCamTexture.didUpdateThisFrame)
            {
                if (NormalizeWebCamFrame())
                {
                    var timestamp = Time.realtimeSinceStartupAsDouble;
                    if (_lastWebCamFrameTimestamp > 0.0)
                    {
                        var instantaneousFramesPerSecond = (float)(1.0 / Math.Max(0.0001, timestamp - _lastWebCamFrameTimestamp));
                        _measuredFramesPerSecond = _measuredFramesPerSecond <= 0.0f ? instantaneousFramesPerSecond : Mathf.Lerp(_measuredFramesPerSecond, instantaneousFramesPerSecond, 0.12f);
                    }

                    _hasWebCamFrame = true;
                    _newWebCamFrameAvailable = true;
                    _frameId++;
                    _lastWebCamFrameTimestamp = timestamp;
                    Status = WebCamFrameSourceStatus.Streaming;
                }
            }
            else if (_hasWebCamFrame && Time.realtimeSinceStartupAsDouble - _lastWebCamFrameTimestamp > _webCamFrameTimeoutSeconds)
            {
                _hasWebCamFrame = false;
                _newWebCamFrameAvailable = false;
                Status = WebCamFrameSourceStatus.Stalled;
            }
        }

        private bool NormalizeWebCamFrame()
        {
            if (_orientationMaterial == null)
            {
                var shader = Resources.Load<Shader>("MizoTakeWebCamOrientation");
                if (shader == null)
                {
                    Debug.LogError("Realtime Depth WebCam orientation shader could not be loaded.");
                    return false;
                }

                _orientationMaterial = new Material(shader) { name = "WebCam Processing Orientation" };
            }

            var rotationQuarterTurns = ((Mathf.RoundToInt(VideoRotationAngle / 90.0f) % 4) + 4) % 4;
            var orientedWidth = rotationQuarterTurns % 2 == 0 ? _webCamTexture.width : _webCamTexture.height;
            var orientedHeight = rotationQuarterTurns % 2 == 0 ? _webCamTexture.height : _webCamTexture.width;
            if (_orientedDisplayTexture == null || _orientedDisplayTexture.width != orientedWidth || _orientedDisplayTexture.height != orientedHeight)
            {
                ReleaseDisplayTexture();
                _orientedDisplayTexture = CreateFrameTexture("WebCam Full Resolution Frame", orientedWidth, orientedHeight);
            }

            var processingSize = CalculateProcessingSize(orientedWidth, orientedHeight, _processingMaximumWidth, _processingMaximumHeight);
            if (_orientedWebCamTexture == null || _orientedWebCamTexture.width != processingSize.x || _orientedWebCamTexture.height != processingSize.y)
            {
                ReleaseProcessingTexture();
                _orientedWebCamTexture = CreateFrameTexture("WebCam Processing Frame", processingSize.x, processingSize.y);
            }

            _orientationMaterial.SetInt("_RotationQuarterTurns", rotationQuarterTurns);
            _orientationMaterial.SetInt("_VerticallyMirrored", VideoVerticallyMirrored ? 1 : 0);
            Graphics.Blit(_webCamTexture, _orientedDisplayTexture, _orientationMaterial);
            Graphics.Blit(_webCamTexture, _orientedWebCamTexture, _orientationMaterial);
            return true;
        }

        private static RenderTexture CreateFrameTexture(string name, int width, int height)
        {
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false };
            texture.Create();
            return texture;
        }

        private static string SelectDeviceName(WebCamDevice[] devices, string preferredDeviceName)
        {
            if (!string.IsNullOrWhiteSpace(preferredDeviceName))
            {
                for (var index = 0; index < devices.Length; index++)
                {
                    if (string.Equals(devices[index].name, preferredDeviceName, StringComparison.Ordinal))
                    {
                        return devices[index].name;
                    }
                }
            }

            return devices[0].name;
        }

        private void OnDisable()
        {
            StopWebCam();
            Status = WebCamFrameSourceStatus.Disabled;
        }

        private void StopWebCam()
        {
            if (_webCamTexture != null)
            {
                if (_webCamTexture.isPlaying)
                {
                    _webCamTexture.Stop();
                }

                Destroy(_webCamTexture);
                _webCamTexture = null;
            }

            ReleaseDisplayTexture();
            ReleaseProcessingTexture();
            if (_orientationMaterial != null)
            {
                Destroy(_orientationMaterial);
                _orientationMaterial = null;
            }

            _hasWebCamFrame = false;
            _newWebCamFrameAvailable = false;
            _lastWebCamFrameTimestamp = 0.0;
            _measuredFramesPerSecond = 0.0f;
        }

        private void ReleaseDisplayTexture()
        {
            if (_orientedDisplayTexture == null)
            {
                return;
            }

            _orientedDisplayTexture.Release();
            Destroy(_orientedDisplayTexture);
            _orientedDisplayTexture = null;
        }

        private void ReleaseProcessingTexture()
        {
            if (_orientedWebCamTexture == null)
            {
                return;
            }

            _orientedWebCamTexture.Release();
            Destroy(_orientedWebCamTexture);
            _orientedWebCamTexture = null;
        }
    }
}
