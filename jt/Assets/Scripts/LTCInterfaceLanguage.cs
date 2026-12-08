using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Discovers authored and dynamically created UI in every game scene.</summary>
public sealed class LTCInterfaceLanguage : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        var host = new GameObject("Interface Language");
        DontDestroyOnLoad(host);
        host.AddComponent<LTCInterfaceLanguage>();
    }

    private IEnumerator Start()
    {
        while (true)
        {
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                LTCLocalizedText.BindTree(canvas.transform);
            foreach (var text in FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                var input = text.GetComponentInParent<InputField>(true);
                if (!text.gameObject.scene.IsValid() || !text.enabled ||
                    (input != null && input.textComponent == text) ||
                    text.GetComponent<LTCLegacyLocalizedText>() != null ||
                    !ShouldTranslate(text.transform)) continue;
                text.gameObject.AddComponent<LTCLegacyLocalizedText>();
            }
            yield return new WaitForSecondsRealtime(.25f);
        }
    }

    internal static bool ShouldTranslate(Transform text)
    {
        // Editable names and account identifiers are player data.
        for (Transform current = text; current != null; current = current.parent)
        {
            if (current.name is "目前語言" or "玩家名稱" or "名稱輸入" or
                "輸入文字" or "PlayerName" or "text_PlayerName" or "使用者名稱數值")
                return false;
        }
        return true;
    }
}
