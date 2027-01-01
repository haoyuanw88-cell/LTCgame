using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LTC.Tests
{
    public sealed class QuizGeneratedAnswerPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private MonoBehaviour quiz;
        private string lastValidatedText;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene("TextPuzzleGame");
            yield return null;
            yield return null;
            foreach (var behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>())
                if (behaviour.GetType().Name == "SeniorTrueFalseQuiz") quiz = behaviour;
            Assert.That(quiz, Is.Not.Null);
            Invoke("HideAssistantMessage");
            Set("pendingAssistantSpeech", null);
            Set("nextAssistantSpeechTime", Time.time);
            Set("localModelName", "__missing_quiz_test_model__");
        }

        [TearDown]
        public void TearDown()
        {
            if (quiz != null) Invoke("CancelCurrentAssessment");
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator GeneratedReplyAppearsBeforeQuestionChanges()
        {
            object question = CurrentQuestion();
            string tip = ReadQuestion(question, "Tip");
            AnswerCorrectly(question);
            Assert.That(Get<GameObject>("assistantBubble").activeSelf, Is.False,
                "等待 AI 時不應先顯示固定句。");
            Assert.That(Get<Action>("answerFallback"), Is.Not.Null);

            // Deliver a validated model result through the same commit path as the HTTP callback.
            string generated = "我們一起記住。" + tip;
            Assert.That(IsValidGenerated("我們一起記住。", tip, true), Is.True);
            Invoke("CancelLocalReply");
            Invoke("CommitAnswerReply", (generated, ReadQuestion(question, "TaiwaneseTip")), true, "我們一起記住。");
            Assert.That(Get<(string, string)>("assistantContent").Item1, Is.EqualTo(generated));
            Assert.That(Get<GameObject>("assistantBubble").activeSelf, Is.True);

            yield return new WaitForSeconds(2.3f);
            Assert.That(Get<int>("currentQuestion"), Is.Zero);
            yield return new WaitForSeconds(.3f);
            Assert.That(Get<int>("currentQuestion"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator UnavailableModelFallsBackWithinOneSecond()
        {
            object question = CurrentQuestion();
            float started = Time.time;
            AnswerCorrectly(question);
            while (Get<Action>("answerFallback") != null && Time.time - started < 1.4f)
                yield return null;

            Assert.That(Get<Action>("answerFallback"), Is.Null);
            Assert.That(Get<GameObject>("assistantBubble").activeSelf, Is.True);
            Assert.That(Get<(string, string)>("assistantContent").Item1,
                Does.EndWith(ReadQuestion(question, "Tip")));
            Assert.That(Time.time - started, Is.LessThan(1.4f));
            while (Time.time - started < 2.7f) yield return null;
            Assert.That(Get<int>("currentQuestion"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RecentHintKeepsSpeechGapAndReplyReadingTime()
        {
            Invoke("ShowQuestionHint");
            float hintTime = Time.time;
            object question = CurrentQuestion();
            AnswerCorrectly(question);
            Invoke("CancelLocalReply");
            Invoke("CommitAnswerReply", ("我們一起記住。" + ReadQuestion(question, "Tip"),
                ReadQuestion(question, "TaiwaneseTip")), true, "我們一起記住。");

            yield return new WaitForSeconds(2.3f);
            Assert.That(Get<GameObject>("assistantBubble").activeSelf, Is.False);
            while (Get<Action>("pendingAssistantSpeech") != null && Time.time - hintTime < 2.8f)
                yield return null;
            Assert.That(Time.time - hintTime, Is.GreaterThanOrEqualTo(2.5f));
            Assert.That(Get<GameObject>("assistantBubble").activeSelf, Is.True);
            Assert.That(Get<int>("currentQuestion"), Is.Zero);
            Assert.That(Get<float>("answerFeedbackUntil"), Is.GreaterThan(Time.time + .8f));
            yield return new WaitForSeconds(1.1f);
            Assert.That(Get<int>("currentQuestion"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator QuestionResetCancelsPendingFallback()
        {
            AnswerCorrectly(CurrentQuestion());
            Invoke("ShowQuestion");
            Assert.That(Get<Action>("answerFallback"), Is.Null);
            yield return new WaitForSeconds(1.2f);
            Assert.That(Get<GameObject>("assistantBubble").activeSelf, Is.False);
            Assert.That(Get<bool>("acceptingAnswer"), Is.True);
        }

        [Test]
        public void GeneratedTextMustPreserveFactsAndCorrectness()
        {
            const string tip = "提款卡密碼要保密，不提供給他人。";
            Assert.That(IsValidGenerated("我們一起記住。", tip, false), Is.True);
            Assert.That(IsValidGenerated("繼續加油", tip, true), Is.True);
            Assert.That(lastValidatedText, Is.EqualTo("繼續加油。" + tip));
            Assert.That(IsValidGenerated("答對了！", tip, false), Is.False);
            Assert.That(IsValidGenerated("我們一起記住。密碼可以告訴陌生人。", tip, false), Is.False);
            Assert.That(IsValidGenerated("你有失智症。", tip, false), Is.False);
        }

        [TestCase(8, true, true)]
        [TestCase(9, true, true)]
        [TestCase(10, true, true)]
        [TestCase(7, true, false)]
        [TestCase(9, false, false)]
        [TestCase(11, true, false)]
        public void TrendComparisonUsesScoringQualityGate(int valid, bool qualityPassed, bool expected)
        {
            object result = CreateResult(valid, qualityPassed);
            var comparable = quiz.GetType().GetMethod("IsComparable", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(comparable.Invoke(null, new[] { result }), Is.EqualTo(expected));
            result.GetType().GetField("eligibleForTrend").SetValue(result, false);
            Assert.That(comparable.Invoke(null, new[] { result }), Is.False);
        }

        [Test]
        public void IneligibleRoundExplainsWhyInsteadOfBlamingHistoryCount()
        {
            var feedback = quiz.GetType().GetMethod("GetAssistantFeedback", Private);
            Assert.That((string)feedback.Invoke(quiz, new[] { CreateResult(7, false) }),
                Does.Contain("不足八題"));
            object result = CreateResult(9, false);
            Assert.That((string)feedback.Invoke(quiz, new[] { result }), Does.Contain("品質或版本"));
            result.GetType().GetField("trialCount").SetValue(result, 9);
            Assert.That((string)feedback.Invoke(quiz, new[] { result }), Does.Contain("紀錄不完整"));
        }

        [TestCase(100f, new float[] { 90f, 80f, 100f, 90f }, "繼續保持")]
        [TestCase(80f, new float[] { 80f, 80f, 80f, 80f }, "繼續保持")]
        [TestCase(40f, new float[] { 50f, 40f, 50f, 40f }, "繼續努力")]
        [TestCase(60f, new float[] { 60f, 60f, 60f, 60f }, "差距不大")]
        [TestCase(100f, new float[] { 60f, 60f, 60f, 60f }, "這局的表現分數比前幾局高")]
        [TestCase(70f, new float[] { 100f, 100f, 100f, 100f }, "這局的表現分數比前幾局低")]
        [TestCase(80f, new float[] { 80f, 100f, 100f, 100f }, "最近兩局的表現分數比先前低")]
        [TestCase(60f, new float[] { 60f, 40f, 40f, 40f }, "最近兩局的表現分數比先前高")]
        [TestCase(70f, new float[] { 90f, 50f, 70f, 70f }, "有高有低")]
        public void TrendFeedbackReflectsLevelAndChanges(float current, float[] previous, string expected)
        {
            var method = quiz.GetType().GetMethod("BuildTrendFeedback", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That((string)method.Invoke(null, new object[] { current, previous }), Does.Contain(expected));
        }

        private object CreateResult(int valid, bool qualityPassed)
        {
            Type type = quiz.GetType().Assembly.GetType("LTCCognitiveAssessment.CognitiveGameResult");
            object result = Activator.CreateInstance(type);
            type.GetField("scoringVersion").SetValue(result, "5.0.0");
            type.GetField("hasScore").SetValue(result, true);
            type.GetField("validResponseCount").SetValue(result, valid);
            type.GetField("trialCount").SetValue(result, 10);
            type.GetField("performanceScore").SetValue(result, 88.9f);
            type.GetField("dataQualityPassed").SetValue(result, qualityPassed);
            type.GetField("eligibleForTrend").SetValue(result, true);
            return result;
        }

        private bool IsValidGenerated(string text, string tip, bool correct)
        {
            Type replyType = quiz.GetType().GetNestedType("GeneratedAnswerReply", BindingFlags.NonPublic);
            object reply = Activator.CreateInstance(replyType, true);
            replyType.GetField("reply").SetValue(reply, text);
            object[] arguments = { reply, tip, correct, Array.Empty<string>(), null };
            bool valid = (bool)quiz.GetType().GetMethod("TryValidateGeneratedAnswer",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, arguments);
            lastValidatedText = (string)arguments[4];
            return valid;
        }

        private object CurrentQuestion() => ((IList)Get<object>("questions"))[Get<int>("currentQuestion")];

        private static string ReadQuestion(object question, string field) =>
            (string)question.GetType().GetField(field).GetValue(question);

        private void AnswerCorrectly(object question)
        {
            bool correct = (bool)question.GetType().GetField("Answer").GetValue(question);
            Get<Button>(correct ? "trueButton" : "falseButton").onClick.Invoke();
        }

        private T Get<T>(string name) => (T)quiz.GetType().GetField(name, Private).GetValue(quiz);
        private void Set(string name, object value) => quiz.GetType().GetField(name, Private).SetValue(quiz, value);
        private void Invoke(string method, params object[] arguments) =>
            quiz.GetType().GetMethod(method, Private | BindingFlags.Public).Invoke(quiz, arguments);
    }
}
