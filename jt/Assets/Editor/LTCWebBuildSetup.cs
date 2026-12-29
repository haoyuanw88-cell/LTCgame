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
        WebGLCompressionFormat previousCompression = PlayerSettings.WebGL.compressionFormat;
        bool previousFallback = PlayerSettings.WebGL.decompressionFallback;
        WebGLTextureSubtarget previousTextures = EditorUserBuildSettings.webGLBuildSubtarget;
        Il2CppCodeGeneration previousCodeGeneration = PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.WebGL);
        try
        {
            PlayerSettings.WebGL.template = "PROJECT:LTCgame";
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

            Debug.Log($"[LTC Web] 已建立 {scenes.Length} 個場景的測試版。{report.summary.outputPath}");
        }
        finally
        {
            PlayerSettings.WebGL.template = previousTemplate;
            PlayerSettings.WebGL.compressionFormat = previousCompression;
            PlayerSettings.WebGL.decompressionFallback = previousFallback;
            EditorUserBuildSettings.webGLBuildSubtarget = previousTextures;
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, previousCodeGeneration);
        }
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
