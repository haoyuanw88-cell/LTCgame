using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using LTCCognitiveAssessment;

public class NumberOrderPoolGameManager : MonoBehaviour, ICognitiveGamePauseTarget
{
    [Header("預先排好的數字按鈕")]
    public List<Button> numberButtons = new List<Button>();

    [Header("按鈕隨機圖片")]
    public List<Sprite> buttonSprites = new List<Sprite>();

    [Header("UI")]
    public TMP_Text scoreText;
    public TMP_Text timerText;
    public TMP_Text difficultyText;
    public GameObject resultPanel;
    public TMP_Text resultTitleText;
    public TMP_Text resultSummaryText;
    public TMP_Text resultText;
    public TMP_Text resultNoteText;

    [Header("錯誤提示")]
    public GameObject wrongImage;
    public float wrongImageShowTime = 0.5f;

    [Header("Game Settings")]
    public float gameTime = 60f;
    public int scorePerCorrect = 10;
    public int wrongPenalty = 5;

    [Header("金幣獎勵")]
    public int coinPerCorrectClick = 1;
    public int coinPerCompletedRound = 2;

    [Header("Number Settings")]
    public int startNumberCount = 3;
    public int maxNumberCount = 8;
    public int positiveMin = 1;
    public int positiveMax = 30;
    public int negativeMin = -20;
    public int negativeStartRound = 5;

    [Header("漸進難度（長者友善）")]
    [Tooltip("每隔幾關才增加一個數字，避免難度跳升過快。")]
    public int roundsPerNumberIncrease = 2;

    private float timeLeft;
    private int score = 0;
    private int round = 1;
    private int correctClickCount = 0;
    private int wrongClickCount = 0;
    private int currentTargetIndex = 0;
    private int earnedCoins = 0;

    private readonly List<Button> activeRoundButtons = new List<Button>();
    private readonly List<int> currentNumbers = new List<int>();
    private readonly List<int> sortedNumbers = new List<int>();

    private bool isGameRunning = false;
    private bool isShowingWrong = false;
    private string assessmentSessionId;
    private int randomSeed;
    private float trialStartTime;
    private float roundStartTime;
    private float blockedSeconds;
    private int trialIndex;
    private float pauseCheckpointTimeLeft;
    private int pauseCheckpointTrialCount;
    private int pauseCheckpointTrialIndex;
    private int pauseCheckpointScore;
    private int pauseCheckpointCorrectClicks;
    private int pauseCheckpointWrongClicks;
    private int pauseCheckpointRound;
    private LTCVideoTutorialView tutorialView;

    public bool IsAssessmentRunning => isGameRunning;
    public bool IsTutorialOpen => tutorialView != null && tutorialView.gameObject.activeSelf;

    void Start()
    {
        if (wrongImage != null)
        {
            wrongImage.SetActive(false);
        }

        HideAllButtons();
        if (resultPanel != null) resultPanel.SetActive(false);
        if (LTCGameSettings.TutorialsEnabled)
            tutorialView = LTCVideoTutorialView.Create(transform, "數字由小到大教學", "NumberOrderTutorial", CloseTutorial);
        else
            StartGame();
    }

    public void CloseTutorial()
    {
        if (!IsTutorialOpen) return;
        tutorialView.Hide();
        StartGame();
    }

    void Update()
    {
        if (!isGameRunning) return;

        timeLeft -= Time.deltaTime;

        if (timeLeft <= 0f)
        {
            timeLeft = 0f;
            EndGame();
        }

        UpdateUI();
    }

