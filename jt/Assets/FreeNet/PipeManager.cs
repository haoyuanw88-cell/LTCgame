using System;
using System.Collections;
using System.Collections.Generic;
using LTCCognitiveAssessment;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro; // ⭐ 新增：使用 TextMesh Pro 必備

public class PipeManager : MonoBehaviour, ICognitiveGamePauseTarget
{
    public bool IsAssessmentRunning => !isGameOver;
    public void RestartCurrentItemAfterPause() { }
    public void CancelCurrentAssessment() { isGameOver = true; StopAllCoroutines(); CognitiveAssessmentService.CancelGame(assessmentSessionId); assessmentSessionId = null; }

    public int width = 12;  
    public int height = 12; 
    [NonSerialized]
    public Blockin[,] allPipes;
    public GameObject winUI; 
    public bool isGameOver = false;

    [Header("關卡資料設定")]
    public PipeLevelData levelToLoad;
    public bool loadLevelOnStart = false;
    public bool clearScenePipesWhenLoading = true;
    public Transform levelRoot;
    public AudioClip defaultPipeRotateSound;
    public PipeLevelSelection levelSelection;
    public bool IsLevelSelectionOpen => levelSelection != null && levelSelection.IsOpen;

    [Header("終點提示設定")]
    public bool showEndpointHintOnStart = true;
    public string endpointHintObjectName = "GUI_2";

    [Header("Tutorial")]
    public bool showTutorialOnStart = true;
    public string tutorialBackgroundObjectName = "black_0";
    public string tutorialPreviousButtonObjectName = "arrowLeft_0";
    public string tutorialNextButtonObjectName = "arrowRight_0";
    public string tutorialCloseButtonObjectName = "cross_0";
    public string tutorialFirstPageObjectName = "10_0";
    public string tutorialSecondPageObjectName = "11_0";

    [Header("音效設定")]
    public AudioSource myAudioSource; 
    public AudioClip winSound;

    [Header("⭐ 遊戲數據 UI 設定")]
    public TextMeshProUGUI moveCountText;  // 拖入畫面上顯示步數的 TMPro
    public TextMeshProUGUI timerText;      // 拖入畫面上顯示時間的 TMPro
    public TextMeshProUGUI winResultText;  // 可選：直接顯示在過關視窗裡的綜合統計文字

    // 內部數據變數
    private int moveCount = 0;
    private int minimumMoves;
    private CognitiveGameResult resultV5;
    private float elapsedTime = 0f;
    private GameObject tutorialBackground;
    private LTCIllustratedTutorialView tutorialView;
    private GameObject tutorialPreviousButton;
    private GameObject tutorialNextButton;
    private GameObject tutorialCloseButton;
    private GameObject tutorialFirstPage;
    private GameObject tutorialSecondPage;
    private int tutorialPageIndex;
    private int trialIndex;
    private int randomSeed;
    private bool tutorialActive;
    // Keep subsequent levels quiet, but show teaching again on a new scene visit.
    // A static flag survives returning home and used to override the enabled setting.
    private bool tutorialShownThisVisit;
    private bool endpointHintPendingAfterTutorial;
    private bool assessmentCompleted;
    private string assessmentSessionId;

    public bool IsTutorialActive => tutorialActive;

    void Start()
    {
        ResetRunState();

        if (loadLevelOnStart && levelToLoad != null)
        {
            BuildLevelObjects(levelToLoad);
        }

        BuildPipeCache();

        // 初始化 UI 顯示
        UpdateUI();
        UpdateTimerUI();

        SetupTutorial();
        if (levelSelection != null)
        {
            levelSelection.Open();
            return;
        }
        if (showTutorialOnStart)
        {
            ShowTutorial();
        }
        else
        {
            CloseTutorial();
        }

        if (showEndpointHintOnStart)
        {
            ShowEndpointHintWhenReady();
        }

        CheckConnections();
    }

