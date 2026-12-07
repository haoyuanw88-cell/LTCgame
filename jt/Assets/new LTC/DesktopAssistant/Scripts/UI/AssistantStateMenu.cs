using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using LTC.DesktopAssistant.AI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LTC.DesktopAssistant
{
    /// <summary>點寵物才展開快捷提問、活動紀錄與外觀設定。</summary>
    public sealed class AssistantStateMenu : MonoBehaviour
    {
        [SerializeField] GameObject menuPanel;
        readonly List<string> history = new List<string>();
        DesktopAssistantController owner;
        AssistantCharacterView character;
        VisionAnalysisController vision;
        Windows.DesktopAssistantSettingsPanel desktopSettings;
        VisionAnalysisSettings gameVisionSettings;
        TMP_FontAsset font;
        TMP_InputField input;
        TMP_Text statusText, historyText;
        TMP_Text captureNotice;
        ScrollRect activityScroll;
        GameObject toolbar, questionPanel, historyPanel, optionsPanel;
        Sprite toolbarSprite;
        Texture2D toolbarTexture;
        Button send;
        CancellationTokenSource questionCancellation;
        bool scanning, hidden, mini;
        bool usesNativeOverlay;
        string status = "就緒";
        string pendingQuestion;
        TextMeshProUGUI sizeLabel;
        GameObject characterObject;
        Image anchorImage;
        float scale;

        void Awake() => Close();

        public void Configure(GameObject panel) => menuPanel = panel;

        public void Initialize(DesktopAssistantController controller, AssistantCharacterView view)
        {
            owner = controller;
            character = view;
            characterObject = view.CharacterImage.gameObject;
            anchorImage = GetComponent<Image>();
            var legacyLabel = menuPanel.GetComponentInChildren<TMP_Text>(true);
            font = legacyLabel == null ? TMP_Settings.defaultFontAsset : legacyLabel.font;
            foreach (Transform child in menuPanel.transform) child.gameObject.SetActive(false);
            vision = FindFirstObjectByType<VisionAnalysisController>();
            desktopSettings = FindFirstObjectByType<Windows.DesktopAssistantSettingsPanel>();
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            usesNativeOverlay = FindFirstObjectByType<Windows.WindowsDesktopOverlayController>() != null;
#endif
            gameVisionSettings = ScriptableObject.CreateInstance<VisionAnalysisSettings>();
            mini = PlayerPrefs.GetInt("LTC_Assistant_Mini", 0) == 1;
            character.ReduceMotion = PlayerPrefs.GetInt("LTC_Assistant_ReduceMotion", 0) == 1;
            scale = Mathf.Clamp(PlayerPrefs.GetFloat("LTC_Assistant_PetScale", 1f), .65f, 1.25f);
            ApplyPetScale();
            character.SetBottomOffset(48f);
            BuildPanel();
            var anchor = (RectTransform)transform;
            anchor.sizeDelta = new Vector2(anchor.sizeDelta.x, 535f);
            if (anchorImage != null) anchorImage.raycastTarget = false;
            if (mini) Show();
            if (vision != null)
            {
                vision.AnalysisStarted += OnAnalysisStarted;
                vision.AnalysisCompleted += OnAnalysisCompleted;
                vision.AnalysisFailed += OnAnalysisFailed;
                vision.AnalysisSourceChanged += OnSourceChanged;
                vision.AnalysisModeChanged += OnModeChanged;
            }
        }

        void OnDestroy()
        {
            questionCancellation?.Cancel();
            if (toolbarSprite != null) Destroy(toolbarSprite);
            if (toolbarTexture != null) Destroy(toolbarTexture);
            if (gameVisionSettings != null) Destroy(gameVisionSettings);
            if (vision == null) return;
            vision.AnalysisStarted -= OnAnalysisStarted;
            vision.AnalysisCompleted -= OnAnalysisCompleted;
            vision.AnalysisFailed -= OnAnalysisFailed;
            vision.AnalysisSourceChanged -= OnSourceChanged;
            vision.AnalysisModeChanged -= OnModeChanged;
        }

        void Update()
        {
            if (owner == null) return;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame &&
                Contains(characterObject, mouse.position.ReadValue()))
            {
                if (desktopSettings != null)
                {
                    Close();
                    desktopSettings.OpenPetSettings();
                }
                else
                {
                    Show();
                    OpenPanel(optionsPanel);
                }
            }
            var keys = Keyboard.current;
            if (keys == null) return;
            if (!usesNativeOverlay && keys.altKey.isPressed && keys.pKey.wasPressedThisFrame) Show();
            if (keys.escapeKey.wasPressedThisFrame && menuPanel.activeSelf)
            {
                if (mini) SetHidden(true);
                else Close();
            }
        }

        public void Toggle()
        {
            if (owner == null || menuPanel == null) return;
            if (menuPanel.activeSelf && !mini) Close();
            else Show();
        }

        public void Show()
        {
            if (owner == null) return;
            SetHidden(false);
            menuPanel.SetActive(true);
            statusText.text = status;
            UpdateCaptureNotice();
        }

        public void Close()
        {
            if (menuPanel == null || (mini && owner != null)) return;
            if (input != null) OpenPanel(null);
            menuPanel.SetActive(false);
        }

        void SetHidden(bool value)
        {
            hidden = value;
            characterObject.SetActive(!hidden && !mini);
            if (hidden)
            {
                OpenPanel(null);
                menuPanel.SetActive(false);
                character.HideBubble();
            }
        }

        public void RecordReminder(string message)
        {
            if (owner == null || string.IsNullOrWhiteSpace(message)) return;
            AddHistory("提醒", message);
            if (!scanning && questionCancellation == null) SetStatus("有新提醒");
        }

        public bool CanShowReminderBubble => !hidden && !mini;

        void OnAnalysisStarted()
        {
            scanning = true;
            if (questionCancellation != null) return;
            owner.SetWorking(true);
            SetStatus("正在分析");
        }

        void OnAnalysisCompleted(VisionAnalysisResult result)
        {
            scanning = false;
            if (questionCancellation != null) return;
            owner.SetWorking(false);
            SetStatus("分析完成");
            AddHistory("畫面分析", Describe(result));
        }

        void OnAnalysisFailed(string message)
        {
            scanning = false;
            if (questionCancellation != null) return;
            owner.SetWorking(false);
            SetStatus("分析遇到問題");
            AddHistory("分析失敗", message);
        }

        void OnSourceChanged()
        {
            CancelCurrentWork();
            SetStatus("等待擷取新畫面");
            UpdateCaptureNotice();
        }

        void OnModeChanged()
        {
            CancelCurrentWork();
            SetStatus(vision.IsUsingMockService ? "本機 Mock" : "AI 後端就緒");
        }

        void CancelCurrentWork()
        {
            scanning = false;
            questionCancellation?.Cancel();
            owner.SetWorking(false);
        }

        void QueueQuestion()
        {
            if (questionCancellation != null || pendingQuestion != null) return;
            string question = input.text.Trim();
            if (question.Length == 0) return;
            if (question.Equals("/pet", StringComparison.OrdinalIgnoreCase))
            {
                input.text = "";
                SetHidden(true);
                return;
            }
            pendingQuestion = question;
            input.text = "";
            StartCoroutine(SubmitAfterRender());
        }

        IEnumerator SubmitAfterRender()
        {
            // 遊戲內擷取等到該影格繪製完成，避免輸入框進入傳送的截圖。
            Capture.ScreenCaptureFrame frame = null;
            if (vision == null)
            {
                menuPanel.SetActive(false);
                yield return new WaitForEndOfFrame();
            }
            string question = pendingQuestion;
            pendingQuestion = null;
            byte[] jpeg = null;
            if (vision == null)
            {
                Texture2D capture = null;
                try
                {
                    int longest = Mathf.Max(Screen.width, Screen.height);
                    capture = ScreenCapture.CaptureScreenshotAsTexture();
                    var pixels = capture.GetPixels32();
                    byte[] rgba = new byte[pixels.Length * 4];
                    for (int y = 0; y < capture.height; y++)
                    for (int x = 0; x < capture.width; x++)
                    {
                        Color32 color = pixels[(capture.height - 1 - y) * capture.width + x];
                        int index = (y * capture.width + x) * 4;
                        rgba[index] = color.r;
                        rgba[index + 1] = color.g;
                        rgba[index + 2] = color.b;
                        rgba[index + 3] = color.a;
                    }
                    frame = new Capture.ScreenCaptureFrame(capture.width, capture.height, rgba, "LTC 遊戲");
                    jpeg = VisionFrameEncoder.EncodeJpeg(frame, Mathf.Min(longest, 1280), 72);
                }
                catch (Exception)
                {
                    if (!hidden) menuPanel.SetActive(true);
                    SetStatus("擷取失敗");
                    AddHistory("提問失敗", "無法擷取目前的 LTC 遊戲畫面。");
                    yield break;
                }
                finally { if (capture != null) Destroy(capture); }
                if (!hidden) menuPanel.SetActive(true);
            }
            SendQuestion(question, frame, jpeg);
        }

        async void SendQuestion(string question, Capture.ScreenCaptureFrame frame, byte[] jpeg)
        {
            using var cancellation = new CancellationTokenSource();
            questionCancellation = cancellation;
            send.interactable = false;
            owner.SetWorking(true);
            SetStatus("正在回答");
            AddHistory("你", question);
            try
            {
                if (vision != null && vision.IsUsingMockService)
                {
                    SetStatus("請切換到 AI 後端");
                    AddHistory("等待操作", "目前使用本機 Mock。切換至後端模式後可以針對畫面提問。");
                    RevealActivity();
                    input.text = question;
                    return;
                }
                if (vision != null)
                    frame = await vision.CaptureForQuestionAsync(cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                jpeg ??= VisionFrameEncoder.EncodeJpeg(frame, 1280, 72);
                var service = new BackendVisionAnalysisService(gameVisionSettings);
                var result = await service.AnalyzeAsync(jpeg, frame.SourceName, frame.CapturedAtUtc.ToString("O"), question, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                result.Normalize(.65f);
                SetStatus("回答完成");
                AddHistory(owner.CurrentPetDisplayName, Describe(result));
                RevealActivity();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this != null && !cancellation.IsCancellationRequested)
                {
                    SetStatus("回答遇到問題");
                    AddHistory("提問失敗", error.Message);
                    RevealActivity();
                }
            }
            finally
            {
                questionCancellation = null;
                if (this != null)
                {
                    send.interactable = true;
                    owner.SetWorking(scanning);
                }
            }
        }

        static string Describe(VisionAnalysisResult result) =>
            result.uncertain ? result.summary + "\n畫面資訊有限：" + result.uncertaintyReason : result.summary;

        void SetStatus(string value)
        {
            status = value;
            if (statusText != null) statusText.text = value;
        }

        void AddHistory(string title, string message)
        {
            history.Insert(0, title + "  " + DateTime.Now.ToString("HH:mm") + "\n" + message);
            if (history.Count > 30) history.RemoveAt(history.Count - 1);
            if (historyText != null) historyText.text = string.Join("\n\n", history);
            if (activityScroll != null) activityScroll.verticalNormalizedPosition = 1f;
        }

        void RevealActivity()
        {
            if (!menuPanel.activeSelf) return;
            OpenPanel(historyPanel);
            activityScroll.verticalNormalizedPosition = 1f;
        }

        static readonly Color Ink = new Color32(52, 50, 37, 255);
        static readonly Color Paper = new Color32(255, 248, 223, 255);
        static readonly Color Green = new Color32(216, 235, 193, 255);

        void BuildPanel()
        {
            var panel = (RectTransform)menuPanel.transform;
            panel.SetAsLastSibling();
            panel.GetComponent<Image>().enabled = false;
            Place(panel, 0, 0, 390, 535);

            var bar = Box(panel, "PetToolbar", 188, 0, 144, 42, Paper);
            toolbar = bar.gameObject;
            var background = bar.GetComponent<Image>();
            background.sprite = CreateToolbarSprite();
            background.type = Image.Type.Sliced;
            ButtonAt(bar, "提問", 8, 4, 63, 34, () => TogglePanel(questionPanel), Color.clear);
            var divider = Box(bar, "Divider", 71, 10, 1, 22, Green);
            divider.GetComponent<Image>().raycastTarget = false;
            ButtonAt(bar, "活動", 74, 4, 62, 34, () => TogglePanel(historyPanel), Color.clear);

            var composer = Box(panel, "QuestionPanel", 12, 370, 360, 82, Paper);
            questionPanel = composer.gameObject;
            var field = Box(composer, "QuickQuestion", 8, 33, 280, 40, Color.white);
            input = field.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = field.GetComponent<Image>();
            input.textViewport = field;
            input.textComponent = Label(field, "Text", "", 18, 8, 0, 264, 40);
            input.textComponent.richText = false;
            input.placeholder = Label(field, "Placeholder", "詢問遊戲畫面", 18, 8, 0, 264, 40);
            input.characterLimit = 400;
            input.onSubmit.AddListener(_ => QueueQuestion());
            send = ButtonAt(composer, "送出", 294, 33, 58, 40, QueueQuestion);
            captureNotice = Label(composer, "CaptureNotice", "", 14, 8, 4, 344, 25);
            captureNotice.overflowMode = TextOverflowModes.Ellipsis;
            UpdateCaptureNotice();
            questionPanel.SetActive(false);

            var activity = Box(panel, "Activity", 0, 355, 380, 172, Paper);
            statusText = Label(activity, "ActivityStatus", status, 16, 8, 141, 364, 28);
            var viewport = Box(activity, "Viewport", 8, 7, 364, 130, Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = activityScroll = activity.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            historyText = Label(viewport, "History", "目前沒有活動", 17, 0, 0, 364, 0);
            var content = historyText.rectTransform;
            content.anchorMin = content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, 1);
            content.anchoredPosition = Vector2.zero;
            historyText.alignment = TextAlignmentOptions.TopLeft;
            historyText.richText = false;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            historyPanel = activity.gameObject;
            historyPanel.SetActive(false);

            // 桌面版使用共用設定視窗，遊戲內則由寵物右鍵開啟同一組設定。
            Transform settingsParent = desktopSettings == null ? panel : desktopSettings.SettingsContent;
            var options = Box(settingsParent, "PetSettings", desktopSettings == null ? 0 : 65,
                desktopSettings == null ? 330 : 495, 380, desktopSettings == null ? 185 : 235, Paper);
            float titleY = desktopSettings == null ? 147 : 197;
            Label(options, "Title", "寵物設定", 24, 10, titleY, 260, 34);
            if (desktopSettings != null)
            {
                ButtonAt(options, "返回", 280, titleY, 90, 30, desktopSettings.ShowGeneralSettings);
                ButtonAt(options, "重設位置", 10, 151, 360, 33, desktopSettings.ResetPosition);
            }
            Label(options, "PetName", owner.CurrentPetDisplayName, 20, 10, 112, 245, 34);
            ButtonAt(options, "隱藏", 280, 112, 90, 30, () => SetHidden(true));
            ButtonAt(options, "更換寵物", 10, 73, 102, 34, () =>
            {
                owner.SelectNextOwnedPet();
                options.Find("PetName").GetComponent<TMP_Text>().text = owner.CurrentPetDisplayName;
            });
            ButtonAt(options, "簡約模式", 126, 73, 102, 34, () => { mini = !mini; PlayerPrefs.SetInt("LTC_Assistant_Mini", mini ? 1 : 0); SetHidden(false); PlayerPrefs.Save(); });
            Button motion = null;
            motion = ButtonAt(options, "減少動態", 243, 73, 127, 34, () =>
            {
                character.ReduceMotion = !character.ReduceMotion;
                PlayerPrefs.SetInt("LTC_Assistant_ReduceMotion", character.ReduceMotion ? 1 : 0);
                PlayerPrefs.Save();
                motion.GetComponentInChildren<TMP_Text>().text = character.ReduceMotion ? "減少動態 ✓" : "減少動態";
            });
            if (character.ReduceMotion) motion.GetComponentInChildren<TMP_Text>().text = "減少動態 ✓";
            sizeLabel = Label(options, "Size", "大小 " + Mathf.RoundToInt(scale * 100) + "%", 18, 122, 27, 137, 35);
            ButtonAt(options, "縮小", 10, 27, 102, 35, () => ChangeSize(-.1f));
            ButtonAt(options, "放大", 265, 27, 105, 35, () => ChangeSize(.1f));
            if (vision != null)
                ButtonAt(options, "切換擷取來源", 10, 2, 360, 24, () =>
                {
                    vision.SelectNextSource();
                    SetStatus(vision.SelectedSourceName);
                    AddHistory("擷取來源", vision.SelectedSourceName);
                });
            optionsPanel = options.gameObject;
            optionsPanel.SetActive(false);
            if (desktopSettings != null)
            {
                var entry = ButtonAt(settingsParent, "寵物設定", 28, 408, 454, 54, desktopSettings.OpenPetSettings);
                desktopSettings.RegisterPetSettings(entry.gameObject, optionsPanel);
            }
        }

        void ChangeSize(float delta)
        {
            scale = Mathf.Clamp(scale + delta, .65f, 1.25f);
            PlayerPrefs.SetFloat("LTC_Assistant_PetScale", scale);
            PlayerPrefs.Save();
            ApplyPetScale();
            sizeLabel.text = "大小 " + Mathf.RoundToInt(scale * 100) + "%";
        }

        void ApplyPetScale() => character.CharacterImage.rectTransform.sizeDelta = Vector2.one * (250f * scale);

        void UpdateCaptureNotice()
        {
            if (captureNotice == null) return;
            string source = vision == null ? "目前的 LTC 遊戲" : vision.SelectedSourceName;
            captureNotice.text = "送出會擷取：" + source;
        }

        public bool ContainsPointer(Vector2 point) =>
            !hidden && (Contains(characterObject, point) || Contains(toolbar, point) ||
                        Contains(questionPanel, point) || Contains(historyPanel, point) || Contains(optionsPanel, point));

        static bool Contains(GameObject target, Vector2 point) =>
            target != null && target.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)target.transform, point);

        void TogglePanel(GameObject panel)
        {
            OpenPanel(panel.activeSelf ? null : panel);
        }

        void OpenPanel(GameObject panel)
        {
            if (panel != questionPanel) input.DeactivateInputField();
            questionPanel.SetActive(panel == questionPanel);
            historyPanel.SetActive(panel == historyPanel);
            if (desktopSettings == null) optionsPanel.SetActive(panel == optionsPanel);
            if (panel == questionPanel)
            {
                UpdateCaptureNotice();
                input.ActivateInputField();
            }
        }

        // 用可縮放的圓角底板繪製快捷列。
        Sprite CreateToolbarSprite()
        {
            const int size = 44;
            const float radius = 20f;
            toolbarTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x + .5f - size * .5f) - (size * .5f - radius));
                float dy = Mathf.Max(0f, Mathf.Abs(y + .5f - size * .5f) - (size * .5f - radius));
                byte alpha = (byte)(255f * Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy)));
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
            toolbarTexture.SetPixels32(pixels);
            toolbarTexture.Apply(false, true);
            toolbarSprite = Sprite.Create(toolbarTexture, new Rect(0, 0, size, size), Vector2.one * .5f,
                100f, 0, SpriteMeshType.FullRect, Vector4.one * radius);
            return toolbarSprite;
        }

        RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var box = new GameObject(name, typeof(RectTransform), typeof(Image));
            box.transform.SetParent(parent, false);
            box.GetComponent<Image>().color = color;
            var rect = (RectTransform)box.transform;
            Place(rect, x, y, w, h);
            return rect;
        }

        TextMeshProUGUI Label(Transform parent, string name, string text, float size, float x, float y, float w, float h)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            var label = obj.GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.color = Ink;
            label.fontSize = size;
            label.text = text;
            label.raycastTarget = false;
            label.richText = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Place(label.rectTransform, x, y, w, h);
            return label;
        }

        Button ButtonAt(Transform parent, string title, float x, float y, float w, float h, Action action, Color? background = null)
        {
            var rect = Box(parent, title, x, y, w, h, background ?? Green);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label(rect, "Label", title, 16, 0, 0, w, h);
            label.alignment = TextAlignmentOptions.Center;
            button.targetGraphic = background == Color.clear ? label : rect.GetComponent<Image>();
            button.onClick.AddListener(() => action());
            return button;
        }

        static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
        }
    }
}
