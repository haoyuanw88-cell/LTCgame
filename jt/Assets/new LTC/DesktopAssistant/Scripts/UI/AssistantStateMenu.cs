using System;
using System.Collections;
using System.Threading;
using LTC.DesktopAssistant.AI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LTC.DesktopAssistant
{
    /// <summary>點寵物展開文字與語音輸入，並在提問面板顯示最新回覆。</summary>
    public sealed class AssistantStateMenu : MonoBehaviour
    {
        [SerializeField] GameObject menuPanel;
        DesktopAssistantController owner;
        AssistantCharacterView character;
        VisionAnalysisController vision;
        Windows.DesktopAssistantSettingsPanel desktopSettings;
        VisionAnalysisSettings gameVisionSettings;
        TMP_FontAsset font;
        TMP_InputField input;
        TMP_Text replyText;
        GameObject toolbar, questionPanel, optionsPanel;
        Sprite toolbarSprite;
        Texture2D toolbarTexture;
        Button send, voiceButton;
        CancellationTokenSource questionCancellation;
        bool scanning, hidden, mini;
        bool usesNativeOverlay;
        string reply = "";
        string pendingQuestion;
        AudioClip recording;
        string voiceDevice;
        CancellationTokenSource voiceCancellation;
        bool listening;
        bool useTaigiVoice;
        bool recordingTaigi;
        int filledRecordingFrames;
        float voiceDeadline;
        TextMeshProUGUI sizeLabel;
        TMP_Text petNameLabel, motionLabel, voiceLanguageLabel;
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
            font = view.InterfaceFont != null ? view.InterfaceFont : TMP_Settings.defaultFontAsset;
            vision = FindFirstObjectByType<VisionAnalysisController>();
            desktopSettings = FindFirstObjectByType<Windows.DesktopAssistantSettingsPanel>();
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            usesNativeOverlay = FindFirstObjectByType<Windows.WindowsDesktopOverlayController>() != null;
#endif
            gameVisionSettings = ScriptableObject.CreateInstance<VisionAnalysisSettings>();
            mini = AssistantPreferences.Mini;
            useTaigiVoice = AssistantPreferences.TaigiVoice;
            character.ReduceMotion = AssistantPreferences.ReduceMotion;
            scale = AssistantPreferences.PetScale;
            ApplyPetScale();
            character.SetBottomOffset(48f);
            BuildPanel();
            AssistantPreferences.OptionsChanged += ApplyOptions;
            AssistantPreferences.SelectedPetChanged += RefreshPetName;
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
            AssistantPreferences.OptionsChanged -= ApplyOptions;
            AssistantPreferences.SelectedPetChanged -= RefreshPetName;
            ReleaseDictation();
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

        void OnDisable() => ReleaseDictation();

        // 錄音只在點擊語音按鍵後開始，轉成文字後由玩家確認送出。
        void ToggleVoice()
        {
            if (questionCancellation != null || pendingQuestion != null || voiceCancellation != null) return;
            if (listening)
            {
                FinishRecording();
                return;
            }
            OpenPanel(questionPanel);
            if (!useTaigiVoice && vision != null && vision.IsUsingMockService)
            {
                SetReply("請先在設定中開啟 AI 後端。");
                return;
            }
            if (Microphone.devices.Length == 0)
            {
                SetReply("找不到麥克風。請接上麥克風，並確認 Windows 允許桌面應用程式存取。");
                return;
            }
            input.DeactivateInputField();
            try
            {
                voiceDevice = Microphone.devices[0];
                recording = Microphone.Start(voiceDevice, false, 16, 16000);
                if (recording == null) throw new InvalidOperationException();
                recordingTaigi = useTaigiVoice;
                listening = true;
                voiceDeadline = Time.unscaledTime + 15f;
                send.interactable = false;
                SetReply(recordingTaigi ? "正在錄台語…再點一次停止並辨識。" : "正在錄音…再點一次停止並轉成文字。");
            }
            catch (Exception)
            {
                ReleaseDictation();
                SetReply("無法開始錄音，請檢查麥克風權限。");
            }
        }

        async void FinishRecording()
        {
            if (!listening || recording == null) return;
            byte[] wav;
            try
            {
                int frames = Microphone.GetPosition(voiceDevice);
                if (frames <= 0 && Time.unscaledTime >= voiceDeadline)
                    frames = filledRecordingFrames;
                if (frames <= 0) throw new InvalidOperationException();
                wav = EncodeVoiceWav(recording, frames);
            }
            catch (Exception)
            {
                SetReply("沒有錄到聲音，請檢查麥克風或再錄一次。");
                return;
            }
            finally { ReleaseDictation(); }

            using var cancellation = new CancellationTokenSource();
            voiceCancellation = cancellation;
            send.interactable = voiceButton.interactable = false;
            SetReply("正在轉成文字…");
            try
            {
                var service = new BackendVisionAnalysisService(gameVisionSettings);
                string transcript = await service.TranscribeAsync(wav, recordingTaigi, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(transcript))
                {
                    SetReply("沒有辨識到語音，請再試一次。");
                    return;
                }
                string combined = (input.text + " " + transcript.Trim()).Trim();
                input.text = combined.Length <= input.characterLimit ? combined : combined.Substring(0, input.characterLimit);
                SetReply("");
                input.ActivateInputField();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this != null && !cancellation.IsCancellationRequested) SetReply(error.Message);
            }
            finally
            {
                voiceCancellation = null;
                if (this != null) send.interactable = voiceButton.interactable = questionCancellation == null;
            }
        }

        // 編碼為單聲道 PCM16 WAV，避免把裝置的多聲道格式直接交給後端。
        static byte[] EncodeVoiceWav(AudioClip clip, int frames)
        {
            var samples = new float[frames * clip.channels];
            if (!clip.GetData(samples, 0)) throw new InvalidOperationException("無法讀取錄音。");
            using var stream = new System.IO.MemoryStream();
            using var writer = new System.IO.BinaryWriter(stream);
            writer.Write(new byte[] { 82, 73, 70, 70 }); // RIFF
            writer.Write(36 + frames * 2);
            writer.Write(new byte[] { 87, 65, 86, 69, 102, 109, 116, 32 }); // WAVEfmt
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(clip.frequency);
            writer.Write(clip.frequency * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(new byte[] { 100, 97, 116, 97 }); // data
            writer.Write(frames * 2);
            for (int i = 0; i < frames; i++)
            {
                float sample = 0;
                for (int ch = 0; ch < clip.channels; ch++) sample += samples[i * clip.channels + ch];
                writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample / clip.channels, -1f, 1f) * 32767f));
            }
            return stream.ToArray();
        }

        void ReleaseDictation()
        {
            voiceCancellation?.Cancel();
            listening = false;
            if (recording != null)
            {
                Microphone.End(voiceDevice);
                Destroy(recording);
                recording = null;
            }
            voiceDevice = null;
            filledRecordingFrames = 0;
            if (send != null) send.interactable = questionCancellation == null && voiceCancellation == null;
        }

        void Update()
        {
            if (owner == null) return;
            if (listening)
            {
                filledRecordingFrames = Mathf.Max(filledRecordingFrames, Microphone.GetPosition(voiceDevice));
                if (Time.unscaledTime >= voiceDeadline) FinishRecording();
            }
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
            AlignQuestionPanel();
            if (hidden)
            {
                OpenPanel(null);
                menuPanel.SetActive(false);
                character.HideBubble();
            }
        }

        public bool CanShowReminderBubble => !hidden && !mini;

        void OnAnalysisStarted()
        {
            scanning = true;
            if (questionCancellation != null) return;
            owner.SetWorking(true);
        }

        void OnAnalysisCompleted(VisionAnalysisResult result)
        {
            scanning = false;
            if (questionCancellation != null) return;
            owner.SetWorking(false);
        }

        void OnAnalysisFailed(string message)
        {
            scanning = false;
            if (questionCancellation != null) return;
            owner.SetWorking(false);
        }

        void OnSourceChanged()
        {
            CancelCurrentWork();
            SetReply("");
        }

        void OnModeChanged()
        {
            CancelCurrentWork();
            SetReply("");
        }

        void CancelCurrentWork()
        {
            scanning = false;
            questionCancellation?.Cancel();
            owner.SetWorking(false);
        }

        void QueueQuestion()
        {
            if (listening || voiceCancellation != null) return;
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
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            // 查詢自己的統計時只需要文字，直接送出，不擷取遊戲畫面。
            if (OllamaVisionAnalysis.IsRecordQuestion(pendingQuestion))
            {
                string recordQuestion = pendingQuestion;
                pendingQuestion = null;
                SendQuestion(recordQuestion, null, null);
                yield break;
            }
#endif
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
                    input.text = question;
                    SetReply("無法擷取目前的 LTC 遊戲畫面。");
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
            voiceButton.interactable = false;
            owner.SetWorking(true);
            SetReply("正在回答…");
            try
            {
                bool records = false;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                records = OllamaVisionAnalysis.IsRecordQuestion(question);
#else
                if (vision != null && vision.IsUsingMockService)
                {
                    SetReply("請在設定中切換到 AI 後端後再送出。");
                    input.text = question;
                    return;
                }
#endif
                if (!records && vision != null)
                    frame = await vision.CaptureForQuestionAsync(cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (!records) jpeg ??= VisionFrameEncoder.EncodeJpeg(frame, 1280, 72);
                var service = new BackendVisionAnalysisService(gameVisionSettings);
                var result = await service.AnalyzeAsync(jpeg, frame?.SourceName, frame?.CapturedAtUtc.ToString("O"), question, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                result.Normalize(.65f);
                SetReply(Describe(result));
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this != null && !cancellation.IsCancellationRequested)
                {
                    if (input.text.Length == 0) input.text = question;
                    SetReply(error.Message);
                }
            }
            finally
            {
                questionCancellation = null;
                if (this != null)
                {
                    send.interactable = true;
                    voiceButton.interactable = true;
                    owner.SetWorking(scanning);
                }
            }
        }

        static string Describe(VisionAnalysisResult result) =>
            result.uncertain ? result.summary + "\n畫面資訊有限：" + result.uncertaintyReason : result.summary;

        void SetReply(string value)
        {
            reply = value;
            replyText.text = value;
            replyText.transform.parent.gameObject.SetActive(value.Length > 0);
        }

        static readonly Color Ink = new Color32(52, 50, 37, 255);
        static readonly Color TextInk = new Color32(30, 28, 21, 255);
        static readonly Color PlaceholderInk = new Color32(76, 70, 55, 255);
        static readonly Color Paper = new Color32(255, 248, 223, 255);
        static readonly Color Green = new Color32(216, 235, 193, 255);

        void BuildPanel()
        {
            var panel = (RectTransform)menuPanel.transform;
            panel.SetAsLastSibling();
            Place(panel, 0, 0, 390, 535);

            var bar = Box(panel, "PetToolbar", 188, 0, 144, 42, Paper);
            toolbar = bar.gameObject;
            var background = bar.GetComponent<Image>();
            background.sprite = CreateToolbarSprite();
            background.type = Image.Type.Sliced;
            var textButton = ButtonAt(bar, "文字輸入", 8, 4, 63, 34, () => TogglePanel(questionPanel), Color.clear);
            DrawInputIcon(textButton, false);
            var divider = Box(bar, "Divider", 71, 10, 1, 22, Green);
            divider.GetComponent<Image>().raycastTarget = false;
            voiceButton = ButtonAt(bar, "語音輸入", 74, 4, 62, 34, ToggleVoice, Color.clear);
            DrawInputIcon(voiceButton, true);

            var composer = Box(panel, "QuestionPanel", 140, 0, 240, 56, Paper);
            questionPanel = composer.gameObject;
            AlignQuestionPanel();
            var field = Box(composer, "QuickQuestion", 8, 8, 160, 40, Color.white);
            input = field.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = field.GetComponent<Image>();
            // 文字、提示和 TMP 游標共用置中的內框，長文也不會溢出輸入列。
            var viewport = new GameObject("TextViewport", typeof(RectTransform), typeof(RectMask2D))
                .GetComponent<RectTransform>();
            viewport.SetParent(field, false);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(8f, 2f);
            viewport.offsetMax = new Vector2(-8f, -2f);
            input.textViewport = viewport;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.textComponent = InputLabel(viewport, "Text", "");
            // 由輸入框統一關閉富文字，避免 IME 插入的底線標記顯示成文字。
            input.richText = false;
            var placeholder = InputLabel(viewport, "Placeholder", "請提問");
            placeholder.color = PlaceholderInk;
            input.placeholder = placeholder;
            input.characterLimit = 400;
            input.onSubmit.AddListener(_ => QueueQuestion());
            send = ButtonAt(composer, "送出", 174, 8, 58, 40, QueueQuestion);
            questionPanel.SetActive(false);

            var response = Box(composer, "Reply", -120, 58, 360, 80, Paper);
            replyText = Label(response, "ReplyText", reply, 17, 8, 4, 344, 72);
            replyText.enableAutoSizing = true;
            replyText.fontSizeMin = 13;
            replyText.fontSizeMax = 17;
            replyText.overflowMode = TextOverflowModes.Ellipsis;
            response.gameObject.SetActive(false);

            // 桌面版使用共用設定視窗，遊戲內則由寵物右鍵開啟同一組設定。
            Transform settingsParent = desktopSettings == null ? panel : desktopSettings.SettingsContent;
            float modelRow = 0f;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            modelRow = 34f;
#endif
            var options = Box(settingsParent, "PetSettings", desktopSettings == null ? 0 : 65,
                desktopSettings == null ? 301 - modelRow : 466 - modelRow, 380,
                (desktopSettings == null ? 214 : 264) + modelRow, Paper);
            float titleY = desktopSettings == null ? 176 : 226;
            Label(options, "Title", "寵物設定", 24, 10, titleY, 260, 34);
            if (desktopSettings != null)
            {
                ButtonAt(options, "返回", 280, titleY, 90, 30, desktopSettings.ShowGeneralSettings);
                ButtonAt(options, "重設位置", 10, 180, 360, 33, desktopSettings.ResetPosition);
            }
            petNameLabel = Label(options, "PetName", owner.CurrentPetDisplayName, 20, 10, 141, 245, 34);
            ButtonAt(options, "隱藏", 280, 141, 90, 30, () => SetHidden(true));
            ButtonAt(options, "更換寵物", 10, 102, 102, 34, owner.SelectNextOwnedPet);
            ButtonAt(options, "簡約模式", 126, 102, 102, 34, () => AssistantPreferences.Mini = !mini);
            motionLabel = ButtonAt(options, "減少動態", 243, 102, 127, 34,
                () => AssistantPreferences.ReduceMotion = !character.ReduceMotion).GetComponentInChildren<TMP_Text>();
            motionLabel.text = character.ReduceMotion ? "減少動態 ✓" : "減少動態";
            sizeLabel = Label(options, "Size", "大小 " + Mathf.RoundToInt(scale * 100) + "%", 18, 122, 56, 137, 35);
            ButtonAt(options, "縮小", 10, 56, 102, 35, () => ChangeSize(-.1f));
            ButtonAt(options, "放大", 265, 56, 105, 35, () => ChangeSize(.1f));
            // 語音模式與寵物設定一起保存，下一次錄音才套用新設定。
            voiceLanguageLabel = ButtonAt(options, VoiceLanguageLabel(), 10, 27, 360, 27,
                () => AssistantPreferences.TaigiVoice = !useTaigiVoice).GetComponentInChildren<TMP_Text>();
            if (vision != null)
                ButtonAt(options, "切換擷取來源", 10, 2, 360, 24, () =>
                {
                    vision.SelectNextSource();
                });
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            // 新增模型列時維持原有控制項的螢幕位置。
            foreach (RectTransform child in options)
                child.anchoredPosition += Vector2.up * modelRow;
            var modelButton = ButtonAt(options, LocalModelLabel(), 10, 2, 360, 29, LTCOllamaBootstrap.SwitchModel);
            var modelLabel = modelButton.GetComponentInChildren<TMP_Text>();
            modelButton.onClick.AddListener(() => modelLabel.text = LocalModelLabel());
#endif
            optionsPanel = options.gameObject;
            optionsPanel.SetActive(false);
            if (desktopSettings != null)
            {
                var entry = ButtonAt(settingsParent, "寵物設定", 28, 408, 454, 54, desktopSettings.OpenPetSettings);
                desktopSettings.RegisterPetSettings(entry.gameObject, optionsPanel);
            }
        }

        string VoiceLanguageLabel() => useTaigiVoice ? "語音語言：台語" : "語音語言：自動";

        static string LocalModelLabel() => LTCOllamaBootstrap.SelectedModelName == LTCOllamaBootstrap.AlternativeModelName
            ? "地端模型：Meta Llama 3.2 Vision 11B"
            : "地端模型：Google Gemma 3 4B";

        void RefreshPetName(string id) => petNameLabel.text = AssistantPreferences.GetPetDisplayName(id);

        void ChangeSize(float delta)
            => AssistantPreferences.PetScale = scale + delta;

        // 套用遊戲設定與寵物選單變更的共同偏好。
        void ApplyOptions()
        {
            bool miniChanged = mini != AssistantPreferences.Mini;
            mini = AssistantPreferences.Mini;
            useTaigiVoice = AssistantPreferences.TaigiVoice;
            character.ReduceMotion = AssistantPreferences.ReduceMotion;
            scale = AssistantPreferences.PetScale;
            ApplyPetScale();
            if (miniChanged)
            {
                SetHidden(false);
                if (mini) menuPanel.SetActive(true);
            }
            sizeLabel.text = "大小 " + Mathf.RoundToInt(scale * 100) + "%";
            motionLabel.text = character.ReduceMotion ? "減少動態 ✓" : "減少動態";
            voiceLanguageLabel.text = VoiceLanguageLabel();
        }

        void ApplyPetScale()
        {
            character.CharacterImage.rectTransform.sizeDelta = Vector2.one * (250f * scale);
            AlignQuestionPanel();
        }

        // 輸入列跟著寵物大小移動，簡約模式則貼在快捷列上方。
        void AlignQuestionPanel()
        {
            if (questionPanel == null) return;
            var panel = (RectTransform)questionPanel.transform;
            var pet = character.CharacterImage.rectTransform;
            float top = mini ? 42f : pet.anchoredPosition.y + pet.rect.height * (1f - pet.pivot.y);
            panel.anchoredPosition = new Vector2(panel.anchoredPosition.x, top + 12f);
        }

        public bool ContainsPointer(Vector2 point) =>
            !hidden && (Contains(characterObject, point) || Contains(toolbar, point) ||
                        Contains(questionPanel, point) ||
                        Contains(replyText == null ? null : replyText.transform.parent.gameObject, point) ||
                        Contains(optionsPanel, point));

        static bool Contains(GameObject target, Vector2 point) =>
            target != null && target.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)target.transform, point);

        void TogglePanel(GameObject panel)
        {
            OpenPanel(panel.activeSelf ? null : panel);
        }

        void OpenPanel(GameObject panel)
        {
            if (panel != questionPanel)
            {
                if (listening || voiceCancellation != null) SetReply("");
                ReleaseDictation();
                input.DeactivateInputField();
            }
            questionPanel.SetActive(panel == questionPanel);
            if (desktopSettings == null) optionsPanel.SetActive(panel == optionsPanel);
            if (panel == questionPanel)
            {
                input.ActivateInputField();
            }
        }

        // 用 Unity UI 畫通用圖示，避免依賴特殊字型字元。
        void DrawInputIcon(Button button, bool voice)
        {
            button.GetComponentInChildren<TMP_Text>().gameObject.SetActive(false);
            button.targetGraphic = button.GetComponent<Image>();
            void Stroke(float x, float y, float width, float height, float rotation = 0f)
            {
                var line = Box(button.transform, "IconStroke", x, y, width, height, Ink);
                line.GetComponent<Image>().raycastTarget = false;
                line.localRotation = Quaternion.Euler(0f, 0f, rotation);
            }
            if (voice)
            {
                Stroke(18, 13, 2, 8);
                Stroke(24, 10, 2, 14);
                Stroke(30, 6, 2, 22);
                Stroke(36, 9, 2, 16);
                Stroke(42, 13, 2, 8);
                return;
            }
            Stroke(20, 9, 2, 17);
            Stroke(20, 8, 21, 2);
            Stroke(39, 9, 2, 9);
            Stroke(21, 25, 9, 2);
            Stroke(28, 13, 19, 3, 45);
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

        TextMeshProUGUI InputLabel(RectTransform viewport, string name, string value)
        {
            var label = Label(viewport, name, value, 18, 0, 0, 0, 0);
            var rect = label.rectTransform;
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return label;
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
            // 問答與寵物設定沿用同一字型，深色粗體在淺色面板上更清楚。
            label.color = TextInk;
            label.fontStyle = FontStyles.Bold;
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
