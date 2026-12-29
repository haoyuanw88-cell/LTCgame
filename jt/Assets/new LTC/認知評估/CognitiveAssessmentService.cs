using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LTC.Identity;
using UnityEngine;

namespace LTCCognitiveAssessment
{
    public interface ICognitiveAssessmentRepository
    {
        void Save(CognitiveAssessmentSession session);
        List<CognitiveAssessmentSession> LoadRecent(string anonymousUserId, int limit);
    }

    public sealed class LocalJsonCognitiveRepository : ICognitiveAssessmentRepository
    {
        readonly string rootPath = Path.Combine(Application.persistentDataPath, "CognitiveAssessment", "sessions");

        public void Save(CognitiveAssessmentSession session)
        {
            Directory.CreateDirectory(rootPath);
            string fileName = Sanitize(session.anonymousUserId) + "_" + session.startedAtUnixMs + "_" + session.sessionId + ".json";
            WindowsProtectedFile.WriteText(Path.Combine(rootPath, fileName), JsonUtility.ToJson(session, true));
        }

        public List<CognitiveAssessmentSession> LoadRecent(string userId, int limit)
        {
            var result = new List<CognitiveAssessmentSession>();
            if (!Directory.Exists(rootPath)) return result;
            foreach (string path in Directory.GetFiles(rootPath, Sanitize(userId) + "_*.json")
                         .OrderByDescending(File.GetLastWriteTimeUtc).Take(Mathf.Max(1, limit)))
            {
                try
                {
                    var session = JsonUtility.FromJson<CognitiveAssessmentSession>(WindowsProtectedFile.ReadText(path, true));
                    if (session != null) result.Add(session);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("無法讀取認知評估紀錄：" + exception.Message);
                }
            }
            return result;
        }

        static string Sanitize(string value)
        {
            value = string.IsNullOrWhiteSpace(value) ? "guest" : value;
            foreach (char character in Path.GetInvalidFileNameChars()) value = value.Replace(character, '_');
            return value;
        }
    }

    public sealed class CognitiveAssessmentProtocol
    {
        public string GameId;
        public string ProtocolId;
        public string TaskVersion;
        public bool UsesRoundSummaries;
        public int MinimumValidTrials;
        public int MinimumTrialsPerCondition;
        public long MinimumReactionTimeMs;
        public long MaximumReactionTimeMs;
        public long MinimumSessionDurationMs;
        public float MaximumExclusionRate = .20f;
        public float MinimumFrameRate = 20f;
    }

    public static class CognitiveProtocolRegistry
    {
        public const string ProtocolVersion = "4.0.0";
        public const string ScoringVersion = "4.0.0";

        static readonly Dictionary<string, CognitiveAssessmentProtocol> Protocols =
            new Dictionary<string, CognitiveAssessmentProtocol>(StringComparer.Ordinal)
            {
                ["stroop_color_match"] = new CognitiveAssessmentProtocol
                {
                    GameId = "stroop_color_match",
                    ProtocolId = "LTC-ATT-STROOP-MATCH-01",
                    TaskVersion = ProtocolVersion,
                    UsesRoundSummaries = false,
                    MinimumValidTrials = 12,
                    MinimumTrialsPerCondition = 4,
                    MinimumReactionTimeMs = 200,
                    MaximumReactionTimeMs = 10000,
                    MinimumSessionDurationMs = 45000
                },
                ["number_order"] = new CognitiveAssessmentProtocol
                {
                    GameId = "number_order",
                    ProtocolId = "LTC-PS-NUMORDER-01",
                    TaskVersion = ProtocolVersion,
                    UsesRoundSummaries = true,
                    MinimumValidTrials = 3,
                    MinimumReactionTimeMs = 500,
                    MaximumReactionTimeMs = 120000,
                    MinimumSessionDurationMs = 45000
                },
                ["number_sum"] = new CognitiveAssessmentProtocol
                {
                    GameId = "number_sum",
                    ProtocolId = "LTC-EF-NUMSUM-01",
                    TaskVersion = ProtocolVersion,
                    UsesRoundSummaries = true,
                    MinimumValidTrials = 3,
                    MinimumReactionTimeMs = 500,
                    MaximumReactionTimeMs = 120000,
                    MinimumSessionDurationMs = 45000
                },
                ["gopher_reaction"] = new CognitiveAssessmentProtocol
                {
                    GameId = "gopher_reaction",
                    ProtocolId = "LTC-PS-GOPHER-01",
                    TaskVersion = ProtocolVersion,
                    MinimumValidTrials = 5,
                    MinimumReactionTimeMs = 100,
                    MaximumReactionTimeMs = 10000,
                    MinimumSessionDurationMs = 10000
                },
                ["card_memory_battle"] = new CognitiveAssessmentProtocol
                {
                    GameId = "card_memory_battle",
                    ProtocolId = "LTC-WM-CARDMATCH-01",
                    TaskVersion = ProtocolVersion,
                    MinimumValidTrials = 3,
                    MinimumReactionTimeMs = 200,
                    MaximumReactionTimeMs = 120000,
                    MinimumSessionDurationMs = 10000
                },
                ["pipe_connection"] = new CognitiveAssessmentProtocol
                {
                    GameId = "pipe_connection",
                    ProtocolId = "LTC-VS-PIPE-01",
                    TaskVersion = ProtocolVersion,
                    UsesRoundSummaries = true,
                    MinimumValidTrials = 1,
                    MinimumReactionTimeMs = 500,
                    MaximumReactionTimeMs = 300000,
                    MinimumSessionDurationMs = 10000
                },
                ["supermarket_shopping"] = new CognitiveAssessmentProtocol
                {
                    GameId = "supermarket_shopping",
                    ProtocolId = "LTC-WM-SHOPPING-01",
                    TaskVersion = ProtocolVersion,
                    UsesRoundSummaries = true,
                    MinimumValidTrials = 1,
                    MinimumReactionTimeMs = 500,
                    MaximumReactionTimeMs = 300000,
                    MinimumSessionDurationMs = 10000
                },
                ["true_false_life_quiz"] = new CognitiveAssessmentProtocol
                {
                    GameId = "true_false_life_quiz",
                    ProtocolId = "LTC-LANG-LIFEQUIZ-01",
                    TaskVersion = ProtocolVersion,
                    MinimumValidTrials = 8,
                    MinimumReactionTimeMs = 200,
                    MaximumReactionTimeMs = 60000,
                    MinimumSessionDurationMs = 10000
                }
            };