    public void LoadLevel(PipeLevelData newLevel)
    {
        if (newLevel == null)
        {
            Debug.LogWarning("LoadLevel failed: level data is null.");
            return;
        }

        CancelCurrentAssessment();
        LTCReturnHomeButton.Hide();
        levelToLoad = newLevel;
        ResetRunState();
        BuildLevelObjects(newLevel);
        BuildPipeCache();
        UpdateUI();
        UpdateTimerUI();
        SetupTutorial();
        if (showTutorialOnStart)
        {
            ShowTutorial();
        }
        else
        {
            CloseTutorial();
        }

        if (showEndpointHintOnStart)
        {
            ShowEndpointHintWhenReady();
        }
        CheckConnections();
    }

    private void ResetRunState()
    {
        isGameOver = false;
        moveCount = 0;
        elapsedTime = 0f;
        trialIndex = 0;
        randomSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        assessmentCompleted = false;
        assessmentSessionId = null;

        if (winUI != null)
        {
            winUI.SetActive(false);
        }
    }

    private void BuildLevelObjects(PipeLevelData level)
    {
        levelRoot = PipeLevelSceneBuilder.BuildLevel(level, levelRoot, clearScenePipesWhenLoading, null, defaultPipeRotateSound);
        width = level.width;
        height = level.height;
    }

    private void BuildPipeCache()
    {
        allPipes = new Blockin[width, height];
        
        Blockin[] pipes = UnityEngine.Object.FindObjectsByType<Blockin>(FindObjectsInactive.Include);
        
        foreach (var p in pipes)
        {
            if (!p.gameObject.activeInHierarchy) continue;
            if (p.x >= 0 && p.x < width && p.y >= 0 && p.y < height)
            {
                allPipes[p.x, p.y] = p;
            }
            else
            {
                Debug.LogError($"[座標錯誤] 水管 {p.name} 在 ({p.x}, {p.y})，超出範圍或為負數！請移動它。");
            }
        }
        // Snapshot the real initial layout, including locks. No scene objects enter the search.
        var tiles = new int[width*height];
        foreach (var pipe in allPipes)
        {
            if (!pipe) continue;
            int tile = 0;
            for (int d=0; d<4; d++) if (pipe.openings[d]) tile |= 1<<d;
            if (pipe.isStartingPipe) tile |= 16;
            if (pipe.isEndingPipe) tile |= 32;
            if (pipe.IsRotationLocked()) tile |= 64;
            if (PipeLevelUtility.NormalizeFlowColor(pipe.pipeColor)==PipeFlowColor.Red) tile |= 128;
            tiles[pipe.x*height+pipe.y] = tile;
        }
        minimumMoves = PipeMinimum.Solve(tiles, height);
    }

    private void ShowEndpointHint()
    {
        GameObject hintObject = FindHintObject(endpointHintObjectName);
        List<Blockin> endpointPipes = FindEndpointPipes();

        if (hintObject != null && endpointPipes.Count > 0)
        {
            EndpointHint.PlayAll(hintObject, endpointPipes);
        }
    }

    private void ShowEndpointHintWhenReady()
    {
        if (tutorialActive)
        {
            endpointHintPendingAfterTutorial = true;
            return;
        }

        endpointHintPendingAfterTutorial = false;
        ShowEndpointHint();
    }

    private GameObject FindHintObject(string hintName)
    {
        if (string.IsNullOrWhiteSpace(hintName))
        {
            return null;
        }

        GameObject activeObject = GameObject.Find(hintName);
        if (activeObject != null)
        {
            return activeObject;
        }

        Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform candidate = transforms[i];
            if (candidate != null && candidate.name == hintName)
            {
                return candidate.gameObject;
            }
        }

