using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LTC.Tests
{
    public sealed class GameSettingsPlayModeTests
    {
        [TestCase(50, 50, 0)]
        [TestCase(5, 2, 20)]
        [TestCase(10, 0, 100)]
        [TestCase(0, 3, 0)]
        public void StroopScoreOffsetsGuessing(int correct, int wrong, int expected)
        {
            var method = TypeOf("ColorMatchStroopGameManager").GetMethod("RoundScore");
            Assert.IsNotNull(method);
            Assert.AreEqual(expected, method.Invoke(null, new object[] { correct, wrong }));
        }

        private const string Key = "LTC_GameTutorialsEnabled";
        private const string UnlockKey = "LTC_UnlockAllLevels";
        private const string TaigiVoiceKey = "LTC_Assistant_TaigiVoice";
        private bool hadPreference;
        private int previousPreference;
        private bool hadUnlockPreference;
        private int previousUnlockPreference;
        private bool hadTaigiVoice;
        private int previousTaigiVoice;
        private static Type TypeOf(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType(name)).First(t => t != null);
        private static MonoBehaviour Find(string name) => UnityEngine.Object.FindObjectsByType<MonoBehaviour>(
            FindObjectsInactive.Include, FindObjectsSortMode.None).First(b => b != null && b.GetType().Name == name);
        private static object Field(object obj, string name) => obj.GetType().GetField(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(obj);
        private static object Property(object obj, string name) => obj.GetType().GetProperty(name).GetValue(obj);
        private static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Invoke(obj, args);
        private static void SetPreference(bool enabled) => TypeOf("LTCGameSettings")
            .GetProperty("TutorialsEnabled").SetValue(null, enabled);

        private static IEnumerator LoadGopherForTutorialTest()
        {
            // Test teaching and countdown without requiring camera hardware/model files.
            SceneManager.sceneLoaded += DisableGopherTracking;
            try
            {
                SceneManager.LoadScene("gopher");
                yield return null;
                yield return null;
            }
            finally { SceneManager.sceneLoaded -= DisableGopherTracking; }
        }

        private static void DisableGopherTracking(Scene scene, LoadSceneMode mode)
        {
            foreach (var behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (behaviour != null && behaviour.gameObject.scene == scene && behaviour.GetType().Name == "HandLandmarkerRunner")
                    behaviour.enabled = false;
            var manager = Find("MoleManager");
            manager.GetType().GetField("handDataSource").SetValue(manager, null);
        }

        [SetUp]
        public void SavePreference()
        {
            hadPreference = PlayerPrefs.HasKey(Key);
            previousPreference = PlayerPrefs.GetInt(Key);
            hadUnlockPreference = PlayerPrefs.HasKey(UnlockKey);
            previousUnlockPreference = PlayerPrefs.GetInt(UnlockKey);
            hadTaigiVoice = PlayerPrefs.HasKey(TaigiVoiceKey);
            previousTaigiVoice = PlayerPrefs.GetInt(TaigiVoiceKey);
        }

        [TearDown]
        public void RestorePreference()
        {
            if (hadPreference) PlayerPrefs.SetInt(Key, previousPreference);
            else PlayerPrefs.DeleteKey(Key);
            if (hadUnlockPreference) PlayerPrefs.SetInt(UnlockKey, previousUnlockPreference);
            else PlayerPrefs.DeleteKey(UnlockKey);
            if (hadTaigiVoice) PlayerPrefs.SetInt(TaigiVoiceKey, previousTaigiVoice);
            else PlayerPrefs.DeleteKey(TaigiVoiceKey);
            PlayerPrefs.Save();
            foreach (string type in new[] { "GameController" })
                TypeOf(type).GetField("tutorialShownThisSession", BindingFlags.NonPublic | BindingFlags.Static)
                    .SetValue(null, false);
        }

        [UnityTest]
        public IEnumerator SettingsOpensSavesAcrossSceneReloadAndReturns()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.DeleteKey(UnlockKey);
            Assert.IsTrue((bool)TypeOf("LTCGameSettings").GetProperty("TutorialsEnabled").GetValue(null),
                "Tutorials should be enabled for players without a saved preference.");
            SceneManager.LoadScene("GameScene"); yield return null; yield return null;
            var catalog = Find("CognitiveGameCatalogController");
            var root = catalog.transform.Find("Cognitive Catalog Canvas");
            root.Find("首次引導").gameObject.SetActive(false);
            root.Find("每日登入彈窗").gameObject.SetActive(false);
            root.Find("底部導覽/我的").GetComponent<Button>().onClick.Invoke();
            var entry = root.Find("我的頁/個人資料內容/設定").GetComponent<Button>();
            Assert.IsTrue(entry.interactable);
            entry.onClick.Invoke();
            var page = root.Find("設定頁");
            Assert.IsTrue(page.gameObject.activeInHierarchy);
            Assert.AreEqual(root.childCount - 1, page.GetSiblingIndex());
            // 從原本的遊戲設定開啟助理設定，切換語音後可返回。
            PlayerPrefs.DeleteKey(TaigiVoiceKey);
            page.Find("設定內容/寵物助理設定").GetComponent<Button>().onClick.Invoke();
            var petPage = page.Find("寵物助理設定頁");
            Assert.IsTrue(petPage.gameObject.activeInHierarchy);
            petPage.Find("寵物助理設定內容/語音語言按鈕").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(1, PlayerPrefs.GetInt(TaigiVoiceKey));
            petPage.Find("返回設定").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(petPage.gameObject.activeSelf);
            var toggle = page.Find("設定內容/遊戲教學開關").GetComponent<Toggle>();
            Assert.IsTrue(toggle.isOn);
            toggle.isOn = false;
            Assert.AreEqual(0, PlayerPrefs.GetInt(Key));
            var unlock = page.Find("設定內容/解鎖所有關卡開關").GetComponent<Toggle>();
            Assert.IsFalse(unlock.isOn);
            unlock.isOn = true;
            Assert.AreEqual(1, PlayerPrefs.GetInt(UnlockKey));
            page.Find("返回我的頁").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(page.gameObject.activeSelf);
            Assert.IsTrue(root.Find("我的頁").gameObject.activeInHierarchy);
            SceneManager.LoadScene("GameScene"); yield return null; yield return null;
            root = Find("CognitiveGameCatalogController").transform.Find("Cognitive Catalog Canvas");
            root.Find("我的頁/個人資料內容/設定").GetComponent<Button>().onClick.Invoke();
            toggle = root.Find("設定頁/設定內容/遊戲教學開關").GetComponent<Toggle>();
            Assert.IsFalse(toggle.isOn, "Reloading must retain the saved setting.");
            unlock = root.Find("設定頁/設定內容/解鎖所有關卡開關").GetComponent<Toggle>();
            Assert.IsTrue(unlock.isOn);
            unlock.isOn = false;
            Assert.AreEqual(0, PlayerPrefs.GetInt(UnlockKey));
            toggle.isOn = true;
            Assert.AreEqual(1, PlayerPrefs.GetInt(Key));
        }

        [UnityTest]
        public IEnumerator QuitConfirmationCanBeCancelledAndReopensWithSettings()
        {
            SceneManager.LoadScene("GameScene"); yield return null; yield return null;
            var root = Find("CognitiveGameCatalogController").transform.Find("Cognitive Catalog Canvas");
            var entry = root.Find("我的頁/個人資料內容/設定").GetComponent<Button>();
            entry.onClick.Invoke();
            var page = root.Find("設定頁");
            var quit = page.Find("退出遊戲").GetComponent<Button>();
            var confirmation = page.Find("退出遊戲確認");
            var cancel = confirmation.Find("確認卡片/取消").GetComponent<Button>();
            var eventSystem = UnityEngine.EventSystems.EventSystem.current;

            Assert.IsFalse(confirmation.gameObject.activeSelf);
            quit.onClick.Invoke();
            Assert.IsTrue(confirmation.gameObject.activeInHierarchy);
            Assert.AreEqual(page.childCount - 1, confirmation.GetSiblingIndex());
            Assert.AreSame(cancel.gameObject, eventSystem.currentSelectedGameObject);

            cancel.onClick.Invoke();
            Assert.IsFalse(confirmation.gameObject.activeSelf);
            Assert.IsTrue(page.gameObject.activeInHierarchy);
            Assert.AreSame(quit.gameObject, eventSystem.currentSelectedGameObject);

            quit.onClick.Invoke();
            page.Find("返回我的頁").GetComponent<Button>().onClick.Invoke();
            entry.onClick.Invoke();
            Assert.IsFalse(confirmation.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator SettingsReturnsToTitleWithACancellableExitButton()
        {
            SceneManager.LoadScene("GameScene"); yield return null; yield return null;
            var root = Find("CognitiveGameCatalogController").transform.Find("Cognitive Catalog Canvas");
            root.Find("我的頁/個人資料內容/設定").GetComponent<Button>().onClick.Invoke();
            yield return WaitForSceneLoader();
            root.Find("設定頁/返回標題介面").GetComponent<Button>().onClick.Invoke();
            yield return WaitForSceneLoader();
            Assert.AreEqual("LoginScene", SceneManager.GetActiveScene().name);

            var exit = GameObject.Find("ExitGameButton").GetComponent<Button>();
            Assert.IsTrue(exit.isActiveAndEnabled && exit.IsInteractable());
            var confirmation = exit.transform.parent.Find("退出遊戲確認");
            Assert.IsFalse(confirmation.gameObject.activeSelf);
            exit.onClick.Invoke();
            Assert.IsTrue(confirmation.gameObject.activeInHierarchy);
            confirmation.Find("確認卡片/取消").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(confirmation.gameObject.activeSelf);
            Assert.AreEqual("LoginScene", SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator TitleShowsBuildVersionAndCanOpenAndCloseReleaseNotes()
        {
            SceneManager.LoadScene("LoginScene"); yield return null; yield return null;
            var version = GameObject.Find("Game Version Text").GetComponent<Text>();
            Assert.AreEqual("版本 v" + Application.version, version.text);
            Assert.AreEqual(Vector2.zero, version.rectTransform.anchorMin);

            var title = GameObject.Find("ExitGameButton").transform.parent;
            var entry = title.Find("版本更新紀錄按鈕").GetComponent<Button>();
            var dialog = title.Find("版本更新紀錄");
            Assert.IsFalse(dialog.gameObject.activeSelf);
            entry.onClick.Invoke();
            yield return null;

            Assert.IsTrue(dialog.gameObject.activeInHierarchy);
            var scroll = dialog.GetComponentInChildren<ScrollRect>();
            Assert.IsFalse(scroll.horizontal);
            Assert.IsTrue(scroll.vertical);
            Assert.NotNull(scroll.content);
            Assert.Greater(scroll.content.rect.height, 0f);
            var label = scroll.content.GetComponents<Component>()
                .Single(component => component.GetType().Name == "TextMeshProUGUI");
            var text = label.GetType().GetProperty("text");
            var notes = Resources.Load<TextAsset>("LTCReleaseNotes");
            Assert.NotNull(notes);
            StringAssert.StartsWith($"<size=34><b>v{Application.version}</b></size>", notes.text);
            Assert.AreEqual(notes.text, text.GetValue(label));
            text.SetValue(label, string.Join("\n", Enumerable.Repeat("更新紀錄", 40)));
            Canvas.ForceUpdateCanvases();
            Assert.Greater(scroll.content.rect.height, scroll.viewport.rect.height);
            scroll.verticalNormalizedPosition = 0f;

            var close = dialog.Find("內容/關閉").GetComponent<Button>();
            close.onClick.Invoke();
            Assert.IsFalse(dialog.gameObject.activeSelf);
            entry.onClick.Invoke();
            Assert.AreEqual(1f, scroll.verticalNormalizedPosition, .01f);
            close.onClick.Invoke();
            Assert.IsFalse(dialog.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator TitleFeedbackRejectsBlankInputAndKeepsUnsentDraft()
        {
            SceneManager.LoadScene("LoginScene"); yield return null; yield return null;
            var title = GameObject.Find("ExitGameButton").transform.parent;
            var entry = title.Find("問題回饋").GetComponent<Button>();
            var dialog = title.Find("問題回饋視窗");
            var submit = dialog.Find("內容/送出意見").GetComponent<Button>();
            var close = dialog.Find("內容/關閉").GetComponent<Button>();
            var input = dialog.Find("內容/意見輸入").GetComponents<Component>()
                .Single(component => component.GetType().Name == "TMP_InputField");

            Assert.IsFalse(dialog.gameObject.activeSelf);
            entry.onClick.Invoke();
            Assert.IsTrue(dialog.gameObject.activeInHierarchy);
            Assert.IsFalse(submit.interactable);
            input.GetType().GetProperty("text").SetValue(input, "　 ");
            Assert.IsFalse(submit.interactable);
            const string draft = "無法登入\n請協助確認。";
            input.GetType().GetProperty("text").SetValue(input, draft);
            Assert.IsTrue(submit.interactable);
            close.onClick.Invoke();
            entry.onClick.Invoke();
            Assert.AreEqual(draft, Property(input, "text"));
        }

        [UnityTest]
        public IEnumerator ReturningToTitleFromPausedSettingsClearsPause()
        {
            SetPreference(false);
            SceneManager.LoadScene("js"); yield return null; yield return null;
            var pause = Find("CognitiveGamePauseMenu");
            Call(pause, "OpenPauseMenu");
            Assert.AreEqual(0f, Time.timeScale);
            var pausePanel = (GameObject)Field(pause, "pausePanel");
            var home = (Button)Field(pause, "homeButton");
            home.transform.parent.Find("設定按鈕").GetComponent<Button>().onClick.Invoke();
            yield return WaitForSceneLoader();
            pausePanel.transform.Find("設定頁/返回標題介面").GetComponent<Button>().onClick.Invoke();
            yield return WaitForSceneLoader();
            Assert.AreEqual("LoginScene", SceneManager.GetActiveScene().name);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse((bool)TypeOf("CognitiveGamePauseMenu").GetProperty("IsGamePaused").GetValue(null));
        }

        private static IEnumerator WaitForSceneLoader()
        {
            var busy = TypeOf("LTC.Mobile.LTCSceneLoader").GetProperty("IsBusy");
            float deadline = Time.realtimeSinceStartup + 15f;
            while ((bool)busy.GetValue(null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse((bool)busy.GetValue(null), "The scene loader did not finish.");
        }

        [UnityTest]
        public IEnumerator DisabledTutorialsStartAllGames() { yield return CheckGames(false); }

        [UnityTest]
        public IEnumerator EnabledTutorialsStillGateAllGames() { yield return CheckGames(true); }

        [UnityTest]
        public IEnumerator IllustratedTutorialsPreserveContentAndNavigateWithTopLeftClose()
        {
            SetPreference(true);
            foreach (var scene in new[] { "CardsGame", "PipeGame", "SupermarketGame" })
            {
                if (scene == "CardsGame")
                    TypeOf("GameController").GetField("tutorialShownThisSession", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false);
                SceneManager.LoadScene(scene); yield return null; yield return null;
                var game = Find(scene == "CardsGame" ? "GameController" : scene == "PipeGame" ? "PipeManager" : "SupermarketGame");
                Call(Field(game, "levelSelection"), "PlaySelected"); yield return null; yield return null;
                var view = (Component)Field(game, scene == "CardsGame" ? "teachingView" : "tutorialView");
                Assert.IsNotNull(view, scene);
                Assert.IsTrue(view.gameObject.activeInHierarchy, scene);
                var sources = (SpriteRenderer[])Property(view, "Sources");
                var pictures = view.GetComponentsInChildren<RawImage>(true);
                Assert.AreEqual(scene == "SupermarketGame" ? 1 : 2, sources.Length);
                Assert.AreEqual(sources.Length, pictures.Length);
                for (int i = 0; i < sources.Length; i++)
                {
                    Assert.AreSame(sources[i].sprite.texture, pictures[i].texture, "Retain the original illustration asset.");
                    Assert.IsFalse(sources[i].enabled, "Hide the old world-space artwork behind the new presentation.");
                }
                var close = (Button)Property(view, "CloseButton");
                Assert.Less(((RectTransform)close.transform).anchorMax.x, .1f);
                Assert.Greater(((RectTransform)close.transform).anchorMin.y, .85f);
                Canvas.ForceUpdateCanvases();
                var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                { position = RectTransformUtility.WorldToScreenPoint(null, close.transform.position) };
                var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                UnityEngine.EventSystems.EventSystem.current.RaycastAll(pointer, hits);
                Assert.IsNotEmpty(hits);
                Assert.AreSame(close, hits[0].gameObject.GetComponentInParent<Button>(), "The legacy level/pause controls must not cover Close.");
                if (scene == "SupermarketGame")
                {
                    Assert.That(pictures[0].uvRect.width, Is.EqualTo(sources[0].sprite.rect.width / sources[0].sprite.texture.width).Within(.0001f));
                    Assert.That(pictures[0].uvRect.height, Is.EqualTo(sources[0].sprite.rect.height / sources[0].sprite.texture.height).Within(.0001f), "Keep the full shopping illustration and all printed instructions.");
                }
                var caption = (Component)Property(view, "Caption");
                if (scene != "SupermarketGame")
                {
                    string first = scene == "CardsGame"
                        ? "每回合開始卡片會翻面" + Convert.ToSingle(Field(game, "previewSeconds")).ToString("0.#") + "秒"
                        : "點擊旋轉水管";
                    Assert.AreEqual(first, Property(caption, "text"));
                    ((Button)Property(view, "NextButton")).onClick.Invoke(); yield return null;
                    Assert.IsTrue(sources[1].gameObject.activeSelf);
                    Assert.AreEqual(scene == "CardsGame" ? "配對成功卡牌可以繼續直到失敗，藍色是攻擊，紅色是回血" : "水管連到終點過關", Property(caption, "text"));
                    ScreenCapture.CaptureScreenshot("Captures/tutorial-style-" + scene + "-page2.png"); yield return null;
                    ((Button)Property(view, "PreviousButton")).onClick.Invoke(); yield return null;
                    Assert.IsTrue(sources[0].gameObject.activeSelf);
                    Assert.AreEqual(first, Property(caption, "text"));
                }
                ScreenCapture.CaptureScreenshot("Captures/tutorial-style-" + scene + ".png"); yield return null;
                close.onClick.Invoke(); yield return null;
                Assert.IsFalse(view.gameObject.activeInHierarchy);
                Assert.IsTrue(scene == "CardsGame" ? (bool)Field(game, "gameFlowStarted") : (bool)Property(game, "IsAssessmentRunning"));
                Call(game, "CancelCurrentAssessment");
            }
        }

        [UnityTest]
        public IEnumerator StroopTeachingShowsCorrectChoicesAndWaitsForClose()
        {
            SetPreference(true);
            SceneManager.LoadScene("js"); yield return null; yield return null;
            var game = Find("ColorMatchStroopGameManager");
            Assert.IsTrue((bool)Property(game, "IsTutorialOpen"));
            Assert.IsFalse((bool)Property(game, "IsAssessmentRunning"));
            var view = (GameObject)Field(game, "tutorialView");
            var pictures = view.GetComponentsInChildren<RawImage>();
            Assert.AreEqual(3, pictures.Length);
            foreach (var picture in pictures) Assert.IsNotNull(picture.texture);
            var card = view.transform.Find("Input Blocker/Safe Area/Teaching Card");
            var expectedMatches = new[] { false, true, false };
            for (int i = 0; i < expectedMatches.Length; i++)
            {
                var example = card.Find("Example " + (i + 1));
                var mark = example.Find("Answer Mark").GetComponents<Component>()
                    .First(c => c.GetType().Name == "GopherTutorialMark");
                Assert.AreEqual(expectedMatches[i], Field(mark, "isCheck"));
                Assert.IsNull(example.Find("Different Answer"));
                Assert.IsNull(example.Find("Same Answer"));
            }
            Call(game, "OnAnswerSelected", true);
            yield return new WaitForSecondsRealtime(.15f);
            Assert.AreEqual(0, Field(game, "questionCount"));
            Assert.AreEqual(0, Field(game, "score"));
            Assert.IsTrue(string.IsNullOrEmpty((string)Field(game, "assessmentSessionId")));
            var close = view.GetComponentInChildren<Button>();
            Assert.Less(((RectTransform)close.transform).anchorMax.x, .1f);
            Assert.Greater(((RectTransform)close.transform).anchorMin.y, .85f);
            close.onClick.Invoke();
            Assert.IsFalse((bool)Property(game, "IsTutorialOpen"));
            Assert.IsTrue((bool)Property(game, "IsAssessmentRunning"));
            Assert.That((float)Field(game, "timeLeft"), Is.EqualTo(60f).Within(.1f));
            var session = (string)Field(game, "assessmentSessionId");
            Assert.IsNotEmpty(session);
            Call(game, "CloseTutorial");
            Assert.AreEqual(session, Field(game, "assessmentSessionId"));
            Call(game, "CancelCurrentAssessment");
            SceneManager.LoadScene("js"); yield return null; yield return null;
            game = Find("ColorMatchStroopGameManager");
            Assert.IsTrue((bool)Property(game, "IsTutorialOpen"));
            Call(game, "CancelCurrentAssessment");
        }

        [UnityTest]
        public IEnumerator StroopSkipsTeachingWhenTutorialSettingIsDisabled()
        {
            yield return VerifyNumberVideoDisabled("js", "ColorMatchStroopGameManager");
        }

        [UnityTest]
        public IEnumerator NumberSumVideoWaitsForCloseBeforeStartingAssessment()
        {
            yield return VerifyNumberVideoWaitsForClose("mb2", "NumberSumGameManager");
        }

        [UnityTest]
        public IEnumerator NumberOrderVideoWaitsForCloseBeforeStartingAssessment()
        {
            yield return VerifyNumberVideoWaitsForClose("mb", "NumberOrderPoolGameManager");
        }

        private IEnumerator VerifyNumberVideoWaitsForClose(string sceneName, string managerType)
        {
            SetPreference(true);
            SceneManager.LoadScene(sceneName); yield return null; yield return null;
            var game = Find(managerType);
            Assert.IsTrue((bool)Property(game, "IsTutorialOpen"));
            Assert.IsFalse((bool)Property(game, "IsAssessmentRunning"));
            var view = (Component)Field(game, "tutorialView");
            var player = Property(view, "Player");
            Assert.IsNotNull(Property(player, "clip"));
            Assert.IsTrue((bool)Property(player, "isLooping"));
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!(bool)Property(player, "isPrepared") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue((bool)Property(player, "isPrepared"), "The bundled MP4 must prepare successfully.");
            yield return new WaitForSecondsRealtime(.3f);
            Assert.IsTrue((bool)Property(player, "isPlaying"));
            Assert.Greater(Convert.ToInt64(Property(player, "frame")), 0, "The teaching must display moving video.");
            Assert.IsTrue(string.IsNullOrEmpty((string)Field(game, "assessmentSessionId")));
            Assert.AreEqual(0, Field(game, "trialIndex"));
            var close = view.GetComponentInChildren<Button>();
            Assert.Less(((RectTransform)close.transform).anchorMax.x, .1f, "Close belongs at the top left.");
            Assert.Greater(((RectTransform)close.transform).anchorMin.y, .85f);
            close.onClick.Invoke();
            Assert.IsFalse((bool)Property(game, "IsTutorialOpen"));
            Assert.IsFalse((bool)Property(player, "isPlaying"));
            Assert.IsTrue((bool)Property(game, "IsAssessmentRunning"));
            Assert.That((float)Field(game, "timeLeft"), Is.EqualTo(60f).Within(.1f));
            var session = (string)Field(game, "assessmentSessionId");
            Assert.IsNotEmpty(session);
            Call(game, "CloseTutorial");
            Assert.AreEqual(session, Field(game, "assessmentSessionId"), "Repeated closing must not restart the game.");
            Call(game, "CancelCurrentAssessment");
            SceneManager.LoadScene(sceneName); yield return null; yield return null;
            game = Find(managerType);
            Assert.IsTrue((bool)Property(game, "IsTutorialOpen"));
            Call(game, "CancelCurrentAssessment");
        }

        [UnityTest]
        public IEnumerator NumberSumSkipsVideoWhenTutorialSettingIsDisabled()
        {
            yield return VerifyNumberVideoDisabled("mb2", "NumberSumGameManager");
        }

        [UnityTest]
        public IEnumerator NumberOrderSkipsVideoWhenTutorialSettingIsDisabled()
        {
            yield return VerifyNumberVideoDisabled("mb", "NumberOrderPoolGameManager");
        }

        private IEnumerator VerifyNumberVideoDisabled(string sceneName, string managerType)
        {
            SetPreference(false);
            SceneManager.LoadScene(sceneName); yield return null; yield return null;
            var game = Find(managerType);
            Assert.IsFalse((bool)Property(game, "IsTutorialOpen"));
            Assert.IsNull(Field(game, "tutorialView"));
            Assert.IsTrue((bool)Property(game, "IsAssessmentRunning"));
            Assert.IsNotEmpty((string)Field(game, "assessmentSessionId"));
            Call(game, "CancelCurrentAssessment");
        }

        [UnityTest]
        public IEnumerator GopherTutorialBlocksInputUntilCloseAndReturnsOnNewVisit()
        {
            SetPreference(true);
            yield return LoadGopherForTutorialTest();
            var game = Find("MoleManager");
            Assert.IsTrue((bool)Property(game, "IsTutorialOpen"));
            Assert.IsFalse(((Component)Field(game, "countdownText")).gameObject.activeSelf);
            var tutorial = (GameObject)Field(game, "tutorialView");
            var pictures = tutorial.GetComponentsInChildren<RawImage>();
            Assert.AreEqual(2, pictures.Length);
            foreach (var picture in pictures) Assert.IsNotNull(picture.texture);
            Call(game, "UpdateFromMediaPipe", Vector2.zero, true, false);
            yield return new WaitForSecondsRealtime(.15f);
            Assert.AreEqual(0, Field(game, "shotCount"));
            Assert.IsFalse((bool)Field(game, "gameRunning"));
            Assert.IsTrue(string.IsNullOrEmpty((string)Field(game, "assessmentSessionId")));
            tutorial.GetComponentInChildren<Button>().onClick.Invoke();
            yield return null;
            Assert.IsFalse((bool)Property(game, "IsTutorialOpen"));
            Assert.IsTrue(((Component)Field(game, "countdownText")).gameObject.activeSelf);
            Call(game, "CloseTutorial");
            Call(game, "CancelCurrentAssessment");

            yield return LoadGopherForTutorialTest();
            game = Find("MoleManager");
            Assert.IsTrue((bool)Property(game, "IsTutorialOpen"), "Teaching returns on a new scene visit.");
            Call(game, "CancelCurrentAssessment");
        }

        [UnityTest]
        public IEnumerator GopherSkipsTutorialWhenSettingIsDisabled()
        {
            SetPreference(false);
            yield return LoadGopherForTutorialTest();
            var game = Find("MoleManager");
            Assert.IsFalse((bool)Property(game, "IsTutorialOpen"));
            Assert.IsNull(Field(game, "tutorialView"));
            Assert.IsTrue(((Component)Field(game, "countdownText")).gameObject.activeSelf);
            Call(game, "CancelCurrentAssessment");
        }

        [UnityTest]
        public IEnumerator PipeTutorialReturnsOnNewVisitWithoutRepeatingBetweenLevels()
        {
            SetPreference(true);
            SceneManager.LoadScene("PipeGame"); yield return null; yield return null;
            var game = Find("PipeManager");
            var selection = Field(game, "levelSelection");
            Call(selection, "PlaySelected"); yield return null;
            Assert.IsTrue((bool)Property(game, "IsTutorialActive"));
            Assert.IsTrue(((GameObject)Field(game, "tutorialFirstPage")).activeInHierarchy);
            Assert.IsTrue(string.IsNullOrEmpty((string)Field(game, "assessmentSessionId")), "Teaching must not start the timed assessment.");
            Call(game, "ShowNextTutorialPage");
            Assert.IsTrue(((GameObject)Field(game, "tutorialSecondPage")).activeInHierarchy);
            Call(game, "CloseTutorial");
            Call(selection, "Open");
            Call(selection, "PlaySelected"); yield return null;
            Assert.IsFalse((bool)Property(game, "IsTutorialActive"), "Do not repeat teaching between levels in the same visit.");

            SceneManager.LoadScene("GameScene"); yield return null; yield return null;
            SetPreference(false);
            SetPreference(true);
            SceneManager.LoadScene("PipeGame"); yield return null; yield return null;
            game = Find("PipeManager");
            Call(Field(game, "levelSelection"), "PlaySelected"); yield return null;
            Assert.IsTrue((bool)Property(game, "IsTutorialActive"), "An earlier visit must not override enabled teaching.");
            Assert.IsTrue(((GameObject)Field(game, "tutorialFirstPage")).activeInHierarchy);
            Assert.IsTrue(string.IsNullOrEmpty((string)Field(game, "assessmentSessionId")));
            Call(game, "CloseTutorial");
            Assert.IsNotEmpty((string)Field(game, "assessmentSessionId"));
            Call(game, "CancelCurrentAssessment");
        }

        private IEnumerator CheckGames(bool enabled)
        {
            SetPreference(enabled);
            SceneManager.LoadScene("CardsGame"); yield return null; yield return null;
            var game = Find("GameController");
            game.GetType().GetField("tutorialShownThisSession", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false);
            Call(Field(game, "levelSelection"), "PlaySelected"); yield return null;
            Assert.AreEqual(enabled, Field(game, "tutorialShowing"), "Card tutorial");
            Assert.AreEqual(!enabled, Field(game, "gameFlowStarted"), "Cards must start when tutorial is skipped.");
            Call(game, "CancelCurrentAssessment");

            SceneManager.LoadScene("PipeGame"); yield return null; yield return null;
            game = Find("PipeManager");
            Call(Field(game, "levelSelection"), "PlaySelected"); yield return null;
            Assert.AreEqual(enabled, Property(game, "IsTutorialActive"), "Pipe tutorial");
            if (!enabled) Assert.IsNotEmpty((string)Field(game, "assessmentSessionId"), "Pipe game must start assessment when tutorial is skipped.");
            Call(game, "CancelCurrentAssessment");

            SceneManager.LoadScene("SupermarketGame"); yield return null; yield return null;
            game = Find("SupermarketGame");
            Call(Field(game, "levelSelection"), "PlaySelected"); yield return null;
            Assert.AreEqual(enabled, Property(game, "IsTutorialOpen"), "Shopping tutorial");
            Assert.AreEqual(!enabled, Property(game, "IsGameStarted"), "Shopping must start when tutorial is skipped.");
            Call(game, "CancelCurrentAssessment");
        }
    }
}
