using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LTCCognitiveAssessment;
using TMPro;
using UnityEngine;

[Serializable]
public class ShoppingRequirement
{
    [Tooltip("把 Project 視窗中的商品圖片（Sprite）拖到這裡")]
    public Sprite productImage;

    [Min(1)]
    [Tooltip("玩家需要購買的數量")]
    public int quantity = 1;

    [NonSerialized] public int remaining;
}

public class SupermarketGame : MonoBehaviour, ICognitiveGamePauseTarget
{
    public bool IsAssessmentRunning => gameStarted && !cleared;
    public SupermarketLevelSelection levelSelection;
    public SupermarketLevelData CurrentLevel { get; private set; }
    public bool HasTutorial => tutorialPanel != null;
    public bool IsTutorialOpen => tutorialPanel != null && tutorialPanel.activeSelf;
    public void RestartCurrentItemAfterPause() { }
    public void CancelCurrentAssessment() { cleared = true; gameStarted = false; StopAllCoroutines(); CognitiveAssessmentService.CancelGame(assessmentSessionId); assessmentSessionId = null; }

    [Header("購物清單（可隨時修改）")]
    public List<ShoppingRequirement> requiredProducts = new List<ShoppingRequirement>();

    [Header("鏡頭")]
    public Camera gameCamera;
    public float productAreaCameraX = -25f;
    public float checkoutCameraX = 0f;

    [Header("背景音樂")]
    public AudioClip backgroundMusic;
    [Range(0f, 1f)] public float musicVolume = 0.35f;

    [Header("Shopping Panel")]
    public float panelHideDelay = 3f;
    public float panelHiddenYOffset = -2.3f;
    public float panelMoveSpeed = 7f;

    [Header("Tutorial")]
    public string tutorialPanelName = "BackTile_12_0 2";
    public string tutorialCloseButtonName = "tile_0016_0";

    private Vector3 panelOffset;
    private float currentPanelYOffset;
    private float targetPanelYOffset;
    private float nextPanelHideTime;
    private float startTime;
    private float clearTime;
    private int failures;
    private int successfulPurchases;
    private Sprite lastProduct;
    private string purchaseStatus;
    private bool purchaseAccepted;
    private int totalRequired;
    private GUIStyle basketStyle;
    private int trialIndex;
    private int randomSeed;
    private bool cleared;
    private bool gameStarted;
    private bool assessmentCompleted;
    private string assessmentSessionId;
    private GameObject tutorialPanel;
    private LTCIllustratedTutorialView tutorialView;
    private bool tutorialCompleted;
    private SpriteRenderer panelRenderer;
    private GUIStyle listStyle;
    private GUIStyle resultStyle;
    private GUIStyle resultBoxStyle;
    private Canvas localizedStatusCanvas;
    private TMP_Text localizedStatus;
    private TMP_Text localizedResult;
    private string lastStatus;
    private string lastResult;

    public bool IsCleared => cleared;
    public int BasketCount => successfulPurchases;
    public bool IsGameStarted => gameStarted;

    private void Awake()
    {
        if (gameCamera == null)
            gameCamera = Camera.main;

        panelRenderer = GetComponent<SpriteRenderer>();
        EnsureCollider(gameObject);

        if (gameCamera != null)
            panelOffset = transform.position - gameCamera.transform.position;

        foreach (ShoppingRequirement requirement in requiredProducts)
        {
            if (requirement != null)
                requirement.remaining = Mathf.Max(1, requirement.quantity);
        }

        SetupTutorial();
        AddClickTargets();
        StartMusic();

        if (!IsTutorialOpen && levelSelection == null)
            StartGame();
    }

