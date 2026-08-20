# MizoTake Realtime Depth

This embedded UPM package provides GPU monocular relative depth and depth-aware light injection for Unity 6. The camera-required `WebCam Relighting` sample now uses the bundled Depth Anything V2 Small model through Unity AI Inference 2.6.1; it no longer uses the luminance and screen-position approximation for its main output.

## WebCam sample

Import `WebCam Relighting`, open its scene, and enter Play Mode. The sample keeps four views available:

- an orientation-corrected full-resolution WebCam texture;
- a separate bounded GPU processing texture and aspect-fit 448x252 model input;
- AI relative depth at a static 448x252 model profile;
- a full-resolution synchronized relit output.

Each accepted camera frame is copied to an immutable color RenderTexture before inference. The AI result, light state, and color snapshot share one `FrameId`; the final compositor does not combine the newest mutable WebCam pixels with an older depth map.

The moving orange-white sphere represents a virtual point light. Its relative depth is compared against real depth per pixel, so a hand with nearer estimated depth can partially or completely hide it. The relighting pass reconstructs an approximate surface from relative depth and ray-marches toward the light in screen space to suppress light behind visible blockers.

The sample requests 640x480 at 30 fps by default. In the 2026-08-20 validation session, the local Logitech C922 delivered about 15.1-15.6 fps at this request. A deterministic 640x480/30 H.264 validation clip delivered about 27-33 depth updates per second in the Editor. These are device/Editor measurements, not Player GPU timings or guarantees for other systems. `SourceDescription` reports the negotiated dimensions and measured source rate.

## Runtime components

`WebCamTextureFrameSourceBehaviour` exposes `DisplayTexture` as the full-resolution orientation-corrected GPU snapshot and `ProcessingTexture` as the bounded texture used for inference. It only updates these textures when `WebCamTexture.didUpdateThisFrame` is true.

`VideoTextureFrameSourceBehaviour` implements the same `ITextureFrameSourceTextures` contract for deterministic clips. It keeps a full-resolution display texture and a separate bounded processing texture, and only publishes a new `FrameId` when `VideoPlayer.frame` advances.

`DepthAwareLightInjectionBehaviour` loads `DepthAnythingV2Small448x252`, letterboxes non-16:9 input on the GPU, executes a reusable Unity AI Inference command buffer with `BackendType.GPUCompute`, retains the matching color snapshot, and outputs depth-aware light injection without production CPU pixel readback. A full-resolution RGB-guided joint bilateral pass uses a sample-count-capped running mean in stable regions. The first four accepted samples form an arithmetic mean; after the count reaches four, each new sample contributes one quarter, so this is not a strict last-four-frame sliding window. Color/depth changes and frame stalls reset the per-pixel history, while an isolated far-depth outlier whose neighbors still match history may be held for one accepted source frame. `TemporalAccumulationFrames`, `TemporalOutlierHoldFrames`, and `TemporalHistoryResetGapSeconds` expose these limits.

The earlier `DepthRuntime` / `DepthSession` / `DepthEstimatorBehaviour` API remains an explicit `ApproximatePreview` diagnostic path. It is not used by the rebuilt WebCam sample.

## Important limitation

Depth Anything V2 Small returns affine-invariant relative depth. The sample places its light sphere in the same per-frame normalized depth space. These values are not meters and must not be compared directly with arbitrary Unity camera depth. General CG occlusion requires either metric depth with matching camera intrinsics or a calibrated mapping from relative depth to camera-space distance.

The current Depth Anything V2 Small path is the lowest-risk Unity/Windows baseline, not the final accuracy ceiling. MoGe-2 ViT-S Normal is the leading metric-depth/point-map/normal candidate, but its official dynamic ONNX contains an `If` operator that Unity AI Inference 2.6 does not list as supported; a static export and parity/performance gate are required before replacement. DepthART TensorRT remains the speed-focused NVIDIA experiment, but its official PC deployment path is Linux-oriented and the redistribution scope of its custom Selective Scan plugin source was not sufficiently clear for this package. Native Media Foundation capture and TensorRT can be added behind the same synchronized-frame contract when those gates are resolved.

See `Documentation~/index.md` and `Third Party Notices.md` for the API summary, validation boundary, and model attribution.
