using System;

namespace MizoTake.RealtimeDepth
{
    internal sealed class DepthFrameScheduler
    {
        private readonly DepthScheduleMode _mode;
        private readonly double _minimumIntervalSeconds;
        private bool _hasSubmitted;
        private double _lastSubmissionTimestamp;

        public ulong DroppedFrames { get; private set; }

        public DepthFrameScheduler(DepthScheduleMode mode, float targetRate)
        {
            _mode = mode;
            _minimumIntervalSeconds = 1.0 / Math.Max(0.001, targetRate);
        }

        public bool ShouldSubmit(double timestampSeconds)
        {
            if (_mode != DepthScheduleMode.FixedRate || !_hasSubmitted || timestampSeconds < _lastSubmissionTimestamp)
            {
                _hasSubmitted = true;
                _lastSubmissionTimestamp = timestampSeconds;
                return true;
            }

            if (timestampSeconds - _lastSubmissionTimestamp + 1e-9 >= _minimumIntervalSeconds)
            {
                _lastSubmissionTimestamp = timestampSeconds;
                return true;
            }

            DroppedFrames++;
            return false;
        }

        public void Reset()
        {
            _hasSubmitted = false;
            _lastSubmissionTimestamp = 0.0;
            DroppedFrames = 0;
        }
    }
}
