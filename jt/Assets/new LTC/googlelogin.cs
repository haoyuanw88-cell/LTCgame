using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using LTC.Identity;

/// <summary>
/// Google sign-in for desktop and mobile. All flows use the LTC player's
/// backend session before entering the game.
/// </summary>
public sealed partial class googlelogin : MonoBehaviour
{
    const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    const float CallbackTimeoutSeconds = 120f;

    [Header("Google 設定（桌面應用程式 OAuth 用戶端）")]
    public string clientID = "98012268898-26ds8midq2tmtfndj3p11sjaunkl1ub9.apps.googleusercontent.com";
    public string redirectURI = "http://localhost:5000/";

    [Header("UI 連結")]
    public TextMeshProUGUI statusText;
    public Image loginButtonImage;
    public Button continueButton;
    public Sprite loggedInSprite;

    readonly Queue<Action> mainThreadQueue = new Queue<Action>();
    HttpListener listener;
    string pendingState;
    string pendingNonce;
    string codeVerifier;
    string activeRedirectUri;
    bool loginInProgress;
    bool switchingGoogleAccount;
    float callbackDeadline;
    PlayerIdentityService identityService;

    void Start()
    {
        identityService = PlayerIdentityService.Current as PlayerIdentityService;
        if (identityService != null) identityService.IdentityChanged += OnIdentityChanged;
        RefreshAuthenticationUi(identityService);
#if UNITY_WEBGL && !UNITY_EDITOR
        ShowWebGoogleButton();
#endif
    }

    void Update()
    {
        lock (mainThreadQueue)
        {
            while (mainThreadQueue.Count > 0)
                mainThreadQueue.Dequeue()?.Invoke();
        }

        if (listener != null && Time.realtimeSinceStartup >= callbackDeadline)
            FinishWithError("等待 Google 登入逾時，請再試一次");
#if UNITY_ANDROID && !UNITY_EDITOR
        if (androidRequest != null && Time.realtimeSinceStartup >= callbackDeadline)
            FinishWithError("等待 Google 登入逾時，請再試一次");
#elif UNITY_IOS && !UNITY_EDITOR
        if (iosRequestId != 0 && Time.realtimeSinceStartup >= callbackDeadline)
            FinishWithError("等待 Google 登入逾時，請再試一次");
#endif
    }

    public void StartLogin()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!loginInProgress) ShowWebGoogleButton();
