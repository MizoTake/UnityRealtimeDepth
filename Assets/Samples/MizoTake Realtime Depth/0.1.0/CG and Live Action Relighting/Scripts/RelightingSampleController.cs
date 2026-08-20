using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MizoTake.RealtimeDepth.Samples
{
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class RelightingSampleController : MonoBehaviour
    {
        [SerializeField] private Texture _fallbackPlate;
        [SerializeField] private bool _animateLight = true;
        [SerializeField] private bool _showDebugViews = true;
        private readonly List<Material> _materials = new List<Material>();
        private Camera _camera;
        private Light _sharedPointLight;
        private Renderer _backgroundRenderer;
        private Material _backgroundMaterial;
        private Material _depthDebugMaterial;
        private WebCamTextureFrameSourceBehaviour _frameSource;
        private DepthEstimatorBehaviour _estimator;
        private DepthRelightBehaviour _relight;
        private bool _built;
        private Vector2 _manualPointerViewport = new Vector2(0.5f, 0.65f);

        public Texture FallbackPlate { get => _fallbackPlate; set => _fallbackPlate = value; }
        public Light SharedPointLight => _sharedPointLight;
        public DepthEstimatorBehaviour Estimator => _estimator;
        public DepthRelightBehaviour Relight => _relight;

        private void OnEnable()
        {
            BuildSample();
        }

        private void BuildSample()
        {
            if (_built)
            {
                return;
            }

            if (Shader.Find("Universal Render Pipeline/Lit") == null || Shader.Find("Universal Render Pipeline/Unlit") == null)
            {
                Debug.LogError("CG and Live Action Relighting requires the Universal Render Pipeline. No scene objects were created.");
                enabled = false;
                return;
            }

            _built = true;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.035f, 0.04f, 0.05f, 1.0f);
            _camera = CreateCamera();
            _backgroundRenderer = CreateBackground();
            CreateCgStage();
            CreateProcessing();
            var depthDebugShader = Shader.Find("Hidden/MizoTake/Realtime Depth/Depth Debug");
            if (depthDebugShader != null)
            {
                _depthDebugMaterial = new Material(depthDebugShader) { name = "Depth Debug Grayscale" };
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
            sampleCamera.backgroundColor = new Color(0.008f, 0.009f, 0.012f, 1.0f);
            cameraObject.AddComponent<AudioListener>();
            return sampleCamera;
        }

        private Renderer CreateBackground()
        {
            var background = GameObject.CreatePrimitive(PrimitiveType.Quad);
            background.name = "Relit Live Action Plate";
            background.transform.SetParent(transform, false);
            background.transform.localPosition = new Vector3(0, 0, 4);
            background.transform.localScale = new Vector3(17.78f, 10.0f, 1.0f);
            Destroy(background.GetComponent<Collider>());
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            _backgroundMaterial = new Material(shader) { name = "Runtime Relit Plate Material" };
            _backgroundMaterial.SetTexture("_BaseMap", _fallbackPlate);
            _materials.Add(_backgroundMaterial);
            var renderer = background.GetComponent<Renderer>();
            renderer.sharedMaterial = _backgroundMaterial;
            return renderer;
        }

        private void CreateCgStage()
        {
            var litShader = Shader.Find("Universal Render Pipeline/Lit");
            var matteMaterial = CreateMaterial(litShader, "Matte White CG", new Color(0.72f, 0.76f, 0.82f, 1.0f), 0.0f, 0.18f);
            var glossyMaterial = CreateMaterial(litShader, "Glossy CG", new Color(0.24f, 0.32f, 0.42f, 1.0f), 0.35f, 0.82f);
            CreatePrimitive(PrimitiveType.Sphere, "CG Sphere", new Vector3(-2.4f, -1.7f, 1.0f), new Vector3(1.55f, 1.55f, 1.55f), glossyMaterial);
            CreatePrimitive(PrimitiveType.Capsule, "CG Capsule", new Vector3(0.0f, -1.45f, 1.15f), new Vector3(1.1f, 1.55f, 1.1f), matteMaterial);
            CreatePrimitive(PrimitiveType.Cube, "CG Cube", new Vector3(2.35f, -1.8f, 1.2f), new Vector3(1.5f, 1.5f, 1.5f), matteMaterial).transform.localRotation = Quaternion.Euler(18, 28, 8);

            var lightRig = new GameObject("Shared Single Point Light");
            lightRig.transform.SetParent(transform, false);
            lightRig.transform.localPosition = new Vector3(-2.8f, 1.55f, -0.2f);
            _sharedPointLight = lightRig.AddComponent<Light>();
            _sharedPointLight.type = LightType.Point;
            _sharedPointLight.color = new Color(1.0f, 0.55f, 0.28f, 1.0f);
            _sharedPointLight.intensity = 600.0f;
            _sharedPointLight.range = 10.0f;
            _sharedPointLight.shadows = LightShadows.Soft;

            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Visible Light Marker (not another Light)";
            marker.transform.SetParent(lightRig.transform, false);
            marker.transform.localScale = Vector3.one * 0.28f;
            Destroy(marker.GetComponent<Collider>());
            var markerShader = Shader.Find("Universal Render Pipeline/Unlit");
            var markerMaterial = new Material(markerShader) { name = "Virtual Light Marker" };
            markerMaterial.SetColor("_BaseColor", new Color(3.0f, 0.35f, 0.04f, 1.0f));
            _materials.Add(markerMaterial);
            marker.GetComponent<Renderer>().sharedMaterial = markerMaterial;
        }

        private void CreateProcessing()
        {
            var processing = new GameObject("Realtime Depth Processing - Approximate Preview");
            processing.transform.SetParent(transform, false);
            _frameSource = processing.AddComponent<WebCamTextureFrameSourceBehaviour>();
            _frameSource.FallbackTexture = _fallbackPlate;
            _estimator = processing.AddComponent<DepthEstimatorBehaviour>();
            _estimator.TextureFrameSource = _frameSource;
            _relight = processing.AddComponent<DepthRelightBehaviour>();
            _relight.DepthEstimator = _estimator;
            _relight.LightColor = _sharedPointLight.color;
            _relight.LightIntensity = 1.53f;
            _relight.LightRadius = 0.85f;
            _relight.LightWrap = 0.65f;
            _relight.Ambient = 1.0f;
        }

        private Material CreateMaterial(Shader shader, string materialName, Color color, float metallic, float smoothness)
        {
            var material = new Material(shader) { name = materialName };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            _materials.Add(material);
            return material;
        }

        private GameObject CreatePrimitive(PrimitiveType primitiveType, string objectName, Vector3 position, Vector3 scale, Material material)
        {
            var primitive = GameObject.CreatePrimitive(primitiveType);
            primitive.name = objectName;
            primitive.transform.SetParent(transform, false);
            primitive.transform.localPosition = position;
            primitive.transform.localScale = scale;
            primitive.GetComponent<Renderer>().sharedMaterial = material;
            return primitive;
        }

        private void Update()
        {
            if (!_built || _sharedPointLight == null || _camera == null || _relight == null)
            {
                return;
            }

            if (_animateLight)
            {
                var time = Time.time * 0.62f;
                _sharedPointLight.transform.localPosition = new Vector3(Mathf.Sin(time) * 3.5f, 1.45f + Mathf.Sin(time * 1.7f) * 0.65f, -0.25f);
            }
            else
            {
                var screenPosition = new Vector3(_manualPointerViewport.x * Screen.width, _manualPointerViewport.y * Screen.height, 9.75f);
                var world = _camera.ScreenToWorldPoint(screenPosition);
                _sharedPointLight.transform.position = new Vector3(world.x, world.y, _sharedPointLight.transform.position.z);
            }

            _relight.SetLightFromScene(_camera, _sharedPointLight);
        }

        private void LateUpdate()
        {
            if (_backgroundMaterial == null || _relight == null)
            {
                return;
            }

            var displayTexture = _relight.OutputTexture != null ? _relight.OutputTexture : _fallbackPlate;
            _backgroundMaterial.SetTexture("_BaseMap", displayTexture);
            var height = _camera.orthographicSize * 2.0f;
            _backgroundRenderer.transform.localScale = new Vector3(height * _camera.aspect, height, 1.0f);
        }

        private void OnGUI()
        {
            if (!_animateLight && Event.current.isMouse && Event.current.button == 0 && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag))
            {
                _manualPointerViewport = new Vector2(Mathf.Clamp01(Event.current.mousePosition.x / Screen.width), Mathf.Clamp01(1.0f - Event.current.mousePosition.y / Screen.height));
            }

            var panel = new Rect(18, 18, 390, 158);
            GUI.Box(panel, string.Empty);
            GUI.Label(new Rect(32, 28, 360, 24), "CG + LIVE ACTION / ONE SHARED LIGHT");
            GUI.Label(new Rect(32, 52, 360, 24), "Preview Backend - Approximate, not AI depth");
            GUI.Label(new Rect(32, 76, 360, 24), _frameSource != null ? _frameSource.SourceDescription : "Source is initializing");
            if (GUI.Button(new Rect(32, 108, 112, 32), _animateLight ? "Auto Light: ON" : "Auto Light: OFF"))
            {
                _animateLight = !_animateLight;
            }

            if (GUI.Button(new Rect(152, 108, 112, 32), _relight != null && _relight.RelightingEnabled ? "Relight: ON" : "Relight: OFF"))
            {
                _relight.RelightingEnabled = !_relight.RelightingEnabled;
            }

            if (GUI.Button(new Rect(272, 108, 112, 32), _showDebugViews ? "Debug: ON" : "Debug: OFF"))
            {
                _showDebugViews = !_showDebugViews;
            }

            if (!_showDebugViews || _estimator == null)
            {
                return;
            }

            var tileWidth = Screen.width * 0.16f;
            var tileHeight = tileWidth * 0.5625f;
            var y = Screen.height - tileHeight - 32;
            DrawDebugTile(new Rect(18, y, tileWidth, tileHeight), _estimator.CurrentSourceTexture, "SOURCE", false);
            DrawDebugTile(new Rect(32 + tileWidth, y, tileWidth, tileHeight), _estimator.RawDepthTexture, "RAW DEPTH", true);
            DrawDebugTile(new Rect(46 + tileWidth * 2, y, tileWidth, tileHeight), _estimator.DepthTexture, "STABILIZED DEPTH", true);
            DrawDebugTile(new Rect(60 + tileWidth * 3, y, tileWidth, tileHeight), _estimator.NormalTexture, "ESTIMATED NORMAL", false);
            DrawDebugTile(new Rect(74 + tileWidth * 4, y, tileWidth, tileHeight), _relight.OutputTexture, "RELIT", false);
        }

        private void DrawDebugTile(Rect rect, Texture texture, string label, bool depthTexture)
        {
            GUI.Box(new Rect(rect.x - 2, rect.y - 22, rect.width + 4, rect.height + 24), string.Empty);
            GUI.Label(new Rect(rect.x + 4, rect.y - 21, rect.width - 8, 20), label);
            if (texture != null)
            {
                if (depthTexture && _depthDebugMaterial != null)
                {
                    Graphics.DrawTexture(rect, texture, _depthDebugMaterial);
                }
                else
                {
                    GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, false);
                }
            }
        }

        private void OnDestroy()
        {
            foreach (var material in _materials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }

            _materials.Clear();
        }
    }
}
