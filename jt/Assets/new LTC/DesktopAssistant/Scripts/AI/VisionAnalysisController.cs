using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using LTC.DesktopAssistant.Capture;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LTC.DesktopAssistant.AI
{
    /// <summary>
    /// 接收有變化的擷取影格、限制分析頻率、編碼 JPEG、呼叫可替換服務並顯示結果。
    /// AI 只產生建議，不會控制任何遊戲。
    /// </summary>
    public sealed class VisionAnalysisController : MonoBehaviour
    {
        /// <summary>完成一次有效分析時通知提醒模組；失敗或取消時不觸發。</summary>
        public event Action<VisionAnalysisResult> AnalysisCompleted;
        public event Action AnalysisStarted;
        public event Action<string> AnalysisFailed;

        /// <summary>最近一次成功且已正規化的分析結果。</summary>
        public VisionAnalysisResult LatestResult { get; private set; }
        public Task<ScreenCaptureFrame> CaptureForQuestionAsync(CancellationToken token) =>
            captureController.CaptureForQuestionAsync(token);
        public string SelectedSourceName => captureController.SelectedSourceName;
        public void SelectNextSource() => captureController.SelectNextSource();
        public event Action AnalysisSourceChanged;
        public event Action AnalysisModeChanged;

        [SerializeField] VisionAnalysisSettings settings;
        [SerializeField] DesktopCaptureController captureController;
        [SerializeField] TMP_Text serviceModeLabel;
        [SerializeField] TMP_Text statusLabel;
        [SerializeField] TMP_Text summaryLabel;
        [SerializeField] TMP_Text detailsLabel;
        [SerializeField] TMP_Text rawJsonLabel;
        [SerializeField] Button analyzeButton;
        [SerializeField] Button automaticButton;
        [SerializeField] TMP_Text automaticButtonLabel;
        [SerializeField] Button serviceModeButton;

        ScreenCaptureFrame latestFrame;
        CancellationTokenSource lifetimeCancellation;
        CancellationTokenSource activeAnalysisCancellation;
        IGameVisionAnalysisService analysisService;
        Coroutine pendingAnalysisRoutine;
        float lastAnalysisTime = float.NegativeInfinity;
        bool automaticAnalysis;
        bool analysisInProgress;

        public bool AutomaticAnalysisEnabled => automaticAnalysis;
        bool useMockService;
        public bool IsUsingMockService => useMockService;

        void Awake()
        {
            useMockService = settings != null && settings.useMockService;
            lifetimeCancellation = new CancellationTokenSource();
            analyzeButton.onClick.AddListener(AnalyzeLatest);
            automaticButton.onClick.AddListener(ToggleAutomaticAnalysis);
            serviceModeButton.onClick.AddListener(ToggleServiceMode);
        }

        void Start()
        {
            captureController.FrameChanged += HandleFrameChanged;
            captureController.SourceChanged += HandleSourceChanged;
            RebuildService();
            statusLabel.text = "請先擷取一張有變化的畫面。";
            summaryLabel.text = "尚無分析結果。";
            detailsLabel.text = string.Empty;
            rawJsonLabel.text = string.Empty;
        }

        void OnDestroy()
        {
            if (captureController != null)
            {
                captureController.FrameChanged -= HandleFrameChanged;
                captureController.SourceChanged -= HandleSourceChanged;
            }
            if (analyzeButton != null) analyzeButton.onClick.RemoveListener(AnalyzeLatest);
            if (automaticButton != null) automaticButton.onClick.RemoveListener(ToggleAutomaticAnalysis);
            if (serviceModeButton != null) serviceModeButton.onClick.RemoveListener(ToggleServiceMode);
            lifetimeCancellation?.Cancel();
            lifetimeCancellation?.Dispose();
        }

        public void Configure(VisionAnalysisSettings value, DesktopCaptureController capture,
            TMP_Text serviceMode, TMP_Text status, TMP_Text summary, TMP_Text details,
            TMP_Text rawJson, Button analyze, Button automatic, TMP_Text automaticLabel,
            Button serviceButton)
        {
            settings = value;
            captureController = capture;
            serviceModeLabel = serviceMode;
            statusLabel = status;
            summaryLabel = summary;
            detailsLabel = details;
            rawJsonLabel = rawJson;
            analyzeButton = analyze;
            automaticButton = automatic;
            automaticButtonLabel = automaticLabel;
            serviceModeButton = serviceButton;
        }

        public void AnalyzeLatest()
        {
            if (latestFrame == null)
            {
                statusLabel.text = "尚未收到可分析的影格，請先按立即擷取。";
                return;
            }
            if (analysisInProgress) return;
            float remaining = settings.minimumAnalysisIntervalSeconds - (Time.unscaledTime - lastAnalysisTime);
            if (remaining > 0f)
            {
                statusLabel.text = "分析冷卻中，約 " + Mathf.CeilToInt(remaining) + " 秒後可再次分析。";
                SchedulePendingAnalysis(remaining);
                return;
            }
            CancelPendingAnalysis();
            _ = AnalyzeFrameAsync(latestFrame, lifetimeCancellation.Token);
        }

        public void ToggleAutomaticAnalysis()
        {
            automaticAnalysis = !automaticAnalysis;
            if (!automaticAnalysis) CancelPendingAnalysis();
            automaticButtonLabel.text = automaticAnalysis ? "停止自動分析" : "啟用自動分析";
            statusLabel.text = automaticAnalysis
                ? "自動分析已啟用，只處理有變化且通過冷卻時間的畫面。"
                : "自動分析已停止。";
            if (automaticAnalysis && latestFrame != null) AnalyzeLatest();
        }

        /// <summary>由最終設定頁明確啟用或停止自動分析。</summary>
        public void SetAutomaticAnalysis(bool enabled)
        {
            if (enabled != automaticAnalysis) ToggleAutomaticAnalysis();
        }

        public void ToggleServiceMode() => SetUseMockService(!useMockService);

        /// <summary>設定是否使用本機 Mock；真實模式仍只會呼叫安全後端代理。</summary>
        public void SetUseMockService(bool useMock)
        {
            if (useMockService == useMock) return;
            useMockService = useMock;
            CancelPendingAnalysis();
            activeAnalysisCancellation?.Cancel();
            ClearAnalysis();
            RebuildService();
            statusLabel.text = useMock
                ? "已切換為本機 Mock，不會上傳圖片。"
                : "已切換為安全後端代理；Unity 內沒有 OpenAI API Key。";
            AnalysisModeChanged?.Invoke();
        }

        void HandleFrameChanged(ScreenCaptureFrame frame)
        {
            latestFrame = frame;
            statusLabel.text = "已收到新影格：" + frame.SourceName;
            if (automaticAnalysis) AnalyzeLatest();
        }

        void HandleSourceChanged()
        {
            latestFrame = null;
            CancelPendingAnalysis();
            activeAnalysisCancellation?.Cancel();
            statusLabel.text = "已切換來源，請先擷取新畫面。";
            ClearAnalysis();
            AnalysisSourceChanged?.Invoke();
        }

        void ClearAnalysis()
        {
            LatestResult = null;
            summaryLabel.text = "尚無分析結果。";
            detailsLabel.text = string.Empty;
            rawJsonLabel.text = string.Empty;
        }

        async Task AnalyzeFrameAsync(ScreenCaptureFrame frame, CancellationToken lifetimeToken)
        {
            using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
            activeAnalysisCancellation = requestCancellation;
            CancellationToken cancellationToken = requestCancellation.Token;
            analysisInProgress = true;
            // 失敗的請求也計入間隔，避免後端離線時連續重送。
            lastAnalysisTime = Time.unscaledTime;
            analyzeButton.interactable = false;
            statusLabel.text = "正在壓縮畫面…";
            try
            {
                AnalysisStarted?.Invoke();
                byte[] jpeg = VisionFrameEncoder.EncodeJpeg(frame,
                    settings.maximumImageDimension, settings.jpegQuality);
                statusLabel.text = "正在分析 JPEG（" + (jpeg.Length / 1024f).ToString("0") + " KB）…";
                VisionAnalysisResult result = await analysisService.AnalyzeAsync(jpeg,
                    frame.SourceName, frame.CapturedAtUtc.ToString("O"), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                result.Normalize(settings.minimumConfidence);
                LatestResult = result;
                lastAnalysisTime = Time.unscaledTime;
                summaryLabel.text = VisionAnalysisPresenter.FormatSummary(result);
                detailsLabel.text = VisionAnalysisPresenter.FormatDetails(result, settings.minimumConfidence);
                rawJsonLabel.text = JsonUtility.ToJson(result, true);
                statusLabel.text = result.uncertain
                    ? "分析完成，但結果含不確定資訊，請勿當成事實。"
                    : "分析完成。AI 僅提供建議。";
                AnalysisCompleted?.Invoke(result);
            }
            catch (OperationCanceledException)
            {
                // 來源切換與場景卸載各自處理介面，不讓舊請求覆蓋狀態。
                if (this != null && !cancellationToken.IsCancellationRequested)
                    statusLabel.text = "分析已取消。";
            }
            catch (Exception exception)
            {
                if (this == null || cancellationToken.IsCancellationRequested) return;
                Debug.LogException(exception, this);
                statusLabel.text = "分析失敗：" + exception.Message;
                AnalysisFailed?.Invoke(exception.Message);
            }
            finally
            {
                activeAnalysisCancellation = null;
                analysisInProgress = false;
                if (this != null && !lifetimeToken.IsCancellationRequested)
                {
                    analyzeButton.interactable = true;
                    // 分析期間收到新影格時，結束後補跑最新一張，並沿用原本的冷卻。
                    if (automaticAnalysis && latestFrame != null && latestFrame != frame)
                        AnalyzeLatest();
                }
            }
        }

        void SchedulePendingAnalysis(float delay)
        {
            if (!automaticAnalysis || pendingAnalysisRoutine != null) return;
            pendingAnalysisRoutine = StartCoroutine(PendingAnalysis(delay));
        }

        void CancelPendingAnalysis()
        {
            if (pendingAnalysisRoutine == null) return;
            StopCoroutine(pendingAnalysisRoutine);
            pendingAnalysisRoutine = null;
        }

        IEnumerator PendingAnalysis(float delay)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(.1f, delay));
            pendingAnalysisRoutine = null;
            if (automaticAnalysis) AnalyzeLatest();
        }

        void RebuildService()
        {
            analysisService = useMockService
                ? new MockVisionAnalysisService()
                : new BackendVisionAnalysisService(settings);
            serviceModeLabel.text = useMockService
                ? "服務：本機 Mock JSON"
                : "服務：安全後端代理";
        }
    }
}