        public static CognitiveAssessmentProtocol Get(string gameId)
        {
            if (gameId != null && Protocols.TryGetValue(gameId, out var protocol)) return protocol;
            return new CognitiveAssessmentProtocol
            {
                GameId = gameId ?? "unknown",
                ProtocolId = "LTC-PILOT-UNREGISTERED",
                TaskVersion = ProtocolVersion,
                MinimumValidTrials = 8,
                MinimumReactionTimeMs = 200,
                MaximumReactionTimeMs = 10000,
                MinimumSessionDurationMs = 30000
            };
        }
    }

    public static class CognitiveAssessmentService
    {
        static readonly Dictionary<string, CognitiveAssessmentSession> ActiveSessions = new Dictionary<string, CognitiveAssessmentSession>();
        static ICognitiveAssessmentRepository repository = new LocalJsonCognitiveRepository();

        public static void SetRepository(ICognitiveAssessmentRepository value)
        {
            repository = value ?? throw new ArgumentNullException(nameof(value));
        }

        public static string BeginGame(string gameId, string taskVersion, string anonymousUserId = null,
            string inputMethod = "touch_or_mouse")
        {
            string id = Guid.NewGuid().ToString("N");
            var protocol = CognitiveProtocolRegistry.Get(gameId);
            if (!string.Equals(taskVersion, protocol.TaskVersion, StringComparison.Ordinal))
                Debug.LogWarning($"{gameId} 的任務版本 {taskVersion} 與評估協定 {protocol.TaskVersion} 不一致，本次只保存為描述性資料。");

            string ownerKey = ResolveUserId(anonymousUserId);
            var identity = Application.isPlaying ? PlayerIdentityService.Current : null;
            bool hasLocalOwner = identity != null && ownerKey == identity.StableLocalPlayerKey;
            bool hasCloudOwner = hasLocalOwner && identity.IsReady;
            ActiveSessions[id] = new CognitiveAssessmentSession
            {
                sessionId = id,
                anonymousUserId = ownerKey,
                uploadOwnerPlayerId = hasCloudOwner ? identity.PlayerId : null,
                uploadApiBaseUrl = hasCloudOwner ? identity.SessionApiBaseUrl
                    : hasLocalOwner ? PlayerIdentityService.ConfiguredApiBaseUrl : null,
                gameId = gameId,
                taskVersion = taskVersion,
                protocolId = protocol.ProtocolId,
                protocolVersion = CognitiveProtocolRegistry.ProtocolVersion,
                scoringVersion = CognitiveProtocolRegistry.ScoringVersion,
                appVersion = Application.version,
                deviceModel = SystemInfo.deviceModel,
                operatingSystem = SystemInfo.operatingSystem,
                locale = System.Globalization.CultureInfo.CurrentCulture.Name,
                screenWidth = Screen.width,
                screenHeight = Screen.height,
                screenDpi = Screen.dpi,
                inputMethod = inputMethod,
                startedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            return id;
        }

        public static void RecordTrial(string id, CognitiveTrialRecord trial)
        {
            if (!ActiveSessions.TryGetValue(id, out var session))
            {
                Debug.LogWarning("找不到認知評估 Session：" + id);
                return;
            }
            trial.sessionId = id;
            trial.gameId = session.gameId;
            trial.taskVersion = session.taskVersion;
            trial.occurredAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (trial.frameRate <= 0f) trial.frameRate = 1f / Mathf.Max(Time.unscaledDeltaTime, .0001f);
            if (string.IsNullOrEmpty(trial.inputMethod)) trial.inputMethod = session.inputMethod;
            session.trials.Add(trial);
        }

        /// <summary>
        /// 取得目前已完成的原始事件數，供遊戲在每題／每關完成後建立可回復的資料邊界。
        /// </summary>
        public static int GetTrialCheckpoint(string id)
        {
            return ActiveSessions.TryGetValue(id, out var session) ? session.trials.Count : 0;
        }

        /// <summary>
        /// 捨棄指定邊界之後的半題操作。用於暫停後重新出同難度題目，避免思考時間污染反應時間。
        /// </summary>
        public static void RollbackToTrialCheckpoint(string id, int checkpoint)
        {
            if (!ActiveSessions.TryGetValue(id, out var session)) return;
            checkpoint = Mathf.Clamp(checkpoint, 0, session.trials.Count);
            if (checkpoint < session.trials.Count)
                session.trials.RemoveRange(checkpoint, session.trials.Count - checkpoint);
        }

        /// <summary>
        /// 取消未完成場次，不寫入本機、不上傳後端，也不納入統計。
        /// </summary>
        public static void CancelGame(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            ActiveSessions.Remove(id);
        }

        public static CognitiveGameResult CompleteGame(string id, CognitiveDomain domain,
            float conditionEffectMs = 0f, float difficultyReached = 0f, int? playScore = null, int level = 0)
        {
            if (!ActiveSessions.TryGetValue(id, out var session))
                throw new InvalidOperationException("找不到認知評估 Session：" + id);
            session.completed = true;
            session.endedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            session.result = CognitiveScoring.BuildGameResult(session, domain, conditionEffectMs, difficultyReached);
            if (playScore.HasValue && session.result.eligibleForTrend) {
                session.result.metrics.Add(new CognitiveMetric { key="play_points",value=playScore.Value,unit="points" });
                session.result.metrics.Add(new CognitiveMetric { key="play_level",value=level,unit="level" });
            }
            repository.Save(session);
            if (session.anonymousUserId == ResolveUserId(null)) LTCProgressionService.RecordCompletedGame(session);
            CognitiveApiUploader.Enqueue(session);
            ActiveSessions.Remove(id);
            return session.result;
        }

        public static CognitiveProfile BuildProfile(string userId = null, int limit = 30)
        {
            string id = ResolveUserId(userId);
            return CognitiveScoring.BuildProfile(id, LoadCurrentUserHistory(id, limit));
        }

        public static float[] BuildDailyTrend(CognitiveDomain? domain = null, int days = 30, string gameId = null)
        {
            days = Mathf.Clamp(days, 2, 365);
            string userId = ResolveUserId(null);
            var values = Enumerable.Repeat(float.NaN, days).ToArray();
            var sessions = LoadCurrentUserHistory(userId, 500);
            DateTime todayUtc = DateTime.UtcNow.Date;
            DateTime firstDayUtc = todayUtc.AddDays(-(days - 1));

            var matchingSessions = sessions
                .Where(session => session != null && session.completed && session.result != null &&
                                  session.endedAtUnixMs > 0 &&
                                  (!domain.HasValue || session.result.primaryDomain == domain.Value) &&
                                  (string.IsNullOrEmpty(gameId) || session.gameId == gameId))
                .ToList();
            var displayedSessions = matchingSessions.Where(session =>
                !float.IsNaN(session.result.performanceScore) &&
                !float.IsInfinity(session.result.performanceScore) &&
                session.result.performanceScore >= 0f && session.result.performanceScore <= 100f);

            var dailyGroups = displayedSessions
                .Select(session => new
                {
                    Session = session,
                    Day = DateTimeOffset.FromUnixTimeMilliseconds(session.endedAtUnixMs).UtcDateTime.Date
                })
                .Where(item => item.Day >= firstDayUtc && item.Day <= todayUtc)
                .GroupBy(item => item.Day);

            foreach (var group in dailyGroups)
            {
                int index = (int)(group.Key - firstDayUtc).TotalDays;
                if (index >= 0 && index < values.Length)
                    values[index] = group.Average(item => item.Session.result.performanceScore);
            }
            return values;
        }

        public static string CurrentUserId => ResolveUserId(null);

        public static List<CognitiveAssessmentSession> GetStatisticsHistory(int limit = 500)
        {
            return LoadCurrentUserHistory(ResolveUserId(null), limit)
                .Where(s => s.completed && s.endedAtUnixMs > 0).ToList();
        }

        static List<CognitiveAssessmentSession> LoadCurrentUserHistory(string userId, int limit)
        {
            var sessions = repository.LoadRecent(userId, limit);

            // Early local builds stored this same player's records under the literal "guest" key.
            if (userId.StartsWith("guest-", StringComparison.Ordinal))
                sessions.AddRange(repository.LoadRecent("guest", limit));

            return sessions
                .Where(session => session != null)
                .GroupBy(session => session.sessionId ?? string.Empty)
                .Select(group => group.OrderByDescending(session => session.endedAtUnixMs).First())
                .OrderByDescending(session => session.endedAtUnixMs)
                .Take(Mathf.Max(1, limit))
                .ToList();
        }

        static string ResolveUserId(string id)
        {
            if (!string.IsNullOrWhiteSpace(id)) return id.Trim();
            if (!Application.isPlaying) return "editor-preview";
            return PlayerIdentityService.Current.StableLocalPlayerKey;
        }
    }

