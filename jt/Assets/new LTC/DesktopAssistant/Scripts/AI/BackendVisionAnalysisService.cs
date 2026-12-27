using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LTC.Identity;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace LTC.DesktopAssistant.AI
{
    /// <summary>
    /// 將圖片送往 LTC 安全後端代理。Unity 只持有玩家 Access Token，
    /// 絕不持有或傳入 OpenAI API Key。
    /// </summary>
    public sealed class BackendVisionAnalysisService : IGameVisionAnalysisService
    {
        const string DefaultApiBaseUrl = "https://staging-hello-8shi.encr.app";
#if UNITY_EDITOR
        const string LocalEditorApi = "http://127.0.0.1:5077";
        const string LocalEditorPreference = "LTC_Assistant_UseLocalGemini";
        static readonly string LocalInstallationId = Guid.NewGuid().ToString("N");
        const string LocalTaigiPortPreference = "LTC_Assistant_LocalTaigiPort";
        static readonly System.Collections.Generic.Dictionary<string, (string Token, DateTimeOffset Expires)> LocalSessions = new();
#endif
        readonly VisionAnalysisSettings settings;

        public BackendVisionAnalysisService(VisionAnalysisSettings settings)
        {
            this.settings = settings;
        }

        public async Task<string> TranscribeAsync(byte[] wav, bool useTaigi, CancellationToken cancellationToken)
        {
            var (baseUrl, token) = await GetBackendSessionAsync(cancellationToken, useTaigi);
            // 台語使用獨立路徑，舊版後端會明確回報尚未支援。
            string path = useTaigi ? "/api/v1/assistant/transcribe/taigi" : "/api/v1/assistant/transcribe";
            if (!IsSafeEndpoint(baseUrl, path, out Uri endpoint))
                throw new InvalidOperationException("語音後端必須使用 HTTPS 或本機測試網址。");
            using var request = new UnityWebRequest(endpoint.AbsoluteUri, UnityWebRequest.kHttpVerbPOST);
            request.redirectLimit = 0;
            request.timeout = settings.requestTimeoutSeconds;
            request.uploadHandler = new UploadHandlerRaw(wav);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "audio/wav");
            request.SetRequestHeader("Authorization", "Bearer " + token);
            await SendAsync(request, cancellationToken);
            if (request.result != UnityWebRequest.Result.Success)
            {
#if UNITY_EDITOR
                if (request.responseCode == 401) LocalSessions.Remove(baseUrl);
#endif
                throw new InvalidOperationException(ReadBackendError(request.downloadHandler.text,
                    request.responseCode == 404
                        ? (useTaigi ? "目前後端尚未部署台語辨識。" : "目前後端尚未部署語音辨識。")
                        : "語音辨識未完成，請確認連線後重試。"));
            }
            return JObject.Parse(request.downloadHandler.text).Value<string>("transcript") ?? "";
        }

        public async Task<VisionAnalysisResult> AnalyzeAsync(byte[] jpegImage, string sourceName,
            string capturedAtUtc, CancellationToken cancellationToken) =>
            await AnalyzeAsync(jpegImage, sourceName, capturedAtUtc, null, cancellationToken);

        public async Task<VisionAnalysisResult> AnalyzeAsync(byte[] jpegImage, string sourceName,
            string capturedAtUtc, string question, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            return await OllamaVisionAnalysis.AnalyzeAsync(jpegImage, question, settings.requestTimeoutSeconds, cancellationToken);
#else
            if (jpegImage == null || jpegImage.Length == 0)
                throw new ArgumentException("沒有可分析的 JPEG 圖片。");
            var (baseUrl, accessToken) = await GetBackendSessionAsync(cancellationToken);

            var payload = new VisionAnalysisRequest
            {
                requestId = Guid.NewGuid().ToString("N"),
                sourceName = sourceName ?? string.Empty,
                capturedAtUtc = capturedAtUtc ?? string.Empty,
                question = question,
                imageBase64 = Convert.ToBase64String(jpegImage)
            };
            string path = string.IsNullOrWhiteSpace(settings.backendPath)
                ? "/api/v1/assistant/analyze"
                : "/" + settings.backendPath.Trim().TrimStart('/');
            if (!IsSafeEndpoint(baseUrl, path, out Uri endpoint))
                throw new InvalidOperationException("畫面分析後端必須使用 HTTPS，或使用本機測試網址。");
            byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

            using var request = new UnityWebRequest(endpoint.AbsoluteUri, UnityWebRequest.kHttpVerbPOST);
            // 截圖與玩家 Token 只會送到設定的端點。
            request.redirectLimit = 0;
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = settings.requestTimeoutSeconds;
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + accessToken);

            await SendAsync(request, cancellationToken);

            if (request.result != UnityWebRequest.Result.Success)
            {
#if UNITY_EDITOR
                if (request.responseCode == 401) LocalSessions.Remove(baseUrl);
#endif
                string message = request.responseCode switch
                {
                    0 => "無法連線至分析後端：" + request.error,
                    401 => "玩家登入已失效，請重新登入或再試一次。",
                    404 => "此後端尚未部署 AI 畫面分析端點。",
                    429 => ReadBackendError(request.downloadHandler.text, "請求太頻繁，請稍後再試。"),
                    _ => ReadBackendError(request.downloadHandler.text, "分析後端回應錯誤。")
                };
                throw new InvalidOperationException(message);
            }

            return ParseResponse(request.downloadHandler.text);
#endif
        }

        static async Task<(string BaseUrl, string Token)> GetBackendSessionAsync(CancellationToken cancellationToken, bool useTaigi = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
#if UNITY_EDITOR
            // 本機開發使用獨立訪客。
            if (UnityEditor.EditorPrefs.GetBool(LocalEditorPreference))
            {
                // 台語服務可用獨立的本機 LTC API 測試，並沿用訪客登入。
                int taigiPort = useTaigi ? UnityEditor.EditorPrefs.GetInt(LocalTaigiPortPreference) : 0;
                string localApi = taigiPort is > 0 and <= 65535
                    ? "http://127.0.0.1:" + taigiPort.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : LocalEditorApi;
                return (localApi, await GetLocalAccessTokenAsync(localApi, cancellationToken));
            }
#else
            await Task.CompletedTask;
#endif
            string token = PlayerIdentityService.Current.AccessToken;
            if (string.IsNullOrWhiteSpace(token))
                throw new InvalidOperationException("請先登入玩家帳號，再使用 AI 助理。");
            return (PlayerPrefs.GetString(PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,
                DefaultApiBaseUrl).Trim().TrimEnd('/'), token);
        }