#else
        if (loginInProgress)
        {
            SetStatus("Google 登入正在進行中…");
            return;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        StartAndroidLogin();
#elif UNITY_IOS && !UNITY_EDITOR
        StartIosLogin();
#else
        if (!TryValidateSettings(out Uri callbackUri, out string validationError))
        {
            SetStatus(validationError);
            Debug.LogError(validationError);
            return;
        }

        try
        {
            // Once this installation has used Google, pressing the Google button is
            // an explicit account selection even when the previous session expired.
            switchingGoogleAccount = HasGoogleIdentity;
            StopListener();
            pendingState = CreateRandomUrlSafeValue(32);
            pendingNonce = CreateRandomUrlSafeValue(32);
            codeVerifier = CreateRandomUrlSafeValue(48);
            activeRedirectUri = callbackUri.AbsoluteUri;

            listener = new HttpListener();
            listener.Prefixes.Add(callbackUri.AbsoluteUri);
            listener.Start();
            callbackDeadline = Time.realtimeSinceStartup + CallbackTimeoutSeconds;
            listener.BeginGetContext(OnRequestReceived, listener);

            loginInProgress = true;
            SetButtonInteractable(false);
            SetContinueInteractable(false);
            SetStatus("請在瀏覽器選擇 Google 帳號…");
            Application.OpenURL(BuildAuthorizationUrl(callbackUri.AbsoluteUri));
        }
        catch (Exception exception)
        {
            FinishWithError("無法啟動 Google 登入");
            Debug.LogError("Google 登入啟動失敗：" + exception.Message);
        }
#endif
#endif
    }

    string BuildAuthorizationUrl(string callbackUri)
    {
        string challenge;
        using (var sha256 = SHA256.Create())
            challenge = ToBase64Url(sha256.ComputeHash(Encoding.ASCII.GetBytes(codeVerifier)));

        var parameters = new Dictionary<string, string>
        {
            { "client_id", clientID.Trim() },
            { "redirect_uri", callbackUri },
            { "response_type", "code" },
            { "scope", "openid email profile" },
            { "code_challenge", challenge },
            { "code_challenge_method", "S256" },
            { "state", pendingState },
            { "nonce", pendingNonce },
            { "prompt", "select_account" }
        };

        var query = new StringBuilder();
        foreach (var pair in parameters)
        {
            if (query.Length > 0) query.Append('&');
            query.Append(Uri.EscapeDataString(pair.Key));
            query.Append('=');
            query.Append(Uri.EscapeDataString(pair.Value));
        }
        return AuthorizationEndpoint + "?" + query;
    }

    void OnRequestReceived(IAsyncResult asyncResult)
    {
        HttpListener activeListener = asyncResult.AsyncState as HttpListener;
        if (activeListener == null || !activeListener.IsListening) return;

        HttpListenerContext context;
        try { context = activeListener.EndGetContext(asyncResult); }
        catch (ObjectDisposedException) { return; }
        catch (HttpListenerException) { return; }
        catch (Exception exception)
        {
            CompleteCallback(activeListener, () => FinishWithError("登入回呼讀取失敗：" + exception.Message));
            return;
        }

        string returnedState = context.Request.QueryString["state"];
        string code = context.Request.QueryString["code"];
        string oauthError = context.Request.QueryString["error"];

        if (returnedState != pendingState || string.IsNullOrEmpty(returnedState))
        {
            SendHtml(context, "等待登入", "請回到 Google 登入頁完成帳號選擇。");
            TryListenAgain(activeListener);
            return;
        }

        if (!string.IsNullOrEmpty(oauthError))
        {
            SendHtml(context, "登入已取消", "你可以關閉此頁面並回到遊戲重新嘗試。");
            CompleteCallback(activeListener, () => FinishWithError("Google 登入已取消"));
            return;
        }

        if (string.IsNullOrEmpty(code))
        {
            SendHtml(context, "等待登入", "請回到 Google 登入頁完成帳號選擇。");
            TryListenAgain(activeListener);
            return;
        }

        SendHtml(context, "Google 授權完成", "遊戲正在驗證身分，現在可以關閉此頁面並回到遊戲。");
        CompleteCallback(activeListener, () => SignInWithAuthorizationCode(code));
    }

    void SignInWithAuthorizationCode(string authorizationCode)
    {
        SetStatus("正在驗證 Google 帳號…");
        PlayerIdentityService.SignInWithGoogleCode(authorizationCode, codeVerifier,
            activeRedirectUri, pendingNonce, switchingGoogleAccount, OnBackendLoginCompleted);
        ClearTransientSecrets();
    }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    void SignInWithMobileToken(string idToken)
    {
        string nonce = pendingNonce;
        ClearTransientSecrets();
        SetStatus("正在驗證 Google 帳號…");
        PlayerIdentityService.SignInWithGoogle(idToken, nonce, switchingGoogleAccount, OnBackendLoginCompleted);
    }
#endif

    void OnBackendLoginCompleted(bool success, string message)
    {
        loginInProgress = false;
        switchingGoogleAccount = false;
        ClearTransientSecrets();
        if (!success)
        {
            RefreshAuthenticationUi(identityService, false);
            SetStatus(message);
#if UNITY_WEBGL && !UNITY_EDITOR
            ShowWebGoogleButton();
#endif
            return;
        }

        SetButtonInteractable(true);
        SetContinueInteractable(true);
        SetStatus("Google 登入完成，正在進入遊戲…");
        Debug.Log("Google 登入及 LTC 玩家身分驗證成功：" + PlayerIdentityService.Current.PlayerCode);
        if (continueButton != null) continueButton.onClick.Invoke();
    }

    void OnIdentityChanged()
    {
        RefreshAuthenticationUi(identityService);
    }

    bool HasGoogleIdentity => identityService != null &&
                              string.Equals(identityService.AuthProvider, "google", StringComparison.OrdinalIgnoreCase);

    void RefreshAuthenticationUi(PlayerIdentityService service, bool updateStatus = true)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (loginButtonImage != null && loginButtonImage.GetComponent<Button>() != null)
            loginButtonImage.gameObject.SetActive(false);
        bool requiresGoogle = service != null && service.RequiresGoogleSignIn;
        SetContinueInteractable(!loginInProgress && !requiresGoogle);
        if (updateStatus && !loginInProgress)
            SetStatus(requiresGoogle ? "請使用原本的 Google 帳號重新登入" :
                HasGoogleIdentity && service.IsReady ? "Google 已登入" : "可使用 Google 登入或以訪客遊玩");
#else
        bool signedInWithGoogle = service != null && service.IsReady &&
                                  string.Equals(service.AuthProvider, "google", StringComparison.OrdinalIgnoreCase);
        SetButtonInteractable(!loginInProgress);
        SetContinueInteractable(!loginInProgress && signedInWithGoogle);
        if (updateStatus && !loginInProgress) SetStatus(signedInWithGoogle
            ? "Google 登入完成；再按 Google 按鈕可切換帳號"
            : service != null && service.RequiresGoogleSignIn
                ? "請用原 Google 帳號恢復 " + service.ExpectedGooglePlayer
                : "請先使用 Google 帳號登入");
