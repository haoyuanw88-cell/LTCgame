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
        public const string ProtocolVersion = "5.0.0";
        public const string ScoringVersion = "5.0.0";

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
            scoreHistory=null;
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
            float conditionEffectMs = 0f, float difficultyReached = 0f, int? playScore = null, int level = 0, string input = null)
        {
            if (!ActiveSessions.TryGetValue(id, out var session))
                throw new InvalidOperationException("找不到認知評估 Session：" + id);
            if (input != null) session.inputMethod = input;
            session.completed = true;
            session.endedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (input != null) foreach (var t in session.trials) t.inputMethod = input;
            session.result = CognitiveScoring.BuildGameResult(session, domain, conditionEffectMs, difficultyReached);
            var result = session.result;
            result.localSessionId = session.sessionId;
            result.requiresReceipt = !string.IsNullOrEmpty(session.uploadApiBaseUrl);
            result.level = level;
            result.arcadePoints = playScore ?? result.correctCount;
            if (result.eligibleForTrend && (session.gameId != "card_memory_battle" || result.arcadePoints >= 0))
            {
                result.metrics.Add(new CognitiveMetric { key="play_points",value=result.arcadePoints,unit="points" });
                result.metrics.Add(new CognitiveMetric { key="play_level",value=level,unit="level" });
            }
            bool owned = session.anonymousUserId == ResolveUserId(null);
            if (owned) result.coins = V5Score.Reward(session, LocalScoreHistory());
            repository.Save(session);
            if (owned) scoreHistory.Add(ScoreSnapshot(session));
            ActiveSessions.Remove(id);
            if (owned)
            {
                if (!result.requiresReceipt) CoinData.AddCoins(result.coins);
                LTCProgressionService.RecordCompletedGame(session);
            }
            CognitiveApiUploader.Enqueue(session);
            return session.result;
        }

        public static CognitiveProfile BuildProfile(string userId = null, int limit = 500)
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
            DateTime todayUtc = DateTime.UtcNow.AddHours(8).Date;
            DateTime firstDayUtc = todayUtc.AddDays(-(days - 1));

            var matchingSessions = sessions
                .Where(session => session != null && session.completed && session.result != null &&
                                  session.endedAtUnixMs > 0 &&
                                  (!domain.HasValue || session.result.primaryDomain == domain.Value) &&
                                  (string.IsNullOrEmpty(gameId) || session.gameId == gameId))
                .ToList();
            if (string.IsNullOrEmpty(gameId))
                gameId = matchingSessions.FirstOrDefault(CognitiveScoring.IsCurrentTrendEligible)?.gameId;
            var displayedSessions = V5Score.Comparable(matchingSessions, gameId);

            var dailyGroups = displayedSessions
                .Select(session => new
                {
                    Session = session,
                    Day = V5Score.Day(session.endedAtUnixMs)
                })
                .Where(item => item.Day >= firstDayUtc && item.Day <= todayUtc)
                .GroupBy(item => item.Day);

            foreach (var group in dailyGroups)
            {
                int index = (int)(group.Key - firstDayUtc).TotalDays;
                if (index >= 0 && index < values.Length)
                    values[index] = V5Score.Median(group.Select(item => item.Session.result.performanceScore));
            }
            return values;
        }

        public static string CurrentUserId => ResolveUserId(null);

        // Retain only per-session score fields for records and weekly ranks, never raw trials or tokens.
        static List<CognitiveAssessmentSession> scoreHistory;
        static string historyOwner;
        static CognitiveAssessmentSession ScoreSnapshot(CognitiveAssessmentSession x) => new CognitiveAssessmentSession {
            sessionId=x.sessionId, anonymousUserId=x.anonymousUserId, gameId=x.gameId, inputMethod=x.inputMethod,
            taskVersion=x.taskVersion, endedAtUnixMs=x.endedAtUnixMs, completed=x.completed,
            result=new CognitiveGameResult {
                scoringVersion=x.result.scoringVersion, hasScore=x.result.hasScore, level=x.result.level,
                eligibleForTrend=x.result.eligibleForTrend, performanceScore=x.result.performanceScore,
                arcadePoints=x.result.arcadePoints, recordBonus=x.result.recordBonus
            }
        };
        public static IEnumerable<CognitiveAssessmentSession> LocalScoreHistory()
        {
            string owner=CurrentUserId;
            if (scoreHistory==null || historyOwner!=owner)
            {
                scoreHistory=GetStatisticsHistory(int.MaxValue).Where(x=>x.result?.scoringVersion==CognitiveProtocolRegistry.ScoringVersion)
                    .Select(ScoreSnapshot).ToList();
                historyOwner=owner;
            }
            return scoreHistory;
        }

        public static List<CognitiveAssessmentSession> GetStatisticsHistory(int limit = 500)
        {
            return LoadCurrentUserHistory(ResolveUserId(null), limit)
                .Where(s => s.completed && s.endedAtUnixMs > 0).ToList();
        }

        static List<CognitiveAssessmentSession> LoadCurrentUserHistory(string userId, int limit)
        {
            var sessions = repository.LoadRecent(userId, limit)
                .Where(x => x != null && x.anonymousUserId == userId).ToList();

            // Early local builds stored this same player's records under the literal "guest" key.
            if (userId.StartsWith("guest-", StringComparison.Ordinal))
                sessions.AddRange(repository.LoadRecent("guest", limit).Where(x=>x?.anonymousUserId=="guest" && x.result?.scoringVersion!=CognitiveProtocolRegistry.ScoringVersion));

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
                if (trial.errorType == "empty_hit") continue;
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
            int omitted = valid.Count(trial => trial.outcome == TrialOutcome.Omitted && trial.errorType != "bomb_avoided");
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

            if (session.gameId == "stroop_color_match") AddInterferenceMetrics(result, valid);
            if (session.gameId == "number_order") AddTrailMakingMetrics(result, all);
            if (session.gameId == "number_sum") AddPlanningMetrics(result, all);

            ApplyQualityRules(session, protocol, responses, valid, result);
            V5Score.Calculate(session, result, valid);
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

        static void AddInterferenceMetrics(CognitiveGameResult result, List<CognitiveTrialRecord> trials)
        {
            var lowCorrect = trials.Where(trial => trial.outcome == TrialOutcome.Correct &&
                                                   trial.condition != null && trial.condition.Contains("low_conflict"))
                .Select(trial => (float)trial.reactionTimeMs).OrderBy(value => value).ToList();
            var highCorrect = trials.Where(trial => trial.outcome == TrialOutcome.Correct &&
                                                    trial.condition != null && trial.condition.Contains("high_conflict"))
                .Select(trial => (float)trial.reactionTimeMs).OrderBy(value => value).ToList();
            var lowAll = trials.Where(trial => trial.condition != null && trial.condition.Contains("low_conflict")).ToList();
            var highAll = trials.Where(trial => trial.condition != null && trial.condition.Contains("high_conflict")).ToList();
            if (lowCorrect.Count == 0 || highCorrect.Count == 0)
            {
                result.interpretationWarnings.Add("missing_conflict_condition");
                return;
            }
            float lowMedian = Median(lowCorrect);
            float highMedian = Median(highCorrect);
            result.conditionEffectMs = highMedian - lowMedian;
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
            if (targets > 0) AddMetric(result,"otp",totalCompletionMs/targets,"ms","完成關的總時間除以格數，已扣除錯誤提示等待。請比較相同難度。");
            if (consecutive.Count > 0) AddMetric(result,"oci",Median(consecutive),"ms","同一關連續兩次答對的間隔中位數，不含第一下。");
            if (hits+sequenceErrors > 0) AddMetric(result,"oer",100f*sequenceErrors/(hits+sequenceErrors),"percent","按錯順序的次數占有效點擊的比例。請搭配速度看。");
            if (elapsed > 0) AddMetric(result,"ocm",60000f*hits/elapsed,"per_min","有效回合內答對格數換算成每分鐘，不含換關時間。");
            if (recovery.Count > 0) AddMetric(result,"ort",Median(recovery),"ms","按錯後，從可再按到下一次點對的中位時間，不含提示。");
            AddMetric(result, "trail_sequence_error_count", sequenceErrors, "count", "順序追蹤錯誤次數");
            AddMetric(result, "trail_completed_round_count", completed, "count", "完成的數字路徑數");
            AddMetric(result, "trail_round_completion_rate", result.completionRate * 100f, "percent", "完成路徑比例");
            if (completed == 0) return;
            result.primaryOutcomeCode = "trail_total_completion_time";
            result.primaryOutcome = totalCompletionMs;
            result.primaryOutcomeUnit = "ms";
            AddMetric(result, "trail_total_completion_time", totalCompletionMs, "ms", "類TMT-A主要結果：所有完成路徑的總完成時間，越短越好");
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

            AddMetric(result, "planning_rule_violation_count", violations, "count", "造成總和超過目標的操作次數");
            AddMetric(result, "planning_round_completion_rate", result.completionRate * 100f, "percent", "完成目標組合的回合比例");
            if (completedRounds.Count == 0) return;
            result.primaryOutcomeCode = "planning_optimal_solution_rate";
            result.primaryOutcome = optimalRate;
            result.primaryOutcomeUnit = "percent";
            AddMetric(result, "planning_optimal_solution_rate", optimalRate, "percent", "類Tower of London主要結果：以最少操作且無超額錯誤完成的回合比例，越高越好");
            AddMetric(result, "planning_median_excess_moves", Median(excessMoves), "count", "實際操作數減理論最少操作數的中位數，越低越好");
            AddMetric(result, "planning_median_initial_thinking_time", Median(thinkingTimes), "ms", "出題至首次操作的中位時間");
            AddMetric(result, "planning_median_execution_time", Median(executionTimes), "ms", "首次操作後至完成的中位時間");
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
            sessions = sessions.Where(x => x != null && x.anonymousUserId == userId).ToList();
            foreach (string game in V5Score.Axes)
            {
                var recent = V5Score.Comparable(sessions, game).Take(5).ToList();
                if (recent.Count < 3) continue;
                profile.domains.Add(new CognitiveDomainScore {
                    domain = recent[0].result.primaryDomain,
                    score = V5Score.Median(recent.Select(x => x.result.performanceScore)),
                    contributingSessions = recent.Count,
                    interpretation = "同款同關近期表現中位數"
                });
            }
            return profile;
        }

        public static bool IsCurrentTrendEligible(CognitiveAssessmentSession session)
        {
            if (session == null || !session.completed || session.result == null) return false;
            return session.result.hasScore && session.result.eligibleForTrend &&
                   session.result.performanceScore >= 0 && session.result.performanceScore <= 100 &&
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

        // Saved results are immutable snapshots.
        public static void RefreshLegacyResult(CognitiveAssessmentSession session) { }
    }

    public static class V5Score
    {
        public static readonly string[] Axes = { "stroop_color_match", "number_order", "number_sum",
            "card_memory_battle", "pipe_connection", "true_false_life_quiz" };
        public static DateTime Day(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.AddHours(8).Date;
        public static float Median(IEnumerable<float> source)
        {
            var a = source.OrderBy(x => x).ToArray();
            return a.Length == 0 ? float.NaN : (a[(a.Length-1)/2] + a[a.Length/2]) / 2f;
        }

        public static IEnumerable<CognitiveAssessmentSession> Comparable(IEnumerable<CognitiveAssessmentSession> rows, string game)
        {
            var current = rows.Where(x => CognitiveScoring.IsCurrentTrendEligible(x) && x.gameId == game)
                .OrderByDescending(x => x.endedAtUnixMs).ToList();
            return current.Where(x => x.result.level == current[0].result.level && x.inputMethod == current[0].inputMethod);
        }

        public static List<int> Week(IEnumerable<CognitiveAssessmentSession> rows, string game, int level, DateTime today)
        {
            DateTime start = today.Date.AddDays(-((int)today.DayOfWeek+6)%7);
            var points = rows.Where(x => CognitiveScoring.IsCurrentTrendEligible(x) && x.gameId==game &&
                x.result.level==level && Day(x.endedAtUnixMs)>=start && Day(x.endedAtUnixMs)<=today.Date &&
                (game!="card_memory_battle" || x.result.arcadePoints>=0))
                .Select(x => x.result.arcadePoints);
            bool lower = game=="card_memory_battle" || game=="pipe_connection" || game=="supermarket_shopping";
            return (lower ? points.OrderBy(x=>x) : points.OrderByDescending(x=>x)).ToList();
        }

        public static int Reward(CognitiveAssessmentSession s, IEnumerable<CognitiveAssessmentSession> rows)
        {
            var prior = rows.Where(x => x.anonymousUserId == s.anonymousUserId && x.gameId == s.gameId &&
                x.completed && x.result != null && x.result.scoringVersion == CognitiveProtocolRegistry.ScoringVersion).ToList();
            if (prior.Any(x => x.sessionId == s.sessionId)) return 0;
            var today = prior.Where(x => Day(x.endedAtUnixMs) == Day(s.endedAtUnixMs)).ToList();
            int coins = 5 + (today.Count == 0 ? 3 : 0);
            if (!s.result.eligibleForTrend) return coins;
            float p = s.result.performanceScore;
            var same = prior.Where(x => x.result.level == s.result.level && x.inputMethod == s.inputMethod &&
                CognitiveScoring.IsCurrentTrendEligible(x)).ToList();
            if (same.Count > 0 && p > same.Max(x => x.result.performanceScore) && !today.Any(x => x.result.recordBonus))
            {
                s.result.recordBonus = true;
                coins += 5;
            }
            return coins + (p >= 90 ? 8 : p >= 80 ? 6 : p >= 70 ? 4 : p >= 60 ? 2 : 0);
        }

        // Provisional gameplay anchors in milliseconds, not population norms.
        static float Speed(float ms, float fast, float slow) =>
            ms <= 0 ? float.NaN : Math.Min(1f, Math.Max(0f, (slow-ms)/(slow-fast)));
        static bool Right(CognitiveTrialRecord t) => t.outcome == TrialOutcome.Correct;
        static float Ratio(float a, float b) => b > 0 ? Math.Min(1f, Math.Max(0f, a/b)) : float.NaN;

        public static void Calculate(CognitiveAssessmentSession s, CognitiveGameResult r, List<CognitiveTrialRecord> v)
        {
            float total = 0;
            void Part(string key, float value, int weight)
            {
                total += weight * value;
                if (!float.IsNaN(value)) r.metrics.Add(new CognitiveMetric { key = key, value = 100*value,
                    unit = "percent", description = $"權重 {weight}%" });
            }
            var wins = v.Where(Right).ToList();
            int count = v.Count;
            float success = Ratio(wins.Count,count);
            float rt = r.medianCorrectReactionTimeMs;
            if (wins.Count == 0)
                r.metrics.RemoveAll(m => m.key=="median_correct_rt" || m.key=="rt_mad" || m.key=="robust_rt_variability");
            if (count == 0) total = float.NaN;
            else switch (s.gameId)
            {
                case "stroop_color_match":
                    Part("correct",success,60);
                    Part("speed",Speed(rt,1000,5000) * (success < .5f ? 0 : 1),25);
                    Part("stability",wins.Count < 3 ? float.NaN : 1-Ratio(r.medianAbsoluteDeviationMs,rt),15);
                    break;
                case "number_order":
                    var ids = new HashSet<int>(v.Select(t => t.roundIndex));
                    var clicks = s.trials.Where(t => !t.isPractice && t.eventKind=="response" && ids.Contains(t.roundIndex)
                        && string.IsNullOrEmpty(t.exclusionReason) && (Right(t) || t.outcome==TrialOutcome.Incorrect)).ToList();
                    int hits = clicks.Count(Right);
                    Part("sequence",Ratio(hits,clicks.Count),45);
                    int steps = wins.Sum(t => t.stimulusCount);
                    Part("speed",steps>0 ? Speed(wins.Sum(t => (float)t.roundElapsedMs)/steps,500,5000) : float.NaN,30);
                    Part("progress",Ratio(hits,v.Sum(t => t.stimulusCount)),25);
                    break;
                case "number_sum":
                    Part("completed",success,40);
                    Part("efficiency",wins.Sum(t => t.minimumActionCount > 0 && t.minimumActionCount <= t.actionCount ?
                        Ratio(t.minimumActionCount,t.actionCount) : float.NaN)/count,35);
                    Part("rules",Ratio(v.Count(t => t.errorCount==0 && t.errorType!="sum_exceeded_target"),count),15);
                    Part("speed",Speed(rt,2000,20000),10);
                    break;
                case "card_memory_battle":
                    var known = v.Where(t => t.knownPair).ToList();
                    Part("pairs",success,40);
                    Part("recall",Ratio(known.Count(Right),known.Count),35);
                    int dealt = v.GroupBy(t=>t.roundIndex).Sum(g=>g.First().difficulty);
                    Part("progress",Ratio(wins.Count*2,dealt),15);
                    Part("speed",Speed((float)v.Average(t => t.reactionTimeMs)/2,500,5000),10);
                    break;
                case "pipe_connection":
                    var pipe = v[0];
                    Part("completed",success,40);
                    Part("efficiency",pipe.minimumActionCount > 0 && pipe.minimumActionCount <= pipe.actionCount ?
                        Ratio(pipe.minimumActionCount,pipe.actionCount) : float.NaN,40);
                    Part("speed",pipe.minimumActionCount>0 ? Speed(rt/pipe.minimumActionCount,2000,12000) : float.NaN,20);
                    break;
                case "supermarket_shopping":
                    var shop = v[0];
                    int bought = shop.actionCount-shop.errorCount;
                    // No extra hint action in this game. Split its 20 points equally.
                    Part("progress",Ratio(bought,shop.stimulusCount),45);
                    Part("purchases",Ratio(bought,shop.actionCount),45);
                    Part("speed",bought>0 ? Speed(rt/bought,3000,30000) : float.NaN,10);
                    break;
                case "true_false_life_quiz":
                    Part("correct",success,70);
                    Part("independent",Ratio(wins.Count(t => !t.usedHint),count),20);
                    Part("answered",Ratio(r.correctCount+r.incorrectCount,count),10);
                    break;
                case "gopher_reaction":
                    int bombs = v.Count(t => t.errorType=="bomb_hit");
                    int avoided = v.Count(t => t.errorType=="bomb_avoided");
                    Part("targets",Ratio(wins.Count,wins.Count+v.Count(t => t.errorType=="missed_visible_mole")),40);
                    Part("shots",Ratio(wins.Count,wins.Count+r.incorrectCount),25);
                    Part("speed",Speed(rt,250,1800),20);
                    Part("avoidance",Ratio(avoided,bombs+avoided),15);
                    break;
                default: total = float.NaN; break;
            }
            r.hasScore = !float.IsNaN(total) && !float.IsInfinity(total);
            if (!r.hasScore)
            {
                r.eligibleForTrend = false;
                r.interpretationLevel = "descriptive_only";
                r.dataQualityNote = "必要指標不足，僅保留原始紀錄";
                return;
            }
            r.performanceScore = Mathf.Round(total*10)/10f;
            r.metrics.Add(new CognitiveMetric { key="task_performance_index", value=r.performanceScore, unit="score_0_100" });
        }
    }
}
