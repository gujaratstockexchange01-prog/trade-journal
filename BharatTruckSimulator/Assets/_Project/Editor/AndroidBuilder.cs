using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BharatTruck.Editor
{
    /// <summary>One-click and command-line Android builds.</summary>
    public static class AndroidBuilder
    {
        [MenuItem("Bharat Truck/Build Android APK (development)")]
        public static void BuildDevelopmentApk() =>
            Build("Builds/Android/BharatTruckSimulator-dev.apk", false, BuildOptions.Development);

        /// <summary>Unsigned for release until a keystore is set in Player Settings.</summary>
        [MenuItem("Bharat Truck/Build Android App Bundle")]
        public static void BuildAppBundle() =>
            Build("Builds/Android/BharatTruckSimulator.aab", true, BuildOptions.None);

        private static void Build(string output, bool appBundle, BuildOptions options)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Install Android Build Support (SDK, NDK, OpenJDK) from Unity Hub.");
            if (!File.Exists(ProjectPaths.Scene)) ProjectSetup.Run();

            Directory.CreateDirectory(Path.GetDirectoryName(output));
            EditorUserBuildSettings.buildAppBundle = appBundle;
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectPaths.Scene },
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = options
            });

            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Android build {summary.result}: {summary.totalErrors} error(s).");
            Debug.Log($"Android build succeeded: {output} ({summary.totalSize / (1024f * 1024f):F1} MB)");
        }
    }
}
