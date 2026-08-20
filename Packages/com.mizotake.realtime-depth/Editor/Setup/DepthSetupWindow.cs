using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;
using PackageManagerPackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace MizoTake.RealtimeDepth.Editor
{
    public sealed class DepthSetupWindow : EditorWindow
    {
        private const string PackageName = "com.mizotake.realtime-depth";
        private const string CompositeSampleName = "CG and Live Action Relighting";
        private const string WebCamSampleName = "WebCam Relighting";

        [MenuItem("Window/Realtime Depth Setup")]
        public static void Open()
        {
            var window = GetWindow<DepthSetupWindow>(true, "Realtime Depth Setup");
            window.minSize = new Vector2(520, 420);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("MizoTake Realtime Depth", EditorStyles.largeLabel);
            var packageVersion = PackageManagerPackageInfo.FindForPackageName(PackageName)?.version ?? "unknown";
            EditorGUILayout.LabelField($"Unity-side vertical slice / {packageVersion}", EditorStyles.miniLabel);
            EditorGUILayout.Space();
            DepthSetupDiagnostics.Draw();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Sample", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("The plate sample uses one shared Unity Point Light. The WebCam sample uses synchronized AI relative depth to inject a movable virtual point light and occlude its marker per pixel.", EditorStyles.wordWrappedLabel);
            var hasUrp = PackageManagerPackageInfo.FindForPackageName("com.unity.render-pipelines.universal") != null;
            EditorGUI.BeginDisabledGroup(!hasUrp);
            if (GUILayout.Button("Import CG and Live Action Relighting Sample", GUILayout.Height(34)))
            {
                ImportSample(CompositeSampleName);
            }
            if (GUILayout.Button("Import WebCam Relighting Sample", GUILayout.Height(34)))
            {
                ImportSample(WebCamSampleName);
            }
            EditorGUI.EndDisabledGroup();
            if (!hasUrp)
            {
                EditorGUILayout.HelpBox("The relighting sample requires the Universal Render Pipeline package.", MessageType.Warning);
            }
        }

        public static bool ImportSample()
        {
            return ImportSample(CompositeSampleName);
        }

        public static bool ImportWebCamSample()
        {
            return ImportSample(WebCamSampleName);
        }

        private static bool ImportSample(string sampleName)
        {
            if (PackageManagerPackageInfo.FindForPackageName("com.unity.render-pipelines.universal") == null)
            {
                Debug.LogError("The CG and Live Action Relighting sample requires the Universal Render Pipeline package.");
                return false;
            }

            var packageInfo = PackageManagerPackageInfo.FindForPackageName(PackageName);
            if (packageInfo == null)
            {
                Debug.LogError($"Realtime Depth package '{PackageName}' is not registered.");
                return false;
            }

            var sample = Sample.FindByPackage(PackageName, packageInfo.version).FirstOrDefault(item => item.displayName == sampleName);
            if (string.IsNullOrEmpty(sample.displayName))
            {
                Debug.LogError($"Realtime Depth sample '{sampleName}' was not found in package {PackageName}.");
                return false;
            }

            var importOptions = Sample.ImportOptions.None;
            if (sample.isImported)
            {
                var overwrite = EditorUtility.DisplayDialog("Reimport Realtime Depth Sample", "The sample is already imported. Reimporting will overwrite changes inside the imported sample folder.", "Overwrite and Reimport", "Cancel");
                if (!overwrite)
                {
                    return false;
                }

                importOptions = Sample.ImportOptions.OverridePreviousImports;
            }

            return sample.Import(importOptions);
        }
    }
}