    public static class CognitiveScoring
    {
        public static CognitiveGameResult BuildGameResult(CognitiveAssessmentSession session, CognitiveDomain domain,
            float suppliedEffect, float difficulty)
        {
            var protocol = CognitiveProtocolRegistry.Get(session.gameId);
            var all = session.trials ?? new List<CognitiveTrialRecord>();
            var practice = all.Where(trial => trial.isPractice).ToList();
            bool roundScored = protocol.UsesRoundSummaries && all.Any(trial => trial.eventKind == "round_summary");
            var responses = all.Where(trial => !trial.isPractice)
                .Where(trial => roundScored
                    ? trial.eventKind == "round_summary"
                    : string.IsNullOrEmpty(trial.eventKind) || trial.eventKind == "response")
                .Where(trial => trial.outcome != TrialOutcome.ValidAction).ToList();

            foreach (var trial in responses)
            {
                if (trial.outcome != TrialOutcome.Omitted && trial.reactionTimeMs <= 0)
                    trial.exclusionReason = "missing_rt";
                else if (trial.reactionTimeMs > 0 && trial.reactionTimeMs < protocol.MinimumReactionTimeMs)
                    trial.exclusionReason = "anticipatory_rt";
                else if (trial.reactionTimeMs > protocol.MaximumReactionTimeMs)
                    trial.exclusionReason = "extreme_rt";
            }

            var valid = responses.Where(trial => string.IsNullOrEmpty(trial.exclusionReason)).ToList();
            int correct = valid.Count(trial => trial.outcome == TrialOutcome.Correct);
            int incorrect = valid.Count(trial => trial.outcome == TrialOutcome.Incorrect);
            int omitted = valid.Count(trial => trial.outcome == TrialOutcome.Omitted);
            int answered = correct + incorrect;
            float accuracy = answered > 0 ? (float)correct / answered : 0f;
            float completionRate = valid.Count > 0 ? (float)answered / valid.Count : 0f;
            var correctTimes = valid.Where(trial => trial.outcome == TrialOutcome.Correct && trial.reactionTimeMs > 0)
                .Select(trial => (float)trial.reactionTimeMs).OrderBy(value => value).ToList();
            float median = Median(correctTimes);
            float mad = Median(correctTimes.Select(value => Mathf.Abs(value - median)).OrderBy(value => value).ToList());

            var result = new CognitiveGameResult
            {
                gameId = session.gameId,
                protocolId = protocol.ProtocolId,
                protocolVersion = CognitiveProtocolRegistry.ProtocolVersion,
                scoringVersion = CognitiveProtocolRegistry.ScoringVersion,
                primaryDomain = domain,
                practiceTrialCount = practice.Count,
                trialCount = responses.Count,
                validResponseCount = valid.Count,
                excludedResponseCount = responses.Count - valid.Count,
                correctCount = correct,
                incorrectCount = incorrect,
                omissionCount = omitted,
                accuracy = accuracy,
                medianCorrectReactionTimeMs = median,
                reactionTimeVariabilityMs = mad * 1.4826f,
                medianAbsoluteDeviationMs = mad,
                inverseEfficiencyMs = accuracy >= .50f ? median / accuracy : 0f,
                difficultyReached = difficulty,
                completionRate = completionRate
            };

            AddMetric(result, "valid_trial_count", valid.Count, "count", "通過技術品質檢查的正式試次數");
            AddMetric(result, "excluded_trial_rate", responses.Count > 0 ? result.excludedResponseCount * 100f / responses.Count : 0f,
                "percent", "因反應時間或資料缺失排除的試次比例");
            AddMetric(result, "completion_rate", completionRate * 100f, "percent", "有實際作答的正式試次比例");
            AddMetric(result, "accuracy", accuracy * 100f, "percent", "有效且有作答試次的正確率");
            AddMetric(result, "omission_rate", valid.Count > 0 ? omitted * 100f / valid.Count : 0f, "percent", "正式試次漏答比例");
            AddMetric(result, "median_correct_rt", median, "ms", "正確反應時間中位數");
            AddMetric(result, "rt_mad", mad, "ms", "正確反應時間中位絕對偏差");
            AddMetric(result, "robust_rt_variability", result.reactionTimeVariabilityMs, "ms", "以 MAD 換算的穩健反應時間變異");
            if (accuracy >= .50f)
                AddMetric(result, "inverse_efficiency", result.inverseEfficiencyMs, "ms", "反應時間除以正確率，越低越好");

            if (session.gameId == "stroop_color_match") AddInterferenceMetrics(result, valid, suppliedEffect);
            if (session.gameId == "number_order") AddTrailMakingMetrics(result, all);
            if (session.gameId == "number_sum") AddPlanningMetrics(result, all);

            ApplyQualityRules(session, protocol, responses, valid, result);
            // 0-100 僅供遊戲介面呈現完成/正確比例；論文對應的主要結果保存在 primaryOutcome。
            float taskIndex = roundScored ? result.completionRate * 100f : (valid.Count > 0 ? correct * 100f / valid.Count : 0f);
            result.performanceScore = Mathf.Round(taskIndex * 10f) / 10f;
            AddMetric(result, "task_performance_index", result.performanceScore, "score_0_100",
                "僅描述本任務完成表現，不是常模或臨床分數");
            return result;
        }

