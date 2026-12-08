#if UNITY_EDITOR_WIN
using UnityEditor;

internal static class LTCOllamaEditorStartup
{
    [InitializeOnLoadMethod]
    private static void Initialize()
    {
        LTCOllamaBootstrap.EnsureStarted();
    }
}
#endif
