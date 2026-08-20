# WebCam Depth-Aware Light Injection

Open `Scenes/WebCamRelighting.unity`, connect a camera, and enter Play Mode.

The sample uses the bundled Apache-2.0 Depth Anything V2 Small model with Unity AI Inference 2.6.1. The orange-white sphere is a virtual point light placed in normalized relative-depth space. Bring a hand in front of the sphere to hide it per pixel; move the hand behind the selected light depth to reveal it again.

Controls:

- `Auto Light`: animate the light or switch to mouse-drag placement.
- `View`: compare the raw full-resolution WebCam snapshot with the synchronized relit output.
- `Debug`: final, relative depth, light visibility, and virtual-sphere occlusion views.
- `Light depth`: place the virtual sphere between foreground and background surfaces.
- `Intensity`: change only the injected light energy.

The displayed camera and inference input are separate GPU textures. A full-resolution oriented color snapshot is paired with the 448x252 depth input by `FrameId`; the compositor does not put an old depth mask over a newly changing `WebCamTexture`. A reusable GPU command buffer submits aspect-fit preprocessing, inference, and tensor-to-texture conversion. RGB-guided spatial filtering and motion-rejected temporal filtering refine the model result at display resolution before relighting.

The default request is 640x480 at 30 fps. In the 2026-08-20 validation session, the local C922 negotiated 640x480 but delivered about 15.1-15.6 fps through `WebCamTexture`; a 640x480 H.264 validation clip delivered about 27-33 model updates per second. The UI reports the actual display size and measured source rate because Unity or the camera driver can negotiate another mode.

For deterministic validation or a prerecorded demo, add `VideoTextureFrameSourceBehaviour`, call `ConfigureUrl` or `ConfigureClip`, and assign it to `DepthAwareLightInjectionBehaviour.FrameSourceBehaviour`. The video and WebCam implementations share `ITextureFrameSourceTextures`; validation media is intentionally not included in this package.

4:3 and portrait inputs are letterboxed into the 16:9 model profile instead of being stretched. The same display-to-model UV transform is applied when the depth is reconstructed at full resolution.

Relative depth is not meters. This sample deliberately puts the virtual light in the same normalized space, which is sufficient for the demonstrated partial/full sphere occlusion. Arbitrary Unity world-space CG requires metric depth or a calibrated relative-to-camera-depth mapping.