        static void ApplyQualityRules(CognitiveAssessmentSession session, CognitiveAssessmentProtocol protocol,
            List<CognitiveTrialRecord> responses, List<CognitiveTrialRecord> valid, CognitiveGameResult result)
        {
            if (!string.Equals(session.taskVersion, protocol.TaskVersion, StringComparison.Ordinal))
                result.qualityFlags.Add("protocol_version_mismatch");
            if (responses.GroupBy(trial => trial.trialIndex).Any(group => group.Count() > 1))
                result.qualityFlags.Add("duplicate_trial_index");
            if (valid.Count < protocol.MinimumValidTrials)
                result.qualityFlags.Add("insufficient_valid_responses");
            if (responses.Count > 0 && result.excludedResponseCount / (float)responses.Count > protocol.MaximumExclusionRate)
                result.qualityFlags.Add("excessive_rt_exclusions");

            var measuredFrameRates = responses.Where(trial => trial.frameRate > 0f).Select(trial => trial.frameRate).ToList();
            if (measuredFrameRates.Count > 0 && measuredFrameRates.Count(value => value < protocol.MinimumFrameRate) /
                (float)measuredFrameRates.Count > .20f)
                result.qualityFlags.Add("unstable_frame_rate");

            long durationMs = Math.Max(0, session.endedAtUnixMs - session.startedAtUnixMs);
            if (durationMs < protocol.MinimumSessionDurationMs)
                result.qualityFlags.Add("session_too_short");

            if (protocol.MinimumTrialsPerCondition > 0)
            {
                int low = valid.Count(trial => trial.condition != null && trial.condition.Contains("low_conflict"));
                int high = valid.Count(trial => trial.condition != null && trial.condition.Contains("high_conflict"));
                if (low < protocol.MinimumTrialsPerCondition || high < protocol.MinimumTrialsPerCondition)
                    result.qualityFlags.Add("unbalanced_condition_trials");
            }

            if (result.accuracy < .55f) result.interpretationWarnings.Add("accuracy_below_interpretation_floor");
            if (result.accuracy >= .98f) result.interpretationWarnings.Add("possible_ceiling_effect");
            if (result.omissionCount > 0 && result.omissionCount / (float)Mathf.Max(1, result.validResponseCount) > .30f)
                result.interpretationWarnings.Add("high_omission_rate");

            result.dataQualityPassed = result.qualityFlags.Count == 0;
            result.eligibleForTrend = result.dataQualityPassed &&
                                      string.Equals(session.taskVersion, protocol.TaskVersion, StringComparison.Ordinal);
            result.interpretationLevel = result.eligibleForTrend ? "within_person_trend" : "descriptive_only";
            result.normReferenceStatus = "not_available";

            if (!result.dataQualityPassed)
                result.dataQualityNote = "本次僅保留原始紀錄，不納入趨勢：" + DescribeQualityCodes(result.qualityFlags);
            else if (result.interpretationWarnings.Count > 0)
                result.dataQualityNote = "可納入個人趨勢，但需注意：" + DescribeQualityCodes(result.interpretationWarnings);
            else
                result.dataQualityNote = "資料品質通過，可納入個人趨勢；目前尚無年齡常模，不代表臨床診斷。";
        }