#if UNITY_EDITOR
        static async Task<string> GetLocalAccessTokenAsync(string baseUrl, CancellationToken cancellationToken)
        {
            if (LocalSessions.TryGetValue(baseUrl, out var session) && session.Expires > DateTimeOffset.UtcNow.AddMinutes(1))
                return session.Token;

            using var request = new UnityWebRequest(baseUrl + "/api/v2/auth/guest", UnityWebRequest.kHttpVerbPOST);
            request.redirectLimit = 0;
            request.timeout = 10;
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(
                "{\"installationUid\":\"" + LocalInstallationId + "\"}"));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            await SendAsync(request, cancellationToken);
            if (request.result != UnityWebRequest.Result.Success)
                throw new InvalidOperationException("本機 AI 後端無法登入，請確認 LTC API 與測試資料庫正在執行。");
            var response = JObject.Parse(request.downloadHandler.text);
            string localAccessToken = response.Value<string>("accessToken");
            if (string.IsNullOrWhiteSpace(localAccessToken) ||
                !DateTimeOffset.TryParse(response["expiresAtUtc"]?.ToString(), out var expires))
                throw new InvalidOperationException("本機 AI 後端回傳的登入資料不完整。");
            LocalSessions[baseUrl] = (localAccessToken, expires);
            return localAccessToken;
        }
#endif

        internal static async Task SendAsync(UnityWebRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            while (!operation.isDone)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    request.Abort();
                    cancellationToken.ThrowIfCancellationRequested();
                }
                await Task.Yield();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        // 驗證原始回應中的欄位，避免反序列化的預設值掩蓋空回應。
        internal static VisionAnalysisResult ParseResponse(string json)
        {
            const string invalidResponse = "後端沒有回傳有效的結構化分析 JSON。";
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException(invalidResponse);

            JObject analysis;
            try
            {
                analysis = JObject.Parse(json);
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException(invalidResponse, exception);
            }

            if (analysis.ContainsKey("success") || analysis.ContainsKey("analysis"))
            {
                if (analysis["success"]?.Type != JTokenType.Boolean)
                    throw new InvalidOperationException(invalidResponse);
                if (!analysis.Value<bool>("success"))
                    throw new InvalidOperationException("後端分析失敗：" + SafeError(analysis["error"]?.ToString()));
                analysis = analysis["analysis"] as JObject;
            }

            // 保留直接回傳分析物件的相容性，核心欄位必須明確出現在回應中。
            JToken confidence = analysis?["overallConfidence"];
            if (analysis?["schemaVersion"]?.Type != JTokenType.String ||
                analysis.Value<string>("schemaVersion") != "1.0" ||
                analysis["summary"]?.Type != JTokenType.String ||
                string.IsNullOrWhiteSpace(analysis.Value<string>("summary")) ||
                (confidence?.Type != JTokenType.Float && confidence?.Type != JTokenType.Integer) ||
                analysis["uncertain"]?.Type != JTokenType.Boolean)
                throw new InvalidOperationException(invalidResponse);

            float score = confidence.Value<float>();
            if (float.IsNaN(score) || score < 0f || score > 1f)
                throw new InvalidOperationException(invalidResponse);

            try
            {
                return JsonUtility.FromJson<VisionAnalysisResult>(analysis.ToString(Formatting.None));
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException(invalidResponse, exception);
            }
        }

        internal static bool IsSafeEndpoint(string baseUrl, string path, out Uri endpoint)
        {
            endpoint = null;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri origin) ||
                !string.IsNullOrEmpty(origin.UserInfo) || !string.IsNullOrEmpty(origin.Query) ||
                !string.IsNullOrEmpty(origin.Fragment) ||
                (origin.Scheme != Uri.UriSchemeHttps && (origin.Scheme != Uri.UriSchemeHttp || !origin.IsLoopback)))
                return false;
            return Uri.TryCreate(origin.AbsoluteUri.TrimEnd('/') + path, UriKind.Absolute, out endpoint);
        }

        static string SafeError(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "沒有錯誤內容";
            string trimmed = message.Trim();
            return trimmed.Length <= 240 ? trimmed : trimmed.Substring(0, 240) + "…";
        }

        static string ReadBackendError(string json, string fallback)
        {
            if (string.IsNullOrWhiteSpace(json)) return fallback;
            try
            {
                JToken error = JObject.Parse(json)["error"];
                if (error?.Type == JTokenType.String && !string.IsNullOrWhiteSpace(error.Value<string>()))
                    return SafeError(error.Value<string>());
            }
            catch (JsonException) { }
            return fallback;
        }
    }
}
