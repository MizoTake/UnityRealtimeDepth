using UnityEngine;

namespace MizoTake.RealtimeDepth
{
    [DefaultExecutionOrder(150)]
    [DisallowMultipleComponent]
    public sealed class DepthOcclusionMaskBehaviour : MonoBehaviour
    {
        [SerializeField] private DepthEstimatorBehaviour _depthEstimator;
        [SerializeField, Range(0.0f, 1.0f)] private float _threshold = 0.36f;
        [SerializeField, Range(0.001f, 0.25f)] private float _feather = 0.02f;
        [SerializeField] private bool _nearIsGreater = true;
        [SerializeField, Range(0, 2)] private int _dilationPixels = 2;
        private Material _material;
        private RenderTexture _outputTexture;
        private ulong _lastProcessedFrameId;
        private bool _settingsDirty = true;

        public DepthEstimatorBehaviour DepthEstimator { get => _depthEstimator; set { if (_depthEstimator == value) { return; } _depthEstimator = value; _settingsDirty = true; } }
        public float Threshold { get => _threshold; set { var clamped = Mathf.Clamp01(value); if (Mathf.Approximately(_threshold, clamped)) { return; } _threshold = clamped; _settingsDirty = true; } }
        public float Feather { get => _feather; set { var clamped = Mathf.Clamp(value, 0.001f, 0.25f); if (Mathf.Approximately(_feather, clamped)) { return; } _feather = clamped; _settingsDirty = true; } }
        public bool NearIsGreater { get => _nearIsGreater; set { if (_nearIsGreater == value) { return; } _nearIsGreater = value; _settingsDirty = true; } }
        public int DilationPixels { get => _dilationPixels; set { var clamped = Mathf.Clamp(value, 0, 2); if (_dilationPixels == clamped) { return; } _dilationPixels = clamped; _settingsDirty = true; } }
        public RenderTexture OutputTexture => _outputTexture;
        public ulong LastProcessedFrameId => _lastProcessedFrameId;

        private void LateUpdate()
        {
            var depthTexture = _depthEstimator != null ? _depthEstimator.DepthTexture : null;
            if (depthTexture == null)
            {
                return;
            }

            var latestFrame = _depthEstimator.LatestFrame;
            if (latestFrame.FrameId == 0 || latestFrame.FrameId == _lastProcessedFrameId && !_settingsDirty)
            {
                return;
            }

            if (!EnsureMaterial())
            {
                return;
            }

            EnsureOutput(depthTexture.width, depthTexture.height);
            _material.SetFloat("_Threshold", _threshold);
            _material.SetFloat("_Feather", _feather);
            _material.SetInt("_NearIsGreater", _nearIsGreater ? 1 : 0);
            _material.SetInt("_DilationPixels", _dilationPixels);
            Graphics.Blit(depthTexture, _outputTexture, _material);
            _lastProcessedFrameId = latestFrame.FrameId;
            _settingsDirty = false;
        }

        private bool EnsureMaterial()
        {
            if (_material != null)
            {
                return true;
            }

            var shader = Resources.Load<Shader>("MizoTakeDepthOcclusionMask");
            if (shader == null)
            {
                Debug.LogError("Realtime Depth occlusion mask shader could not be loaded.");
                return false;
            }

            _material = new Material(shader) { name = "Depth Foreground Mask" };
            return true;
        }

        private void EnsureOutput(int width, int height)
        {
            if (_outputTexture != null && _outputTexture.width == width && _outputTexture.height == height)
            {
                return;
            }

            ReleaseOutput();
            _outputTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "Depth Foreground Mask", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false };
            _outputTexture.Create();
        }

        private void OnDisable()
        {
            if (_material != null)
            {
                DestroyUnityObject(_material);
                _material = null;
            }

            ReleaseOutput();
            _lastProcessedFrameId = 0;
            _settingsDirty = true;
        }

        private void ReleaseOutput()
        {
            if (_outputTexture == null)
            {
                return;
            }

            _outputTexture.Release();
            DestroyUnityObject(_outputTexture);
            _outputTexture = null;
        }

        private static void DestroyUnityObject(Object target)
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