        static void AddInterferenceMetrics(CognitiveGameResult result, List<CognitiveTrialRecord> trials, float fallback)
        {
            var lowCorrect = trials.Where(trial => trial.outcome == TrialOutcome.Correct &&
                                                   trial.condition != null && trial.condition.Contains("low_conflict"))
                .Select(trial => (float)trial.reactionTimeMs).OrderBy(value => value).ToList();
            var highCorrect = trials.Where(trial => trial.outcome == TrialOutcome.Correct &&
                                                    trial.condition != null && trial.condition.Contains("high_conflict"))
                .Select(trial => (float)trial.reactionTimeMs).OrderBy(value => value).ToList();
            var lowAll = trials.Where(trial => trial.condition != null && trial.condition.Contains("low_conflict")).ToList();
            var highAll = trials.Where(trial => trial.condition != null && trial.condition.Contains("high_conflict")).ToList();
            float lowMedian = Median(lowCorrect);
            float highMedian = Median(highCorrect);
            result.conditionEffectMs = lowCorrect.Count > 0 && highCorrect.Count > 0 ? highMedian - lowMedian : fallback;
            result.conditionEffectRatio = lowMedian > 0 ? highMedian / lowMedian : 0f;
            float lowAccuracy = AnsweredAccuracy(lowAll);
            float highAccuracy = AnsweredAccuracy(highAll);
            float lowErrorRate = 1f - lowAccuracy;
            float highErrorRate = 1f - highAccuracy;

            result.primaryOutcomeCode = "stroop_rt_interference";
            result.primaryOutcome = result.conditionEffectMs;
            result.primaryOutcomeUnit = "ms";

            AddMetric(result, "low_interference_median_rt", lowMedian, "ms", "低干擾條件正確反應時間中位數");
            AddMetric(result, "high_interference_median_rt", highMedian, "ms", "高干擾條件正確反應時間中位數");
            AddMetric(result, "stroop_rt_interference", result.conditionEffectMs, "ms", "Stroop主要結果：高干擾減低干擾之正確反應時間差，越小代表干擾較低");
            AddMetric(result, "interference_ratio", result.conditionEffectRatio, "ratio", "高干擾與低干擾反應時間比值");
            AddMetric(result, "stroop_error_interference", (highErrorRate - lowErrorRate) * 100f, "percentage_point",
                "高干擾錯誤率減低干擾錯誤率，越小代表干擾較低");
        }

