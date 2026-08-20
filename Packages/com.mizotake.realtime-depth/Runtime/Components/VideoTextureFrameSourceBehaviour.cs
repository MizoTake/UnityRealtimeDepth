using System;
using UnityEngine;
using UnityEngine.Video;

namespace MizoTake.RealtimeDepth
{
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoPlayer))]
    public sealed class VideoTextureFrameSourceBehaviour : MonoBehaviour, ITextureFrameSourceTextures
    {
        [SerializeField] private VideoClip _videoClip;
        [SerializeField] private string _url;
        [SerializeField] private bool _playOnEnable = true;
        [SerializeField] private bool _loop = true;
        [SerializeField, Min(16)] private int _processingMaximumWidth = 448;
        [SerializeField, Min(16)] private int _processingMaximumHeight = 252;
        private VideoPlayer _videoPlayer;
        private RenderTexture _displayTexture;
        private RenderTexture _processingTexture;
        private long _lastVideoFrame = -1;
        private ulong _frameId;
        private bool _newFrameAvailable;
        private double _lastFrameTimestamp;
        private float _measuredFramesPerSecond;

        public Texture DisplayTexture => _displayTexture;
        public Texture ProcessingTexture => _processingTexture;
        public string SourceDescription => _videoPlayer != null && _videoPlayer.isPlaying && _displayTexture != null ? $"Video: {SourceName} (display {_displayTexture.width}x{_displayTexture.height} at {_measuredFramesPerSecond:0.0} fps, processing {_processingTexture.width}x{_processingTexture.height})" : _videoPlayer != null && _videoPlayer.isPrepared ? $"Video paused: {SourceName}" : string.IsNullOrWhiteSpace(SourceName) ? "Video source is not configured" : $"Preparing video: {SourceName}";
        public bool HasActiveTexture => _processingTexture != null;
        public bool IsPlaying => _videoPlayer != null && _videoPlayer.isPlaying;
        public float MeasuredFramesPerSecond => _measuredFramesPerSecond;
        public ulong LatestFrameId => _frameId;
        public string Url => _url;
        private string SourceName => _videoClip != null ? _videoClip.name : string.IsNullOrWhiteSpace(_url) ? string.Empty : System.IO.Path.GetFileName(_url);

        private void OnEnable()
        {
            InitializePlayer();
        }

        private void Update()
        {
            if (_videoPlayer == null || _videoPlayer.texture == null || _videoPlayer.frame < 0 || _videoPlayer.frame == _lastVideoFrame)
            {
                return;
            }

            CopyVideoFrame(_videoPlayer.texture);
            var timestamp = Time.realtimeSinceStartupAsDouble;
            if (_lastFrameTimestamp > 0.0)
            {
                var instantaneousFramesPerSecond = (float)(1.0 / Math.Max(0.0001, timestamp - _lastFrameTimestamp));
                _measuredFramesPerSecond = _measuredFramesPerSecond <= 0.0f ? instantaneousFramesPerSecond : Mathf.Lerp(_measuredFramesPerSecond, instantaneousFramesPerSecond, 0.12f);
            }

            _lastVideoFrame = _videoPlayer.frame;
            _lastFrameTimestamp = timestamp;
            _frameId++;
            _newFrameAvailable = true;
        }

        bool ITextureFrameSource.TryGetFrame(out TextureFrame frame)
        {
            if (!_newFrameAvailable || _processingTexture == null)
            {
                frame = default;
                return false;
            }

            _newFrameAvailable = false;
            frame = new TextureFrame(_processingTexture, _frameId, _lastFrameTimestamp, TextureColorEncoding.ProjectDefault);
            return true;
        }

        bool ITextureFrameSourceStatus.HasActiveTexture => HasActiveTexture;

        public void ConfigureUrl(string url, bool playOnEnable = true)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("A video URL or absolute file path is required.", nameof(url));
            }

            _videoClip = null;
            _url = url;
            _playOnEnable = playOnEnable;
            if (isActiveAndEnabled)
            {
                Restart();
            }
        }

        public void ConfigureClip(VideoClip videoClip, bool playOnEnable = true)
        {
            _videoClip = videoClip != null ? videoClip : throw new ArgumentNullException(nameof(videoClip));
            _url = string.Empty;
            _playOnEnable = playOnEnable;
            if (isActiveAndEnabled)
            {
                Restart();
            }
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

            _processingMaximumWidth = maximumWidth;
            _processingMaximumHeight = maximumHeight;
            ReleaseTexture(ref _processingTexture);
        }

        public void Play()
        {
            if (_videoPlayer != null && _videoPlayer.isPrepared)
            {
                _videoPlayer.Play();
            }
        }

        public void Restart()
        {
            ReleaseFrameTextures();
            InitializePlayer();
        }

        private void InitializePlayer()
        {
            if (_videoPlayer == null)
            {
                _videoPlayer = GetComponent<VideoPlayer>();
            }

            _videoPlayer.Stop();
            _videoPlayer.renderMode = VideoRenderMode.APIOnly;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            _videoPlayer.isLooping = _loop;
            _videoPlayer.skipOnDrop = true;
            _videoPlayer.waitForFirstFrame = true;
            _videoPlayer.prepareCompleted -= OnPrepared;
            _videoPlayer.prepareCompleted += OnPrepared;
            if (_videoClip != null)
            {
                _videoPlayer.source = VideoSource.VideoClip;
                _videoPlayer.clip = _videoClip;
            }
            else if (!string.IsNullOrWhiteSpace(_url))
            {
                _videoPlayer.source = VideoSource.Url;
                _videoPlayer.url = _url;
            }
            else
            {
                return;
            }

            _lastVideoFrame = -1;
            _frameId = 0;
            _lastFrameTimestamp = 0.0;
            _measuredFramesPerSecond = 0.0f;
            _newFrameAvailable = false;
            _videoPlayer.Prepare();
        }

        private void OnPrepared(VideoPlayer player)
        {
            if (_playOnEnable)
            {
                player.Play();
            }
        }

        private void CopyVideoFrame(Texture source)
        {
            if (_displayTexture == null || _displayTexture.width != source.width || _displayTexture.height != source.height)
            {
                ReleaseTexture(ref _displayTexture);
                _displayTexture = CreateFrameTexture("Video Full Resolution Frame", source.width, source.height);
            }

            var processingSize = WebCamTextureFrameSourceBehaviour.CalculateProcessingSize(source.width, source.height, _processingMaximumWidth, _processingMaximumHeight);
            if (_processingTexture == null || _processingTexture.width != processingSize.x || _processingTexture.height != processingSize.y)
            {
                ReleaseTexture(ref _processingTexture);
                _processingTexture = CreateFrameTexture("Video Processing Frame", processingSize.x, processingSize.y);
            }

            Graphics.Blit(source, _displayTexture);
            Graphics.Blit(_displayTexture, _processingTexture);
        }

        private static RenderTexture CreateFrameTexture(string name, int width, int height)
        {
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false };
            texture.Create();
            return texture;
        }

        private void OnDisable()
        {
            if (_videoPlayer != null)
            {
                _videoPlayer.prepareCompleted -= OnPrepared;
                _videoPlayer.Stop();
            }

            ReleaseFrameTextures();
        }

        private void ReleaseFrameTextures()
        {
            ReleaseTexture(ref _displayTexture);
            ReleaseTexture(ref _processingTexture);
            _lastVideoFrame = -1;
            _newFrameAvailable = false;
        }

        private static void ReleaseTexture(ref RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            texture.Release();
            Destroy(texture);
            texture = null;
        }
    }
}