    public void StartGame()
    {
        if (tutorialView != null) tutorialView.Hide();
        if (!Mathf.Approximately(gameTime, 60f))
        {
            Debug.LogWarning("評估協定 3.0 固定正式測驗為 60 秒，已覆寫 Inspector 設定。");
            gameTime = 60f;
        }
        randomSeed = Random.Range(int.MinValue, int.MaxValue);
        Random.InitState(randomSeed);
        assessmentSessionId = CognitiveAssessmentService.BeginGame("number_order", CognitiveProtocolRegistry.ProtocolVersion);
        trialIndex = 0;
        score = 0;
        round = 1;
        correctClickCount = 0;
        wrongClickCount = 0;
        currentTargetIndex = 0;
        earnedCoins = 0;
        timeLeft = gameTime;
        isGameRunning = true;
        BindResultReturnButton();
        isShowingWrong = false;

        if (resultPanel != null)
        {
            resultPanel.SetActive(false);
        }

        if (wrongImage != null)
        {
            wrongImage.SetActive(false);
        }

        SavePauseCheckpoint();
        SpawnRound();
        UpdateUI();
    }

private void BindResultReturnButton()
    {
        if (resultPanel == null) return;
        Button returnButton = resultPanel.GetComponentInChildren<Button>(true);
        if (returnButton == null)
        {
            Debug.LogWarning("結算頁找不到返回主頁按鈕。");
            return;
        }
        returnButton.onClick.RemoveAllListeners();
        returnButton.onClick.AddListener(ReturnToMainMenu);
        TMP_Text label = returnButton.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.text = "返回主頁";
    }

    public void ReturnToMainMenu()
    {
        LTC.Mobile.LTCSceneLoader.LoadScene("GameScene");
    }


    void SpawnRound()
    {
        HideAllButtons();

        activeRoundButtons.Clear();
        currentNumbers.Clear();
        sortedNumbers.Clear();
        currentTargetIndex = 0;

        int numberCount = GetNumberCountForRound(round);
        numberCount = Mathf.Min(numberCount, numberButtons.Count);

        List<Button> availableButtons = new List<Button>(numberButtons);

        for (int i = 0; i < numberCount; i++)
        {
            int randomIndex = Random.Range(0, availableButtons.Count);
            Button selectedButton = availableButtons[randomIndex];
            availableButtons.RemoveAt(randomIndex);

            int number = GenerateUniqueNumber();

            currentNumbers.Add(number);
            activeRoundButtons.Add(selectedButton);

            SetupButton(selectedButton, number);
        }

        sortedNumbers.AddRange(currentNumbers);
        sortedNumbers.Sort();
        trialStartTime = Time.time;
        roundStartTime = Time.time;
        blockedSeconds = 0;
    }

    int GenerateUniqueNumber()
    {
        int number;
        int safety = 0;

        do
        {
            number = GenerateNumber();
            safety++;
        }
        while (currentNumbers.Contains(number) && safety < 100);

        return number;
    }

    int GenerateNumber()
    {
        bool allowNegative = round >= negativeStartRound;

        if (allowNegative && Random.value < 0.4f)
        {
            return Random.Range(negativeMin, 0);
        }

        return Random.Range(positiveMin, positiveMax + 1);
    }

