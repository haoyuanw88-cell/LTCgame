using UnityEngine;
using UnityEngine.SceneManagement; // 這是跳轉場景必備的
using UnityEngine.UI;

public class SceneManagerScript : MonoBehaviour
{
    [SerializeField] private Button exitButton;

    private void Awake()
    {
        if (exitButton == null) return;
        LTCQuitConfirmation.Ensure(exitButton);
        LTCPlayerFeedback.AddToTitle(exitButton);
    }

    // 這個方法要給「開始遊戲」按鈕呼叫
    public void StartGame()
    {
        if (LTC.Identity.PlayerIdentityService.Current is LTC.Identity.PlayerIdentityService identity)
            identity.ContinueAsGuest();
        // 確保引號內的名稱跟你在 Build Settings 看到的一模一樣
        SceneManager.LoadScene("GameScene");
    }

    internal static void LoadTitle() => LTC.Mobile.LTCSceneLoader.LoadScene("LoginScene");

    internal static void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
