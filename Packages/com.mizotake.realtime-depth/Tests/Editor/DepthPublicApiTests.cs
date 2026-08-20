using System;
using System.IO;
using NUnit.Framework;
using UnityEditor.PackageManager;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Rendering;

namespace MizoTake.RealtimeDepth.Tests
{
    public sealed class DepthPublicApiTests
    {
        [Test]
        public void FrameInputPreservesSynchronizationMetadata()
        {
            var uv = new Rect(0.1f, 0.2f, 0.7f, 0.6f);
            var input = new DepthFrameInput(42, 12.5, uv);

            Assert.That(input.FrameId, Is.EqualTo(42));
            Assert.That(input.TimestampSeconds, Is.EqualTo(12.5));
            Assert.That(input.SourceUv, Is.EqualTo(uv));
            Assert.That(input.HasCameraIntrinsics, Is.False);
        }

        [Test]
        public void SessionOptionsUseLiveSafeDefaults()
        {
            var options = new DepthSessionOptions();

            Assert.That(options.ModelId, Is.EqualTo("preview.approximate.relative"));
            Assert.That(options.ScheduleMode, Is.EqualTo(DepthScheduleMode.LatestFrameWins));
            Assert.That(options.TargetInferenceRate, Is.EqualTo(59.94f).Within(0.0001f));
            Assert.That(options.Backend, Is.EqualTo(DepthBackendKind.ApproximatePreview));
            Assert.That(options.Temporal.NormalStrength, Is.EqualTo(0.25f).Within(0.0001f));
        }

        [Test]
        public void FixedRateSchedulerDropsFramesArrivingBeforeInterval()
        {
            var scheduler = new DepthFrameScheduler(DepthScheduleMode.FixedRate, 30.0f);

            Assert.That(scheduler.ShouldSubmit(1.0), Is.True);
            Assert.That(scheduler.ShouldSubmit(1.02), Is.False);
            Assert.That(scheduler.ShouldSubmit(1.034), Is.True);
            Assert.That(scheduler.DroppedFrames, Is.EqualTo(1));
        }

        [Test]
        public void SchedulerResetAllowsImmediateSubmission()
        {
            var scheduler = new DepthFrameScheduler(DepthScheduleMode.FixedRate, 1.0f);
            Assert.That(scheduler.ShouldSubmit(10.0), Is.True);
            Assert.That(scheduler.ShouldSubmit(10.1), Is.False);

            scheduler.Reset();

            Assert.That(scheduler.ShouldSubmit(10.1), Is.True);
            Assert.That(scheduler.DroppedFrames, Is.Zero);
        }

        [Test]
        public void TensorRtBackendCannotBeMistakenForInstalledBackend()
        {
            DepthRuntime.InitializeAsync().GetAwaiter().GetResult();

            Assert.That(DepthRuntime.Status, Is.EqualTo(DepthRuntimeStatus.PreviewReady));
            Assert.That(DepthRuntime.IsProductionReady, Is.False);
            Assert.That(DepthRuntime.ActiveBackendName, Does.Contain("not AI depth"));
            Assert.Throws<NotSupportedException>(() => DepthRuntime.CreateSession(new DepthSessionOptions { Backend = DepthBackendKind.TensorRt }));
            DepthRuntime.Shutdown();
        }

        [Test]
        public void SessionSnapshotsMutableOptionsAtCreation()
        {
            DepthRuntime.InitializeAsync().GetAwaiter().GetResult();
            var options = new DepthSessionOptions();
            var session = DepthRuntime.CreateSession(options);

            options.Backend = DepthBackendKind.TensorRt;
            options.ScheduleMode = DepthScheduleMode.FixedRate;

            Assert.That(session.Backend, Is.EqualTo(DepthBackendKind.ApproximatePreview));
            session.Dispose();
            DepthRuntime.Shutdown();
        }

        [Test]
        public void ShutdownInvalidatesExistingSessions()
        {
            DepthRuntime.InitializeAsync().GetAwaiter().GetResult();
            var session = DepthRuntime.CreateSession(new DepthSessionOptions());
            var commandBuffer = new CommandBuffer();
            var source = new Texture2D(2, 2);

            DepthRuntime.Shutdown();
            var result = session.Enqueue(commandBuffer, source, new DepthFrameInput(1, 0.0, new Rect(0, 0, 1, 1)));

            Assert.That(result, Is.EqualTo(DepthSubmitResult.BackendUnavailable));
            Assert.That(session.State, Is.EqualTo(DepthSessionState.Faulted));
            session.Dispose();
            commandBuffer.Dispose();
            UnityEngine.Object.DestroyImmediate(source);
        }

