using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LTC.Tests
{
    public sealed class InterfaceLanguagePlayModeTests
    {
        private const string Key = "LTC_GameLanguage";
        private bool hadPreference;
        private string previousLanguage;
        private GameObject host;

        private static Type RuntimeType(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name)).First(type => type != null);

        private static void Language(string value)
        {
            RuntimeType("LTCGameLanguage").GetProperty("Current").SetValue(null,
                Enum.Parse(RuntimeType("LTCGameLanguageMode"), value));
        }

        private static string Text(Component label) => (string)label.GetType().GetProperty("text").GetValue(label);

        private static void Source(Component label, string value) => label.GetType().GetProperty("text").SetValue(label, value);

        private static void Localize(Component label, string value, string taiwanese = null)
        {
            RuntimeType("LTCLocalizedText").GetMethod("Set").Invoke(null, new object[] { label, value, taiwanese });
        }

        [SetUp]
        public void PreservePreference()
        {
            hadPreference = PlayerPrefs.HasKey(Key);
            previousLanguage = PlayerPrefs.GetString(Key);
            Language("Mandarin");
            host = new GameObject("Localization Regression", typeof(RectTransform));
        }

        [TearDown]
        public void RestorePreference()
        {
            Language(previousLanguage == "nan-TW" ? "Taiwanese" :
                previousLanguage == "zh-TW-zhuyin" ? "MandarinWithZhuyin" : "Mandarin");
            if (!hadPreference) PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
            UnityEngine.Object.Destroy(host);
        }

        [UnityTest]
        public IEnumerator DynamicScoresAndExplicitQuestionsSurviveLanguageRoundTrips()
        {
            var label = host.AddComponent(RuntimeType("TMPro.TextMeshProUGUI"));
            Localize(label, "敵人將攻擊15點生命");
            Language("Taiwanese");
            Assert.AreEqual("敵人欲攻擊15點性命", Text(label));
            Source(label, "敵人將攻擊21點生命");
            yield return null;
            yield return null;
            Assert.AreEqual("敵人欲攻擊21點性命", Text(label));
            Language("MandarinWithZhuyin");
            Assert.That(Text(label), Does.Contain("<nobr>"));
            Assert.That(Text(label), Does.Contain("21"));
            Assert.That(Text(label), Does.Not.Contain("\n<size="));
            Language("Mandarin");
            Assert.AreEqual("敵人將攻擊21點生命", Text(label));

            Localize(label, "這是第一題", "這是頭一題");
            Assert.AreEqual("這是第一題", Text(label));
            Language("Taiwanese");
            Assert.AreEqual("這是頭一題", Text(label), "An explicit translation must survive a new source assignment.");
            Language("MandarinWithZhuyin");
            Language("Taiwanese");
            Assert.AreEqual("這是頭一題", Text(label));
        }

        [UnityTest]
        public IEnumerator LegacyLabelsTranslateAndReturnToTheirOriginalText()
        {
            var label = host.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 30;
            label.text = "返回首頁";
            host.AddComponent(RuntimeType("LTCLegacyLocalizedText"));
            Language("Taiwanese");
            yield return null;
            yield return null;
            var translated = host.transform.Find("Localized Legacy Label");
            Assert.IsNotNull(translated);
            Assert.IsFalse(label.enabled);
            Assert.AreEqual("轉去首頁", Text(translated.GetComponent(RuntimeType("TMPro.TextMeshProUGUI"))));
            label.text = "返回遊戲";
            yield return null;
            yield return null;
            Assert.AreEqual("轉去遊戲", Text(translated.GetComponent(RuntimeType("TMPro.TextMeshProUGUI"))));
            Language("Mandarin");
            yield return null;
            Assert.IsTrue(label.enabled);
            Assert.AreEqual("返回遊戲", label.text);
            Assert.IsFalse(translated.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator PrintedTutorialCaptionsFollowLanguageAndKeepArtworkClickable()
        {
            var texture = new Texture2D(20, 30);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 20, 30), new Vector2(.5f, .5f));
            try
            {
                var artwork = host.AddComponent<SpriteRenderer>();
                artwork.sprite = sprite;
                RuntimeType("LTCSpriteLanguageCaption").GetMethod("Add").Invoke(null,
                    new object[] { artwork, new Rect(.1f, .1f, .8f, .3f),
                        "點擊旋轉水管", Color.black, Color.white, 12f });
                var canvas = host.transform.Find("Translated Tutorial Captions");
                RuntimeType("LTCSpriteLanguageCaption").GetMethod("Add").Invoke(null,
                    new object[] { artwork, new Rect(.1f, .1f, .8f, .3f),
                        "點擊旋轉水管", Color.black, Color.white, 12f });
                Assert.AreEqual(1, canvas.childCount, "Reopening a tutorial must not duplicate its captions.");
                Assert.IsFalse(canvas.gameObject.activeSelf);
                Language("Taiwanese");
                Assert.IsTrue(canvas.gameObject.activeSelf);
                var label = canvas.GetComponentInChildren(RuntimeType("TMPro.TextMeshProUGUI"));
                Assert.AreEqual("按水管共伊斡", Text(label));
                foreach (var graphic in canvas.GetComponentsInChildren<Graphic>())
                    Assert.IsFalse(graphic.raycastTarget);
                Language("MandarinWithZhuyin");
                Assert.That(Text(label), Does.Contain("<nobr>"));
                Language("Mandarin");
                Assert.IsFalse(canvas.gameObject.activeSelf);
                Assert.IsTrue(artwork.enabled);
                yield return null;
            }
            finally
            {
                UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator NewlyCreatedLabelsBindWhilePlayerNamesRemainEditable()
        {
            host.AddComponent<Canvas>();
            var caption = new GameObject("操作提示", typeof(RectTransform));
            caption.transform.SetParent(host.transform, false);
            var label = caption.AddComponent(RuntimeType("TMPro.TextMeshProUGUI"));
            Source(label, "選出剛才清單中的 3 件商品；選錯即失敗");
            var player = new GameObject("玩家名稱", typeof(RectTransform));
            player.transform.SetParent(host.transform, false);
            var name = player.AddComponent(RuntimeType("TMPro.TextMeshProUGUI"));
            Source(name, "小林");
            RuntimeType("LTCLocalizedText").GetMethod("BindTree").Invoke(null, new object[] { host.transform });
            Language("Taiwanese");
            Assert.AreEqual("揀出頭先清單的 3 件物件；揀毋著就失敗", Text(label));
            Assert.AreEqual("小林", Text(name));
            Language("MandarinWithZhuyin");
            Assert.That(Text(label), Does.Contain("<nobr>"));
            Assert.AreEqual("小林", Text(name));
            yield return null;
        }
    }
}