        static void AddTrailMakingMetrics(CognitiveGameResult result, List<CognitiveTrialRecord> all)
        {
            var formal = all.Where(trial => !trial.isPractice).ToList();
            var rounds = formal.Where(trial => trial.eventKind == "round_summary" && string.IsNullOrEmpty(trial.exclusionReason)).ToList();
            int completed = rounds.Count(trial => trial.outcome == TrialOutcome.Correct);
            result.completionRate = rounds.Count > 0 ? (float)completed / rounds.Count : 0f;
            float totalCompletionMs = rounds.Where(trial => trial.outcome == TrialOutcome.Correct)
                .Sum(trial => (float)Math.Max(0, trial.roundElapsedMs));
            var clicks = formal.Where(t => t.eventKind == "response" && string.IsNullOrEmpty(t.exclusionReason))
                .ToLookup(t => t.roundIndex);
            int sequenceErrors = 0, hits = 0, targets = 0;
            float elapsed = 0;
            var consecutive = new List<float>();
            var recovery = new List<float>();
            foreach (var r in rounds)
            {
                elapsed += r.roundElapsedMs;
                if (r.outcome == TrialOutcome.Correct) targets += r.stimulusCount;
                CognitiveTrialRecord previous = null;
                foreach (var c in clicks[r.roundIndex].OrderBy(t => t.trialIndex))
                {
                    if (c.outcome == TrialOutcome.Incorrect) sequenceErrors++;
                    if (c.outcome == TrialOutcome.Correct)
                    {
                        hits++;
                        if (previous != null && c.reactionTimeMs > 0)
                        {
                            if (previous.outcome == TrialOutcome.Correct) consecutive.Add(c.reactionTimeMs);
                            if (previous.outcome == TrialOutcome.Incorrect) recovery.Add(c.reactionTimeMs);
                        }
                    }
                    previous = c;
                }
            }
            consecutive.Sort();
            recovery.Sort();
            if (targets > 0) AddMetric(result,"otp",totalCompletionMs/targets,"ms","完成關的總時間除以格數，包含錯誤提示。請比較相同難度。");
            if (consecutive.Count > 0) AddMetric(result,"oci",Median(consecutive),"ms","同一關連續兩次答對的間隔中位數，不含第一下。");
            if (hits+sequenceErrors > 0) AddMetric(result,"oer",100f*sequenceErrors/(hits+sequenceErrors),"percent","按錯順序的次數占有效點擊的比例。請搭配速度看。");
            if (elapsed > 0) AddMetric(result,"ocm",60000f*hits/elapsed,"per_min","有效回合內答對格數換算成每分鐘，不含換關時間。");
            if (recovery.Count > 0) AddMetric(result,"ort",Median(recovery),"ms","按錯後，從可再按到下一次點對的中位時間，不含提示。");
            result.primaryOutcomeCode = "trail_total_completion_time";
            result.primaryOutcome = totalCompletionMs;
            result.primaryOutcomeUnit = "ms";
            AddMetric(result, "trail_total_completion_time", totalCompletionMs, "ms", "類TMT-A主要結果：所有完成路徑的總完成時間，越短越好");
            AddMetric(result, "trail_sequence_error_count", sequenceErrors, "count", "順序追蹤錯誤次數；錯誤後需修正並繼續計時");
            AddMetric(result, "trail_completed_round_count", completed, "count", "完成的數字路徑數");
            AddMetric(result, "trail_round_completion_rate", result.completionRate * 100f, "percent", "完成路徑比例");
        }

