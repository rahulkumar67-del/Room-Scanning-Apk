using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Arena.EditorTools
{
    /// <summary>
    /// Headless builds. Both targets are driven from the command line so a build is
    /// reproducible and can be produced without opening the Editor:
    ///
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod Arena.EditorTools.ArenaBuild.Windows
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod Arena.EditorTools.ArenaBuild.Android
    /// </summary>
    public static class ArenaBuild
    {
        const string OutDir = "Builds";
        const string ProductName = "LivingRoomArena";

        [MenuItem("Arena/Build/Windows Simulator")]
        public static void Windows()
        {
            var report = Run(
                BuildTargetGroup.Standalone,
                BuildTarget.StandaloneWindows64,
                Path.Combine(OutDir, "Windows", ProductName + ".exe"));
            Finish(report);
        }

        [MenuItem("Arena/Build/Quest APK")]
        public static void Android()
        {
            ConfigureQuest();
            var report = Run(
                BuildTargetGroup.Android,
                BuildTarget.Android,
                Path.Combine(OutDir, "Android", ProductName + ".apk"));
            Finish(report);
        }

        static BuildReport Run(BuildTargetGroup group, BuildTarget target, string outputPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? OutDir);

            // Make sure the scene exists before trying to build it.
            if (!File.Exists(ArenaSceneBuilder.SimScenePath))
            {
                Debug.Log("[Arena] Simulator scene missing; generating it first.");
                ArenaSceneBuilder.BuildAll();
            }

            var scenes = CollectScenes();
            if (scenes.Length == 0)
                throw new BuildFailedException("No enabled scenes in Build Settings - nothing to build.");

            EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = target,
                targetGroup = group,
                options = BuildOptions.None,
            };

            Debug.Log($"[Arena] Building {target} -> {outputPath} ({scenes.Length} scene(s))");
            return BuildPipeline.BuildPlayer(options);
        }

        static string[] CollectScenes()
        {
            var all = EditorBuildSettings.scenes;
            var list = new System.Collections.Generic.List<string>(all.Length);
            foreach (var s in all)
                if (s.enabled && File.Exists(s.path)) list.Add(s.path);
            return list.ToArray();
        }

        /// <summary>
        /// Player settings the Quest requires. Set in code rather than clicked into the
        /// Editor so a fresh clone builds a correct APK without a setup checklist.
        /// </summary>
        static void ConfigureQuest()
        {
            PlayerSettings.companyName = "Arena";
            PlayerSettings.productName = "Living Room Arena";
            PlayerSettings.SetApplicationIdentifier(
                NamedBuildTarget.Android, "com.arena.livingroomarena");

            // Quest is 64-bit only, and IL2CPP is required for ARM64.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            // Vulkan first; Quest 3 prefers it and it is where the driver work goes.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });

            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // A splash screen in VR is a black screen you cannot skip.
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.colorSpace = ColorSpace.Linear;

            // Standalone headset, not tethered.
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            EditorUserBuildSettings.buildAppBundle = false;
        }

        static void Finish(BuildReport report)
        {
            var s = report.summary;
            string msg =
                $"[Arena] Build {s.result} | {s.outputPath} | " +
                $"{s.totalSize / (1024f * 1024f):0.0} MB | {s.totalTime.TotalSeconds:0} s | " +
                $"{s.totalErrors} error(s), {s.totalWarnings} warning(s)";

            if (s.result == BuildResult.Succeeded)
            {
                Debug.Log(msg);
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError(msg);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
