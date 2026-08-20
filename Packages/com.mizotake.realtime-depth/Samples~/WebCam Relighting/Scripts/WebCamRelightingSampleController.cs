using System.Collections.Generic;
using UnityEngine;

namespace MizoTake.RealtimeDepth.Samples.WebCam
{
    [DefaultExecutionOrder(-400)]
    [DisallowMultipleComponent]
    public sealed class WebCamRelightingSampleController : MonoBehaviour
    {
        [SerializeField] private bool _animateLight = true;
        [SerializeField] private bool _showDebugViews = true;
        private readonly List<Material> _materials = new List<Material>();
        private Camera _camera;
        private Renderer _backgroundRenderer;
        private Material _backgroundMaterial;
        private Material _depthDebugMaterial;
        private WebCamTextureFrameSourceBehaviour _frameSource;
        private DepthAwareLightInjectionBehaviour _lightInjection;
        private bool _built;
        private bool _showRawWebCam;
        private string _sourceDescription = "WebCam source is initializing";
        private double _nextSourceDescriptionUpdate;
        private float _unityFrameRate;
        private int _renderedFrames;
        private double _frameRateWindowStart;
        private int _previousTargetFrameRate;
        private bool _overrodeTargetFrameRate;
        private Vector2 _manualPointerViewport = new Vector2(0.58f, 0.52f);

        public WebCamTextureFrameSourceBehaviour FrameSource => _frameSource;
        public DepthAwareLightInjectionBehaviour LightInjection => _lightInjection;
        public Renderer BackgroundRenderer => _backgroundRenderer;

        public void UseFrameSource(MonoBehaviour frameSourceBehaviour)
        {
            if (_lightInjection == null)
            {
                throw new System.InvalidOperationException("The sample must be built before changing its frame source.");
            }

            _lightInjection.FrameSourceBehaviour = frameSourceBehaviour;
        }

        private void OnEnable()
        {
            BuildSample();
            ApplyFrameRateCap();
            _frameRateWindowStart = Time.realtimeSinceStartupAsDouble;
        }

        private void BuildSample()
        {
            if (_built)
            {
                return;
            }

            var compositeShader = Shader.Find("Hidden/MizoTake/Realtime Depth/WebCam Composite");
            var debugShader = Shader.Find("Hidden/MizoTake/Realtime Depth/WebCam Sample Depth Debug");
            if (compositeShader == null)
            {
                Debug.LogError("WebCam Relighting could not find its display shader.");
                enabled = false;
                return;
            }

            _built = true;
            _camera = CreateCamera();
            _backgroundRenderer = CreateBackground(compositeShader);
            CreateProcessing();
            if (debugShader != null)
            {
                _depthDebugMaterial = new Material(debugShader) { name = "WebCam Depth Debug" };
                _materials.Add(_depthDebugMaterial);
            }
        }

        private Camera CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.localPosition = new Vector3(0, 0, -10);
            cameraObject.tag = "MainCamera";
            var sampleCamera = cameraObject.AddComponent<Camera>();
            sampleCamera.orthographic = true;
            sampleCamera.orthographicSize = 5.0f;
            sampleCamera.clearFlags = CameraClearFlags.SolidColor;
            sampleCamera.backgroundColor = Color.black;
            cameraObject.AddComponent<AudioListener>();
            return sampleCamera;
        }

        private Renderer CreateBackground(Shader shader)
        {
            var background = GameObject.CreatePrimitive(PrimitiveType.Quad);
            background.name = "Synchronized Full Resolution WebCam Output";
            background.transform.SetParent(transform, false);
            background.transform.localPosition = Vector3.zero;
            Destroy(background.GetComponent<Collider>());
            _backgroundMaterial = new Material(shader) { name = "Depth Aware WebCam Display", renderQueue = 1000 };
            _backgroundMaterial.SetTexture("_MainTex", Texture2D.blackTexture);
            _backgroundMaterial.SetInt("_UseOcclusion", 0);
            _backgroundMaterial.SetInt("_RotationQuarterTurns", 0);
            _backgroundMaterial.SetInt("_VerticallyMirrored", 0);
            _materials.Add(_backgroundMaterial);
            var renderer = background.GetComponent<Renderer>();
            renderer.sharedMaterial = _backgroundMaterial;
            renderer.enabled = false;
            return renderer;
        }

