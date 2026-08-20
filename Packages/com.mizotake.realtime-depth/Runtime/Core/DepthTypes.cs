using System;
using UnityEngine;

namespace MizoTake.RealtimeDepth
{
    [Serializable]
    public struct DepthTemporalSettings
    {
        [Range(0.0f, 1.0f)] public float Response;
        [Min(0.0f)] public float NormalStrength;

        public static DepthTemporalSettings Default => new DepthTemporalSettings { Response = 0.82f, NormalStrength = 0.25f };
    }

    public readonly struct DepthCameraIntrinsics
    {
        public readonly float FocalLengthX;
        public readonly float FocalLengthY;
        public readonly float PrincipalPointX;
        public readonly float PrincipalPointY;

        public DepthCameraIntrinsics(float focalLengthX, float focalLengthY, float principalPointX, float principalPointY)
        {
            FocalLengthX = focalLengthX;
            FocalLengthY = focalLengthY;
            PrincipalPointX = principalPointX;
            PrincipalPointY = principalPointY;
        }
    }

    public readonly struct DepthFrameInput
    {
        public readonly ulong FrameId;
        public readonly double TimestampSeconds;
        public readonly Rect SourceUv;
        public readonly bool HasCameraIntrinsics;
        public readonly DepthCameraIntrinsics CameraIntrinsics;

        public DepthFrameInput(ulong frameId, double timestampSeconds, Rect sourceUv, bool hasCameraIntrinsics = false, DepthCameraIntrinsics cameraIntrinsics = default)
        {
            FrameId = frameId;
            TimestampSeconds = timestampSeconds;
            SourceUv = sourceUv;
            HasCameraIntrinsics = hasCameraIntrinsics;
            CameraIntrinsics = cameraIntrinsics;
        }
    }

    public readonly struct DepthFrameInfo
    {
        public readonly ulong FrameId;
        public readonly double TimestampSeconds;
        public readonly double CompletedTimestampSeconds;
        public readonly int Width;
        public readonly int Height;
        public readonly DepthBackendKind Backend;

        public DepthFrameInfo(ulong frameId, double timestampSeconds, double completedTimestampSeconds, int width, int height, DepthBackendKind backend)
        {
            FrameId = frameId;
            TimestampSeconds = timestampSeconds;
            CompletedTimestampSeconds = completedTimestampSeconds;
            Width = width;
            Height = height;
            Backend = backend;
        }
    }

    public readonly struct DepthRuntimeStats
    {
        public readonly double PreprocessGpuMs;
        public readonly double InferenceGpuMs;
        public readonly double PostprocessGpuMs;
        public readonly double FrameAgeMs;
        public readonly ulong SubmittedFrames;
        public readonly ulong CompletedFrames;
        public readonly ulong DroppedFrames;
        public readonly long NativeMemoryBytes;
        public readonly long DeviceMemoryBytes;

        internal DepthRuntimeStats(double frameAgeMs, ulong submittedFrames, ulong completedFrames, ulong droppedFrames, long deviceMemoryBytes)
        {
            PreprocessGpuMs = 0.0;
            InferenceGpuMs = 0.0;
            PostprocessGpuMs = 0.0;
            FrameAgeMs = frameAgeMs;
            SubmittedFrames = submittedFrames;
            CompletedFrames = completedFrames;
            DroppedFrames = droppedFrames;
            NativeMemoryBytes = 0;
            DeviceMemoryBytes = deviceMemoryBytes;
        }
    }

    public readonly struct TextureFrame
    {
        public readonly Texture Texture;
        public readonly ulong FrameId;
        public readonly double TimestampSeconds;
        public readonly TextureColorEncoding ColorEncoding;

        public TextureFrame(Texture texture, ulong frameId, double timestampSeconds, TextureColorEncoding colorEncoding = TextureColorEncoding.ProjectDefault)
        {
            Texture = texture;
            FrameId = frameId;
            TimestampSeconds = timestampSeconds;
            ColorEncoding = colorEncoding;
        }
    }

    public interface ITextureFrameSource
    {
        bool TryGetFrame(out TextureFrame frame);
    }

    public interface ITextureFrameSourceStatus
    {
        bool HasActiveTexture { get; }
    }

    public interface ITextureFrameSourceTextures : ITextureFrameSource, ITextureFrameSourceStatus
    {
        Texture DisplayTexture { get; }
        Texture ProcessingTexture { get; }
        string SourceDescription { get; }
    }
}