        [Test]
        public void SceneLightBindingSynchronizesIntensityRangeAndEnabledState()
        {
            var cameraObject = new GameObject("Test Camera");
            var lightObject = new GameObject("Test Light");
            var relightObject = new GameObject("Test Relight");
            var camera = cameraObject.AddComponent<Camera>();
            var light = lightObject.AddComponent<Light>();
            var relight = relightObject.AddComponent<DepthRelightBehaviour>();
            light.intensity = 1000.0f;
            light.range = 10.0f;
            light.enabled = false;

            relight.SetLightFromScene(camera, light);

            Assert.That(relight.LightIntensity, Is.EqualTo(2.55f).Within(0.001f));
            Assert.That(relight.LightRadius, Is.EqualTo(0.85f).Within(0.001f));
            Assert.That(relight.SceneLightEnabled, Is.False);
            UnityEngine.Object.DestroyImmediate(cameraObject);
            UnityEngine.Object.DestroyImmediate(lightObject);
            UnityEngine.Object.DestroyImmediate(relightObject);
        }

        [Test]
        public void RuntimeAndManifestContainNoDeckLinkDependency()
        {
            var packageInfo = PackageInfo.FindForAssembly(typeof(DepthRuntime).Assembly);
            Assert.That(packageInfo, Is.Not.Null);
            foreach (var file in Directory.EnumerateFiles(packageInfo.resolvedPath, "*", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}Samples~{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}Tests{Path.DirectorySeparatorChar}"))
                {
                    continue;
                }

                var extension = Path.GetExtension(file);
                if (extension != ".json" && extension != ".asmdef" && extension != ".cs")
                {
                    continue;
                }

                Assert.That(File.ReadAllText(file), Does.Not.Contain("DeckLink"), $"Unexpected DeckLink dependency in {file}");
            }
        }

        [Test]
        public void PackageContainsDedicatedWebCamRelightingSample()
        {
            var packageInfo = PackageInfo.FindForAssembly(typeof(DepthRuntime).Assembly);
            Assert.That(packageInfo, Is.Not.Null);
            var manifest = File.ReadAllText(Path.Combine(packageInfo.resolvedPath, "package.json"));
            var samplePath = Path.Combine(packageInfo.resolvedPath, "Samples~", "WebCam Relighting");

            Assert.That(manifest, Does.Contain("\"displayName\": \"WebCam Relighting\""));
            Assert.That(manifest, Does.Contain("\"path\": \"Samples~/WebCam Relighting\""));
            Assert.That(File.Exists(Path.Combine(samplePath, "README.md")), Is.True);
            Assert.That(File.Exists(Path.Combine(samplePath, "Scenes", "WebCamRelighting.unity")), Is.True);
            Assert.That(File.Exists(Path.Combine(samplePath, "Scripts", "WebCamRelightingSampleController.cs")), Is.True);
        }

        [TestCase(1280, 720, 480, 270, 480, 270)]
        [TestCase(1920, 1080, 480, 270, 480, 270)]
        [TestCase(720, 1280, 480, 270, 152, 270)]
        [TestCase(320, 240, 480, 270, 320, 240)]
        public void WebCamProcessingSizeFitsBoundsWithoutUpscaling(int sourceWidth, int sourceHeight, int maximumWidth, int maximumHeight, int expectedWidth, int expectedHeight)
        {
            var size = WebCamTextureFrameSourceBehaviour.CalculateProcessingSize(sourceWidth, sourceHeight, maximumWidth, maximumHeight);

            Assert.That(size, Is.EqualTo(new Vector2Int(expectedWidth, expectedHeight)));
        }