        private void CreateProcessing()
        {
            var processing = new GameObject("WebCam Depth Anything V2 Processing");
            processing.transform.SetParent(transform, false);
            _frameSource = processing.AddComponent<WebCamTextureFrameSourceBehaviour>();
            _frameSource.FallbackTexture = null;
            _frameSource.ConfigureCapture(640, 480, 30);
            _frameSource.ConfigureProcessingResolution(448, 252);
            _lightInjection = processing.AddComponent<DepthAwareLightInjectionBehaviour>();
            _lightInjection.FrameSource = _frameSource;
            _lightInjection.LightViewportPosition = _manualPointerViewport;
        }

        private void Update()
        {
            if (!_built || _lightInjection == null)
            {
                return;
            }

            if (_animateLight)
            {
                var time = Time.time * 0.65f;
                _lightInjection.LightViewportPosition = new Vector2(0.5f + Mathf.Sin(time) * 0.28f, 0.52f + Mathf.Sin(time * 1.43f) * 0.22f);
            }
            else
            {
                _lightInjection.LightViewportPosition = _manualPointerViewport;
            }

            if (Time.realtimeSinceStartupAsDouble >= _nextSourceDescriptionUpdate)
            {
                _sourceDescription = _lightInjection.SourceDescription;
                _nextSourceDescriptionUpdate = Time.realtimeSinceStartupAsDouble + 0.5;
            }

            _renderedFrames++;
            var elapsed = Time.realtimeSinceStartupAsDouble - _frameRateWindowStart;
            if (elapsed >= 0.5)
            {
                _unityFrameRate = (float)(_renderedFrames / elapsed);
                _renderedFrames = 0;
                _frameRateWindowStart = Time.realtimeSinceStartupAsDouble;
            }
        }

        private void LateUpdate()
        {
            if (_backgroundMaterial == null || _backgroundRenderer == null || _camera == null || _lightInjection == null)
            {
                return;
            }

            var displayTexture = _showRawWebCam ? _lightInjection.RawWebCamTexture : _lightInjection.DisplayTexture;
            _backgroundRenderer.enabled = displayTexture != null;
            if (displayTexture == null)
            {
                return;
            }

            _backgroundMaterial.SetTexture("_MainTex", displayTexture);
            var viewHeight = _camera.orthographicSize * 2.0f;
            var viewWidth = viewHeight * _camera.aspect;
            var sourceAspect = (float)displayTexture.width / displayTexture.height;
            var fittedWidth = Mathf.Min(viewWidth, viewHeight * sourceAspect);
            var fittedHeight = fittedWidth / sourceAspect;
            _backgroundRenderer.transform.localScale = new Vector3(fittedWidth, fittedHeight, 1.0f);
        }

        private void OnGUI()
        {
            if (!_animateLight && Event.current.isMouse && Event.current.button == 0 && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag))
            {
                _manualPointerViewport = new Vector2(Mathf.Clamp01(Event.current.mousePosition.x / Screen.width), Mathf.Clamp01(1.0f - Event.current.mousePosition.y / Screen.height));
            }

            GUI.Box(new Rect(18, 18, 520, 250), string.Empty);
            GUI.Label(new Rect(32, 28, 490, 24), "DEPTH ANYTHING V2 / DEPTH-AWARE LIGHT INJECTION");
            GUI.Label(new Rect(32, 52, 490, 40), _sourceDescription);
            var synchronizedFrameId = _lightInjection != null ? _lightInjection.LatestFrame.FrameId : 0;
            var scheduleMilliseconds = _lightInjection != null ? _lightInjection.LastScheduleCpuMilliseconds : 0.0;
            GUI.Label(new Rect(32, 94, 490, 24), $"Unity {_unityFrameRate:0.0} fps / paired frame {synchronizedFrameId} / schedule CPU {scheduleMilliseconds:0.00} ms");
            if (_lightInjection != null && !_lightInjection.IsReady && !string.IsNullOrEmpty(_lightInjection.FailureReason))
            {
                GUI.Label(new Rect(32, 118, 490, 40), $"Model error: {_lightInjection.FailureReason}");
            }

            if (GUI.Button(new Rect(32, 150, 118, 34), _animateLight ? "Auto Light: ON" : "Auto Light: OFF"))
            {
                _animateLight = !_animateLight;
            }

