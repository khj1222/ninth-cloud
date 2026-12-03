using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NinthCloud.EditorTools
{
    /// Command-line and menu builds. The game builds itself at runtime (Boot in Game.cs), so the scene is empty.
    public static class BuildScript
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Ninth Cloud/Build Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Build/Win/NinthCloud.exe");

        static void Build(BuildTarget target, string output)
        {
            EnsureScene();
            EnsureMaterial("Assets/Resources/NinthLit.mat", "Standard", 0.15f);
            EnsureMaterial("Assets/Resources/NinthSky.mat", "Unlit/Texture", -1f);
            EnsureIcon();
            PlayerSettings.productName = "Ninth Cloud";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.show = false; // ignored where the licence requires the splash
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.03f, 0.05f, 0.11f);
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

        /// Materials in Resources make sure their shaders are included in the player build.
        static void EnsureMaterial(string path, string shader, float gloss)
        {
            if (File.Exists(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var m = new Material(Shader.Find(shader));
            if (gloss >= 0) m.SetFloat("_Glossiness", gloss);
            AssetDatabase.CreateAsset(m, path);
            AssetDatabase.SaveAssets();
        }

        /// App icon drawn from code: a gold stepped skyscraper silhouette with a spire on night blue.
        static void EnsureIcon()
        {
            const string path = "Assets/Editor/Icon.png";
            if (!File.Exists(path))
            {
                const int n = 256;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var bg = new Color(0.04f, 0.07f, 0.15f); var gold = new Color(1f, 0.79f, 0.36f); var lit = new Color(1f, 0.93f, 0.7f);
                float c = n / 2f;
                bool In(float x, float y, float x0, float x1, float y0, float y1) => x >= x0 && x < x1 && y >= y0 && y < y1;
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float qx = Mathf.Max(Mathf.Abs(x + 0.5f - c) - (c - 48), 0), qy = Mathf.Max(Mathf.Abs(y + 0.5f - c) - (c - 48), 0);
                        float tile = Mathf.Clamp01(48 - Mathf.Sqrt(qx * qx + qy * qy));
                        var col = Color.Lerp(bg, new Color(0.10f, 0.12f, 0.26f), y / (float)n);
                        // tower: podium, shaft, two setbacks, spire (y grows upwards)
                        bool tower = In(x, y, 70, 186, 28, 56) || In(x, y, 92, 164, 56, 170) || In(x, y, 104, 152, 170, 196) || In(x, y, 116, 140, 196, 214) || In(x, y, 125, 131, 214, 236);
                        if (tower)
                        {
                            col = gold;
                            bool window = y >= 62 && y < 166 && x >= 98 && x < 158 && (x - 98) % 12 < 6 && (y - 62) % 12 < 6;
                            if (window) col = ((x / 12 + y / 12) % 3 == 0) ? lit : new Color(0.55f, 0.38f, 0.12f);
                        }
                        col.a = tile;
                        t.SetPixel(x, y, col);
                    }
                File.WriteAllBytes(path, t.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (icon != null) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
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
