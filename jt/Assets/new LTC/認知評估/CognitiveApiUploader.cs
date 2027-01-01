using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using LTC.Identity;

namespace LTCCognitiveAssessment
{
    /// <summary>
    /// Keeps completed assessments locally and synchronizes them to the LTC API.
    /// Pending files remain on disk until the server confirms successful storage.
    /// </summary>
    public sealed class CognitiveApiUploader : MonoBehaviour
    {
        public const string ApiBaseUrlPlayerPrefsKey = "LTC_CognitiveApiBaseUrl";
        static CognitiveApiUploader instance;
        public static event Action<string,int> RewardConfirmed;
        static readonly Dictionary<string,WeakReference<CognitiveGameResult>> pendingResults = new Dictionary<string,WeakReference<CognitiveGameResult>>();
        bool isProcessing;
        bool processingRequested;
        IPlayerIdentityProvider identityProvider;
        string PendingDirectory => Path.Combine(Application.persistentDataPath, "CognitiveAssessment", "pending_uploads");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            EnsureInstance();
        }

        static CognitiveApiUploader EnsureInstance()
        {
            if (instance != null) return instance;
            var host = new GameObject("Cognitive API Uploader");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<CognitiveApiUploader>();
            return instance;
        }

        public static void Enqueue(CognitiveAssessmentSession session)
        {
            if (session == null || !Guid.TryParseExact(session.sessionId, "N", out _) ||
                string.IsNullOrEmpty(session.anonymousUserId) || string.IsNullOrEmpty(session.uploadApiBaseUrl)) return;
            var uploader = EnsureInstance();
            string directory = uploader.OwnerDirectory(session.anonymousUserId);
            Directory.CreateDirectory(directory);
            WindowsProtectedFile.WriteText(Path.Combine(directory, session.sessionId + ".json"), JsonUtility.ToJson(session, true));
            if (session.result != null && session.result.requiresReceipt)
                pendingResults[session.sessionId] = new WeakReference<CognitiveGameResult>(session.result);
            uploader.StartProcessing();
        }