    void SetupButton(Button button, int number)
    {
        if (button == null) return;

        button.gameObject.SetActive(true);
        button.interactable = true;

        Image image = button.GetComponent<Image>();
        if (image != null && buttonSprites != null && buttonSprites.Count > 0)
        {
            image.sprite = buttonSprites[Random.Range(0, buttonSprites.Count)];
        }

        TMP_Text text = button.GetComponentInChildren<TMP_Text>();
        if (text != null)
        {
            text.text = number.ToString();
            // 白字加深色描邊，在深色、淺色或花紋按鈕上都保持清楚。
            text.color = Color.white;
            text.fontStyle = FontStyles.Bold;
            text.outlineColor = new Color32(28, 42, 54, 255);
            text.outlineWidth = 0.25f;
        }

        button.navigation = new Navigation { mode = Navigation.Mode.None };

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            OnNumberClicked(number, button);
        });
    }

    void OnNumberClicked(int number, Button button)
    {
        if (!isGameRunning) return;
        if (isShowingWrong) return;
        if (currentTargetIndex >= sortedNumbers.Count) return;

        int targetNumber = sortedNumbers[currentTargetIndex];
        bool isCorrect = number == targetNumber;
        trialIndex++;
        CognitiveAssessmentService.RecordTrial(assessmentSessionId, new CognitiveTrialRecord
        {
            trialIndex = trialIndex,
            roundIndex = round,
            stepIndex = currentTargetIndex + 1,
            eventKind = "response",
            stimulusCount = activeRoundButtons.Count,
            randomSeed = randomSeed,
            difficulty = activeRoundButtons.Count,
            condition = round >= negativeStartRound ? "positive_and_negative" : "positive_only",
            stimulus = string.Join(",", currentNumbers),
            expectedAnswer = targetNumber.ToString(),
            userAnswer = number.ToString(),
            outcome = isCorrect ? TrialOutcome.Correct : TrialOutcome.Incorrect,
            reactionTimeMs = Mathf.RoundToInt((Time.time - trialStartTime) * 1000f),
            errorType = isCorrect ? "" : "sequence_error"
        });
        trialStartTime = Time.time;

        if (isCorrect)
        {
            score += scorePerCorrect;
            correctClickCount++;
            currentTargetIndex++;

            button.gameObject.SetActive(false);

            if (currentTargetIndex >= sortedNumbers.Count)
            {
                RecordRoundSummary(TrialOutcome.Correct, "");
                round++;
                SavePauseCheckpoint();
                SpawnRound();
            }
        }
        else
        {
            score -= wrongPenalty;
            wrongClickCount++;

            if (score < 0)
            {
                score = 0;
            }

            StartCoroutine(ShowWrongThenContinueRound());
        }

        UpdateUI();
    }

    void SavePauseCheckpoint()
    {
        pauseCheckpointTimeLeft = timeLeft;
        pauseCheckpointTrialCount = CognitiveAssessmentService.GetTrialCheckpoint(assessmentSessionId);
        pauseCheckpointTrialIndex = trialIndex;
        pauseCheckpointScore = score;
        pauseCheckpointCorrectClicks = correctClickCount;
        pauseCheckpointWrongClicks = wrongClickCount;
        pauseCheckpointRound = round;
    }

    public void RestartCurrentItemAfterPause()
    {
        if (!isGameRunning) return;
        CognitiveAssessmentService.RollbackToTrialCheckpoint(assessmentSessionId, pauseCheckpointTrialCount);
        StopAllCoroutines();
        timeLeft = pauseCheckpointTimeLeft;
        trialIndex = pauseCheckpointTrialIndex;
        score = pauseCheckpointScore;
        correctClickCount = pauseCheckpointCorrectClicks;
        wrongClickCount = pauseCheckpointWrongClicks;
        round = pauseCheckpointRound;
        isShowingWrong = false;
        if (wrongImage != null) wrongImage.SetActive(false);

        // 關卡編號不變，因此數量、正負數範圍與難度完全相同，只更換題目內容。
        SpawnRound();
        UpdateUI();
    }

    public void CancelCurrentAssessment()
    {
        if (tutorialView != null) tutorialView.Hide();
        isGameRunning = false;
        StopAllCoroutines();
        CognitiveAssessmentService.CancelGame(assessmentSessionId);
        assessmentSessionId = null;
    }

    int GetNumberCountForRound(int roundNumber)
    {
        int increaseEvery = Mathf.Max(1, roundsPerNumberIncrease);
        return Mathf.Min(startNumberCount + (Mathf.Max(1, roundNumber) - 1) / increaseEvery, maxNumberCount);
    }

    void RecordRoundSummary(TrialOutcome outcome, string error)
    {
        trialIndex++;
        CognitiveAssessmentService.RecordTrial(assessmentSessionId, new CognitiveTrialRecord {
            trialIndex=trialIndex, roundIndex=round, stepIndex=currentTargetIndex, eventKind="round_summary",
            randomSeed=randomSeed, difficulty=activeRoundButtons.Count, stimulusCount=activeRoundButtons.Count,
            condition=round>=negativeStartRound?"positive_and_negative":"positive_only", stimulus=string.Join(",",currentNumbers),
            expectedAnswer=string.Join(",",sortedNumbers), userAnswer=currentTargetIndex.ToString(), outcome=outcome,
            reactionTimeMs=Mathf.RoundToInt((Time.time-roundStartTime)*1000f), roundElapsedMs=Mathf.RoundToInt((Time.time-roundStartTime-blockedSeconds)*1000f),
            timedOut=outcome==TrialOutcome.Omitted, errorType=error
        });
    }

    IEnumerator ShowWrongThenContinueRound()
    {
        isShowingWrong = true;

        SetRoundButtonsInteractable(false);

        if (wrongImage != null)
        {
            wrongImage.SetActive(true);
        }

        float blockedStart = Time.time;
        yield return new WaitForSeconds(wrongImageShowTime);
        blockedSeconds += Time.time - blockedStart;

        if (wrongImage != null)
        {
            wrongImage.SetActive(false);
        }

        SetRoundButtonsInteractable(true);
        trialStartTime = Time.time;

        isShowingWrong = false;
    }

    void SetRoundButtonsInteractable(bool interactable)
    {
        for (int i = 0; i < activeRoundButtons.Count; i++)
        {
            if (activeRoundButtons[i] != null)
            {
                activeRoundButtons[i].interactable = interactable;
            }
        }
    }

    void HideAllButtons()
    {
        for (int i = 0; i < numberButtons.Count; i++)
        {
            if (numberButtons[i] != null)
            {
                numberButtons[i].gameObject.SetActive(false);
            }
        }
    }

    void UpdateUI()
    {
        if (scoreText != null)
        {
            scoreText.text = "分數：" + score;
        }

        if (timerText != null)
        {
            timerText.text = "時間：" + Mathf.CeilToInt(timeLeft);
        }

        if (difficultyText != null)
        {
            int count = GetNumberCountForRound(round);
            difficultyText.text = "第 " + round + " 關｜" + count + " 個數字｜請由小到大點選";
        }
    }

    void EndGame()
    {
        if (currentTargetIndex < sortedNumbers.Count) RecordRoundSummary(TrialOutcome.Omitted, "timeout");
        isGameRunning = false;
        HideAllButtons();

        if (wrongImage != null)
        {
            wrongImage.SetActive(false);
        }

        int completedRounds = Mathf.Max(0, round - 1);
        CognitiveGameResult cognitiveResult = CognitiveAssessmentService.CompleteGame(
            assessmentSessionId,
            CognitiveDomain.ProcessingSpeedVisualSearch,
            0f,
            GetNumberCountForRound(Mathf.Max(1, round)), score);
        earnedCoins = cognitiveResult.coins;


        if (resultPanel != null)
        {
            resultPanel.SetActive(false);
            MeadowUI.Result(1,$"{score} 分　金幣 +{earnedCoins}",cognitiveResult,0,
            $"完成　{completedRounds} 關|依序點完所有數字才算完成。",$"錯誤　{wrongClickCount} 次|沒有按順序點選的次數。",$"正確點擊　{correctClickCount} 次|依順序點中的數字總數。","完成總時間　"+(completedRounds>0?(cognitiveResult.primaryOutcome/1000f).ToString("0.00")+" 秒":"—")+"|只加總完成回合的時間，請在相同關數及難度下比較。");
        }

        if (resultTitleText != null) resultTitleText.text = "本次測驗完成";
        if (resultSummaryText != null) resultSummaryText.text = "分數  " + score + "     金幣  +" + earnedCoins;
        if (resultText != null) resultText.text =
            "搜尋與排序表現\n完成關卡  " + completedRounds + " 關\n正確點擊  " + correctClickCount + " 次\n錯誤點擊  " + wrongClickCount + " 次";
        if (resultNoteText != null) resultNoteText.text =
            "處理速度與視覺搜尋｜" + cognitiveResult.ScoreLabel + "\n" + cognitiveResult.dataQualityNote;
    }
}
