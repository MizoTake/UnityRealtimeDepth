using UnityEditor;

namespace MizoTake.RealtimeDepth.Editor
{
    internal static class DepthSettingsProvider
    {
        [SettingsProvider]
        public static SettingsProvider CreateProvider()
        {
            return new SettingsProvider("Project/MizoTake Realtime Depth", SettingsScope.Project)
            {
                label = "Realtime Depth",
                guiHandler = _ => DepthSetupDiagnostics.Draw(),
                keywords = new System.Collections.Generic.HashSet<string> { "depth", "relighting", "TensorRT", "GPU", "MizoTake" }
            };
        }
    }
}
