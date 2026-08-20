# MizoTake Realtime Depth 0.1.0

## Recommended sample path

1. Import `WebCam Relighting` from Package Manager.
2. Open `Scenes/WebCamRelighting.unity` inside the imported sample.
3. Connect a WebCam and enter Play Mode.
4. Move a hand in front of and behind the orange-white light sphere.
5. Use `Light depth` until the sphere lies between the foreground subject and the room.
6. Cycle `Debug` through final output, relative depth, light visibility, and sphere occlusion.

`View: RAW` shows the orientation-corrected camera snapshot without depth effects. `View: RELIT` shows the last completed synchronized color/depth pair. Camera input therefore remains visible while the model starts or if depth processing fails.

## Processing pipeline

```text
WebCamTexture.didUpdateThisFrame or VideoPlayer.frame change
    -> full-resolution oriented color RT
    -> bounded oriented processing RT
    -> GPU aspect-fit 448x252 RT and display-to-model UV transform
    -> reusable command buffer: TextureConverter input [1,3,252,448]
    -> Depth Anything V2 Small / Unity AI Inference GPUCompute
    -> GPU per-frame relative-depth normalization
    -> full-resolution RGB-guided spatial refinement and sample-count-capped temporal running mean
    -> screen-space light visibility and real-vs-virtual depth comparison
    -> full-resolution synchronized output
```

There is no `ReadPixels`, `GetPixels`, or `AsyncGPUReadback` in this production runtime path. Tests may use readback to verify GPU output.

## Synchronization contract

`SynchronizedDepthFrame` rejects different color and depth IDs. The WebCam sample copies the accepted full-resolution color before scheduling the corresponding model input. The final output publishes only after the color, AI depth, relight state, and virtual-light pose have been submitted in order for the same frame.

## Light occlusion

The bundled model uses a higher-is-nearer normalized convention after per-frame min/max normalization. For a virtual light sample `Dvirtual`, real pixels occlude the light when:

```text
Dreal > Dvirtual + bias
```

This comparison is performed per pixel, not with one foreground threshold. The virtual sphere also has a small relative-depth radius, which produces partial occlusion around its silhouette.

The real-surface relighting path reconstructs approximate positions from relative depth and samples depth along the screen-space segment to the light. This can reproduce visible-image blockers, but it cannot represent off-screen or hidden geometry.

## Model and backend

- Model: Depth Anything V2 Small
- License: Apache-2.0
- Input profile: static 448x252 RGB float
- Output: normalized relative depth 448x252
- Runtime: `com.unity.ai.inference` 2.6.1, `BackendType.GPUCompute`
- Output residency: GPU RenderTexture

The exported ONNX uses linear interpolation for one positional Resize because AI Inference does not support that node's original cubic mode. ONNX Runtime comparison against the unmodified export measured MAE 0.00873, about 0.76% of the raw random-input output range. This is a conversion check, not an accuracy benchmark on a depth dataset.

## WebCam behavior

`WebCamTextureFrameSourceBehaviour.DisplayTexture` is a full-resolution orientation-corrected RenderTexture. `ProcessingTexture` is independently bounded and is updated only for a new camera frame. The sample renders at up to 60 fps when VSync is off while camera capture remains independent.

The default request is 640x480/30. In the 2026-08-20 validation session, the local C922 negotiated 640x480 but delivered about 15.1-15.6 fps. Unity may negotiate a different mode and `WebCamTexture` does not expose the selected MJPEG/YUY2 mode. Native Media Foundation capture is the next option when exact media types, rational frame rates, and D3D11 zero-copy surfaces are required.

`VideoTextureFrameSourceBehaviour` provides the same full-resolution display and bounded processing contract for deterministic video. A 640x480/30 H.264 validation clip delivered about 27-33 depth updates per second in the Editor on the RTX 4070 system; this is not a standalone Player GPU timing.

## Legacy preview path

`DepthRuntime`, `DepthSession`, `DepthEstimatorBehaviour`, `DepthRelightBehaviour`, and `DepthOcclusionMaskBehaviour` remain available for the original integration preview and tests. `DepthBackendKind.ApproximatePreview` is explicitly not AI or metric depth. The rebuilt WebCam sample does not use it.

## Deferred production backends

- Media Foundation native asynchronous capture with D3D11 device manager
- TensorRT FP16 backend and CUDA/D3D11 interop
- static MoGe-2 ViT-S Normal export parity and latency evaluation
- camera calibration, lens rectification, and metric depth
- URP real-depth prepass for arbitrary world-space CG
- DeckLink adapter
