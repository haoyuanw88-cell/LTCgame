#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using AOT;
using UnityEngine;

public sealed partial class googlelogin
{
    enum IosLoginResult
    {
        Success,
        Cancelled,
        Unavailable,
        Failed
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void IosLoginCallback(int requestId, IosLoginResult result, IntPtr idToken);

    [DllImport("__Internal", CallingConvention = CallingConvention.Cdecl)]
    static extern void LTCGoogleSignInIOS(int requestId, string nonce, IosLoginCallback callback);

    static readonly IosLoginCallback iosCallback = OnIosLoginCompleted;
    static readonly object iosLoginLock = new object();
    static googlelogin iosLoginOwner;
    static int nextIosRequestId;
    int iosRequestId;

    void StartIosLogin()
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

            lock (iosLoginLock)
            {
                iosRequestId = ++nextIosRequestId;
                iosLoginOwner = this;
            }
            LTCGoogleSignInIOS(iosRequestId, pendingNonce, iosCallback);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("iOS Google Sign-In could not start: " + exception.GetType().Name);
            FinishWithError("無法開啟 Google 登入，請再試一次");
        }
    }

    [MonoPInvokeCallback(typeof(IosLoginCallback))]
    static void OnIosLoginCompleted(int requestId, IosLoginResult result, IntPtr idToken)
    {
        googlelogin owner;
        lock (iosLoginLock)
            owner = iosLoginOwner;
        if (ReferenceEquals(owner, null)) return;

        // The string pointer belongs to the SDK callback and is valid only until it returns.
        string token = idToken == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(idToken);
        lock (owner.mainThreadQueue)
            owner.mainThreadQueue.Enqueue(() => owner.CompleteIosLogin(requestId, result, token));
    }

    void CompleteIosLogin(int requestId, IosLoginResult result, string token)
    {
        if (iosRequestId != requestId) return;
        StopIosLogin();
        if (result == IosLoginResult.Success && !string.IsNullOrWhiteSpace(token))
        {
            SignInWithMobileToken(token);
            return;
        }

        FinishWithError(result == IosLoginResult.Cancelled
            ? "Google 登入已取消"
            : result == IosLoginResult.Unavailable
                ? "無法開啟 Google 登入，請再試一次"
                : "Google 登入未完成，請確認網路後再試一次");
    }

    void StopIosLogin()
    {
        lock (iosLoginLock)
        {
            if (ReferenceEquals(iosLoginOwner, this)) iosLoginOwner = null;
            iosRequestId = 0;
        }
    }
}
#endif