        [Test]
        public void WebCamProcessingSizeRejectsInvalidDimensions()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => WebCamTextureFrameSourceBehaviour.CalculateProcessingSize(0, 720, 480, 270));
            Assert.Throws<ArgumentOutOfRangeException>(() => WebCamTextureFrameSourceBehaviour.CalculateProcessingSize(1280, 720, 0, 270));
        }

        [TestCase(640, 480, 448, 252, 0.75f, 1.0f, 0.125f, 0.0f)]
        [TestCase(1280, 720, 448, 252, 1.0f, 1.0f, 0.0f, 0.0f)]
        [TestCase(480, 640, 448, 252, 0.421875f, 1.0f, 0.2890625f, 0.0f)]
        public void ModelInputAspectFitReturnsDisplayToModelUvTransform(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, float expectedScaleX, float expectedScaleY, float expectedOffsetX, float expectedOffsetY)
        {
            var transform = DepthAwareLightInjectionBehaviour.CalculateAspectFitUvTransform(sourceWidth, sourceHeight, targetWidth, targetHeight);

            Assert.That(transform.x, Is.EqualTo(expectedScaleX).Within(0.0001f));
            Assert.That(transform.y, Is.EqualTo(expectedScaleY).Within(0.0001f));
            Assert.That(transform.z, Is.EqualTo(expectedOffsetX).Within(0.0001f));
            Assert.That(transform.w, Is.EqualTo(expectedOffsetY).Within(0.0001f));
        }

        [Test]
        public void WebCamAndVideoSourcesShareTheSameGpuTextureContract()
        {
            Assert.That(typeof(ITextureFrameSourceTextures).IsAssignableFrom(typeof(WebCamTextureFrameSourceBehaviour)), Is.True);
            Assert.That(typeof(ITextureFrameSourceTextures).IsAssignableFrom(typeof(VideoTextureFrameSourceBehaviour)), Is.True);
        }

        [Test]
        public void DepthRefinementComputeShaderIsPackagedAsRuntimeResource()
        {
            Assert.That(Resources.Load<ComputeShader>("MizoTakeDepthRefinement"), Is.Not.Null);
        }

        [Test]
        public void DepthAwareLightInjectionUsesBoundedTemporalAccumulationDefaults()
        {
            var gameObject = new GameObject("Depth Accumulation Defaults") { hideFlags = HideFlags.HideAndDontSave };
            gameObject.SetActive(false);
            var injection = gameObject.AddComponent<DepthAwareLightInjectionBehaviour>();

            Assert.That(injection.TemporalAccumulationFrames, Is.EqualTo(4));
            Assert.That(injection.TemporalOutlierHoldFrames, Is.EqualTo(1));
            Assert.That(injection.TemporalHistoryResetGapSeconds, Is.EqualTo(0.2f).Within(0.0001f));
            UnityEngine.Object.DestroyImmediate(gameObject);
        }

        [TestCase(11ul, 1.03, false)]
        [TestCase(12ul, 1.03, true)]
        [TestCase(11ul, 1.25, true)]
        [TestCase(11ul, 0.99, true)]
        public void TemporalAccumulationResetsAcrossFrameOrTimestampDiscontinuity(ulong frameId, double timestampSeconds, bool expectedReset)
        {
            var latestFrame = new SynchronizedDepthFrame(10, 10, 1.0);

            Assert.That(DepthAwareLightInjectionBehaviour.IsTemporalHistoryDiscontinuous(frameId, timestampSeconds, latestFrame, 0.2), Is.EqualTo(expectedReset));
        }

        [Test]
        public void DepthAccumulationStateFormatSupportsSamplingAndRandomWrite()
        {
            var format = DepthAwareLightInjectionBehaviour.SelectAccumulationStateFormat();

            Assert.That(SystemInfo.IsFormatSupported(format, UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Sample), Is.True);
            Assert.That(SystemInfo.IsFormatSupported(format, UnityEngine.Experimental.Rendering.GraphicsFormatUsage.LoadStore), Is.True);
        }

        [Test]
        public void DepthRefinementRejectsHistoryAcrossMovingColorEdge()
        {
            var shader = Resources.Load<ComputeShader>("MizoTakeDepthRefinement");
            var kernel = shader.FindKernel("KRefine");
            var currentDepth = CreateFloatTexture(4, 1, 1.0f);
            var historyDepth = CreateFloatTexture(4, 1, 0.0f);
            var currentColor = new Texture2D(4, 1, TextureFormat.RGBAFloat, false, true);
            currentColor.SetPixels(new[] { Color.black, Color.black, Color.white, Color.white });
            currentColor.Apply(false, false);
            var historyColor = new Texture2D(4, 1, TextureFormat.RGBAFloat, false, true);
            historyColor.SetPixels(new[] { Color.black, Color.black, Color.black, Color.black });
            historyColor.Apply(false, false);
            var historyState = CreateStateRenderTexture(4, 1, 4.0f, 0.0f);
            var descriptor = new RenderTextureDescriptor(4, 1, UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat, 0) { enableRandomWrite = true };
            var output = new RenderTexture(descriptor);
            output.Create();
            var stateDescriptor = new RenderTextureDescriptor(4, 1, DepthAwareLightInjectionBehaviour.SelectAccumulationStateFormat(), 0) { enableRandomWrite = true };
            var outputState = new RenderTexture(stateDescriptor);
            outputState.Create();
            shader.SetTexture(kernel, "_InputDepth", currentDepth);
            shader.SetTexture(kernel, "_CurrentColor", currentColor);
            shader.SetTexture(kernel, "_HistoryDepth", historyDepth);
            shader.SetTexture(kernel, "_HistoryColor", historyColor);
            shader.SetTexture(kernel, "_HistoryState", historyState);
            shader.SetTexture(kernel, "_OutputDepth", output);
            shader.SetTexture(kernel, "_OutputState", outputState);
            shader.SetInt("_OutputWidth", 4);
            shader.SetInt("_OutputHeight", 1);
            shader.SetInt("_HistoryValid", 1);
            shader.SetInt("_MaximumAccumulationFrames", 4);
            shader.SetInt("_OutlierHoldFrames", 1);
            shader.SetVector("_InputDepthTexelSize", new Vector4(0.25f, 1.0f, 0.0f, 0.0f));
            shader.SetVector("_DepthUvScaleOffset", new Vector4(1.0f, 1.0f, 0.0f, 0.0f));
            shader.SetFloat("_SpatialSigma", 0.65f);
            shader.SetFloat("_ColorSigma", 20.0f);
            shader.SetFloat("_DepthSigma", 52.0f);
            shader.SetFloat("_HistoryColorThreshold", 0.1f);
            shader.SetFloat("_HistoryDepthThreshold", 2.0f);
            shader.Dispatch(kernel, 1, 1, 1);
            var readback = AsyncGPUReadback.Request(output, 0, TextureFormat.RFloat);
            readback.WaitForCompletion();
            var values = readback.GetData<float>();

            Assert.That(values[0], Is.EqualTo(0.25f).Within(0.01f), "Stable color must use a bounded arithmetic mean.");
            Assert.That(values[3], Is.GreaterThan(0.9f), "A moving color edge must follow current depth without a history trail.");
            if (RenderTexture.active == outputState || RenderTexture.active == output || RenderTexture.active == historyState)
            {
                RenderTexture.active = null;
            }

            outputState.Release();
            UnityEngine.Object.DestroyImmediate(outputState);
            output.Release();
            UnityEngine.Object.DestroyImmediate(output);
            UnityEngine.Object.DestroyImmediate(currentDepth);
            UnityEngine.Object.DestroyImmediate(historyDepth);
            UnityEngine.Object.DestroyImmediate(currentColor);
            UnityEngine.Object.DestroyImmediate(historyColor);
            historyState.Release();
            UnityEngine.Object.DestroyImmediate(historyState);
        }

        [Test]
        public void DepthRefinementAveragesStableSamplesUsingAccumulatedCount()
        {
            var result = DispatchCenterPixelRefinement(1, 1.0f, 1.0f, 0.5f, 3.0f, 0.0f, Color.gray, Color.gray, 2.0f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.625f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(4.0f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void DepthRefinementCapsAccumulatedSampleCount()
        {
            var result = DispatchCenterPixelRefinement(1, 1.0f, 1.0f, 0.5f, 16.0f, 0.0f, Color.gray, Color.gray, 2.0f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.625f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(4.0f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void DepthRefinementUsesTheSameWeightForPartialAcceptanceAndSampleCount()
        {
            var result = DispatchCenterPixelRefinement(1, 0.375f, 0.375f, 0.0f, 3.0f, 0.0f, Color.gray, Color.gray, 0.25f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.15f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void DepthRefinementHoldsOneStableColorDepthOutlier()
        {
            var result = DispatchCenterPixelRefinement(5, 0.1f, 0.8f, 0.8f, 4.0f, 0.0f, Color.gray, Color.gray, 0.05f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(4.0f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void DepthRefinementAcceptsPersistentDepthChangeAfterOutlierHold()
        {
            var result = DispatchCenterPixelRefinement(5, 0.1f, 0.8f, 0.8f, 4.0f, 1.0f, Color.gray, Color.gray, 0.05f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void DepthRefinementAcceptsCoherentDepthChangeWithoutPersistence()
        {
            var result = DispatchCenterPixelRefinement(5, 0.1f, 0.1f, 0.8f, 4.0f, 0.0f, Color.gray, Color.gray, 0.05f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(0.0f).Within(0.001f));
        }

        [Test]
        public void DepthRefinementAcceptsNewNearDepthWithoutPersistence()
        {
            var result = DispatchCenterPixelRefinement(5, 0.8f, 0.1f, 0.1f, 4.0f, 0.0f, Color.gray, Color.gray, 0.05f, 4, 1);

            Assert.That(result.depth, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(result.count, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(result.disagreement, Is.EqualTo(0.0f).Within(0.001f));
        }

        private static Texture2D CreateFloatTexture(int width, int height, float value)
        {
            var texture = new Texture2D(width, height, TextureFormat.RFloat, false, true);
            var pixels = new Color[width * height];
            for (var index = 0; index < pixels.Length; index++)
            {
                pixels[index] = new Color(value, 0.0f, 0.0f, 1.0f);
            }

            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static Texture2D CreateStateTexture(int width, int height, float count, float disagreement)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGFloat, false, true);
            var pixels = new Color[width * height];
            for (var index = 0; index < pixels.Length; index++)
            {
                pixels[index] = new Color(count, disagreement, 0.0f, 0.0f);
            }

            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static RenderTexture CreateStateRenderTexture(int width, int height, float count, float disagreement)
        {
            var source = CreateStateTexture(width, height, count, disagreement);
            var descriptor = new RenderTextureDescriptor(width, height, DepthAwareLightInjectionBehaviour.SelectAccumulationStateFormat(), 0) { enableRandomWrite = true };
            var texture = new RenderTexture(descriptor) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.Create();
            var previous = RenderTexture.active;
            Graphics.Blit(source, texture);
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(source);
            return texture;
        }

        private static (float depth, float count, float disagreement) DispatchCenterPixelRefinement(int size, float currentCenterDepthValue, float currentSurroundingDepthValue, float historyDepthValue, float historyCount, float historyDisagreement, Color currentColorValue, Color historyColorValue, float historyDepthThreshold, int maximumAccumulationFrames, int outlierHoldFrames)
        {
            var shader = Resources.Load<ComputeShader>("MizoTakeDepthRefinement");
            var kernel = shader.FindKernel("KRefine");
            var currentDepth = CreateFloatTexture(size, size, currentSurroundingDepthValue);
            currentDepth.SetPixel(size / 2, size / 2, new Color(currentCenterDepthValue, 0.0f, 0.0f, 1.0f));
            currentDepth.Apply(false, false);
            var historyDepth = CreateFloatTexture(size, size, historyDepthValue);
            var historyState = CreateStateRenderTexture(size, size, historyCount, historyDisagreement);
            var currentColor = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            var currentColors = new Color[size * size];
            for (var index = 0; index < currentColors.Length; index++)
            {
                currentColors[index] = currentColorValue;
            }

            currentColor.SetPixels(currentColors);
            currentColor.Apply(false, false);
            var historyColor = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            var historyColors = new Color[size * size];
            for (var index = 0; index < historyColors.Length; index++)
            {
                historyColors[index] = historyColorValue;
            }

            historyColor.SetPixels(historyColors);
            historyColor.Apply(false, false);
            var depthDescriptor = new RenderTextureDescriptor(size, size, UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat, 0) { enableRandomWrite = true };
            var outputDepth = new RenderTexture(depthDescriptor);
            outputDepth.Create();
            var stateDescriptor = new RenderTextureDescriptor(size, size, DepthAwareLightInjectionBehaviour.SelectAccumulationStateFormat(), 0) { enableRandomWrite = true };
            var outputState = new RenderTexture(stateDescriptor);
            outputState.Create();
            shader.SetTexture(kernel, "_InputDepth", currentDepth);
            shader.SetTexture(kernel, "_CurrentColor", currentColor);
            shader.SetTexture(kernel, "_HistoryDepth", historyDepth);
            shader.SetTexture(kernel, "_HistoryColor", historyColor);
            shader.SetTexture(kernel, "_HistoryState", historyState);
            shader.SetTexture(kernel, "_OutputDepth", outputDepth);
            shader.SetTexture(kernel, "_OutputState", outputState);
            shader.SetInt("_OutputWidth", size);
            shader.SetInt("_OutputHeight", size);
            shader.SetInt("_HistoryValid", 1);
            shader.SetInt("_MaximumAccumulationFrames", maximumAccumulationFrames);
            shader.SetInt("_OutlierHoldFrames", outlierHoldFrames);
            shader.SetVector("_InputDepthTexelSize", new Vector4(1.0f / size, 1.0f / size, 0.0f, 0.0f));
            shader.SetVector("_DepthUvScaleOffset", new Vector4(1.0f, 1.0f, 0.0f, 0.0f));
            shader.SetFloat("_SpatialSigma", 0.65f);
            shader.SetFloat("_ColorSigma", 20.0f);
            shader.SetFloat("_DepthSigma", 52.0f);
            shader.SetFloat("_HistoryColorThreshold", 0.1f);
            shader.SetFloat("_HistoryDepthThreshold", historyDepthThreshold);
            shader.Dispatch(kernel, Mathf.CeilToInt(size / 8.0f), Mathf.CeilToInt(size / 8.0f), 1);
            var depthReadback = AsyncGPUReadback.Request(outputDepth, 0, TextureFormat.RFloat);
            var stateReadback = AsyncGPUReadback.Request(outputState, 0, TextureFormat.RGFloat);
            depthReadback.WaitForCompletion();
            stateReadback.WaitForCompletion();
            var centerIndex = size * (size / 2) + size / 2;
            var depth = depthReadback.GetData<float>()[centerIndex];
            var state = stateReadback.GetData<float>();
            var result = (depth, state[centerIndex * 2], state[centerIndex * 2 + 1]);
            if (RenderTexture.active == outputDepth || RenderTexture.active == outputState || RenderTexture.active == historyState)
            {
                RenderTexture.active = null;
            }

            outputDepth.Release();
            outputState.Release();
            UnityEngine.Object.DestroyImmediate(outputDepth);
            UnityEngine.Object.DestroyImmediate(outputState);
            UnityEngine.Object.DestroyImmediate(currentDepth);
            UnityEngine.Object.DestroyImmediate(historyDepth);
            historyState.Release();
            UnityEngine.Object.DestroyImmediate(historyState);
            UnityEngine.Object.DestroyImmediate(currentColor);
            UnityEngine.Object.DestroyImmediate(historyColor);
            return result;
        }

        [Test]
        public void OcclusionMaskUsesForegroundFriendlyPreviewDefaults()
        {
            var gameObject = new GameObject("Occlusion Mask Defaults") { hideFlags = HideFlags.HideAndDontSave };
            gameObject.SetActive(false);
            var mask = gameObject.AddComponent<DepthOcclusionMaskBehaviour>();

            Assert.That(mask.NearIsGreater, Is.True);
            Assert.That(mask.Threshold, Is.EqualTo(0.36f).Within(0.0001f));
            Assert.That(mask.Feather, Is.EqualTo(0.02f).Within(0.0001f));
            Assert.That(mask.DilationPixels, Is.EqualTo(2));
            UnityEngine.Object.DestroyImmediate(gameObject);
        }

        [Test]
        public void SynchronizedFramePairRejectsDifferentColorAndDepthFrames()
        {
            Assert.Throws<ArgumentException>(() => new SynchronizedDepthFrame(10, 11, 2.5));
        }

        [Test]
        public void SynchronizedFramePairAcceptsMatchingFrames()
        {
            var frame = new SynchronizedDepthFrame(27, 27, 4.25);

            Assert.That(frame.FrameId, Is.EqualTo(27));
            Assert.That(frame.TimestampSeconds, Is.EqualTo(4.25));
        }

        [TestCase(0.8f, 0.5f, true, true)]
        [TestCase(0.4f, 0.5f, true, false)]
        [TestCase(0.2f, 0.5f, false, true)]
        [TestCase(0.7f, 0.5f, false, false)]
        public void RelativeDepthComparisonUsesPerPixelVirtualDepth(float realDepth, float virtualDepth, bool nearIsGreater, bool expectedRealInFront)
        {
            Assert.That(DepthOcclusionComparison.IsRealInFront(realDepth, virtualDepth, 0.01f, nearIsGreater), Is.EqualTo(expectedRealInFront));
        }

        [Test]
        public void DepthAwareLightSphereShaderComparesRealAndVirtualDepthPerPixel()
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
            var previous = RenderTexture.active;
            Graphics.Blit(source, output, material);
            RenderTexture.active = output;
            var readable = new Texture2D(4, 2, TextureFormat.RGBAFloat, false, true);
            readable.ReadPixels(new Rect(0, 0, 4, 2), 0, 0);
            readable.Apply(false, false);
            RenderTexture.active = previous;

            Assert.That(readable.GetPixel(0, 0).maxColorComponent, Is.LessThan(0.1f), "Real depth nearer than the virtual sphere must occlude it.");
            Assert.That(readable.GetPixel(3, 0).maxColorComponent, Is.GreaterThan(1.0f), "The virtual sphere must remain visible where real depth is behind it.");
            if (RenderTexture.active == output)
            {
                RenderTexture.active = null;
            }

            output.Release();
            UnityEngine.Object.DestroyImmediate(output);
            UnityEngine.Object.DestroyImmediate(readable);
            UnityEngine.Object.DestroyImmediate(source);
            UnityEngine.Object.DestroyImmediate(depth);
            UnityEngine.Object.DestroyImmediate(material);
        }

        [Test]
        public void BundledDepthAnythingModelExecutesOnGpuWithoutCpuPixelPath()
        {
            var modelAsset = Resources.Load<ModelAsset>("DepthAnythingV2Small448x252");
            Assert.That(modelAsset, Is.Not.Null);
            var importedModel = ModelLoader.Load(modelAsset);
            var graph = new FunctionalGraph();
            var inputs = graph.AddInputs(importedModel);
            var rawOutput = Functional.Forward(importedModel, inputs)[0];
            var minimum = Functional.ReduceMin(rawOutput, new[] { 1, 2 }, false);
            var maximum = Functional.ReduceMax(rawOutput, new[] { 1, 2 }, false);
            var runtimeModel = graph.Compile((rawOutput - minimum) / (maximum - minimum));
            using var worker = new Worker(runtimeModel, BackendType.GPUCompute);
            using var input = new Tensor<float>(new TensorShape(1, 3, 252, 448));
            var source = new Texture2D(32, 18, TextureFormat.RGBA32, false, true);
            var pixels = new Color[32 * 18];
            for (var y = 0; y < 18; y++)
            {
                for (var x = 0; x < 32; x++)
                {
                    var foreground = x > 10 && x < 22 && y < 12;
                    pixels[x + y * 32] = foreground ? new Color(0.85f, 0.2f, 0.1f, 1.0f) : new Color(y / 17.0f, x / 31.0f, 0.75f, 1.0f);
                }
            }

            source.SetPixels(pixels);
            source.Apply(false, false);
            TextureConverter.ToTensor(source, input, new TextureTransform().SetTensorLayout(TensorLayout.NCHW).SetCoordOrigin(CoordOrigin.BottomLeft));
            worker.Schedule(input);
            var output = worker.PeekOutput() as Tensor<float>;
            Assert.That(output, Is.Not.Null);
            if (output.shape.rank == 3)
            {
                output.Reshape(output.shape.Unsqueeze(0));
            }

            var depth = new RenderTexture(448, 252, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            depth.Create();
            TextureConverter.RenderToTexture(output, depth, new TextureTransform().SetCoordOrigin(CoordOrigin.BottomLeft));
            var readback = AsyncGPUReadback.Request(depth, 0, TextureFormat.RFloat);
            readback.WaitForCompletion();
            Assert.That(readback.hasError, Is.False);
            var values = readback.GetData<float>();
            var smallest = float.MaxValue;
            var largest = float.MinValue;
            for (var index = 0; index < values.Length; index++)
            {
                smallest = Mathf.Min(smallest, values[index]);
                largest = Mathf.Max(largest, values[index]);
            }

            Assert.That(smallest, Is.GreaterThanOrEqualTo(-0.001f));
            Assert.That(largest, Is.LessThanOrEqualTo(1.001f));
            Assert.That(largest - smallest, Is.GreaterThan(0.9f));
            if (RenderTexture.active == depth)
            {
                RenderTexture.active = null;
            }

            depth.Release();
            UnityEngine.Object.DestroyImmediate(depth);
            UnityEngine.Object.DestroyImmediate(source);
        }
    }
}
