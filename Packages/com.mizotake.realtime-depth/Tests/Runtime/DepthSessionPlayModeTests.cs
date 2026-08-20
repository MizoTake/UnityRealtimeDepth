using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace MizoTake.RealtimeDepth.Tests
{
    public sealed class IntermittentTextureFrameSource : MonoBehaviour, ITextureFrameSource, ITextureFrameSourceStatus
    {
        public Texture Texture { get; set; }
        public bool EmitFrame { get; set; }
        public bool HasActiveTexture { get; set; }
        private ulong _frameId;

        bool ITextureFrameSource.TryGetFrame(out TextureFrame frame)
        {
            if (!EmitFrame || Texture == null)
            {
                frame = default;
                return false;
            }

            EmitFrame = false;
            frame = new TextureFrame(Texture, ++_frameId, Time.realtimeSinceStartupAsDouble);
            return true;
        }

        bool ITextureFrameSourceStatus.HasActiveTexture => HasActiveTexture;
    }

    public sealed class DepthSessionPlayModeTests
    {
        [UnityTest]
        public IEnumerator PreviewSessionCreatesGpuOutputsAndFrameMetadata()
        {
            var initialization = DepthRuntime.InitializeAsync();
            while (!initialization.IsCompleted)
            {
                yield return null;
            }

            Assert.That(initialization.IsFaulted, Is.False);
            Assert.That(DepthRuntime.Status, Is.EqualTo(DepthRuntimeStatus.PreviewReady));

            var source = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            var commandBuffer = new CommandBuffer { name = "Realtime Depth Test" };
            var session = DepthRuntime.CreateSession(new DepthSessionOptions { OutputWidth = 16, OutputHeight = 16 });
            var result = session.Enqueue(commandBuffer, source, new DepthFrameInput(7, Time.realtimeSinceStartupAsDouble, new Rect(0, 0, 1, 1)));
            Assert.That(session.TryGetLatestFrame(out _), Is.False);
            Assert.That(session.Stats.CompletedFrames, Is.Zero);
            Graphics.ExecuteCommandBuffer(commandBuffer);
            yield return null;

            var completedFrame = default(DepthFrameInfo);
            for (var frame = 0; frame < 60 && !session.TryGetLatestFrame(out completedFrame); frame++)
            {
                yield return null;
            }

            Assert.That(result, Is.EqualTo(DepthSubmitResult.Submitted));
            Assert.That(session.RawDepthTexture, Is.Not.Null);
            Assert.That(session.DepthTexture, Is.Not.Null);
            Assert.That(session.NormalTexture, Is.Not.Null);
            Assert.That(completedFrame.FrameId, Is.EqualTo(7));
            Assert.That(session.Stats.SubmittedFrames, Is.EqualTo(1));
            var staging = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(session.RawDepthTexture, staging);
            yield return null;
            var previous = RenderTexture.active;
            RenderTexture.active = staging;
            var readable = new Texture2D(16, 16, TextureFormat.RGBAFloat, false, true);
            readable.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = previous;
            var pixels = readable.GetPixels();
            var minimum = float.MaxValue;
            var maximum = float.MinValue;
            for (var index = 0; index < pixels.Length; index++)
            {
                minimum = Mathf.Min(minimum, pixels[index].r);
                maximum = Mathf.Max(maximum, pixels[index].r);
            }

            Assert.That(maximum - minimum, Is.GreaterThan(0.25f));

            session.Dispose();
            commandBuffer.Dispose();
            RenderTexture.ReleaseTemporary(staging);
            Object.Destroy(readable);
            Object.Destroy(source);
            DepthRuntime.Shutdown();
        }

        [UnityTest]
        public IEnumerator EstimatorLatchesLatestTextureBetweenIntermittentFramesAndClearsWhenSourceIsLost()
        {
            var gameObject = new GameObject("Intermittent Frame Source Test");
            var source = gameObject.AddComponent<IntermittentTextureFrameSource>();
            var estimator = gameObject.AddComponent<DepthEstimatorBehaviour>();
            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            source.Texture = texture;
            source.HasActiveTexture = true;
            source.EmitFrame = true;
            estimator.TextureFrameSource = source;

            for (var frame = 0; frame < 10 && estimator.CurrentSourceTexture == null; frame++)
            {
                yield return null;
            }

            Assert.That(estimator.CurrentSourceTexture, Is.SameAs(texture));
            yield return null;
            yield return null;
            Assert.That(estimator.CurrentSourceTexture, Is.SameAs(texture));

            source.HasActiveTexture = false;
            yield return null;
            Assert.That(estimator.CurrentSourceTexture, Is.Null);

            Object.Destroy(gameObject);
            Object.Destroy(texture);
            DepthRuntime.Shutdown();
        }

        [UnityTest]
        public IEnumerator WebCamOrientationShaderPreservesNonUniformSourceColors()
        {
            var shader = Resources.Load<Shader>("MizoTakeWebCamOrientation");
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            material.SetInt("_RotationQuarterTurns", 0);
            material.SetInt("_VerticallyMirrored", 0);
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point };
            source.SetPixels(new[] { Color.red, Color.green, Color.blue, Color.white });
            source.Apply(false, false);
            var output = RenderTexture.GetTemporary(2, 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            output.filterMode = FilterMode.Point;
            Graphics.Blit(source, output, material);
            yield return null;

            var previous = RenderTexture.active;
            RenderTexture.active = output;
            var readable = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, 2, 2), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = previous;
            var pixels = readable.GetPixels32();
            var hasRed = false;
            var hasGreen = false;
            var hasBlue = false;
            var hasWhite = false;
            foreach (var pixel in pixels)
            {
                hasRed |= pixel.r > 200 && pixel.g < 40 && pixel.b < 40;
                hasGreen |= pixel.r < 40 && pixel.g > 200 && pixel.b < 40;
                hasBlue |= pixel.r < 40 && pixel.g < 40 && pixel.b > 200;
                hasWhite |= pixel.r > 200 && pixel.g > 200 && pixel.b > 200;
            }

            Assert.That(hasRed && hasGreen && hasBlue && hasWhite, Is.True, "The orientation pass must sample the source texture instead of the shader default texture.");
            RenderTexture.ReleaseTemporary(output);
            Object.Destroy(source);
            Object.Destroy(material);
            Object.Destroy(readable);
        }

        [UnityTest]
        public IEnumerator WebCamCompositeUsesRelativeDepthAsForegroundOcclusionMask()
        {
            var shader = Resources.Load<Shader>("MizoTakeWebCamComposite");
            Assert.That(shader, Is.Not.Null);
            var red = CreateSolidTexture(Color.red);
            var green = CreateSolidTexture(Color.green);
            var depth = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            depth.SetPixels(new[] { Color.black, Color.white, Color.black, Color.white });
            depth.Apply(false, false);
            var backgroundMaterial = new Material(shader) { renderQueue = 1000 };
            backgroundMaterial.SetTexture("_MainTex", red);
            backgroundMaterial.SetInt("_UseOcclusion", 0);
            var foregroundMaterial = new Material(shader) { renderQueue = 3000 };
            foregroundMaterial.SetTexture("_MainTex", green);
            foregroundMaterial.SetTexture("_DepthMap", depth);
            foregroundMaterial.SetInt("_UseOcclusion", 1);
            foregroundMaterial.SetInt("_NearIsGreater", 0);
            foregroundMaterial.SetFloat("_OcclusionThreshold", 0.5f);
            foregroundMaterial.SetFloat("_OcclusionFeather", 0.01f);
            var background = CreateTestQuad("Test Background", 1.0f, backgroundMaterial);
            var foreground = CreateTestQuad("Test Foreground", 0.0f, foregroundMaterial);
            var cameraObject = new GameObject("WebCam Composite Test Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 0, -10);
            camera.orthographic = true;
            camera.orthographicSize = 1.0f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.blue;
            var output = new RenderTexture(4, 4, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            camera.targetTexture = output;
            camera.Render();
            yield return null;

            var previous = RenderTexture.active;
            RenderTexture.active = output;
            var readable = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = previous;
            var lowDepthPixel = readable.GetPixel(0, 2);
            var highDepthPixel = readable.GetPixel(3, 2);

            Assert.That(lowDepthPixel.g, Is.GreaterThan(lowDepthPixel.r + 0.5f), "Low relative depth should place the WebCam foreground over CG.");
            Assert.That(highDepthPixel.r, Is.GreaterThan(highDepthPixel.g + 0.5f), "High relative depth should leave CG visible for Near: LOW.");
            camera.targetTexture = null;
            output.Release();
            Object.Destroy(output);
            Object.Destroy(readable);
            Object.Destroy(cameraObject);
            Object.Destroy(background);
            Object.Destroy(foreground);
            Object.Destroy(backgroundMaterial);
            Object.Destroy(foregroundMaterial);
            Object.Destroy(red);
            Object.Destroy(green);
            Object.Destroy(depth);
        }

        [UnityTest]
        public IEnumerator OcclusionMaskShaderDilatesNearHighDepthBeforeThresholding()
        {
            var shader = Resources.Load<Shader>("MizoTakeDepthOcclusionMask");
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            material.SetFloat("_Threshold", 0.5f);
            material.SetFloat("_Feather", 0.01f);
            material.SetInt("_NearIsGreater", 1);
            material.SetInt("_DilationPixels", 1);
            var source = new Texture2D(5, 5, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var depth = new Color[25];
            for (var index = 0; index < depth.Length; index++)
            {
                depth[index] = Color.black;
            }

            depth[2 + 2 * 5] = Color.white;
            source.SetPixels(depth);
            source.Apply(false, false);
            var output = new RenderTexture(5, 5, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Graphics.Blit(source, output, material);
            yield return null;

            var previous = RenderTexture.active;
            RenderTexture.active = output;
            var readable = new Texture2D(5, 5, TextureFormat.RGBA32, false, true);
            readable.ReadPixels(new Rect(0, 0, 5, 5), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = previous;

            Assert.That(readable.GetPixel(2, 2).r, Is.GreaterThan(0.9f));
            Assert.That(readable.GetPixel(3, 2).r, Is.GreaterThan(0.9f), "A one-pixel mask gap next to foreground should be filled.");
            Assert.That(readable.GetPixel(0, 0).r, Is.LessThan(0.1f), "Dilation must not turn the whole frame into foreground.");
            output.Release();
            Object.Destroy(output);
            Object.Destroy(readable);
            Object.Destroy(source);
            Object.Destroy(material);
        }

        [UnityTest]
        public IEnumerator DepthAwareLightSphereUsesPerPixelRealAndVirtualDepth()
        {
            var shader = Resources.Load<Shader>("MizoTakeDepthAwareLightInjection");
            Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            var source = new Texture2D(4, 2, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            var depth = new Texture2D(4, 2, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            var sourcePixels = new Color[8];
            var depthPixels = new Color[8];
            for (var y = 0; y < 2; y++)
            {
                for (var x = 0; x < 4; x++)
                {
                    sourcePixels[x + y * 4] = Color.black;
                    depthPixels[x + y * 4] = x < 2 ? Color.white : Color.black;
                }
            }

            source.SetPixels(sourcePixels);
            source.Apply(false, false);
            depth.SetPixels(depthPixels);
            depth.Apply(false, false);
            material.SetTexture("_DepthTex", depth);
            material.SetVector("_LightViewportDepth", new Vector4(0.5f, 0.5f, 0.5f, 1.0f));
            material.SetColor("_LightColor", Color.white);
            material.SetFloat("_LightIntensity", 0.0f);
            material.SetFloat("_LightRadius", 1.0f);
            material.SetFloat("_LightDepthRadius", 0.0f);
            material.SetFloat("_OcclusionBias", 0.01f);
            material.SetFloat("_OcclusionSoftness", 0.001f);
            material.SetFloat("_DepthGeometryScale", 1.0f);
            material.SetFloat("_Aspect", 1.0f);
            material.SetInt("_RaySteps", 1);
            material.SetInt("_DebugMode", 0);
            var output = new RenderTexture(4, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
            Graphics.Blit(source, output, material);
            yield return null;

            var previous = RenderTexture.active;
            RenderTexture.active = output;
            var readable = new Texture2D(4, 2, TextureFormat.RGBAFloat, false, true);
            readable.ReadPixels(new Rect(0, 0, 4, 2), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = previous;
            var realForegroundPixel = readable.GetPixel(0, 0);
            var virtualForegroundPixel = readable.GetPixel(3, 0);

            Assert.That(realForegroundPixel.maxColorComponent, Is.LessThan(0.1f), "Real depth nearer than the virtual sphere must occlude the sphere.");
            Assert.That(virtualForegroundPixel.maxColorComponent, Is.GreaterThan(1.0f), "The virtual sphere must remain visible where real depth is behind it.");
            output.Release();
            Object.Destroy(output);
            Object.Destroy(readable);
            Object.Destroy(source);
            Object.Destroy(depth);
            Object.Destroy(material);
        }

        private static Texture2D CreateSolidTexture(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point };
            texture.SetPixel(0, 0, color);
            texture.Apply(false, false);
            return texture;
        }

        private static GameObject CreateTestQuad(string name, float z, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.position = new Vector3(0, 0, z);
            quad.transform.localScale = Vector3.one * 2.0f;
            quad.GetComponent<Renderer>().sharedMaterial = material;
            Object.Destroy(quad.GetComponent<Collider>());
            return quad;
        }
    }
}
