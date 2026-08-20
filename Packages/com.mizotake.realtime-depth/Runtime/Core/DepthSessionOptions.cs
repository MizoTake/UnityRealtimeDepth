using System;

namespace MizoTake.RealtimeDepth
{
    [Serializable]
    public sealed class DepthSessionOptions
    {
        public string ModelId = "preview.approximate.relative";
        public DepthBackendKind Backend = DepthBackendKind.ApproximatePreview;
        public DepthPrecision Precision = DepthPrecision.Fp16;
        public DepthExecutionMode ExecutionMode = DepthExecutionMode.SynchronousSameFrame;
        public DepthScheduleMode ScheduleMode = DepthScheduleMode.LatestFrameWins;
        public float TargetInferenceRate = 59.94f;
        public DepthOutputMode OutputMode = DepthOutputMode.StabilizedRelative;
        public DepthTemporalSettings Temporal = DepthTemporalSettings.Default;
        public int OutputWidth;
        public int OutputHeight;

        internal void Validate()
        {
            if (Backend != DepthBackendKind.ApproximatePreview)
            {
                throw new NotSupportedException("The TensorRT backend is not included in this preview implementation.");
            }

            if (ExecutionMode != DepthExecutionMode.SynchronousSameFrame)
            {
                throw new NotSupportedException("Only SynchronousSameFrame is implemented in the preview backend.");
            }

            if (OutputWidth < 0 || OutputHeight < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(OutputWidth), "Output dimensions must be zero for automatic sizing or greater than zero.");
            }

            TargetInferenceRate = Math.Max(0.001f, TargetInferenceRate);
            Temporal.Response = UnityEngine.Mathf.Clamp01(Temporal.Response);
            Temporal.NormalStrength = Math.Max(0.0f, Temporal.NormalStrength);
        }

        internal DepthSessionOptions CreateValidatedSnapshot()
        {
            var snapshot = new DepthSessionOptions
            {
                ModelId = ModelId,
                Backend = Backend,
                Precision = Precision,
                ExecutionMode = ExecutionMode,
                ScheduleMode = ScheduleMode,
                TargetInferenceRate = TargetInferenceRate,
                OutputMode = OutputMode,
                Temporal = Temporal,
                OutputWidth = OutputWidth,
                OutputHeight = OutputHeight
            };
            snapshot.Validate();
            return snapshot;
        }
    }
}