        public static void SetApiBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) PlayerPrefs.DeleteKey(ApiBaseUrlPlayerPrefsKey);
            else PlayerPrefs.SetString(ApiBaseUrlPlayerPrefsKey, url.TrimEnd('/'));
            PlayerPrefs.Save();
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            identityProvider = PlayerIdentityService.Current;
            identityProvider.IdentityChanged += StartProcessing;
            ProtectLegacyPendingFiles();
            StartProcessing();
        }

        void OnDestroy()
        {
            if (identityProvider != null)
                identityProvider.IdentityChanged -= StartProcessing;
            if (instance == this) instance = null;
        }

        string OwnerDirectory(string ownerKey)
        {
            using (var hash = SHA256.Create())
            {
                string folder = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(ownerKey))).Replace("-", "");
                return Path.Combine(PendingDirectory, folder);
            }
        }

        void ProtectLegacyPendingFiles()
        {
            // These files predate account and server binding. Preserve them for local recovery.
            if (!WindowsProtectedFile.IsSupported || !Directory.Exists(PendingDirectory)) return;
            foreach (string path in Directory.GetFiles(PendingDirectory, "*.json"))
            {
                try { WindowsProtectedFile.ReadText(path, true); }
                catch (Exception exception) { Debug.LogWarning("無法保護舊版待傳認知資料：" + exception.Message); }
            }
        }

        void StartProcessing()
        {
            processingRequested = true;
            if (!isProcessing) StartCoroutine(ProcessQueue());
        }

        IEnumerator ProcessQueue()
        {
            isProcessing = true;
            try
            {
                while (processingRequested)
                {
                    processingRequested = false;
                    var identity = identityProvider;
                    if (!identity.IsReady || string.IsNullOrEmpty(identity.PlayerId) ||
                        string.IsNullOrEmpty(identity.StableLocalPlayerKey) || string.IsNullOrEmpty(identity.AccessToken) ||
                        string.IsNullOrEmpty(identity.SessionApiBaseUrl)) continue;

                    yield return ProcessOwnerQueue(identity, new UploadContext(identity));
                }
            }
            finally { isProcessing = false; }
        }

        IEnumerator ProcessOwnerQueue(IPlayerIdentityProvider identity, UploadContext owner)
        {
            string directory = OwnerDirectory(owner.LocalKey);
            if (!Directory.Exists(directory)) yield break;
            var paths = Directory.GetFiles(directory,"*.json");
            Array.Sort(paths, (a,b)=>File.GetCreationTimeUtc(a).CompareTo(File.GetCreationTimeUtc(b)));
            foreach (string path in paths)
            {
                if (!owner.IsCurrent(identity)) yield break;
                CognitiveAssessmentSession session;
                try
                {
                    session = JsonUtility.FromJson<CognitiveAssessmentSession>(
                        WindowsProtectedFile.ReadText(path, !WindowsProtectedFile.IsSupported));
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("無法讀取待同步認知資料：" + exception.Message);
                    continue;
                }
                if (!owner.Owns(session)) continue;

                if (!HasValidReservation(session))
                {
                    StartAssessmentResponse reservation = null;
                    yield return ReserveAssessmentSession(owner, session, value => reservation = value);
                    if (!owner.IsCurrent(identity) || reservation == null) yield break;

                    session.uploadOwnerPlayerId = owner.PlayerId;
                    session.uploadSessionId = reservation.sessionId;
                    session.uploadSessionToken = reservation.sessionToken;
                    session.uploadSessionExpiresAtUtc = reservation.expiresAtUtc;
                    try { WindowsProtectedFile.WriteText(path, JsonUtility.ToJson(session, true)); }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("無法保存雲端測驗編號，稍後會重試：" + exception.Message);
                        break;
                    }
                }

                bool uploaded = false, responseHasBalance = false, rejected = false;
                AssessmentResponse uploadResponse = null;
                yield return PostJson(owner, "/api/v1/assessments", BuildAssessmentJson(session), (ok, responseJson) =>
                {
                    uploaded = ok;
                    if (!ok || string.IsNullOrWhiteSpace(responseJson)) return;
                    responseHasBalance = responseJson.Contains("\"walletBalance\"");
                    try { uploadResponse = JsonUtility.FromJson<AssessmentResponse>(responseJson); }
                    catch (Exception exception) { Debug.LogWarning("雲端測驗回應格式錯誤：" + exception.Message); }
                }, status => rejected = status == 400 && session.taskVersion == "5.0.0");
                // Keep rejected evidence locally. One invalid round must not block later receipts.
                if (rejected) continue;
                if (!uploaded) break;
                if (session.taskVersion=="5.0.0" && (uploadResponse==null || !uploadResponse.stored || !responseHasBalance))
                    continue;

                try { File.Delete(path); }
                catch (Exception exception) { Debug.LogWarning("資料已同步，但無法刪除待傳檔案：" + exception.Message); }
                if (!owner.IsCurrent(identity)) yield break;
                if (uploadResponse != null && responseHasBalance && uploadResponse.walletBalance >= 0)
                    CoinData.SetCoins(uploadResponse.walletBalance);
                if (uploadResponse!=null && session.taskVersion=="5.0.0")
                {
                    if(pendingResults.TryGetValue(session.sessionId,out var reference) && reference.TryGetTarget(out var result))
                    {
                        result.coins=uploadResponse.rewardCoins;
                        result.credited=true;
                    }
                    pendingResults.Remove(session.sessionId);
                    RewardConfirmed?.Invoke(session.sessionId,uploadResponse.rewardCoins);
                }
                Debug.Log("認知測驗已同步至資料庫：" + session.uploadSessionId);
            }
        }

        IEnumerator ReserveAssessmentSession(UploadContext owner, CognitiveAssessmentSession session, Action<StartAssessmentResponse> completed)
        {
            string json = JsonUtility.ToJson(new StartAssessmentRequest { gameCode = GameCode(session.gameId) });
            yield return PostJson(owner, "/api/v1/assessments/start", json, (ok, responseJson) =>
            {
                StartAssessmentResponse response = null;
                if (ok)
                {
                    try { response = JsonUtility.FromJson<StartAssessmentResponse>(responseJson); }
                    catch (Exception exception) { Debug.LogWarning("雲端測驗編號格式錯誤：" + exception.Message); }
                }
                if (response != null && (!IsShortSessionId(response.sessionId) || string.IsNullOrWhiteSpace(response.sessionToken)))
                    response = null;
                completed(response);
            });
        }

        IEnumerator PostJson(UploadContext owner, string route, string json, Action<bool, string> completed,
            Action<long> reportStatus = null)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            using (var request = new UnityWebRequest(owner.ApiBaseUrl + route, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(body);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + owner.Token);
                request.timeout = 10;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                bool ok = request.result == UnityWebRequest.Result.Success;
                reportStatus?.Invoke(request.responseCode);
                if (!ok)
                    Debug.LogWarning("認知資料暫存於本機，API 尚未同步：" + request.error);
                completed(ok, ok ? request.downloadHandler.text : string.Empty);
            }
        }

        internal readonly struct UploadContext
        {
            public readonly string LocalKey;
            public readonly string PlayerId;
            public readonly string ApiBaseUrl;
            public readonly string Token;

            public UploadContext(IPlayerIdentityProvider identity)
            {
                LocalKey = identity.StableLocalPlayerKey;
                PlayerId = identity.PlayerId;
                ApiBaseUrl = identity.SessionApiBaseUrl;
                Token = identity.AccessToken;
            }

            public bool IsCurrent(IPlayerIdentityProvider identity) =>
                identity.IsReady && LocalKey == identity.StableLocalPlayerKey && PlayerId == identity.PlayerId &&
                ApiBaseUrl == identity.SessionApiBaseUrl && Token == identity.AccessToken;

            public bool Owns(CognitiveAssessmentSession session) =>
                session != null && session.anonymousUserId == LocalKey && session.uploadApiBaseUrl == ApiBaseUrl &&
                (session.uploadOwnerPlayerId == PlayerId ||
                 (string.IsNullOrEmpty(session.uploadOwnerPlayerId) && LocalKey.StartsWith("guest-", StringComparison.Ordinal) &&
                  string.IsNullOrEmpty(session.uploadSessionToken)));
        }

        static string BuildAssessmentJson(CognitiveAssessmentSession session)
        {
            var request = new AssessmentRequest
            {
                sessionId = session.uploadSessionId,
                sessionToken = session.uploadSessionToken,
                gameCode = GameCode(session.gameId),
                clientId = session.sessionId,
                level = session.result?.level ?? 0,
                inputMethod = session.inputMethod,
                taskVersion = session.taskVersion,
                mode = session.scoringVersion == CognitiveProtocolRegistry.ScoringVersion ? "standard" : "legacy",
                startedAtUtc = ToIsoUtc(session.startedAtUnixMs),
                endedAtUtc = ToIsoUtc(session.endedAtUnixMs),
                completionStatus = session.completed ? "completed" : "aborted"
            };

            foreach (var trial in session.trials ?? new List<CognitiveTrialRecord>())
            {
                request.trials.Add(new TrialRequest
                {
                    trialIndex = trial.trialIndex,
                    trialType = ConditionCode(string.IsNullOrEmpty(trial.condition) ? trial.eventKind : trial.condition),
                    eventCode = EventCode(trial.eventKind),
                    outcomeCode = OutcomeCode(trial.outcome),
                    expectedResponse = trial.expectedAnswer,
                    actualResponse = trial.userAnswer,
                    stimulusJson = JsonUtility.ToJson(trial),
                    reactionTimeMs = ClampToInt(trial.reactionTimeMs)
                });
            }

            if (session.result != null)
            {
                string domainCode = DomainCode(session.result.primaryDomain);
                foreach (var metric in session.result.metrics ?? new List<CognitiveMetric>())
                {
                    string metricCode = MetricCode(metric.key);
                    if (string.IsNullOrEmpty(metricCode)) continue;
                    request.metrics.Add(new MetricRequest
                    {
                        metricCode = metricCode,
                        value = metric.value,
                        calculationVersion = session.scoringVersion=="4.0.0" && metric.key.Length==3 &&
                            metric.key.ToUpperInvariant()==metricCode ? "numeric-v2" : session.scoringVersion,
                        domainCode = domainCode,
                        qualityFlag = session.result.eligibleForTrend ? "valid" : "review"
                    });
                }
            }
            return JsonUtility.ToJson(request);
        }

        static string ToIsoUtc(long unixMs)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime.ToString("O");
        }

        static int ClampToInt(long value)
        {
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, value));
        }

        static string DomainCode(CognitiveDomain domain)
        {
            switch (domain)
            {
                case CognitiveDomain.AttentionInhibitoryControl: return "ATT";
                case CognitiveDomain.ProcessingSpeedVisualSearch: return "SPD";
                case CognitiveDomain.ExecutiveFunctionNumericalReasoning: return "EXE";
                case CognitiveDomain.WorkingMemory: return "VWM";
                case CognitiveDomain.VisuospatialAbility: return "VSP";
                case CognitiveDomain.EpisodicMemory: return "EPM";
                case CognitiveDomain.Language: return "LNG";
                case CognitiveDomain.Orientation: return "ORI";
                default: return "UNK";
            }
        }

        static string GameCode(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "stroop_color_match": case "stroop_color": case "stp": return "STP";
                case "number_order": case "trail_making": case "ord": return "ORD";
                case "number_sum": case "sum": return "SUM";
                case "pipe_connection": case "pipe_puzzle": case "pip": return "PIP";
                case "card_memory_battle": case "memory_cards": case "crd": return "CRD";
                case "gopher_reaction": case "body_whack_a_mole": case "gop": return "GOP";
                case "supermarket_shopping": case "supermarket": case "sup": return "SUP";
                case "true_false_life_quiz": case "life_quiz": case "qiz": return "QIZ";
                default: return string.Empty;
            }
        }

        static string ConditionCode(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "match_low_conflict": case "mlc": return "MLC";
                case "mismatch_low_conflict": case "xlc": return "XLC";
                case "match_high_conflict": case "mhc": return "MHC";
                case "mismatch_high_conflict": case "xhc": return "XHC";
                case "positive_only": case "pos": return "POS";
                case "positive_and_negative": case "pan": return "PAN";
                case "target_sum": case "tsm": return "TSM";
                case "response": case "rsp": return "RSP";
                case "round_summary": case "rnd": return "RND";
                case "selection": case "sel": return "SEL";
                default: return "UNK";
            }
        }

        static string EventCode(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "response": case "rsp": return "RSP";
                case "round_summary": case "rnd": return "RND";
                case "selection": case "sel": return "SEL";
                default: return "UNK";
            }
        }

        static string OutcomeCode(TrialOutcome value)
        {
            switch (value)
            {
                case TrialOutcome.Correct: return "COR";
                case TrialOutcome.Incorrect: return "INC";
                case TrialOutcome.Omitted: return "OMI";
                case TrialOutcome.Aborted: return "ABT";
                case TrialOutcome.ValidAction: return "VAL";
                default: return "UNK";
            }
        }

        static string MetricCode(string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "play_points": return "PTS";
                case "play_level": return "LVL";
                case "valid_trial_count": case "vtc": return "VTC";
                case "excluded_trial_rate": case "exr": return "EXR";
                case "completion_rate": case "cpr": return "CPR";
                case "accuracy": case "acc": return "ACC";
                case "omission_rate": case "omr": return "OMR";
                case "median_correct_rt": case "mrt": return "MRT";
                case "rt_mad": case "mad": return "MAD";
                case "robust_rt_variability": case "rtv": return "RTV";
                case "inverse_efficiency": case "ies": return "IES";
                case "task_performance_index": case "tpi": return "TPI";
                case "low_interference_median_rt": case "lrt": return "LRT";
                case "high_interference_median_rt": case "hrt": return "HRT";
                case "stroop_rt_interference": case "sri": return "SRI";
                case "interference_ratio": case "ir": return "IR";
                case "stroop_error_interference": case "sei": return "SEI";
                case "trail_total_completion_time": case "tct": return "TCT";
                case "trail_sequence_error_count": case "sec": return "SEC";
                case "trail_completed_round_count": case "crc": return "CRC";
                case "trail_round_completion_rate": case "rcr": return "RCR";
                case "planning_optimal_solution_rate": case "osr": return "OSR";
                case "planning_median_excess_moves": case "exm": return "EXM";
                case "planning_median_initial_thinking_time": case "pit": return "PIT";
                case "planning_median_execution_time": case "ext": return "EXT";
                case "planning_rule_violation_count": case "rvc": return "RVC";
                case "planning_round_completion_rate": case "pcr": return "PCR";
                case "otp": return "OTP";
                case "oci": return "OCI";
                case "oer": return "OER";
                case "ocm": return "OCM";
                case "ort": return "ORT";
                case "sur": return "SUR";
                case "sor": return "SOR";
                case "sfr": return "SFR";
                case "sft": return "SFT";
                case "sem": return "SEM";
                default: return string.Empty;
            }
        }

        static bool IsShortSessionId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 9 || value[0] != 'S') return false;
            for (int i = 1; i < value.Length; i++)
                if (value[i] < '0' || value[i] > '9') return false;
            return true;
        }

        static bool HasValidReservation(CognitiveAssessmentSession session)
        {
            if (session == null || !IsShortSessionId(session.uploadSessionId) ||
                string.IsNullOrWhiteSpace(session.uploadSessionToken)) return false;
            DateTime expiresAt;
            return DateTime.TryParse(session.uploadSessionExpiresAtUtc, null,
                System.Globalization.DateTimeStyles.RoundtripKind, out expiresAt) &&
                expiresAt.ToUniversalTime() > DateTime.UtcNow.AddMinutes(1);
        }

        [Serializable] sealed class StartAssessmentRequest { public string gameCode; }
        [Serializable] sealed class StartAssessmentResponse
        {
            public string sessionId; public string sessionToken; public string expiresAtUtc;
        }
        [Serializable] sealed class TrialRequest
        {
            public string stimulusJson;
            public int trialIndex; public string trialType;
            public string eventCode; public string outcomeCode;
            public string expectedResponse; public string actualResponse; public int reactionTimeMs;
        }
        [Serializable] sealed class MetricRequest
        {
            public string calculationVersion;
            public string metricCode; public float value; public string domainCode; public string qualityFlag;
        }
        [Serializable] sealed class AssessmentRequest
        {
            public string clientId, inputMethod; public int level;
            public string taskVersion; public string mode;
			public string sessionId; public string sessionToken; public string gameCode;
			public string startedAtUtc; public string endedAtUtc;
            public string completionStatus;
            public List<TrialRequest> trials = new List<TrialRequest>();
            public List<MetricRequest> metrics = new List<MetricRequest>();
        }
        [Serializable] sealed class AssessmentResponse
        {
            public string sessionId; public bool stored; public bool created;
            public int trialCount; public int metricCount; public int rewardCoins; public int walletBalance;
        }
    }
}