#endif
    }

    bool TryValidateSettings(out Uri callbackUri, out string error)
    {
        callbackUri = null;
        error = null;
        if (string.IsNullOrWhiteSpace(clientID) || !clientID.Trim().EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal))
        {
            error = "Google Client ID 尚未正確設定";
            return false;
        }
        if (!Uri.TryCreate(redirectURI.Trim(), UriKind.Absolute, out callbackUri) ||
            callbackUri.Scheme != Uri.UriSchemeHttp || !callbackUri.IsLoopback ||
            !callbackUri.AbsolutePath.EndsWith("/", StringComparison.Ordinal) ||
            callbackUri.UserInfo.Length != 0 || callbackUri.Query.Length != 0 || callbackUri.Fragment.Length != 0)
        {
            error = "登入回呼網址必須是以 / 結尾的 localhost 網址";
            return false;
        }
        return true;
    }

    void FinishWithError(string message)
    {
        StopListener();
#if UNITY_ANDROID && !UNITY_EDITOR
        StopAndroidLogin();
#elif UNITY_IOS && !UNITY_EDITOR
        StopIosLogin();
#endif
        loginInProgress = false;
        switchingGoogleAccount = false;
        ClearTransientSecrets();
        RefreshAuthenticationUi(identityService, false);
        SetStatus(message);
    }

    void CompleteCallback(HttpListener activeListener, Action action)
    {
        lock (mainThreadQueue)
        {
            mainThreadQueue.Enqueue(() =>
            {
                if (!ReferenceEquals(listener, activeListener)) return;
                StopListener();
                action();
            });
        }
    }

    void TryListenAgain(HttpListener activeListener)
    {
        try
        {
            if (activeListener != null && activeListener.IsListening)
                activeListener.BeginGetContext(OnRequestReceived, activeListener);
        }
        catch { }
    }

    void SendHtml(HttpListenerContext context, string title, string message)
    {
        string html = "<!doctype html><html lang='zh-Hant'><head><meta charset='utf-8'>" +
                      "<meta name='viewport' content='width=device-width,initial-scale=1'>" +
                      "<title>" + WebUtility.HtmlEncode(title) + "</title></head>" +
                      "<body style='font-family:sans-serif;text-align:center;padding:56px;background:#f4f8f5;color:#173b36'>" +
                      "<h1>" + WebUtility.HtmlEncode(title) + "</h1><p>" + WebUtility.HtmlEncode(message) + "</p></body></html>";
        byte[] buffer = Encoding.UTF8.GetBytes(html);
        try
        {
            context.Response.StatusCode = 200;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Close(buffer, true);
        }
        catch (IOException) { }
        catch (HttpListenerException) { }
        catch (ObjectDisposedException) { }
    }

    void SetStatus(string message)
    {
        if (statusText == null) return;
        statusText.gameObject.SetActive(true);
        statusText.text = message;
    }

    void SetButtonInteractable(bool interactable)
    {
        if (loginButtonImage == null) return;
        Button button = loginButtonImage.GetComponent<Button>();
        if (button != null) button.interactable = interactable;
    }

    void SetContinueInteractable(bool interactable)
    {
        if (continueButton != null) continueButton.interactable = interactable;
    }

    static string CreateRandomUrlSafeValue(int byteCount)
    {
        byte[] bytes = new byte[byteCount];
        using (RandomNumberGenerator generator = RandomNumberGenerator.Create())
            generator.GetBytes(bytes);
        return ToBase64Url(bytes);
    }

    static string ToBase64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    void ClearTransientSecrets()
    {
        pendingState = null;
        pendingNonce = null;
        codeVerifier = null;
        activeRedirectUri = null;
    }

    void StopListener()
    {
        if (listener == null) return;
        try { listener.Stop(); listener.Close(); }
        catch { }
        listener = null;
    }

    void OnDestroy()
    {
        if (identityService != null) identityService.IdentityChanged -= OnIdentityChanged;
        identityService = null;
        StopListener();
#if UNITY_ANDROID && !UNITY_EDITOR
        StopAndroidLogin();
#elif UNITY_IOS && !UNITY_EDITOR
        StopIosLogin();
#elif UNITY_WEBGL && !UNITY_EDITOR
        LTCWebHideGoogleButton(gameObject.name);
#endif
        ClearTransientSecrets();
    }

}
