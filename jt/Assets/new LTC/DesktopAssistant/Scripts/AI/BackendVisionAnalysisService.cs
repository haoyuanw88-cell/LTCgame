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
        readonly VisionAnalysisSettings settings;

        public BackendVisionAnalysisService(VisionAnalysisSettings settings)
        {
            this.settings = settings;
        }

        public async Task<VisionAnalysisResult> AnalyzeAsync(byte[] jpegImage, string sourceName,
            string capturedAtUtc, CancellationToken cancellationToken) =>
            await AnalyzeAsync(jpegImage, sourceName, capturedAtUtc, null, cancellationToken);

        public async Task<VisionAnalysisResult> AnalyzeAsync(byte[] jpegImage, string sourceName,
            string capturedAtUtc, string question, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (jpegImage == null || jpegImage.Length == 0)
                throw new ArgumentException("沒有可分析的 JPEG 圖片。");
            string accessToken = PlayerIdentityService.Current.AccessToken;
            if (string.IsNullOrWhiteSpace(accessToken))
                throw new InvalidOperationException("請先登入玩家帳號，再使用 AI 畫面分析。");

            var payload = new VisionAnalysisRequest
            {
                requestId = Guid.NewGuid().ToString("N"),
                sourceName = sourceName ?? string.Empty,
                capturedAtUtc = capturedAtUtc ?? string.Empty,
                question = question,
                imageBase64 = Convert.ToBase64String(jpegImage)
            };
            string baseUrl = PlayerPrefs.GetString(
                PlayerIdentityService.ApiBaseUrlPlayerPrefsKey,
                DefaultApiBaseUrl).Trim().TrimEnd('/');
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

            if (request.result != UnityWebRequest.Result.Success)
            {
                string message = request.responseCode switch
                {
                    0 => "無法連線至分析後端：" + request.error,
                    401 => "玩家登入已失效，請重新登入後再分析。",
                    404 => "此後端尚未部署 AI 畫面分析端點。",
                    429 => ReadBackendError(request.downloadHandler.text, "請求太頻繁，請稍後再試。"),
                    _ => ReadBackendError(request.downloadHandler.text, "分析後端回應錯誤。")
                };
                throw new InvalidOperationException(message);
            }

            return ParseResponse(request.downloadHandler.text);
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
