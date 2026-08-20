using System;

namespace MizoTake.RealtimeDepth
{
    public readonly struct SynchronizedDepthFrame
    {
        public readonly ulong FrameId;
        public readonly double TimestampSeconds;

        public SynchronizedDepthFrame(ulong colorFrameId, ulong depthFrameId, double timestampSeconds)
        {
            if (colorFrameId == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(colorFrameId));
            }

            if (colorFrameId != depthFrameId)
            {
                throw new ArgumentException($"Color frame {colorFrameId} cannot be paired with depth frame {depthFrameId}.", nameof(depthFrameId));
            }

            FrameId = colorFrameId;
            TimestampSeconds = timestampSeconds;
        }
    }

    public static class DepthOcclusionComparison
    {
        public static bool IsRealInFront(float realDepth, float virtualDepth, float bias, bool nearIsGreater)
        {
            var nonNegativeBias = Math.Max(0.0f, bias);
            return nearIsGreater ? realDepth > virtualDepth + nonNegativeBias : realDepth < virtualDepth - nonNegativeBias;
        }
    }
}
