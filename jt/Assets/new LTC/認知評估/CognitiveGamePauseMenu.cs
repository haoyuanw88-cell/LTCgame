using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 三款認知遊戲提供給共用暫停選單的最小介面。
/// </summary>
public interface ICognitiveGamePauseTarget
{
    bool IsAssessmentRunning { get; }
    void RestartCurrentItemAfterPause();
    void CancelCurrentAssessment();
}

/// <summary>
/// 暫停時凍結遊戲；恢復時捨棄未完成題，回到上一題完成後的計時邊界並換同難度新題。
/// </summary>
public sealed class CognitiveGamePauseMenu : MonoBehaviour
{
    public Button pauseButton;
    public GameObject pausePanel;
    public Button resumeButton;
    public Button homeButton;
    public TMP_Text messageText;
    public string gameHomeScene = "GameScene";

    public bool resumeKeepsProgress;
    public static bool IsGamePaused { get; private set; }
    float previousTimeScale = 1f;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPauseState() { IsGamePaused = false; }
    private ICognitiveGamePauseTarget pauseTarget;
    private bool isPaused;

    private void Awake()
    {
        ResolveTarget();
        if (pausePanel != null) pausePanel.SetActive(false);
        if (pauseButton != null) pauseButton.onClick.AddListener(OpenPauseMenu);
        if (resumeButton != null) resumeButton.onClick.AddListener(ResumeGame);
        if (homeButton != null) homeButton.onClick.AddListener(ReturnHomeWithoutSaving);
        if (pausePanel) MeadowUI.Pause(this);
        if (messageText != null)
        {
            messageText.text = resumeKeepsProgress ? "返回遊戲時，會保留目前進度，\n從暫停的位置繼續遊戲。\n回到主頁則不儲存本次紀錄。" :
                "返回遊戲時，會捨棄目前這一題，\n" +
                "恢復到上一題完成時的剩餘時間，\n" +
                "並重新產生相同難度的新題目。";
        }
        if (pausePanel != null) LTCLocalizedText.BindTree(pausePanel.transform);
    }

    private void AddSettingsButton()
    {
        if (pausePanel == null || resumeButton == null || homeButton == null) return;

        Transform controls = homeButton.transform.parent;
        if (controls.parent != pausePanel.transform || resumeButton.transform.parent != controls) return;

        Button settings = Instantiate(homeButton, controls, false);
        settings.name = "設定按鈕";
        settings.onClick = new Button.ButtonClickedEvent();
        var label = settings.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = "設定";

        PlacePauseButton(resumeButton, .08f, .36f);
        PlacePauseButton(settings, .37f, .63f);
        PlacePauseButton(homeButton, .64f, .92f);
        LTCGameSettingsPanel.AttachToPause(pausePanel, controls.gameObject, settings, LeaveAssessment);
    }

    private static void PlacePauseButton(Button button, float left, float right)
    {
        var rect = (RectTransform)button.transform;
        rect.anchorMin = new Vector2(left, .16f);
        rect.anchorMax = new Vector2(right, .36f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null) return;
        label.enableAutoSizing = true;
        label.fontSizeMin = 16f;
        label.fontSizeMax = 28f;
    }

    private void ResolveTarget()
    {
        MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);

        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour is ICognitiveGamePauseTarget target)
            {
                pauseTarget = target;
                return;
            }
        }
    }

    public void OpenPauseMenu()
    {
        if (isPaused) return;
        if (pauseTarget == null) ResolveTarget();
        if (pauseTarget == null || !pauseTarget.IsAssessmentRunning) return;

        previousTimeScale = Time.timeScale;
        isPaused = true;
        IsGamePaused = true;
        if (pausePanel != null)
        {
            pausePanel.SetActive(true);
            pausePanel.transform.SetAsLastSibling();
        }

        Time.timeScale = 0f;
    }

    public void ResumeGame()
    {
        if (!isPaused) return;

        Time.timeScale = previousTimeScale;
        IsGamePaused = false;
        pauseTarget?.RestartCurrentItemAfterPause();
        if (pausePanel != null) pausePanel.SetActive(false);
        isPaused = false;
    }

    public void ReturnHomeWithoutSaving()
    {
        LeaveAssessment();
        LTC.Mobile.LTCSceneLoader.LoadScene(gameHomeScene);
    }

    private void LeaveAssessment()
    {
        Time.timeScale = 1f;
        IsGamePaused = false;
        pauseTarget?.CancelCurrentAssessment();
        isPaused = false;
    }

    private void OnDisable()
    {
        if (!isPaused) return;
        Time.timeScale = previousTimeScale;
        IsGamePaused = false;
        isPaused = false;
        if (pausePanel != null) pausePanel.SetActive(false);
    }
}