        return null;
    }

    private List<Blockin> FindEndpointPipes()
    {
        List<Blockin> endpointPipes = new List<Blockin>();
        if (allPipes == null)
        {
            return endpointPipes;
        }

        foreach (var pipe in allPipes)
        {
            if (pipe != null && pipe.isEndingPipe)
            {
                endpointPipes.Add(pipe);
            }
        }

        return endpointPipes;
    }

    void Update()
    {
        if (CognitiveGamePauseMenu.IsGamePaused || IsLevelSelectionOpen) return;
        HandleTutorialInput();

        // 如果遊戲還沒結束，就持續累加時間
        if (!isGameOver && !tutorialActive)
        {
            elapsedTime += Time.deltaTime;
            UpdateTimerUI();
        }
    }

    // ⭐ 新增：提供給 Blockin 呼叫的方法
    public void AddMoveCount()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (isGameOver) return;
        moveCount++;
        RecordPipeMove();
        UpdateUI();
    }

    private void StartAssessmentIfNeeded()
    {
        if (!string.IsNullOrEmpty(assessmentSessionId))
        {
            return;
        }

        assessmentSessionId = CognitiveAssessmentService.BeginGame(
            "pipe_connection",
            CognitiveProtocolRegistry.ProtocolVersion);
    }

    private void RecordPipeMove()
    {
        if (string.IsNullOrEmpty(assessmentSessionId))
        {
            return;
        }

        trialIndex++;
        CognitiveAssessmentService.RecordTrial(assessmentSessionId, new CognitiveTrialRecord
        {
            trialIndex = trialIndex,
            roundIndex = 1,
            stepIndex = moveCount,
            eventKind = "selection",
            randomSeed = randomSeed,
            difficulty = Mathf.Max(1, width * height),
            stimulusCount = width * height,
            condition = "pipe_rotation",
            stimulus = "moves=" + moveCount,
            expectedAnswer = "connect_start_to_end",
            userAnswer = "rotate_pipe",
            outcome = TrialOutcome.ValidAction,
            reactionTimeMs = Mathf.RoundToInt(elapsedTime * 1000f),
            actionCount = moveCount
        });
    }

    // ⭐ 新增：即時更新步數 UI
    private void UpdateUI()
    {
        if (moveCountText != null)
        {
            moveCountText.text = $"步數：{moveCount}";
        }
    }

    // ⭐ 新增：即時更新時間 UI (將秒數轉為 00:00 格式)
    private void UpdateTimerUI()
    {
        if (timerText != null)
        {
            int minutes = Mathf.FloorToInt(elapsedTime / 60f);
            int seconds = Mathf.FloorToInt(elapsedTime % 60f);
            timerText.text = string.Format("時間：{0:00}:{1:00}", minutes, seconds);
        }
    }

    public void CheckConnections()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (isGameOver) return;

        foreach (var p in allPipes)
        {
            if (p == null)
            {
                continue;
            }

            p.ClearFlow();
            if (p.isStartingPipe)
            {
                p.SetFlowColor(p.pipeColor);
            }
        }

        Queue<Blockin> checkQueue = new Queue<Blockin>();
        foreach (var p in allPipes)
        {
            if (p != null && p.isStartingPipe) checkQueue.Enqueue(p);
        }

        while (checkQueue.Count > 0)
        {
            Blockin current = checkQueue.Dequeue();
            CheckNeighbor(current, 0, 0, 1, checkQueue);  // 上
            CheckNeighbor(current, 1, 1, 0, checkQueue);  // 右
            CheckNeighbor(current, 2, 0, -1, checkQueue); // 下
            CheckNeighbor(current, 3, -1, 0, checkQueue); // 左
        }

        bool hasEndingPipe = false;
        bool gameWin = true;
        foreach (var p in allPipes)
        {
            if (p != null)
            {
                p.UpdateVisual();
                if (p.isEndingPipe)
                {
                    hasEndingPipe = true;
                    PipeFlowColor requiredColor = PipeLevelUtility.NormalizeFlowColor(p.pipeColor);
                    if (!p.hasWater || p.currentFlowColor != requiredColor)
                    {
                        gameWin = false;
                    }
                }
            }
        }

        if (hasEndingPipe && gameWin) { WinGame(); }
    }

    void CheckNeighbor(Blockin curr, int dir, int dx, int dy, Queue<Blockin> queue)
    {
        PipeFlowColor flowColor = curr.currentFlowColor;
        if (flowColor == PipeFlowColor.None)
        {
            return;
        }

        int nx = curr.x + dx;
        int ny = curr.y + dy;

        if (nx >= 0 && nx < width && ny >= 0 && ny < height)
        {
            Blockin neighbor = allPipes[nx, ny];
            if (neighbor != null) 
            {
                int oppositeDir = (dir + 2) % 4; 

                if (curr.openings[dir] && neighbor.openings[oppositeDir] && neighbor.CanAcceptFlow(flowColor))
                {
                    if (!neighbor.hasWater)
                    {
                        neighbor.SetFlowColor(flowColor);
                        queue.Enqueue(neighbor);
                        Debug.DrawLine(curr.transform.position, neighbor.transform.position, flowColor == PipeFlowColor.Red ? Color.red : Color.cyan, 1f);
                    }
                }
            }
        }
    }

    void WinGame()
    {
        if (isGameOver) return;
        StartAssessmentIfNeeded();
        isGameOver = true;
        CompleteAssessment();
        if (myAudioSource != null && winSound != null) myAudioSource.PlayOneShot(winSound);
        if (levelSelection != null)
        {
            levelSelection.ShowCompletion(false);
            int tier = levelSelection.SelectedIndex + 1;
            MeadowUI.Celebrate($"第 {tier} 關成功接通！", $"{moveCount} 步完成　用時 {elapsedTime:0.0} 秒", () =>
            {
                if (this && isGameOver && levelSelection && !levelSelection.IsOpen) ShowResults();
            });
            return;
        }
        ShowResults();
        
        // ⭐ 新增：過關時計算最終時間並顯示在結算畫面上
        if (winResultText != null)
        {
            int minutes = Mathf.FloorToInt(elapsedTime / 60f);
            int seconds = Mathf.FloorToInt(elapsedTime % 60f);
            string timeStr = string.Format("{0:00}:{1:00}", minutes, seconds);
            
            winResultText.text = $"過關！\n步數：{moveCount}\n時間：{timeStr}";
        }

        if (winUI != null) {
            winUI.SetActive(true);
            StartCoroutine(PopUpEffect(winUI.transform));
        }

        LTCReturnHomeButton.Show();
    }

    private void CompleteAssessment()
    {
        if (assessmentCompleted || string.IsNullOrEmpty(assessmentSessionId))
        {
            return;
        }

        assessmentCompleted = true;
        CognitiveAssessmentService.RecordTrial(assessmentSessionId, new CognitiveTrialRecord
        {
            trialIndex = ++trialIndex,
            roundIndex = 1,
            stepIndex = moveCount,
            eventKind = "round_summary",
            randomSeed = randomSeed,
            difficulty = Mathf.Max(1, width * height),
            stimulusCount = width * height,
            condition = "pipe_completion",
            stimulus = "width=" + width + "|height=" + height,
            expectedAnswer = "connected",
            userAnswer = "connected",
            outcome = TrialOutcome.Correct,
            reactionTimeMs = Mathf.RoundToInt(elapsedTime * 1000f),
            roundElapsedMs = Mathf.RoundToInt(elapsedTime * 1000f),
            actionCount = moveCount,
            minimumActionCount = minimumMoves
        });
        resultV5 = CognitiveAssessmentService.CompleteGame(
            assessmentSessionId,
            CognitiveDomain.VisuospatialAbility,
            0f,
            moveCount,moveCount,levelSelection?levelSelection.SelectedIndex+1:0);
    }

    private void ShowResults()
    {
        MeadowUI.Result(5,$"接通！ 金幣 +{resultV5.coins}",resultV5,levelSelection?levelSelection.SelectedIndex+1:0,$"步數　{moveCount} 步|旋轉水管的總步數，同一關卡步數較少代表操作較精簡。",$"用時　{elapsedTime:0.0} 秒|從開始到接通的遊戲時間，包含觀察與操作。");
    }

    IEnumerator PopUpEffect(Transform target)
    {
        float duration = 0.3f;
        float elapsed = 0f;
        target.localScale = Vector3.zero;
        while (elapsed < duration) {
            elapsed += Time.deltaTime;
            target.localScale = Vector3.Lerp(Vector3.zero, Vector3.one, elapsed / duration);
            yield return null;
        }
        target.localScale = Vector3.one;
    }

    private void SetupTutorial()
    {
        tutorialBackground = FindTutorialObject(tutorialBackgroundObjectName, "\u9ED1_0", "black_0");
        tutorialPreviousButton = FindTutorialObject(tutorialPreviousButtonObjectName, "arrowLeft_0");
        tutorialNextButton = FindTutorialObject(tutorialNextButtonObjectName, "arrowRight_0");
        tutorialCloseButton = FindTutorialObject(tutorialCloseButtonObjectName, "cross_0");
        tutorialFirstPage = FindTutorialObject(tutorialFirstPageObjectName, "10_0");
        tutorialSecondPage = FindTutorialObject(tutorialSecondPageObjectName, "11_0");
        LTCSpriteLanguageCaption.Add(tutorialFirstPage != null ? tutorialFirstPage.GetComponent<SpriteRenderer>() : null,
            new Rect(.03f, .14f, .94f, .22f), "點擊旋轉水管", Color.black, Color.white, 58);
        var secondArtwork = tutorialSecondPage != null ? tutorialSecondPage.GetComponent<SpriteRenderer>() : null;
        LTCSpriteLanguageCaption.Add(secondArtwork, new Rect(.01f, .14f, .98f, .22f),
            "水管連到終點過關", Color.black, Color.white, 52);
        LTCSpriteLanguageCaption.Add(secondArtwork, new Rect(.24f, .72f, .21f, .13f),
            "終點", new Color32(137, 198, 107, 255), Color.white, 42);

        AddTutorialButtonListener(tutorialPreviousButton, ShowPreviousTutorialPage);
        AddTutorialButtonListener(tutorialNextButton, ShowNextTutorialPage);
        AddTutorialButtonListener(tutorialCloseButton, CloseTutorial);
        if (tutorialView == null && tutorialBackground != null && tutorialFirstPage != null && tutorialSecondPage != null)
            tutorialView = LTCIllustratedTutorialView.Create(tutorialBackground.transform, "旋轉接水管教學",
                new[] { tutorialFirstPage.GetComponent<SpriteRenderer>(), tutorialSecondPage.GetComponent<SpriteRenderer>() },
                new[] { new Rect(0, .47f, 1, .32f), new Rect(0, .44f, 1, .43f) },
                new[] { "點擊旋轉水管", "水管連到終點過關" }, null,
                CloseTutorial, ShowNextTutorialPage, ShowPreviousTutorialPage);
    }

    private GameObject FindTutorialObject(params string[] names)
    {
        Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

        for (int i = 0; i < names.Length; i++)
        {
            string targetName = names[i];
            if (string.IsNullOrWhiteSpace(targetName))
            {
                continue;
            }

            for (int j = 0; j < transforms.Length; j++)
            {
                Transform candidate = transforms[j];
                if (candidate != null && candidate.name == targetName)
                {
                    return candidate.gameObject;
                }
            }
        }

        for (int i = 0; i < names.Length; i++)
        {
            string targetName = names[i];
            if (string.IsNullOrWhiteSpace(targetName))
            {
                continue;
            }

            for (int j = 0; j < transforms.Length; j++)
            {
                Transform candidate = transforms[j];
                if (candidate == null)
                {
                    continue;
                }

                SpriteRenderer spriteRenderer = candidate.GetComponent<SpriteRenderer>();
                if (spriteRenderer != null && spriteRenderer.sprite != null && spriteRenderer.sprite.name == targetName)
                {
                    return candidate.gameObject;
                }

                Image image = candidate.GetComponent<Image>();
                if (image != null && image.sprite != null && image.sprite.name == targetName)
                {
                    return candidate.gameObject;
                }
            }
        }

        return null;
    }

    private void AddTutorialButtonListener(GameObject target, UnityEngine.Events.UnityAction action)
    {
        if (target == null || action == null)
        {
            return;
        }

        Button button = target.GetComponent<Button>();
        if (button == null)
        {
            return;
        }

        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private void ShowTutorial()
    {
        if (!LTCGameSettings.TutorialsEnabled || tutorialShownThisVisit)
        {
            CloseTutorial();
            return;
        }
        if (tutorialBackground == null && tutorialFirstPage == null && tutorialSecondPage == null)
        {
            tutorialActive = false;
            StartAssessmentIfNeeded();
            return;
        }

        tutorialShownThisVisit = true;
        tutorialActive = true;
        SetTutorialPage(0);
        CenterTutorial();
    }

    private void LateUpdate()
    {
        if (tutorialActive) CenterTutorial();
    }

    // The tutorial uses world-space sprites; follow the camera fitted to each board.
    public void CenterTutorial()
    {
        if (tutorialView != null) return;
        if (!tutorialActive || tutorialBackground == null) return;
        Camera camera = Camera.main;
        SpriteRenderer background = tutorialBackground.GetComponent<SpriteRenderer>();
        if (camera == null || !camera.orthographic || background == null) return;
        Vector3 size = background.bounds.size;
        float viewportHeight = camera.orthographicSize * 2f;
        float factor = Mathf.Min(viewportHeight * camera.aspect * .84f / Mathf.Max(.01f, size.x),
            viewportHeight * .78f / Mathf.Max(.01f, size.y));
        Vector3 scale = tutorialBackground.transform.localScale;
        tutorialBackground.transform.localScale = new Vector3(scale.x * factor, scale.y * factor, scale.z);
        Vector3 position = tutorialBackground.transform.position;
        position.x += camera.transform.position.x - background.bounds.center.x;
        position.y += camera.transform.position.y - background.bounds.center.y;
        tutorialBackground.transform.position = position;
    }

    public void ShowPreviousTutorialPage()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (!tutorialActive)
        {
            return;
        }

        SetTutorialPage(tutorialPageIndex - 1);
    }

    public void ShowNextTutorialPage()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (!tutorialActive)
        {
            return;
        }

        SetTutorialPage(tutorialPageIndex + 1);
    }

    public void CloseTutorial()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        tutorialActive = false;
        SetTutorialElementActive(tutorialFirstPage, false);
        SetTutorialElementActive(tutorialSecondPage, false);
        SetTutorialElementActive(tutorialPreviousButton, false);
        SetTutorialElementActive(tutorialNextButton, false);
        SetTutorialElementActive(tutorialCloseButton, false);
        SetTutorialElementActive(tutorialBackground, false);

        if (endpointHintPendingAfterTutorial)
        {
            ShowEndpointHintWhenReady();
        }

        if (!isGameOver)
        {
            StartAssessmentIfNeeded();
        }
    }

    private void SetTutorialPage(int pageIndex)
    {
        tutorialPageIndex = Mathf.Clamp(pageIndex, 0, 1);

        SetTutorialElementActive(tutorialBackground, true);
        SetTutorialElementActive(tutorialFirstPage, tutorialPageIndex == 0);
        SetTutorialElementActive(tutorialSecondPage, tutorialPageIndex == 1);
        SetTutorialElementActive(tutorialPreviousButton, tutorialPageIndex > 0);
        SetTutorialElementActive(tutorialNextButton, tutorialPageIndex < 1);
        SetTutorialElementActive(tutorialCloseButton, true);
    }

    private void SetTutorialElementActive(GameObject target, bool active)
    {
        if (target != null)
        {
            target.SetActive(active);
        }
    }

    private void HandleTutorialInput()
    {
        if (tutorialView != null) return;
        if (!tutorialActive || !TryGetPointerDownPosition(out Vector2 screenPosition))
        {
            return;
        }

        if (IsTutorialElementHit(tutorialCloseButton, screenPosition))
        {
            CloseTutorial();
            return;
        }

        if (IsTutorialElementHit(tutorialPreviousButton, screenPosition))
        {
            ShowPreviousTutorialPage();
            return;
        }

        if (IsTutorialElementHit(tutorialNextButton, screenPosition))
        {
            ShowNextTutorialPage();
        }
    }

    private bool TryGetPointerDownPosition(out Vector2 screenPosition)
    {
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            screenPosition = mouse.position.ReadValue();
            return true;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null && touchscreen.primaryTouch.press.wasPressedThisFrame)
        {
            screenPosition = touchscreen.primaryTouch.position.ReadValue();
            return true;
        }

        screenPosition = Vector2.zero;
        return false;
    }

    private bool IsTutorialElementHit(GameObject target, Vector2 screenPosition)
    {
        if (target == null || !target.activeInHierarchy || target.GetComponent<Button>() != null)
        {
            return false;
        }

        RectTransform rectTransform = target.GetComponent<RectTransform>();
        if (rectTransform != null)
        {
            Canvas canvas = target.GetComponentInParent<Canvas>();
            Camera uiCamera = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                uiCamera = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
            }

            return RectTransformUtility.RectangleContainsScreenPoint(rectTransform, screenPosition, uiCamera);
        }

        SpriteRenderer spriteRenderer = target.GetComponent<SpriteRenderer>();
        Camera mainCamera = Camera.main;
        if (spriteRenderer == null || mainCamera == null)
        {
            return false;
        }

        Vector3 worldPosition = mainCamera.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, -mainCamera.transform.position.z));
        worldPosition.z = spriteRenderer.bounds.center.z;
        return spriteRenderer.bounds.Contains(worldPosition);
    }
}

