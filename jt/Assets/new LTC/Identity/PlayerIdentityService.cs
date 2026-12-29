using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace LTC.Identity
{
    public interface IPlayerIdentityProvider
    {
        bool IsReady { get; }
        string PlayerId { get; }
        string PlayerCode { get; }
        string AccessToken { get; }
        string SessionApiBaseUrl { get; }
        string InstallationUid { get; }
        string StableLocalPlayerKey { get; }
        event Action IdentityChanged;
        void Refresh();
    }

    public sealed class PlayerIdentityService : MonoBehaviour, IPlayerIdentityProvider
    {
        public const string ApiBaseUrlPlayerPrefsKey = "LTC_CognitiveApiBaseUrl";
        const string DefaultApiBaseUrl = "https://staging-hello-8shi.encr.app";
        const int MaximumRetryDelaySeconds = 60;
        const int HeartbeatIntervalSeconds = 60;
        const string GoogleRequiredKey = "LTC_Identity_GoogleRequired";
        const string ExpectedPlayerKey = "LTC_Identity_ExpectedGooglePlayer";
        public bool RequiresGoogleSignIn => PlayerPrefs.GetInt(GoogleRequiredKey, 0) == 1 && !IsReady;
        public string ExpectedGooglePlayer => PlayerPrefs.GetString(ExpectedPlayerKey, string.Empty);
        static PlayerIdentityService instance;
        Coroutine signInRoutine;
        Coroutine heartbeatRoutine;
        Coroutine profileSyncRoutine;
        Coroutine googleSignInRoutine;
        Coroutine signOutRoutine;
        bool connectionWarningLogged;

        public static IPlayerIdentityProvider Current
        {
            get
            {
                if (instance == null)
                {
                    var host = new GameObject("Player Identity Service");
                    DontDestroyOnLoad(host);
                    instance = host.AddComponent<PlayerIdentityService>();
                }
                return instance;
            }
        }

        public bool IsReady { get; private set; }
        public string PlayerId { get; private set; } = string.Empty;
        public string PlayerCode { get; private set; } = string.Empty;
        public string AccessToken { get; private set; } = string.Empty;
        public string SessionApiBaseUrl { get; private set; } = string.Empty;
        public string InstallationUid { get; private set; } = string.Empty;
        public string AuthProvider { get; private set; } = "guest";
        public string StableLocalPlayerKey => IsReady && AuthProvider == "google"
            ? PlayerId
            : "guest-" + InstallationUid;
        public event Action IdentityChanged;

        internal static string ConfiguredApiBaseUrl => PlayerPrefs.GetString(ApiBaseUrlPlayerPrefsKey, DefaultApiBaseUrl).Trim().TrimEnd('/');
        string IdentityDirectory => Path.Combine(Application.persistentDataPath, "Identity");
        string InstallationFilePath => Path.Combine(IdentityDirectory, "installation.id");
        string SessionFilePath => Path.Combine(IdentityDirectory, "player.session.protected");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            LegacyLevelProgressOwner = PlayerPrefs.GetString(ExpectedPlayerKey, string.Empty);
        }

        internal static string LegacyLevelProgressOwner { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize() { _ = Current; }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            InstallationUid = LoadOrCreateInstallationUid();
            RemoveLegacySessionFiles();
            if (!TryRestoreCachedSession()) Refresh();
        }

        void OnDisable()
        {
            StopAllCoroutines();
            signInRoutine = null;
            heartbeatRoutine = null;
            profileSyncRoutine = null;
            googleSignInRoutine = null;
            signOutRoutine = null;
        }

        void OnDestroy()
        {
            StopAllCoroutines();
            heartbeatRoutine = null;
            profileSyncRoutine = null;
            googleSignInRoutine = null;
            if (instance == this) instance = null;
        }


        public void Refresh()
        {
            if (signOutRoutine != null) return;
            if (signInRoutine != null) StopCoroutine(signInRoutine);
            if (heartbeatRoutine != null) StopCoroutine(heartbeatRoutine);
            if (googleSignInRoutine != null) StopCoroutine(googleSignInRoutine);
            IsReady = false;
            PlayerId = string.Empty;
            PlayerCode = string.Empty;
            AccessToken = string.Empty;
            SessionApiBaseUrl = string.Empty;
            heartbeatRoutine = null;
            googleSignInRoutine = null;
            if (PlayerPrefs.GetInt(GoogleRequiredKey, 0) == 1 || AuthProvider == "google")
            {
                AuthProvider = "google";
                signInRoutine = null;
                IdentityChanged?.Invoke();
                Debug.LogWarning("請重新使用原本的 Google 帳號登入；不會自動切換成訪客。");
                return;
            }
            signInRoutine = StartCoroutine(SignInWithRetry());
        }

        public void SignOut(Action<bool> completed)
        {
            if (signOutRoutine != null || googleSignInRoutine != null)
            {
                completed?.Invoke(false);
                return;
            }
            if (!IsReady)
            {
                if (signInRoutine != null) StopCoroutine(signInRoutine);
                signInRoutine = null;
                completed?.Invoke(DeleteCachedSession());
                return;
            }
            signOutRoutine = StartCoroutine(SignOutRoutine(AccessToken, SessionApiBaseUrl, completed));
        }

        public void ContinueAsGuest()
        {
            if (!IsReady && !RequiresGoogleSignIn && signInRoutine == null && googleSignInRoutine == null)
                Refresh();
        }

        IEnumerator SignOutRoutine(string token, string baseUrl, Action<bool> completed)
        {
            bool revoked = false;
            yield return RevokeSession(token, baseUrl, success => revoked = success);
            signOutRoutine = null;
            if (!revoked)
            {
                completed?.Invoke(false);
                yield break;
            }
            if (heartbeatRoutine != null) StopCoroutine(heartbeatRoutine);
            if (profileSyncRoutine != null) StopCoroutine(profileSyncRoutine);
            heartbeatRoutine = null;
            profileSyncRoutine = null;
            IsReady = false;
            PlayerId = string.Empty;
            PlayerCode = string.Empty;
            AccessToken = string.Empty;
            SessionApiBaseUrl = string.Empty;
            bool removed = DeleteCachedSession();
            IdentityChanged?.Invoke();
            completed?.Invoke(removed);
        }

        static IEnumerator RevokeSession(string token, string baseUrl, Action<bool> completed)
        {
            using (var request = new UnityWebRequest(baseUrl + "/api/v2/auth/logout", UnityWebRequest.kHttpVerbPOST))
            {
                request.SetRequestHeader("Authorization", "Bearer " + token);
                request.timeout = 10;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success && request.responseCode != 401)
                {
                    completed(false);
                    yield break;
                }
            }

            // Older deployments report successful logout without invalidating the token.
            using (var verification = UnityWebRequest.Get(baseUrl + "/api/v2/auth/me"))
            {
                verification.SetRequestHeader("Authorization", "Bearer " + token);
                verification.timeout = 10;
                verification.redirectLimit = 0;
                yield return verification.SendWebRequest();
                completed(verification.responseCode == 401);
            }
        }

        // This is only a recovery hint, never authentication. The server verifies
        // Google ownership before issuing a token, and does not merge guest data.
        public static void RequireExistingGoogleAccount(string expectedPlayerId)
        {
            if (!IsValidPlayerId(expectedPlayerId)) throw new ArgumentException("Invalid player ID");
            PlayerPrefs.SetInt(GoogleRequiredKey, 1);
            PlayerPrefs.SetString(ExpectedPlayerKey, expectedPlayerId);
            PlayerPrefs.Save();
            if (instance != null && Application.isPlaying) instance.Refresh();
        }

        public static void SignInWithGoogle(string idToken, string nonce, Action<bool, string> completed)
        {
            SignInWithGoogle(idToken, nonce, false, completed);
        }

        public static void SignInWithGoogle(string idToken, string nonce, bool switchAccount,
            Action<bool, string> completed)
        {
            BeginGoogleSignIn(new GoogleSignInRequest { idToken = idToken, nonce = nonce },
                "/api/v2/auth/google", switchAccount, completed);
        }

        public static void SignInWithGoogleCode(string authorizationCode, string codeVerifier,
            string redirectUri, string nonce, bool switchAccount, Action<bool, string> completed)
        {
            BeginGoogleSignIn(new GoogleSignInRequest
            {
                authorizationCode = authorizationCode,
                codeVerifier = codeVerifier,
                redirectUri = redirectUri,
                nonce = nonce
            }, "/api/v2/auth/google/desktop", switchAccount, completed);
        }

        static void BeginGoogleSignIn(GoogleSignInRequest payload, string path, bool switchAccount,
            Action<bool, string> completed)
        {
            if (string.IsNullOrWhiteSpace(payload.nonce) ||
                (string.IsNullOrWhiteSpace(payload.idToken) && string.IsNullOrWhiteSpace(payload.authorizationCode)))
            {
                completed?.Invoke(false, "Google 登入憑證不完整");
                return;
            }
            var service = Current as PlayerIdentityService;
            if (service == null)
            {
                completed?.Invoke(false, "玩家身分服務尚未啟動");
                return;
            }
            if (!Uri.TryCreate(ConfiguredApiBaseUrl, UriKind.Absolute, out Uri apiUri) ||
                (apiUri.Scheme != Uri.UriSchemeHttps && (apiUri.Scheme != Uri.UriSchemeHttp || !apiUri.IsLoopback)))
            {
                completed?.Invoke(false, "Google 登入服務需要安全連線");
                return;
            }
            if (service.googleSignInRoutine != null || service.signOutRoutine != null)
            {
                completed?.Invoke(false, "Google 登入正在處理中");
                return;
            }
            if (service.signInRoutine != null) { service.StopCoroutine(service.signInRoutine); service.signInRoutine = null; }
            service.googleSignInRoutine = service.StartCoroutine(
                service.GoogleSignInRoutine(payload, path, switchAccount, completed));
        }

        public static void SyncCurrentProfile()
        {
            var service = Current as PlayerIdentityService;
            if (service == null || !service.IsReady) return;
            if (service.profileSyncRoutine != null) service.StopCoroutine(service.profileSyncRoutine);
            service.profileSyncRoutine = service.StartCoroutine(service.SyncProfileRoutine());
        }

        IEnumerator SignInWithRetry()
        {
            int delaySeconds = 2;
            while (isActiveAndEnabled && !IsReady)
            {
                var payload = new GuestSignInRequest
                {
                    installationUid = InstallationUid,
                    displayName = ResolveDisplayName()
                };
                byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));

                string baseUrl = ConfiguredApiBaseUrl;
                using (var request = new UnityWebRequest(baseUrl + "/api/v2/auth/guest", UnityWebRequest.kHttpVerbPOST))
                {
                    request.uploadHandler = new UploadHandlerRaw(body);
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.timeout = 10;
                    request.redirectLimit = 0;
                    yield return request.SendWebRequest();

                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        PlayerSessionResponse response = null;
                        try { response = JsonUtility.FromJson<PlayerSessionResponse>(request.downloadHandler.text); }
                        catch (Exception exception) { Debug.LogWarning("玩家身分服務回應格式無法解析：" + exception.Message); }

                        if (response != null && IsValidPlayerId(response.playerId) &&
                            !string.IsNullOrWhiteSpace(response.playerCode) &&
                            !string.IsNullOrWhiteSpace(response.accessToken))
                        {
                            ApplySession(response, "guest", baseUrl, true);
                            break;
                        }
                        if (response != null) Debug.LogWarning("玩家身分服務回傳了不完整的登入資料。");
                    }
                    else if (!connectionWarningLogged)
                    {
                        connectionWarningLogged = true;
                        Debug.LogWarning($"玩家身分服務暫時無法連線，資料仍會保存在本機：{request.responseCode} {request.error}");
                    }
                }

                if (!IsReady && isActiveAndEnabled)
                {
                    yield return new WaitForSecondsRealtime(delaySeconds);
                    delaySeconds = Mathf.Min(delaySeconds * 2, MaximumRetryDelaySeconds);
                }
            }
            signInRoutine = null;
        }

        IEnumerator GoogleSignInRoutine(GoogleSignInRequest payload, string path, bool switchAccount,
            Action<bool, string> completed)
        {
            // Switching is an explicit new Google identity. Never merge the
            // previous player's installation or enforce their recovery ID.
            string baseUrl = ConfiguredApiBaseUrl;
            bool canLinkGuest = !switchAccount && string.IsNullOrEmpty(ExpectedGooglePlayer) &&
                AuthProvider == "guest" && (!IsReady || SessionApiBaseUrl == baseUrl) &&
                !string.IsNullOrWhiteSpace(InstallationUid);
            payload.installationUid = canLinkGuest ? InstallationUid : string.Empty;
            payload.guestSessionToken = canLinkGuest && IsReady && AccessToken.Length == 43 ? AccessToken : string.Empty;
            payload.expectedPlayerId = switchAccount ? string.Empty : ExpectedGooglePlayer;
            payload.displayName = switchAccount ? string.Empty : ResolveDisplayName();
            if (!string.IsNullOrEmpty(payload.installationUid) && string.IsNullOrEmpty(payload.guestSessionToken))
            {
                // 先確認目前安裝的訪客工作階段，後端才會移轉原本的玩家資料。
                var guestPayload = new GuestSignInRequest { installationUid = InstallationUid, displayName = payload.displayName };
                using (var guestRequest = new UnityWebRequest(baseUrl + "/api/v2/auth/guest", UnityWebRequest.kHttpVerbPOST))
                {
                    guestRequest.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(guestPayload)));
                    guestRequest.downloadHandler = new DownloadHandlerBuffer();
                    guestRequest.SetRequestHeader("Content-Type", "application/json");
                    guestRequest.timeout = 10;
                    guestRequest.redirectLimit = 0;
                    yield return guestRequest.SendWebRequest();
                    if (guestRequest.result == UnityWebRequest.Result.Success)
                    {
                        try
                        {
                            var guest = JsonUtility.FromJson<PlayerSessionResponse>(guestRequest.downloadHandler.text);
                            if (IsCompleteSession(guest)) payload.guestSessionToken = guest.accessToken;
                        }
                        catch (ArgumentException) { }
                    }
                }
                if (string.IsNullOrEmpty(payload.guestSessionToken))
                {
                    googleSignInRoutine = null;
                    completed?.Invoke(false, "無法驗證原訪客資料，請確認連線後重新登入。");
                    yield break;
                }
            }
            byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
            using (var request = new UnityWebRequest(baseUrl + path, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(body);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = 25;
                request.redirectLimit = 0;
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    PlayerSessionResponse response = null;
                    try { response = JsonUtility.FromJson<PlayerSessionResponse>(request.downloadHandler.text); }
                    catch (Exception exception) { Debug.LogWarning("Google 登入回應格式無法解析：" + exception.Message); }

                    if (IsCompleteSession(response))
                    {
                        if (!switchAccount && !string.IsNullOrEmpty(ExpectedGooglePlayer) &&
                            response.playerId != ExpectedGooglePlayer)
                        {
                            googleSignInRoutine = null;
                            completed?.Invoke(false, "登入帳號與原玩家不符，請選擇原本的 Google 帳號。");
                            yield break;
                        }
                        if (signInRoutine != null)
                        {
                            StopCoroutine(signInRoutine);
                            signInRoutine = null;
                        }
                        if (IsReady && AccessToken != response.accessToken)
                        {
                            bool revoked = false;
                            yield return RevokeSession(AccessToken, SessionApiBaseUrl, success => revoked = success);
                            if (!revoked)
                            {
                                googleSignInRoutine = null;
                                completed?.Invoke(false, "無法確認前一個帳號已登出，請稍後重試。");
                                yield break;
                            }
                        }
                        ApplySession(response, "google", baseUrl, true);
                        googleSignInRoutine = null;
                        completed?.Invoke(true, string.IsNullOrWhiteSpace(response.displayName)
                            ? "Google 登入成功"
                            : response.displayName + "，歡迎回來");
                        yield break;
                    }
                }

                string message = "暫時無法連接登入服務";
                BackendLoginError error = null;
                try { error = JsonUtility.FromJson<BackendLoginError>(request.downloadHandler.text); } catch (Exception) { }
                if (error != null && error.message != null && error.message.Contains("already belongs to another player"))
                    message = "此 Google 帳號已綁定其他玩家，恢復已停止；資料未合併。";
                else if (error != null && error.message != null && error.message.Contains("not authorized for this legacy recovery"))
                    message = "帳號不符合恢復條件或授權已到期，請聯絡管理員。";
                else if (request.responseCode == 401)
                    message = "Google 身分驗證未通過，請重新登入。";
                Debug.LogWarning($"Google 登入未完成：{request.responseCode} {request.error}");
                googleSignInRoutine = null;
                completed?.Invoke(false, message);
            }
        }

        IEnumerator HeartbeatLoop()
        {
            string route = "/api/v1/presence/heartbeat";
            while (isActiveAndEnabled && IsReady)
            {
                bool presence = route == "/api/v1/presence/heartbeat";
                using (var request = new UnityWebRequest(SessionApiBaseUrl + route,
                    presence ? UnityWebRequest.kHttpVerbPOST : UnityWebRequest.kHttpVerbGET))
                {
                    string requestToken = AccessToken;
                    if (presence) request.uploadHandler = new UploadHandlerRaw(Array.Empty<byte>());
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.SetRequestHeader("Authorization", "Bearer " + requestToken);
                    request.timeout = 10;
                    request.redirectLimit = 0;
                    yield return request.SendWebRequest();
                    // A response from the previous account must not expire the
                    // newly selected account's session.
                    if (requestToken != AccessToken) yield break;
                    if (signOutRoutine != null)
                    {
                        yield return new WaitForSecondsRealtime(HeartbeatIntervalSeconds);
                        continue;
                    }
                    if (presence && request.responseCode == 404)
                    {
                        route = "/api/v2/auth/me";
                        continue;
                    }
                    if (request.responseCode == 401)
                    {
                        string expiredProvider = AuthProvider;
                        if (expiredProvider == "google") RememberGoogleIdentity(PlayerId);
                        IsReady = false;
                        PlayerId = string.Empty;
                        PlayerCode = string.Empty;
                        AccessToken = string.Empty;
                        SessionApiBaseUrl = string.Empty;
                        DeleteCachedSession();
                        heartbeatRoutine = null;
                        IdentityChanged?.Invoke();
                        if (expiredProvider == "guest")
                        {
                            if (signInRoutine != null) StopCoroutine(signInRoutine);
                            signInRoutine = StartCoroutine(SignInWithRetry());
                        }
                        else
                        {
                            Debug.LogWarning("Google 登入已過期，請在登入頁重新登入。");
                        }
                        yield break;
                    }
                }
                yield return new WaitForSecondsRealtime(HeartbeatIntervalSeconds);
            }
            heartbeatRoutine = null;
        }

        IEnumerator SyncProfileRoutine()
        {
            var payload = new ProfileUpdateRequest
            {
                displayName = ResolveDisplayName(),
                birthDate = PlayerPrefs.GetString("LTC_ProfileBirthDate", string.Empty),
                sexCode = PlayerPrefs.GetString("LTC_ProfileGender", string.Empty),
                educationYears = EducationYears(PlayerPrefs.GetString("LTC_ProfileEducation", string.Empty))
            };
            if (string.IsNullOrWhiteSpace(payload.birthDate) || string.IsNullOrWhiteSpace(payload.sexCode))
            {
                profileSyncRoutine = null;
                yield break;
            }

            byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
            using (var request = new UnityWebRequest(SessionApiBaseUrl + "/api/v1/profile", UnityWebRequest.kHttpVerbPUT))
            {
                request.uploadHandler = new UploadHandlerRaw(body);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + AccessToken);
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                    Debug.LogWarning("玩家基本資料尚未同步至後端：" + request.error);
            }
            profileSyncRoutine = null;
        }

        static bool HasCompletedProfile()
        {
            return !string.IsNullOrWhiteSpace(PlayerPrefs.GetString("LTC_ProfileBirthDate", string.Empty)) &&
                   !string.IsNullOrWhiteSpace(PlayerPrefs.GetString("LTC_ProfileGender", string.Empty));
        }

        static int EducationYears(string code)
        {
            switch (code)
            {
                case "primary": return 6;
                case "junior_high": return 9;
                case "senior_high": return 12;
                case "college": return 16;
                case "graduate": return 18;
                default: return 0;
            }
        }

        void ApplySession(PlayerSessionResponse response, string provider, string baseUrl, bool persist)
        {
            string previousGooglePlayerId = string.Equals(AuthProvider, "google", StringComparison.OrdinalIgnoreCase)
                ? (IsValidPlayerId(PlayerId) ? PlayerId : ExpectedGooglePlayer)
                : string.Empty;
            if (provider == "google" && IsValidPlayerId(previousGooglePlayerId) &&
                previousGooglePlayerId != response.playerId)
                SwitchLocalProfile(previousGooglePlayerId, response.playerId);
            if (provider == "google") RememberGoogleIdentity(response.playerId);
            PlayerId = response.playerId;
            PlayerCode = response.playerCode;
            AccessToken = response.accessToken;
            SessionApiBaseUrl = baseUrl;
            AuthProvider = provider;
            IsReady = true;
            connectionWarningLogged = false;
            if (!string.IsNullOrWhiteSpace(response.displayName))
                PlayerPrefs.SetString("SavedPlayerName", response.displayName.Trim());
            if (persist) SaveCachedSession(response, provider, baseUrl);
            if (heartbeatRoutine != null) StopCoroutine(heartbeatRoutine);
            heartbeatRoutine = StartCoroutine(HeartbeatLoop());
            // A restored account must not be overwritten with another session's
            // local profile. Profile writes are triggered explicitly by the UI.
            IdentityChanged?.Invoke();
        }

        static void SwitchLocalProfile(string previousPlayerId, string nextPlayerId)
        {
            const string prefix = "LTC_LocalProfile_";
            string[] fields = { "SavedPlayerName", "AccountName", "LTC_ProfileBirthDate",
                "LTC_ProfileGender", "LTC_ProfileEducation", "LTC_OnboardingCompleted_v1" };
            foreach (string field in fields)
            {
                string savedValue = field == "LTC_OnboardingCompleted_v1"
                    ? PlayerPrefs.GetInt(field, 0).ToString()
                    : PlayerPrefs.GetString(field, string.Empty);
                PlayerPrefs.SetString(prefix + previousPlayerId + "_" + field, savedValue);
                string nextValue = PlayerPrefs.GetString(prefix + nextPlayerId + "_" + field, string.Empty);
                if (field == "LTC_OnboardingCompleted_v1")
                    PlayerPrefs.SetInt(field, nextValue == "1" ? 1 : 0);
                else if (string.IsNullOrEmpty(nextValue))
                    PlayerPrefs.DeleteKey(field);
                else
                    PlayerPrefs.SetString(field, nextValue);
            }
            PlayerPrefs.Save();
        }

        bool TryRestoreCachedSession()
        {
            try
            {
                if (!WindowsProtectedFile.IsSupported || !File.Exists(SessionFilePath)) return false;
                var cached = JsonUtility.FromJson<CachedSession>(WindowsProtectedFile.ReadText(SessionFilePath, false));
                if (cached != null && cached.authProvider == "google" && string.IsNullOrEmpty(ExpectedGooglePlayer)) RememberGoogleIdentity(cached.playerId);
                if (PlayerPrefs.GetInt(GoogleRequiredKey, 0) == 1 &&
                    (cached == null || cached.authProvider != "google" ||
                    (!string.IsNullOrEmpty(ExpectedGooglePlayer) && cached.playerId != ExpectedGooglePlayer))) return false;
                // Sessions cached before the P000000 migration may not contain a
                // textual playerId, but playerCode already carries the same key.
                if (cached != null && !IsValidPlayerId(cached.playerId) && IsValidPlayerId(cached.playerCode))
                    cached.playerId = cached.playerCode;
                if (cached == null || !IsValidPlayerId(cached.playerId) ||
                    string.IsNullOrWhiteSpace(cached.playerCode) ||
                    string.IsNullOrWhiteSpace(cached.accessToken) ||
                    !string.Equals(cached.apiBaseUrl, ConfiguredApiBaseUrl, StringComparison.Ordinal) ||
                    !DateTime.TryParse(cached.expiresAtUtc, null,
                        System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime expiresAt) ||
                    expiresAt <= DateTime.UtcNow.AddMinutes(1))
                {
                    DeleteCachedSession();
                    return false;
                }

                ApplySession(new PlayerSessionResponse
                {
                    playerId = cached.playerId,
                    playerCode = cached.playerCode,
                    displayName = cached.displayName,
                    accessToken = cached.accessToken,
                    expiresAtUtc = cached.expiresAtUtc,
                    isNewPlayer = false
                }, cached.authProvider == "google" ? "google" : "guest", cached.apiBaseUrl, false);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("本機登入狀態無法讀取，將重新登入：" + exception.Message);
                DeleteCachedSession();
                return false;
            }
        }

        void SaveCachedSession(PlayerSessionResponse response, string provider, string baseUrl)
        {
            if (!WindowsProtectedFile.IsSupported) return;
            try
            {
                Directory.CreateDirectory(IdentityDirectory);
                var cached = new CachedSession
                {
                    playerId = response.playerId,
                    playerCode = response.playerCode,
                    displayName = response.displayName,
                    accessToken = response.accessToken,
                    expiresAtUtc = response.expiresAtUtc,
                    authProvider = provider,
                    apiBaseUrl = baseUrl
                };
                WindowsProtectedFile.WriteText(SessionFilePath, JsonUtility.ToJson(cached));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("登入成功，但無法保存本機登入狀態：" + exception.Message);
            }
        }

        bool DeleteCachedSession()
        {
            bool removed = RemoveLocalFile(SessionFilePath);
            removed = RemoveLocalFile(SessionFilePath + ".tmp") && removed;
            return RemoveLegacySessionFiles() && removed;
        }

        bool RemoveLegacySessionFiles()
        {
            string legacyPath = Path.Combine(IdentityDirectory, "player.session.json");
            bool removed = RemoveLocalFile(legacyPath);
            removed = RemoveLocalFile(legacyPath + ".previous") && removed;
            return RemoveLocalFile(legacyPath + ".tmp") && removed;
        }

        static bool RemoveLocalFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); return true; }
            catch (Exception exception)
            {
                Debug.LogWarning("無法清除本機登入狀態：" + exception.Message);
                return false;
            }
        }

        static void RememberGoogleIdentity(string playerId)
        {
            PlayerPrefs.SetInt(GoogleRequiredKey, 1);
            if (IsValidPlayerId(playerId)) PlayerPrefs.SetString(ExpectedPlayerKey, playerId);
            PlayerPrefs.Save();
        }

        static bool IsCompleteSession(PlayerSessionResponse response)
        {
            return response != null && IsValidPlayerId(response.playerId) &&
                   !string.IsNullOrWhiteSpace(response.playerCode) &&
                   !string.IsNullOrWhiteSpace(response.accessToken) &&
                   !string.IsNullOrWhiteSpace(response.expiresAtUtc);
        }

        static bool IsValidPlayerId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 7 || value[0] != 'P') return false;
            for (int index = 1; index < value.Length; index++)
                if (value[index] < '0' || value[index] > '9') return false;
            return value != "P000000";
        }

        string LoadOrCreateInstallationUid()
        {
            Directory.CreateDirectory(IdentityDirectory);
            if (File.Exists(InstallationFilePath))
            {
                try
                {
                    string existing = WindowsProtectedFile.ReadText(InstallationFilePath, true).Trim();
                    if (IsValidInstallationUid(existing)) return existing;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("無法解鎖本機安裝憑證：" + exception.GetType().Name);
                    return string.Empty;
                }
            }

            string created = CreateRandomInstallationUid();
            WindowsProtectedFile.WriteText(InstallationFilePath, created);
            return created;
        }

        static string CreateRandomInstallationUid()
        {
            byte[] random = new byte[24];
            using (var generator = RandomNumberGenerator.Create()) generator.GetBytes(random);
            return Convert.ToBase64String(random).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static bool IsValidInstallationUid(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < 16 || value.Length > 64) return false;
            foreach (char character in value)
                if (!(char.IsLetterOrDigit(character) || character == '-' || character == '_')) return false;
            return true;
        }

        static string ResolveDisplayName()
        {
            string value = PlayerPrefs.GetString("SavedPlayerName", PlayerPrefs.GetString("AccountName", string.Empty));
            value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            return value != null && value.Length > 40 ? value.Substring(0, 40) : value;
        }

        [Serializable]
        sealed class GuestSignInRequest
        {
            public string installationUid;
            public string displayName;
        }

        [Serializable]
        sealed class BackendLoginError { public string code; public string message; }

        [Serializable]
        sealed class GoogleSignInRequest
        {
            public string guestSessionToken;
            public string expectedPlayerId;
            public string idToken;
            public string authorizationCode;
            public string codeVerifier;
            public string redirectUri;
            public string nonce;
            public string installationUid;
            public string displayName;
        }

        [Serializable]
        sealed class ProfileUpdateRequest
        {
            public string displayName;
            public string birthDate;
            public string sexCode;
            public int educationYears;
        }

        [Serializable]
        sealed class PlayerSessionResponse
        {
            public string playerId;
            public string playerCode;
            public string displayName;
            public string accessToken;
            public string expiresAtUtc;
            public bool isNewPlayer;
        }

        [Serializable]
        sealed class CachedSession
        {
            public string playerId;
            public string playerCode;
            public string displayName;
            public string accessToken;
            public string expiresAtUtc;
            public string authProvider;
            public string apiBaseUrl;
        }
    }
}