    private void Start() { if (levelSelection != null) levelSelection.Open(); }
    public List<Sprite> AvailableProducts()
    {
        var products = new List<Sprite>();
        foreach (var sprite in FindObjectsByType<SpriteRenderer>())
            if (IsPurchasable(sprite) && !products.Contains(sprite.sprite)) products.Add(sprite.sprite);
        return products;
    }
    public bool IsPurchasable(SpriteRenderer sprite)
    {
        if (sprite == null || sprite.sprite == null || sprite.gameObject == gameObject || IsTutorialObject(sprite.gameObject)) return false;
        string objectName = sprite.name.ToLowerInvariant();
        return !IsDecoration(objectName) && !objectName.StartsWith("tile_") && !objectName.StartsWith("backtile_");
    }
    public void CloseTutorial() { if (tutorialPanel != null) tutorialPanel.SetActive(false); }
    public bool LoadLevel(SupermarketLevelData level)
    {
        if (level == null) return false;
        if (!level.ValidateProducts(AvailableProducts(), out string error)) { Debug.LogWarning(error); return false; }
        CancelCurrentAssessment();
        CurrentLevel = level;
        requiredProducts = level.CreateRequirements();
        panelHideDelay = Mathf.Max(.5f, level.panelHideDelay);
        failures = 0; clearTime = 0; cleared = false;
        currentPanelYOffset = targetPanelYOffset = 0;
        nextPanelHideTime = float.PositiveInfinity;
        if (gameCamera != null)
        {
            var position = gameCamera.transform.position; position.x = checkoutCameraX;
            gameCamera.transform.position = position;
        }
        LTCReturnHomeButton.Hide();
        if (tutorialPanel != null) tutorialPanel.SetActive(LTCGameSettings.TutorialsEnabled && !tutorialCompleted);
        return true;
    }

