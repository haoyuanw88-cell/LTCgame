#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using LTC.Identity;
using UnityEngine.Scripting;

public sealed partial class googlelogin
{
    // Shared with native Google Sign-In so browsers authenticate against the same token audience.
    const string WebGoogleClientId = "98012268898-pk8l3mvj7reh8h9vsulnd44esjnhcuf0.apps.googleusercontent.com";

    [DllImport("__Internal")]
    static extern void LTCWebShowGoogleButton(string receiver, string clientId, string nonce);

    [DllImport("__Internal")]
    static extern void LTCWebHideGoogleButton(string receiver);

    void ShowWebGoogleButton()
    {
        pendingNonce = CreateRandomUrlSafeValue(32);
        LTCWebShowGoogleButton(gameObject.name, WebGoogleClientId, pendingNonce);
    }

    [Preserve]
    public void ReceiveWebGoogleCredential(string idToken)
    {
        if (loginInProgress || string.IsNullOrEmpty(pendingNonce) || string.IsNullOrWhiteSpace(idToken))
            return;

        string nonce = pendingNonce;
        pendingNonce = null;
        loginInProgress = true;
        switchingGoogleAccount = HasGoogleIdentity;
        SetContinueInteractable(false);
        SetStatus("正在驗證 Google 帳號…");
        PlayerIdentityService.SignInWithGoogle(idToken, nonce, switchingGoogleAccount, OnBackendLoginCompleted);
    }

    [Preserve]
    public void OnWebGoogleUnavailable()
    {
        if (!loginInProgress) SetStatus("Google 登入暫時無法使用，請重新整理後再試");
    }
}
#endif
