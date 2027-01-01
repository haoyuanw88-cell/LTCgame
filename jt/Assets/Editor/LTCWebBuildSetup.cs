#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class LTCWebBuildSetup
{
    [MenuItem("LTC/Web/建立完整網頁測試版")]
    public static void BuildTest()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            throw new BuildFailedException("請安裝與目前 Unity Editor 對應的 Web Build Support。");

        string[] scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .OrderByDescending(path => Path.GetFileNameWithoutExtension(path) == "LoginScene")
            .ToArray();

        if (scenes.Length == 0 || Path.GetFileNameWithoutExtension(scenes[0]) != "LoginScene")
            throw new BuildFailedException("請在建置場景清單中啟用 LoginScene。");

        string output = Environment.GetEnvironmentVariable("LTC_WEB_BUILD_OUTPUT");
        if (string.IsNullOrWhiteSpace(output))
            output = "Builds/Web/LTCgame";

        string previousTemplate = PlayerSettings.WebGL.template;
        bool previousHashes = PlayerSettings.WebGL.nameFilesAsHashes;
        WebGLCompressionFormat previousCompression = PlayerSettings.WebGL.compressionFormat;
        bool previousFallback = PlayerSettings.WebGL.decompressionFallback;
        WebGLTextureSubtarget previousTextures = EditorUserBuildSettings.webGLBuildSubtarget;
        Il2CppCodeGeneration previousCodeGeneration = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.WebGL);
        try
        {
            PlayerSettings.WebGL.template = "PROJECT:LTCgame";
            PlayerSettings.WebGL.nameFilesAsHashes = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSize);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                subtarget = (int)WebGLTextureSubtarget.ASTC,
                locationPathName = output,
                scenes = scenes
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("LTC Web 建置失敗：" + report.summary.result);

            WriteAppIcons(output);
            Debug.Log($"[LTC Web] 已建立 {scenes.Length} 個場景的測試版。{report.summary.outputPath}");
        }
        finally
        {
            PlayerSettings.WebGL.template = previousTemplate;
            PlayerSettings.WebGL.nameFilesAsHashes = previousHashes;
            PlayerSettings.WebGL.compressionFormat = previousCompression;
            PlayerSettings.WebGL.decompressionFallback = previousFallback;
            EditorUserBuildSettings.webGLBuildSubtarget = previousTextures;
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, previousCodeGeneration);
        }
    }

    private static void WriteAppIcons(string output)
    {
        const string source = "Assets/new LTC/遊戲素材/寵物高清/Resources/Pets/GachaUnified/cat.png";
        var cat = new Texture2D(2, 2);
        try
        {
            if (!cat.LoadImage(File.ReadAllBytes(source)))
                throw new BuildFailedException("無法讀取遊戲圖示：" + source);

            foreach (int size in new[] { 192, 512 })
            {
                var icon = new Texture2D(size, size, TextureFormat.RGB24, false);
                try
                {
                    Color paper = new Color32(244, 235, 217, 255);
                    for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        Color pixel = cat.GetPixelBilinear((x + .5f) / size, (y + .5f) / size);
                        icon.SetPixel(x, y, Color.Lerp(paper, pixel, pixel.a));
                    }
                    File.WriteAllBytes(Path.Combine(output, $"icon-{size}.png"), icon.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(icon); }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(cat); }
    }
}

internal sealed class LTCWebSceneSetup : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.WebGL)
            return;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null)
                    continue;

                Type type = component.GetType();
                if (type == typeof(Mediapipe.Unity.Screen))
                {
                    var screen = new SerializedObject(component).FindProperty("_screen");
                    if (screen?.objectReferenceValue is RawImage preview)
                        preview.enabled = false;
                    UnityEngine.Object.DestroyImmediate(component);
                }
                else if (type == typeof(HandMoleInteraction) ||
                         (type.Namespace?.StartsWith("Mediapipe.Unity.Sample", StringComparison.Ordinal) ?? false))
                {
                    UnityEngine.Object.DestroyImmediate(component);
                }
            }
        }
    }
}

internal sealed class LTCWebTutorialAssets : BuildPlayerProcessor
{
    public override void PrepareForBuild(BuildPlayerContext context)
    {
        if (context.BuildPlayerOptions.target != BuildTarget.WebGL)
            return;

        foreach (string name in new[] { "NumberOrderTutorial.mp4", "NumberSumTutorial.mp4" })
            context.AddAdditionalPathToStreamingAssets("Assets/Resources/" + name, "Tutorials/" + name);
    }
}
#endif
