using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MizoTake.RealtimeDepth
{
    public static class DepthRuntime
    {
        private const string ComputeResourceName = "MizoTakeRealtimeDepth";
        private static ComputeShader _computeShader;
        private static int _generation;

        public static DepthRuntimeStatus Status { get; private set; } = DepthRuntimeStatus.Uninitialized;
        public static bool IsProductionReady => Status == DepthRuntimeStatus.Ready;
        public static string ActiveBackendName => Status == DepthRuntimeStatus.PreviewReady ? "Approximate Preview (not AI depth)" : string.Empty;
        public static string LastError { get; private set; } = string.Empty;
        internal static ComputeShader ComputeShader => _computeShader;
        internal static int CurrentGeneration => _generation;

        public static Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled(cancellationToken);
            }

            if (Status == DepthRuntimeStatus.PreviewReady || Status == DepthRuntimeStatus.Ready)
            {
                return Task.CompletedTask;
            }

            Status = DepthRuntimeStatus.Initializing;
            LastError = string.Empty;
            if (!SystemInfo.supportsComputeShaders)
            {
                Status = DepthRuntimeStatus.Unsupported;
                LastError = "This device does not support ComputeShader processing.";
                return Task.CompletedTask;
            }

            _computeShader = Resources.Load<ComputeShader>(ComputeResourceName);
            if (_computeShader == null)
            {
                Status = DepthRuntimeStatus.Failed;
                LastError = $"Compute resource '{ComputeResourceName}' was not found.";
                return Task.CompletedTask;
            }

            Status = DepthRuntimeStatus.PreviewReady;
            unchecked
            {
                _generation++;
            }

            return Task.CompletedTask;
        }

        public static DepthSession CreateSession(DepthSessionOptions options)
        {
            if (Status != DepthRuntimeStatus.PreviewReady && Status != DepthRuntimeStatus.Ready)
            {
                throw new InvalidOperationException("DepthRuntime.InitializeAsync must complete before creating a session.");
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return new DepthSession(options.CreateValidatedSnapshot(), _computeShader, _generation);
        }

        public static void Shutdown()
        {
            _computeShader = null;
            unchecked
            {
                _generation++;
            }

            Status = DepthRuntimeStatus.Uninitialized;
            LastError = string.Empty;
        }

        internal static bool IsGenerationActive(int generation)
        {
            return generation == _generation && (Status == DepthRuntimeStatus.PreviewReady || Status == DepthRuntimeStatus.Ready);
        }
    }
}
