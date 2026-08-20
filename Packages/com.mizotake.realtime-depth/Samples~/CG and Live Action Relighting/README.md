# CG and Live Action Relighting

Open `Scenes/CGAndLiveActionRelighting.unity` and enter Play Mode.

This sample requires the Universal Render Pipeline. The core runtime assembly itself does not reference URP.

The scene contains exactly one enabled Unity `Point Light`. Its position, color, intensity, range, and enabled state drive both the URP-lit CG primitives and the screen-space relighting of the live-action plate. If a WebCam frame is available it becomes the input; otherwise the bundled plate is used.

The bundled backend is deliberately labeled `Approximate Preview - not AI depth`. It validates the Unity API, GPU texture flow, estimated-normal postprocess, and relighting presentation without claiming that DepthART or TensorRT is installed.

Use the buttons in the upper-left to pause the moving light, disable plate relighting, or hide the debug views. When automatic movement is disabled, hold the left mouse button to move the light.
