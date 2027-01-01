using System;
using System.Collections.Generic;

namespace LTCCognitiveAssessment
{
    public enum CognitiveDomain
    {
        AttentionInhibitoryControl,
        ProcessingSpeedVisualSearch,
        ExecutiveFunctionNumericalReasoning,
        WorkingMemory,
        EpisodicMemory,
        Language,
        VisuospatialAbility,
        Orientation
    }

    public enum TrialOutcome { Correct, Incorrect, Omitted, Aborted, ValidAction }

    [Serializable]
    public class CognitiveTrialRecord
    {
        public string sessionId;
        public string gameId;
        public string taskVersion;
        public int trialIndex;
        public int roundIndex;
        public int stepIndex;
        public string eventKind = "response";
        public int randomSeed;
        public int difficulty;
        public int stimulusCount;
        public string condition;
        public string stimulus;
        public string expectedAnswer;
        public string userAnswer;
        public TrialOutcome outcome;
        public long reactionTimeMs;
        public long roundElapsedMs;
        public long initialPlanningTimeMs;
        public int minimumActionCount;
        public int actionCount;
        public int errorCount;
        public long occurredAtUnixMs;
        public string errorType;
        public string exclusionReason;
        public bool knownPair, usedHint;
        public bool isPractice;
        public bool timedOut;
        public float frameRate;
        public string inputMethod;
    }

    [Serializable]
    public class CognitiveMetric
    {
        public string key;
        public float value;
        public string unit;
        public string description;
    }

    [Serializable]
    public class CognitiveGameResult
    {
        public string gameId;
        public string protocolId;
        public string protocolVersion;
        public string scoringVersion;
        public CognitiveDomain primaryDomain;
        public int practiceTrialCount;
        public int trialCount;
        public int validResponseCount;
        public int excludedResponseCount;
        public int correctCount;
        public int incorrectCount;
        public int omissionCount;
        public float accuracy;
        public float medianCorrectReactionTimeMs;
        public float reactionTimeVariabilityMs;
        public float medianAbsoluteDeviationMs;
        public float inverseEfficiencyMs;
        public float conditionEffectMs;
        public float conditionEffectRatio;
        public float completionRate;
        public float primaryOutcome;
        public string primaryOutcomeCode;
        public string primaryOutcomeUnit;
        public float difficultyReached;
        public float performanceScore;
        public int level, coins, arcadePoints;
        public string localSessionId;
        public bool requiresReceipt;
        [NonSerialized] public bool credited;
        public bool hasScore, recordBonus;
        public string ScoreLabel => hasScore ? $"V5 表現 {performanceScore:0.#} 分" : "V5 資料不足";
        public bool dataQualityPassed;
        public bool eligibleForTrend;
        public string interpretationLevel;
        public string normReferenceStatus = "not_available";
        public string dataQualityNote;
        public List<string> qualityFlags = new List<string>();
        public List<string> interpretationWarnings = new List<string>();
        public List<CognitiveMetric> metrics = new List<CognitiveMetric>();
    }

    [Serializable]
    public class CognitiveAssessmentSession
    {
        public string schemaVersion = "3.0";
        public string sessionId;
        public string uploadSessionId;
        public string uploadSessionToken;
        public string uploadSessionExpiresAtUtc;
        public string anonymousUserId;
        public string uploadOwnerPlayerId;
        public string uploadApiBaseUrl;
        public string gameId;
        public string taskVersion;
        public string protocolId;
        public string protocolVersion;
        public string scoringVersion;
        public string appVersion;
        public string deviceModel;
        public string operatingSystem;
        public string locale;
        public int screenWidth;
        public int screenHeight;
        public float screenDpi;
        public string inputMethod;
        public long startedAtUnixMs;
        public long endedAtUnixMs;
        public bool completed;
        public List<CognitiveTrialRecord> trials = new List<CognitiveTrialRecord>();
        public CognitiveGameResult result;
    }

    [Serializable]
    public class CognitiveDomainScore
    {
        public CognitiveDomain domain;
        public float score;
        public int contributingSessions;
        public string interpretation;
    }

    [Serializable]
    public class CognitiveProfile
    {
        public string anonymousUserId;
        public long generatedAtUnixMs;
        public List<CognitiveDomainScore> domains = new List<CognitiveDomainScore>();
        public string disclaimer = "本結果是遊戲內的縱向表現指標，不是醫療診斷；尚未建立年齡與教育程度常模前，不應用單次分數判定認知障礙。";
    }
}