    private void Update()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (gameStarted && !cleared && Time.time >= nextPanelHideTime)
            targetPanelYOffset = panelHiddenYOffset;
    }

    private void OnMouseDown()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (gameStarted && !cleared)
            ShowShoppingPanel();
    }

    public void ShowShoppingPanel()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        targetPanelYOffset = 0f;
        nextPanelHideTime = Time.time + panelHideDelay;
    }

    public void StartGame()
    {
        if (levelSelection != null && levelSelection.IsOpen) return;
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (gameStarted)
            return;

        if (IsTutorialOpen) tutorialCompleted = true;
        gameStarted = true;
        startTime = Time.time;
        randomSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        trialIndex = 0;
        successfulPurchases = 0;
        lastProduct = null;
        totalRequired = requiredProducts.Where(item => item != null && item.productImage != null).Sum(item => item.remaining);
        assessmentCompleted = false;
        assessmentSessionId = CognitiveAssessmentService.BeginGame(
            "supermarket_shopping",
            CognitiveProtocolRegistry.ProtocolVersion);
        ShowShoppingPanel();

        if (tutorialPanel != null)
            tutorialPanel.SetActive(false);
    }

    private void UpdatePanelPosition()
    {
        currentPanelYOffset = Mathf.MoveTowards(
            currentPanelYOffset,
            targetPanelYOffset,
            panelMoveSpeed * Time.deltaTime);

        transform.position = gameCamera.transform.position
            + panelOffset
            + Vector3.up * currentPanelYOffset;
    }

    private void SetupTutorial()
    {
        tutorialPanel = FindObjectByName(tutorialPanelName);
        if (tutorialPanel == null)
            return;

        tutorialPanel.SetActive(LTCGameSettings.TutorialsEnabled);
        var artwork = tutorialPanel.GetComponentsInChildren<SpriteRenderer>(true)
            .FirstOrDefault(sprite => sprite.sprite != null &&
                sprite.sprite.name == "ShoppingTutorialWatercolor");
        gameStarted = false;
        targetPanelYOffset = 0f;
        currentPanelYOffset = 0f;
        nextPanelHideTime = float.PositiveInfinity;

        if (tutorialView == null && artwork != null)
            tutorialView = LTCIllustratedTutorialView.Create(tutorialPanel.transform, "超市採購教學",
                new[] { artwork }, null, new[] {
                    "看清單記住商品和數量，按箭頭到貨架。每點一下買 1 件。\n點清單可再看還缺幾件。選錯或多點不會加入，買齊就過關！"
                }, null, StartGame);

        GameObject closeButton = FindObjectByName(tutorialCloseButtonName);
        if (closeButton == null || !IsChildOf(closeButton.transform, tutorialPanel.transform))
            return;

        EnsureCollider(closeButton);
        TutorialStartClick startClick = closeButton.GetComponent<TutorialStartClick>();
        if (startClick == null)
            startClick = closeButton.AddComponent<TutorialStartClick>();
        startClick.Setup(this);
    }

    private static GameObject FindObjectByName(string objectName)
    {
        if (string.IsNullOrEmpty(objectName))
            return null;

        Transform[] transforms = FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (Transform item in transforms)
        {
            if (item.name == objectName)
                return item.gameObject;
        }

        return null;
    }

    private bool IsTutorialObject(GameObject target)
    {
        return tutorialPanel != null && target != null && IsChildOf(target.transform, tutorialPanel.transform);
    }

    private static bool IsChildOf(Transform child, Transform parent)
    {
        if (child == null || parent == null)
            return false;

        Transform current = child;
        while (current != null)
        {
            if (current == parent)
                return true;
            current = current.parent;
        }

        return false;
    }

    private void LateUpdate()
    {
        // 購物清單面板固定跟著鏡頭，切換區域時仍保持在畫面相同位置。
        if (gameCamera != null)
            UpdatePanelPosition();
        if (localizedStatusCanvas != null)
            localizedStatusCanvas.gameObject.SetActive(gameStarted &&
                LTCGameLanguage.Current != LTCGameLanguageMode.Mandarin);
        if (localizedResult != null) localizedResult.gameObject.SetActive(cleared && levelSelection == null);
    }

    public void MoveCamera(bool goToProductArea)
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (!gameStarted || gameCamera == null || cleared)
            return;

        // Each supermarket background represents a shopping area. Copied areas
        // remain navigable without hard-coding a fixed number of pages.
        var backgrounds = new List<SpriteRenderer>();
        float rightmostCenter = float.NegativeInfinity;
        foreach (var sprite in FindObjectsByType<SpriteRenderer>())
        {
            if (!sprite.name.ToLowerInvariant().StartsWith("background") || sprite.sprite == null) continue;
            backgrounds.Add(sprite);
            rightmostCenter = Mathf.Max(rightmostCenter, sprite.bounds.center.x);
        }
        Vector3 position = gameCamera.transform.position;
        float nextX = position.x;
        float nearestDistance = float.PositiveInfinity;
        foreach (var background in backgrounds)
        {
            float candidate = checkoutCameraX + background.bounds.center.x - rightmostCenter;
            float distance = candidate - position.x;
            if ((goToProductArea ? distance < -.1f : distance > .1f) && Mathf.Abs(distance) < nearestDistance)
            {
                nextX = candidate;
                nearestDistance = Mathf.Abs(distance);
            }
        }
        if (backgrounds.Count < 2) nextX = goToProductArea ? productAreaCameraX : checkoutCameraX;
        position.x = nextX;
        gameCamera.transform.position = position;
    }

    public void Buy(SpriteRenderer product)
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (!gameStarted || cleared || product == null)
            return;

        lastProduct = product.sprite;
        ShoppingRequirement match = requiredProducts.Find(
            item => item != null && item.productImage == product.sprite && item.remaining > 0);

        if (match == null)
        {
            purchaseAccepted = false;
            purchaseStatus = requiredProducts.Exists(item => item != null && item.productImage == product.sprite)
                ? "已買齊，沒有再加入" : "不在清單，沒有加入";
            failures++;
            RecordPurchaseTrial(product, false, "unlisted_or_extra_product");
            return;
        }

        RecordPurchaseTrial(product, true, "");
        successfulPurchases++;
        match.remaining--;
        purchaseAccepted = true;
        purchaseStatus = $"已加入 1 件　{match.quantity - match.remaining} / {match.quantity} 件" +
            (match.remaining == 0 ? "　已買齊" : "");

        bool allDone = requiredProducts.Count > 0;
        foreach (ShoppingRequirement item in requiredProducts)
        {
            if (item != null && item.productImage != null && item.remaining > 0)
            {
                allDone = false;
                break;
            }
        }

        if (allDone)
        {
            cleared = true;
            clearTime = Time.time - startTime;
            CompleteAssessment();
            if (levelSelection != null)
            {
                LTCLevelSelection.MarkCleared(SupermarketLevelCatalog.ResourceName, CurrentLevel);
                levelSelection.ShowCompletion(clearTime, failures, resultV5.ScoreLabel);
            }
            MeadowUI.Result(6,$"採購成功　金幣 +{resultV5.coins}",resultV5,levelSelection?levelSelection.SelectedIndex+1:0,
                $"買齊　{successfulPurchases} 件|成功加入購物籃的指定商品件數。",
                $"錯買　{failures} 次|選到非清單商品或超過需求的次數。",
                $"用時　{clearTime:0.0} 秒|從開始採購至買齊商品的遊戲時間。");
        }
    }

    private void RecordPurchaseTrial(SpriteRenderer product, bool correct, string errorType)
    {
        if (string.IsNullOrEmpty(assessmentSessionId))
            return;

        trialIndex++;
        CognitiveAssessmentService.RecordTrial(assessmentSessionId, new CognitiveTrialRecord
        {
            trialIndex = trialIndex,
            roundIndex = 1,
            stepIndex = trialIndex,
            eventKind = "response",
            randomSeed = randomSeed,
            difficulty = Mathf.Max(1, requiredProducts.Count),
            stimulusCount = totalRequired,
            condition = "shopping_list_selection",
            stimulus = BuildRemainingListSnapshot(),
            expectedAnswer = "required_product",
            userAnswer = ProductName(product),
            outcome = correct ? TrialOutcome.Correct : TrialOutcome.Incorrect,
            reactionTimeMs = Mathf.RoundToInt(Mathf.Max(0f, Time.time - startTime) * 1000f),
            errorType = errorType
        });
    }

    private CognitiveGameResult resultV5;
    private void CompleteAssessment()
    {
        if (assessmentCompleted || string.IsNullOrEmpty(assessmentSessionId))
            return;

        assessmentCompleted = true;
        CognitiveAssessmentService.RecordTrial(assessmentSessionId, new CognitiveTrialRecord
        {
            trialIndex = ++trialIndex,
            roundIndex = 1,
            stepIndex = trialIndex,
            eventKind = "round_summary",
            randomSeed = randomSeed,
            difficulty = Mathf.Max(1, requiredProducts.Count),
            stimulusCount = totalRequired,
            condition = "shopping_completion",
            stimulus = "required=" + totalRequired + "|successes=" + successfulPurchases + "|failures=" + failures,
            expectedAnswer = "complete_list",
            userAnswer = "complete_list",
            outcome = TrialOutcome.Correct,
            reactionTimeMs = Mathf.RoundToInt(clearTime * 1000f),
            roundElapsedMs = Mathf.RoundToInt(clearTime * 1000f),
            actionCount = successfulPurchases + failures,
            errorCount = failures
        });
        resultV5 = CognitiveAssessmentService.CompleteGame(
            assessmentSessionId,
            CognitiveDomain.WorkingMemory,
            0f,
            totalRequired, failures, levelSelection ? levelSelection.SelectedIndex+1 : 0);
    }

    private string BuildRemainingListSnapshot()
    {
        List<string> items = new List<string>();
        foreach (ShoppingRequirement item in requiredProducts)
        {
            if (item == null || item.productImage == null)
                continue;
            items.Add(item.productImage.name + ":" + item.remaining);
        }

        return string.Join(",", items);
    }

    private static string ProductName(SpriteRenderer product)
    {
        if (product == null)
            return "";
        if (product.sprite != null)
            return product.sprite.name;
        return product.name;
    }

    private void AddClickTargets()
    {
        SpriteRenderer[] sprites = FindObjectsByType<SpriteRenderer>();
        foreach (SpriteRenderer sprite in sprites)
        {
            GameObject target = sprite.gameObject;
            string objectName = target.name.ToLowerInvariant();

            if (target == gameObject || IsTutorialObject(target))
                continue;

            if (sprite.sprite != null && (sprite.sprite.name == "tile_0185_0" || sprite.sprite.name == "tile_0186_0"))
            {
                EnsureCollider(target);
                CameraArrow arrow = target.GetComponent<CameraArrow>();
                if (arrow == null)
                    arrow = target.AddComponent<CameraArrow>();
                arrow.Setup(this, sprite.sprite.name == "tile_0185_0");
                continue;
            }

            if (!IsPurchasable(sprite))
                continue;

            EnsureCollider(target);
            ProductClick productClick = target.GetComponent<ProductClick>();
            if (productClick == null)
                productClick = target.AddComponent<ProductClick>();
            productClick.Setup(this);
        }
    }

    private static bool IsDecoration(string objectName)
    {
        return objectName.StartsWith("background")
            || objectName.StartsWith("counter")
            || objectName.StartsWith("conveyor")
            || objectName.StartsWith("cashier")
            || objectName.StartsWith("computer")
            || objectName.StartsWith("hat_")
            || objectName.StartsWith("speaker");
    }

    private static void EnsureCollider(GameObject target)
    {
        if (target.GetComponent<Collider2D>() == null)
            target.AddComponent<BoxCollider2D>();
    }

    private void StartMusic()
    {
        if (backgroundMusic == null)
            return;

        AudioSource source = GetComponent<AudioSource>();
        if (source == null)
            source = gameObject.AddComponent<AudioSource>();

        source.clip = backgroundMusic;
        source.loop = true;
        source.playOnAwake = false;
        source.volume = musicVolume;
        source.spatialBlend = 0f;
        source.Play();
    }

    private void OnGUI()
    {
        if (!gameStarted || gameCamera == null || panelRenderer == null)
            return;

        CreateStyles();
        DrawShoppingList();
        if (!cleared && !CognitiveGamePauseMenu.IsGamePaused) DrawBasket();

        if (cleared && levelSelection == null)
        {
            Rect box = new Rect(Screen.width * 0.25f, Screen.height * 0.32f,
                Screen.width * 0.5f, Screen.height * 0.28f);
            GUI.Box(box, string.Empty, resultBoxStyle);
            string result = $"{resultV5?.ScoreLabel}　金幣 +{resultV5?.coins}\n時間：{clearTime:0.00} 秒\n失敗次數：{failures}";
            if (LTCGameLanguage.Current == LTCGameLanguageMode.Mandarin) GUI.Label(box, result, resultStyle);
            else DrawLocalizedStatus(ref localizedResult, ref lastResult, box, result, resultStyle);
        }
    }

    private void DrawBasket()
    {
        if (basketStyle == null)
            basketStyle = new GUIStyle(listStyle) { alignment = TextAnchor.MiddleCenter };
        float h = Screen.height * .078f;
        // Leave the top shelf visible. When the list is open use the gap between shelves.
        float listTop = Screen.height - gameCamera.WorldToScreenPoint(panelRenderer.bounds.max).y;
        float barTop = listTop > Screen.height * .92f ? Screen.height * .83f : Screen.height * .155f;
        var bar = new Rect(Screen.width * .22f, barTop, Screen.width * .56f, h);
        var border = lastProduct && !purchaseAccepted ? new Color32(158,65,34,255) : new Color32(62,100,54,255);
        GUI.DrawTexture(bar, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, border, 0, h/2);
        GUI.DrawTexture(new Rect(bar.x+2,bar.y+2,bar.width-4,h-4),Texture2D.whiteTexture,
            ScaleMode.StretchToFill,true,0,new Color32(255,249,229,255),0,h/2);
        if (lastProduct) DrawSprite(new Rect(bar.x+h*.36f,bar.y+h*.12f,h*.76f,h*.76f),lastProduct);
        bar.xMin += lastProduct ? h*1.1f : 0;
        basketStyle.fontSize = Mathf.Max(11, (int)Mathf.Min(h*.46f, bar.width/25f));
        basketStyle.normal.textColor = border;
        GUI.Label(bar, lastProduct ? $"{purchaseStatus}　共 {successfulPurchases}/{totalRequired} 件"
            : $"每點一下買 1 件，買齊 {totalRequired} 件就過關", basketStyle);
    }

    private void DrawShoppingList()
    {
        Bounds bounds = panelRenderer.bounds;
        Vector3 topLeft = gameCamera.WorldToScreenPoint(
            new Vector3(bounds.min.x, bounds.max.y, transform.position.z));
        Vector3 bottomRight = gameCamera.WorldToScreenPoint(
            new Vector3(bounds.max.x, bounds.min.y, transform.position.z));

        Rect panel = new Rect(
            topLeft.x,
            Screen.height - topLeft.y,
            bottomRight.x - topLeft.x,
            topLeft.y - bottomRight.y);

        panel.x += panel.width * 0.12f;
        panel.y += panel.height * 0.12f;
        panel.width *= 0.76f;
        panel.height *= 0.76f;

        List<ShoppingRequirement> visibleItems = requiredProducts.FindAll(
            item => item != null && item.productImage != null);

        if (visibleItems.Count > 0)
        {
            float slotWidth = panel.width / visibleItems.Count;
            float iconSize = Mathf.Min(slotWidth * 0.65f, panel.height * 0.58f);
            float iconY = panel.y + panel.height * 0.06f;

            for (int i = 0; i < visibleItems.Count; i++)
            {
                ShoppingRequirement item = visibleItems[i];
                Rect iconRect = new Rect(
                    panel.x + slotWidth * i + (slotWidth - iconSize) * 0.5f,
                    iconY,
                    iconSize,
                    iconSize);

                DrawSprite(iconRect, item.productImage);

                Rect countRect = new Rect(
                    panel.x + slotWidth * i,
                    iconY + iconSize,
                    slotWidth,
                    panel.height * 0.22f);
                GUI.Label(countRect, item.remaining == 0 ? "買齊" : $"缺 {item.remaining}", listStyle);
            }
        }

        Rect statusRect = new Rect(
            panel.x,
            panel.y + panel.height * 0.80f,
            panel.width,
            panel.height * 0.20f);
        string status = $"失敗：{failures}　時間：{(cleared ? clearTime : Time.time - startTime):0.0}秒";
        if (LTCGameLanguage.Current == LTCGameLanguageMode.Mandarin) GUI.Label(statusRect, status, listStyle);
        else DrawLocalizedStatus(ref localizedStatus, ref lastStatus, statusRect, status, listStyle);
    }

    private void DrawLocalizedStatus(ref TMP_Text label, ref string previous, Rect area, string content, GUIStyle style)
    {
        if (localizedStatusCanvas == null)
        {
            var canvasObject = new GameObject("Localized Shopping Status", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            localizedStatusCanvas = canvasObject.GetComponent<Canvas>();
            localizedStatusCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            localizedStatusCanvas.sortingOrder = 10;
        }
        if (label == null)
        {
            var textObject = new GameObject("Shopping Status", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(localizedStatusCanvas.transform, false);
            label = textObject.GetComponent<TextMeshProUGUI>();
            label.font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic") ?? TMP_Settings.defaultFontAsset;
            label.fontSize = style.fontSize;
            label.enableAutoSizing = true;
            label.fontSizeMax = style.fontSize;
            label.fontSizeMin = style.fontSize * .5f;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
        }
        var rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(area.x, -area.y);
        rect.sizeDelta = area.size;
        label.color = style.normal.textColor;
        if (previous == content) return;
        previous = content;
        LTCLocalizedText.Set(label, content);
    }

    private static void DrawSprite(Rect rect, Sprite sprite)
    {
        if (sprite == null || sprite.texture == null)
            return;

        Rect textureRect = sprite.textureRect;
        Rect uv = new Rect(
            textureRect.x / sprite.texture.width,
            textureRect.y / sprite.texture.height,
            textureRect.width / sprite.texture.width,
            textureRect.height / sprite.texture.height);

        GUI.DrawTextureWithTexCoords(rect, sprite.texture, uv, true);
    }

    private void CreateStyles()
    {
        if (listStyle != null)
            return;

        listStyle = new GUIStyle(GUI.skin.label)
        {
            font = Resources.Load<Font>("SocialArt/RecapFont"),
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height / 42f), 14, 28),
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        listStyle.normal.textColor = new Color(0.12f, 0.24f, 0.08f);

        resultStyle = new GUIStyle(listStyle)
        {
            fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height / 24f), 24, 48)
        };

        resultBoxStyle = new GUIStyle(GUI.skin.box);
        resultBoxStyle.normal.background = MakeTexture(new Color(1f, 0.96f, 0.78f, 0.96f));
    }

    private static Texture2D MakeTexture(Color color)
    {
        Texture2D texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }
}