            if (GUI.Button(new Rect(158, 150, 118, 34), _showRawWebCam ? "View: RAW" : "View: RELIT"))
            {
                _showRawWebCam = !_showRawWebCam;
            }

            if (GUI.Button(new Rect(284, 150, 104, 34), $"Debug: {(_lightInjection != null ? _lightInjection.DebugMode : 0)}"))
            {
                _lightInjection.DebugMode = (_lightInjection.DebugMode + 1) % 4;
            }

            if (GUI.Button(new Rect(396, 150, 126, 34), "Restart Source"))
            {
                if (_lightInjection.FrameSourceBehaviour is WebCamTextureFrameSourceBehaviour webCamSource)
                {
                    webCamSource.Restart();
                }
                else if (_lightInjection.FrameSourceBehaviour is VideoTextureFrameSourceBehaviour videoSource)
                {
                    videoSource.Restart();
                }
            }

            if (_lightInjection != null)
            {
                GUI.Label(new Rect(32, 194, 120, 24), $"Light depth {_lightInjection.LightRelativeDepth:0.00}");
                _lightInjection.LightRelativeDepth = GUI.HorizontalSlider(new Rect(154, 202, 160, 18), _lightInjection.LightRelativeDepth, 0.05f, 0.95f);
                GUI.Label(new Rect(324, 194, 112, 24), $"Intensity {_lightInjection.LightIntensity:0.00}");
                _lightInjection.LightIntensity = GUI.HorizontalSlider(new Rect(424, 202, 98, 18), _lightInjection.LightIntensity, 0.0f, 3.0f);
            }

            GUI.Label(new Rect(32, 228, 490, 24), _animateLight ? "Move your hand in front of the white/orange light sphere." : "Drag anywhere to move the light sphere; move your hand in front of it.");
            if (!_showDebugViews || _lightInjection == null)
            {
                return;
            }

            var tileWidth = Screen.width * 0.19f;
            var tileHeight = tileWidth * 0.5625f;
            var y = Screen.height - tileHeight - 32;
            DrawDebugTile(new Rect(18, y, tileWidth, tileHeight), _lightInjection.RawWebCamTexture, "RAW FULL-RES INPUT", false);
            DrawDebugTile(new Rect(32 + tileWidth, y, tileWidth, tileHeight), _lightInjection.ModelInputTexture, "ASPECT-FIT MODEL INPUT", false);
            DrawDebugTile(new Rect(46 + tileWidth * 2, y, tileWidth, tileHeight), _lightInjection.RelativeDepthTexture, "AI RELATIVE DEPTH", true);
            DrawDebugTile(new Rect(60 + tileWidth * 3, y, tileWidth, tileHeight), _lightInjection.OutputTexture, "PAIRED RELIT OUTPUT", false);
        }

        private void DrawDebugTile(Rect rect, Texture texture, string label, bool depthTexture)
        {
            GUI.Box(new Rect(rect.x - 2, rect.y - 22, rect.width + 4, rect.height + 24), string.Empty);
            GUI.Label(new Rect(rect.x + 4, rect.y - 21, rect.width - 8, 20), label);
            if (texture == null)
            {
                return;
            }

            if (depthTexture && _depthDebugMaterial != null)
            {
                Graphics.DrawTexture(rect, texture, _depthDebugMaterial);
            }
            else
            {
                GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, false);
            }
        }

        private void OnDestroy()
        {
            RestoreFrameRateCap();
            foreach (var material in _materials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }

            _materials.Clear();
        }

        private void OnDisable()
        {
            RestoreFrameRateCap();
        }

        private void ApplyFrameRateCap()
        {
            if (!Application.isPlaying || QualitySettings.vSyncCount != 0 || Application.targetFrameRate >= 0 && Application.targetFrameRate <= 60)
            {
                return;
            }

            _previousTargetFrameRate = Application.targetFrameRate;
            Application.targetFrameRate = 60;
            _overrodeTargetFrameRate = true;
        }

        private void RestoreFrameRateCap()
        {
            if (!_overrodeTargetFrameRate)
            {
                return;
            }

            if (Application.targetFrameRate == 60)
            {
                Application.targetFrameRate = _previousTargetFrameRate;
            }

            _overrodeTargetFrameRate = false;
        }
    }
}
