# Third Party Notices

## Depth Anything V2 Small

This package includes an ONNX export derived from `depth-anything/Depth-Anything-V2-Small-hf` by Lihe Yang and the Depth Anything contributors.

- Source: https://huggingface.co/depth-anything/Depth-Anything-V2-Small-hf
- Upstream project: https://github.com/DepthAnything/Depth-Anything-V2
- License: Apache License 2.0. A complete copy is included at `Documentation~/Apache-2.0.txt`.
- Included profile: RGB float input `[1,3,252,448]`, relative-depth output `[1,252,448]`
- Included ONNX SHA-256: `96e4b3ec080d001cff507c6d08a5969e3c5b9c3ff1939084de531abd0d4e6cd1`

The bundled file is a modified derivative, not an official upstream ONNX release. It was exported from the Transformers checkpoint to ONNX opset 19 with a static `[1,3,252,448]` input. A positional resize operation was changed from cubic to linear for Unity AI Inference compatibility. The filename and SHA-256 above identify the modified artifact distributed by this package.

The Small model is used because its upstream model card identifies it as Apache-2.0. The Base, Large, and Giant variants are not included.

## Unity AI Inference

Runtime inference uses `com.unity.ai.inference` 2.6.1. Its use and redistribution are governed by the Unity package terms distributed with that package.

## Sample plate

The bundled fallback plate was generated specifically for the non-WebCam sample with OpenAI image generation tooling and contains no external logos or text.