public class ProductClick : MonoBehaviour
{
    private Color original;
    private SupermarketGame game;
    private SpriteRenderer sprite;

    public void Setup(SupermarketGame owner)
    {
        game = owner;
        sprite = GetComponent<SpriteRenderer>();
        original = sprite.color;
    }

    private void OnMouseDown()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (game == null || !game.IsGameStarted || game.IsCleared)
            return;

        int before = game.BasketCount;
        game.Buy(sprite);
        StopAllCoroutines();
        StartCoroutine(ClickFlash(game.BasketCount > before));
    }

    private IEnumerator ClickFlash(bool added)
    {
        if (sprite == null)
            yield break;

        sprite.color = added ? new Color(0.65f, 1f, 0.65f, original.a) : new Color(1f,.58f,.4f,original.a);
        yield return new WaitForSeconds(0.24f);
        sprite.color = original;
    }
}

public class TutorialStartClick : MonoBehaviour
{
    private SupermarketGame game;

    public void Setup(SupermarketGame owner)
    {
        game = owner;
    }

    private void OnMouseDown()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (game != null)
            game.StartGame();
    }
}

public class CameraArrow : MonoBehaviour
{
    private SupermarketGame game;
    private bool goToProductArea;

    private float areaCameraX;
    private SpriteRenderer arrowRenderer;