        static void AddPlanningMetrics(CognitiveGameResult result, List<CognitiveTrialRecord> all)
        {
            var formal = all.Where(trial => !trial.isPractice).ToList();
            var rounds = formal.Where(trial => trial.eventKind == "round_summary" && string.IsNullOrEmpty(trial.exclusionReason)).ToList();
            var completedRounds = rounds.Where(trial => trial.outcome == TrialOutcome.Correct).ToList();
            result.completionRate = rounds.Count > 0 ? completedRounds.Count / (float)rounds.Count : 0f;
            int optimal = completedRounds.Count(trial => trial.minimumActionCount > 0 &&
                trial.actionCount == trial.minimumActionCount && trial.errorCount == 0);
            float optimalRate = completedRounds.Count > 0 ? optimal * 100f / completedRounds.Count : 0f;
            var excessMoves = completedRounds.Where(trial => trial.minimumActionCount > 0)
                .Select(trial => (float)Math.Max(0, trial.actionCount - trial.minimumActionCount)).OrderBy(x => x).ToList();
            var thinkingTimes = completedRounds.Where(trial => trial.initialPlanningTimeMs > 0)
                .Select(trial => (float)trial.initialPlanningTimeMs).OrderBy(x => x).ToList();
            var executionTimes = completedRounds.Where(trial => trial.roundElapsedMs >= trial.initialPlanningTimeMs)
                .Select(trial => (float)(trial.roundElapsedMs - trial.initialPlanningTimeMs)).OrderBy(x => x).ToList();
            int violations = rounds.Count(r => r.errorType == "sum_exceeded_target");
            var undo = formal.Where(t => t.eventKind == "selection" && t.errorType == "selection_removed"
                && string.IsNullOrEmpty(t.exclusionReason)).ToLookup(t => t.roundIndex);
            var first = rounds.Where(r => r.actionCount > 0 && r.initialPlanningTimeMs > 0 &&
                r.initialPlanningTimeMs <= r.roundElapsedMs).Select(r => (float)r.initialPlanningTimeMs).OrderBy(x => x).ToList();
            if (first.Count > 0) AddMetric(result,"sft",Median(first),"ms","出題到第一次操作的中位時間，含未成功關，也包含看題與點擊。");
            if (excessMoves.Count > 0) AddMetric(result,"sem",Median(excessMoves),"count","完成關的操作數減最少步數，再取中位數。取消也算一步。");
            if (rounds.Count > 0)
            {
                AddMetric(result,"sur",rounds.Sum(r => undo[r.roundIndex].Count()),"count","有效回合中取消選取的總次數，不代表一定算錯。");
                AddMetric(result,"sor",100f*violations/rounds.Count,"percent","超過目標的關數除以有效關數，含逾時關。");
                int clean = completedRounds.Count(r => r.actionCount > 0 && !undo.Contains(r.roundIndex) && r.errorCount == 0);
                AddMetric(result,"sfr",100f*clean/rounds.Count,"percent","未取消就完成的關數除以有效關數。不一定是最少步數。");
            }

            result.primaryOutcomeCode = "planning_optimal_solution_rate";
            result.primaryOutcome = optimalRate;
            result.primaryOutcomeUnit = "percent";
            AddMetric(result, "planning_optimal_solution_rate", optimalRate, "percent", "類Tower of London主要結果：以最少操作且無超額錯誤完成的回合比例，越高越好");
            AddMetric(result, "planning_median_excess_moves", Median(excessMoves), "count", "實際操作數減理論最少操作數的中位數，越低越好");
            AddMetric(result, "planning_median_initial_thinking_time", Median(thinkingTimes), "ms", "出題至首次操作的中位時間");
            AddMetric(result, "planning_median_execution_time", Median(executionTimes), "ms", "首次操作後至完成的中位時間");
            AddMetric(result, "planning_rule_violation_count", violations, "count", "造成總和超過目標的操作次數");
            AddMetric(result, "planning_round_completion_rate", result.completionRate * 100f, "percent", "完成目標組合的回合比例");
        }

