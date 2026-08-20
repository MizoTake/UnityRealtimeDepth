namespace MizoTake.RealtimeDepth
{
    public enum DepthRuntimeStatus
    {
        Uninitialized,
        Initializing,
        PreviewReady,
        Ready,
        Unsupported,
        Failed
    }

    public enum DepthSessionState
    {
        Created,
        Running,
        Disposed,
        Faulted
    }

    public enum DepthPrecision
    {
        Fp16,
        Fp32
    }

    public enum DepthExecutionMode
    {
        SynchronousSameFrame,
        PipelinedOneFrame
    }

    public enum DepthScheduleMode
    {
        EveryFrame,
        FixedRate,
        LatestFrameWins,
        OnDemand
    }

    public enum DepthOutputMode
    {
        RawRelative,
        StabilizedRelative
    }

    public enum DepthBackendKind
    {
        ApproximatePreview,
        TensorRt
    }

    public enum DepthSubmitResult
    {
        Submitted,
        SkippedBySchedule,
        InvalidInput,
        BackendUnavailable,
        Disposed
    }

    public enum TextureColorEncoding
    {
        ProjectDefault,
        Linear,
        Srgb
    }

    public enum WebCamFrameSourceStatus
    {
        Disabled,
        NoDevice,
        Starting,
        Streaming,
        Stalled
    }

    public enum WebCamFrameSourceKind
    {
        None,
        WebCam,
        Fallback
    }
}