// Enumerate only orientations reached by a flow frontier. Unvisited tiles cannot
// affect the solution and cost zero. Replay the same FIFO colour priority as CheckConnections.
public static class PipeMinimum
{
    public static int Solve(int[] tiles, int height)
    {
        int n = tiles.Length, best = int.MaxValue, visits = 0;
        var masks = new int[n];
        var queue = new int[n];
        var flow = new int[n];
        int[] offset = {1,height,-1,-height};
        for (int i=0;i<n;i++)
            masks[i] = (tiles[i]&112)!=0 || (tiles[i]&15)==0 ? tiles[i]&15 : -1;

        void Search(int cost)
        {
            if (cost>=best || ++visits>2000000) return;
            int tail=0;
            for (int i=0;i<n;i++)
            {
                flow[i]=0;
                if ((tiles[i]&16)==0) continue;
                queue[tail++]=i;
                flow[i]=1+(tiles[i]>>7);
            }
            for (int k=0;k<tail;k++)
            {
                int a=queue[k];
                for (int d=0;d<4;d++)
                {
                    if ((masks[a]&(1<<d))==0 || (d==0 && a%height==height-1) || (d==2 && a%height==0)) continue;
                    int b=a+offset[d];
                    if (b<0 || b>=n || flow[b]!=0) continue;
                    if (masks[b]<0)
                    {
                        int original=tiles[b]&15, mask=original;
                        for (int turn=0;turn<4;turn++)
                        {
                            masks[b]=mask;
                            Search(cost+turn);
                            mask=((mask<<1)&15)|(mask>>3);
                            if (mask==original) break;
                        }
                        masks[b]=-1;
                        return;
                    }
                    if ((masks[b]&(1<<(d^2)))==0 || ((tiles[b]&32)!=0 && flow[a]!=1+(tiles[b]>>7))) continue;
                    flow[b]=flow[a];
                    queue[tail++]=b;
                }
            }
            for (int i=0;i<n;i++) if ((tiles[i]&32)!=0 && flow[i]==0) return;
            best=cost;
        }
        Search(0);
        return visits>2000000 || best==int.MaxValue ? -1 : best;
    }
}
