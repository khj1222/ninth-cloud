using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Skyline.EditorTools
{
    /// Command-line and menu builds. The game builds itself at runtime (Boot.cs), so the scene is empty.
    public static class BuildScript
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Skyline/Build Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Build/Win/Skyline.exe");

        [MenuItem("Skyline/Build WebGL")]
        public static void BuildWebGL() => Build(BuildTarget.WebGL, "Build/WebGL");

        static void Build(BuildTarget target, string output)
        {
            EnsureScene();
            EnsureMaterial();
            PlayerSettings.productName = "Skyline";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.usePlayerLog = true;
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = target,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"[BUILD] {target} {s.result} errors={s.totalErrors} size={s.totalSize / 1024}KB time={s.totalTime.TotalSeconds:F0}s -> {output}");
            if (Application.isBatchMode && s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        /// Primitives use this material so the Standard shader is included in the player build.
        static void EnsureMaterial()
        {
            const string path = "Assets/Resources/SkylineLit.mat";
            if (File.Exists(path)) return;
            Directory.CreateDirectory("Assets/Resources");
            var m = new Material(Shader.Find("Standard")) { enableInstancing = true };
            m.SetFloat("_Glossiness", 0.15f);
            AssetDatabase.CreateAsset(m, path);
            AssetDatabase.SaveAssets();
        }

        static void EnsureScene()
        {
            if (File.Exists(ScenePath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
    }
}
