# Changelog

## [Unreleased]

- Added Unity AI Inference 2.6.1 and a bundled Apache-2.0 Depth Anything V2 Small ONNX profile at 448x252.
- Replaced the WebCam sample's luminance/Y-position pseudo-depth and threshold foreground quad with real monocular depth, synchronized color/depth snapshots, per-pixel real/virtual depth comparison, and screen-space light visibility.
- Split the oriented full-resolution WebCam display texture from its bounded processing texture.
- Changed the WebCam sample to request 640x480 at 30 fps after the local C922 produced about 7 fps at the previous 1280x720 request and about 25 fps at 640x480.
- Added GPU model execution and virtual-light depth-comparison tests.
- Added a shared GPU texture-source contract and `VideoTextureFrameSourceBehaviour` for deterministic video validation.
- Reused one Unity AI Inference command buffer instead of allocating the texture conversion command buffers for every source frame.
- Added GPU aspect-fit preprocessing and matching UV reconstruction so 4:3 and portrait sources are no longer stretched into the 448x252 model profile.
- Added full-resolution RGB-guided spatial refinement and motion-rejected temporal depth stabilization.
- Replaced fixed-weight temporal depth blending with a four-sample-count-capped running mean, per-pixel sample counts, motion/stall resets, and one-frame isolated far-depth outlier rejection.
- Added depth-discontinuity-resistant normals and a white HDR emitter core with a wider colored halo.
- Reduced the default screen-space visibility ray steps from 10 to 6 and added early termination for fully blocked rays.
- Added the complete Apache-2.0 license text and explicit modification notice for the bundled Depth Anything V2 Small ONNX derivative.

## [0.1.0] - 2026-08-18

- Added the initial Unity-side public API and Component API.
- Added an explicit approximate preview backend for GPU depth, normals, and relighting validation.
- Added fixed-rate scheduling metadata and EditMode/PlayMode tests.
- Added a WebCam-or-bundled-plate sample driven by one shared CG point light.
- Added a separate WebCam-required relighting sample with explicit input state and GPU orientation normalization.
- Fixed the WebCam orientation pass so `Graphics.Blit` binds the source texture instead of sampling the shader's default gray texture.
- Reduced approximate-normal sensitivity and retuned both relighting samples to preserve the original camera exposure while adding a softer shared light.
- Split WebCam display from processing so the camera texture stays full resolution while depth, normals, and relighting use a bounded GPU texture only when a new camera frame arrives.
- Added adjustable relative-depth foreground occlusion for the WebCam sample and skipped duplicate relighting work for unchanged depth frames.
- Corrected the approximate-depth foreground polarity and moved WebCam occlusion to a dedicated GPU mask with hole-closing dilation, explicit alpha assignment, and a live mask debug view.
- Matched the sample's uncapped render loop to its 30 fps camera request when VSync is disabled, while preserving and restoring an existing lower target.