    public void Setup(SupermarketGame owner, bool goToProducts)
    {
        game = owner;
        goToProductArea = goToProducts;
        arrowRenderer = GetComponent<SpriteRenderer>();
        float nearest = float.PositiveInfinity;
        float rightmost = float.NegativeInfinity;
        float areaCenter = owner.checkoutCameraX;
        foreach (var background in FindObjectsByType<SpriteRenderer>())
        {
            if (!background.name.ToLowerInvariant().StartsWith("background") || background.sprite == null) continue;
            float center = background.bounds.center.x;
            rightmost = Mathf.Max(rightmost, center);
            float distance = Mathf.Abs(center - transform.position.x);
            if (distance < nearest) { nearest = distance; areaCenter = center; }
        }
        areaCameraX = float.IsNegativeInfinity(rightmost) ? areaCenter : owner.checkoutCameraX + areaCenter - rightmost;
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (game == null || game.gameCamera == null || !game.gameCamera.orthographic || arrowRenderer == null) return;
        // Keep the complete arrow inside its area's camera view at every aspect ratio.
        float halfWidth = game.gameCamera.orthographicSize * game.gameCamera.aspect;
        float inset = arrowRenderer.bounds.extents.x + .5f;
        Vector3 position = transform.position;
        position.x = areaCameraX + (goToProductArea ? -1f : 1f) * Mathf.Max(0f, halfWidth - inset);
        position.y = game.gameCamera.transform.position.y;
        transform.position = position;
    }

    private void OnMouseDown()
    {
        if (CognitiveGamePauseMenu.IsGamePaused) return;
        if (game != null)
            game.MoveCamera(goToProductArea);
    }
}
