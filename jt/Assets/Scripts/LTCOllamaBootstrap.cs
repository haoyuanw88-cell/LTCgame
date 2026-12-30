using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public static class LTCOllamaBootstrap
{
    public const string DefaultModelName = "gemma3:4b";
    public const string AlternativeModelName = "llama3.2-vision:11b";
    public const int ContextLength = 4096;
    const string ModelKey = "LTC_Assistant_LocalModel";
    const string StandardHost = "127.0.0.1:11434";
    const string CompatibilityHost = "127.0.0.1:11444";
    const string CompatibilityVersion = "0.24.0";

    // Meta 使用可載入 mllama 的獨立服務，Gemma 沿用原本的 Ollama。
    public static string ApiUrl(string model, string operation) =>
        "http://" + (model == AlternativeModelName ? CompatibilityHost : StandardHost) + "/api/" + operation;

    // 僅允許已審核的本機視覺模型，忽略舊版或外部寫入的未知模型值。
    public static string SelectedModelName =>
        PlayerPrefs.GetString(ModelKey) == AlternativeModelName ? AlternativeModelName : DefaultModelName;

    public static void SwitchModel()
    {
        PlayerPrefs.SetString(ModelKey, SelectedModelName == DefaultModelName ? AlternativeModelName : DefaultModelName);
        PlayerPrefs.Save();
        EnsureStarted();
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    private static readonly object StartupLock = new();
    private static Task<bool> startupTask;
    private static Task<bool> compatibilityStartupTask;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void EnsureStarted() => _ = WaitUntilReadyAsync(SelectedModelName);

    public static Task<bool> WaitUntilReadyAsync(string model)
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        lock (StartupLock)
        {
            bool compatibility = model == AlternativeModelName;
            ref Task<bool> task = ref (compatibility ? ref compatibilityStartupTask : ref startupTask);
            if (task == null || task.IsCompleted)
                task = Task.Run(() => StartAsync(compatibility));
            return task;
        }
#else
        return Task.FromResult(false);
#endif
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    private static async Task<bool> StartAsync(bool compatibility)
    {
        try
        {
            string host = compatibility ? CompatibilityHost : StandardHost;
            string version = compatibility ? CompatibilityVersion : null;
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            {
                BaseAddress = new Uri("http://" + host),
                Timeout = TimeSpan.FromSeconds(60)
            };
            if (!await IsReadyAsync(client, version))
            {
                string executable = compatibility ? FindCompatibilityExecutable() : FindExecutable();
                if (executable == null)
                {
                    UnityEngine.Debug.LogWarning(compatibility
                        ? "找不到 Meta 模型所需的 Ollama " + CompatibilityVersion + "。"
                        : "找不到 Ollama，請先安裝。");
                    return false;
                }
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = "serve",
                    WorkingDirectory = Path.GetDirectoryName(executable),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                startInfo.EnvironmentVariables["OLLAMA_HOST"] = host;
                startInfo.EnvironmentVariables["OLLAMA_NO_CLOUD"] = "1";
                // 只允許 LTC 後台擴充功能的固定來源存取本機模型。
                if (compatibility) startInfo.EnvironmentVariables.Remove("OLLAMA_ORIGINS");
                else startInfo.EnvironmentVariables["OLLAMA_ORIGINS"] =
                    "chrome-extension://lachbdfpbhgddnfmncfmpccflfoobcji";
                // Keep the local service available across scene changes and editor Play sessions.
                using (Process.Start(startInfo)) { }
                DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                while (!await IsReadyAsync(client, version))
                {
                    if (DateTime.UtcNow >= deadline)
                        throw new TimeoutException("Ollama 服務啟動逾時");
                    await Task.Delay(250);
                }
            }

            // 實際提問時才載入已選模型，避免切換時在背景額外占用顯示記憶體。
            return true;
        }
        catch (Exception exception)
        {
            UnityEngine.Debug.LogWarning("Ollama 自動啟動未完成：" + exception.Message);
            return false;
        }
    }

    private static async Task<bool> IsReadyAsync(HttpClient client, string requiredVersion)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            using var response = await client.GetAsync("/api/version", timeout.Token);
            if (!response.IsSuccessStatusCode) return false;
            if (requiredVersion == null) return true;
            string json = await response.Content.ReadAsStringAsync();
            return Newtonsoft.Json.Linq.JObject.Parse(json)["version"]?.ToString() == requiredVersion;
        }
        catch (HttpRequestException) { return false; }
        catch (TaskCanceledException) { return false; }
    }

    private static string FindCompatibilityExecutable()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LTC-DevTools", "ollama-0.24", "ollama.exe");
        return File.Exists(path) ? path : null;
    }

    private static string FindExecutable()
    {
        string defaultPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Ollama", "ollama.exe");
        if (File.Exists(defaultPath)) return defaultPath;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string candidate = Path.Combine(Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"')), "ollama.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
#endif
}