        static float AnsweredAccuracy(List<CognitiveTrialRecord> trials)
        {
            int correct = trials.Count(trial => trial.outcome == TrialOutcome.Correct);
            int incorrect = trials.Count(trial => trial.outcome == TrialOutcome.Incorrect);
            return correct + incorrect > 0 ? correct / (float)(correct + incorrect) : 0f;
        }

        static void AddMetric(CognitiveGameResult result, string key, float value, string unit, string description)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            result.metrics.Add(new CognitiveMetric { key = key, value = value, unit = unit, description = description });
        }

        static float Median(List<float> values)
        {
            if (values == null || values.Count == 0) return 0f;
            int middle = values.Count / 2;
            return values.Count % 2 == 0 ? (values[middle - 1] + values[middle]) * .5f : values[middle];
        }

        public static CognitiveProfile BuildProfile(string userId, List<CognitiveAssessmentSession> sessions)
        {
            var profile = new CognitiveProfile
            {
                anonymousUserId = userId,
                generatedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            foreach (CognitiveDomain domain in Enum.GetValues(typeof(CognitiveDomain)))
            {
                var matching = sessions.Where(session => session.completed && session.result != null &&
                                                         session.result.primaryDomain == domain).ToList();
                var current = matching.Where(IsCurrentTrendEligible).ToList();
                var valid = (current.Count > 0 ? current : matching.Where(IsLegacyHistoryVisible))
                    .OrderByDescending(session => session.endedAtUnixMs).Take(5).ToList();
                if (valid.Count == 0) continue;
                float score = valid.Average(session => session.result.performanceScore);
                profile.domains.Add(new CognitiveDomainScore
                {
                    domain = domain,
                    score = Mathf.Round(score * 10f) / 10f,
                    contributingSessions = valid.Count,
                    interpretation = "任務內個人近期趨勢；尚未建立年齡常模"
                });
            }
            return profile;
        }

        public static bool IsCurrentTrendEligible(CognitiveAssessmentSession session)
        {
            if (session == null || !session.completed || session.result == null) return false;
            return session.result.eligibleForTrend &&
                   string.Equals(session.taskVersion, CognitiveProtocolRegistry.ProtocolVersion, StringComparison.Ordinal) &&
                   string.Equals(session.result.scoringVersion, CognitiveProtocolRegistry.ScoringVersion, StringComparison.Ordinal);
        }

        public static bool IsLegacyHistoryVisible(CognitiveAssessmentSession session)
        {
            if (session == null || !session.completed || session.result == null || session.endedAtUnixMs <= 0) return false;
            if (string.Equals(session.taskVersion, CognitiveProtocolRegistry.ProtocolVersion, StringComparison.Ordinal))
                return false;
            float score = session.result.performanceScore;
            return !float.IsNaN(score) && !float.IsInfinity(score) && score >= 0f && score <= 100f;
        }

        static string DescribeQualityCodes(IEnumerable<string> codes)
        {
            return string.Join("、", codes.Select(code =>
            {
                switch (code)
                {
                    case "protocol_version_mismatch": return "遊戲版本與評估協定不一致";
                    case "duplicate_trial_index": return "題目序號重複";
                    case "insufficient_valid_responses": return "有效正式試次不足";
                    case "excessive_rt_exclusions": return "異常反應時間比例過高";
                    case "unstable_frame_rate": return "執行期間畫面更新率不穩";
                    case "session_too_short": return "測驗時間短於標準協定";
                    case "unbalanced_condition_trials": return "高低干擾條件題數不足或不平衡";
                    case "accuracy_below_interpretation_floor": return "正確率偏低，解讀反應時間時需謹慎";
                    case "possible_ceiling_effect": return "接近滿分，可能存在天花板效應";
                    case "high_omission_rate": return "漏答比例偏高";
                    default: return code;
                }
            }));
        }

        public static void RefreshLegacyResult(CognitiveAssessmentSession session)
        {
            if (session == null || session.result == null) return;
            if (session.result.scoringVersion == CognitiveProtocolRegistry.ScoringVersion) return;
            session.result = BuildGameResult(session, session.result.primaryDomain,
                session.result.conditionEffectMs, session.result.difficultyReached);
        }
    }
}
