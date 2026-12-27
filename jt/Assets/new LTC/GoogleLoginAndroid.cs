#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Scripting;

public sealed partial class googlelogin
{
    // Google Cloud web OAuth client for the Android sign-in ID token audience.
    const string AndroidServerClientId = "98012268898-pk8l3mvj7reh8h9vsulnd44esjnhcuf0.apps.googleusercontent.com";
    const string AndroidBridge = "tw.edu.ncut.ltcgame.auth.GoogleSignInBridge";

    AndroidJavaObject androidRequest;
    AndroidLoginCallback androidCallback;

    void StartAndroidLogin()
    {
        try
        {
            switchingGoogleAccount = HasGoogleIdentity;
            pendingNonce = CreateRandomUrlSafeValue(32);
            callbackDeadline = Time.realtimeSinceStartup + CallbackTimeoutSeconds;
            loginInProgress = true;
            SetButtonInteractable(false);
            SetContinueInteractable(false);
            SetStatus("請選擇 Google 帳號…");

            androidCallback = new AndroidLoginCallback(this);
            androidRequest = new AndroidJavaObject("android.os.CancellationSignal");
            using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var bridge = new AndroidJavaClass(AndroidBridge))
                bridge.CallStatic("signIn", activity, AndroidServerClientId, pendingNonce, androidRequest, androidCallback);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Android Google Sign-In could not start: " + exception.GetType().Name);
            FinishWithError("無法開啟 Google 登入，請再試一次");
        }
    }

    void CompleteAndroidLogin(AndroidLoginCallback callback, string idToken, string error)
    {
        lock (mainThreadQueue)
        {
            mainThreadQueue.Enqueue(() =>
            {
                if (!ReferenceEquals(androidCallback, callback)) return;
                androidCallback = null;
                androidRequest.Dispose();
                androidRequest = null;
                if (string.IsNullOrWhiteSpace(idToken))
                {
                    FinishWithError(error);
                    return;
                }

                SignInWithMobileToken(idToken);
            });
        }
    }

    void StopAndroidLogin()
    {
        androidCallback = null;
        if (androidRequest == null) return;
        try { androidRequest.Call("cancel"); }
        catch (AndroidJavaException)
        {
            Debug.LogWarning("Android Google Sign-In cancellation could not reach Credential Manager.");
        }
        finally
        {
            androidRequest.Dispose();
            androidRequest = null;
        }
    }

    sealed class AndroidLoginCallback : AndroidJavaProxy
    {
        readonly googlelogin owner;

        public AndroidLoginCallback(googlelogin owner) : base(AndroidBridge + "$Callback")
        {
            this.owner = owner;
        }

        [Preserve]
        public void onToken(string idToken)
        {
            owner.CompleteAndroidLogin(this, idToken, "Google 沒有傳回登入資料，請再試一次");
        }

        [Preserve]
        public void onError(string reason)
        {
            string message;
            switch (reason)
            {
                case "cancelled":
                    message = "Google 登入已取消";
                    break;
                case "no_credential":
                    message = "找不到可用的 Google 帳號，請先在裝置上新增帳號再試一次";
                    break;
                case "unavailable":
                    message = "目前無法使用 Google 登入，請確認 Google Play 服務可用並再試一次";
                    break;
                default:
                    message = "Google 登入未完成，請確認網路後再試一次";
                    break;
            }
            owner.CompleteAndroidLogin(this, null, message);
        }
    }
}
#endif
