using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public static class LTCOllamaBootstrap
{
    public const string DefaultModelName = "gemma3:4b";
    public const int ContextLength = 4096;

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    private static readonly object StartupLock = new();
    private static Task startupTask;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void EnsureStarted()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        lock (StartupLock)
        {
            if (startupTask == null || startupTask.IsCompleted)
                startupTask = Task.Run(StartAsync);
        }
#endif
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    private static async Task StartAsync()
    {
        try
        {
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false })
            {
                BaseAddress = new Uri("http://127.0.0.1:11434"),
                Timeout = TimeSpan.FromSeconds(60)
            };
            if (!await IsReadyAsync(client))
            {
                string executable = FindExecutable();
                if (executable == null)
                {
                    UnityEngine.Debug.LogWarning("找不到 Ollama，請先安裝；問答助手暫用固定文案。");
                    return;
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
                startInfo.EnvironmentVariables["OLLAMA_HOST"] = "127.0.0.1:11434";
                startInfo.EnvironmentVariables["OLLAMA_NO_CLOUD"] = "1";
                // 只允許 LTC 後台擴充功能的固定來源存取本機模型。
                startInfo.EnvironmentVariables["OLLAMA_ORIGINS"] =
                    "chrome-extension://lachbdfpbhgddnfmncfmpccflfoobcji";
                // Keep the local service available across scene changes and editor Play sessions.
                using (Process.Start(startInfo)) { }
                DateTime deadline = DateTime.UtcNow.AddSeconds(15);
                while (!await IsReadyAsync(client))
                {
                    if (DateTime.UtcNow >= deadline)
                        throw new TimeoutException("Ollama 服務啟動逾時");
                    await Task.Delay(250);
                }
            }

            using var body = new StringContent(
                "{\"model\":\"" + DefaultModelName + "\",\"messages\":[],\"stream\":false," +
                "\"keep_alive\":\"10m\",\"options\":{\"num_ctx\":" + ContextLength + "}}",
                Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("/api/chat", body);
            response.EnsureSuccessStatusCode();
            UnityEngine.Debug.Log("本機 Ollama 已就緒，已預載 " + DefaultModelName);
        }
        catch (Exception exception)
        {
            UnityEngine.Debug.LogWarning("Ollama 自動啟動或預載未完成，助手暫用固定文案：" + exception.Message);
        }
    }

    private static async Task<bool> IsReadyAsync(HttpClient client)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            using var response = await client.GetAsync("/api/version", timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (TaskCanceledException) { return false; }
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
