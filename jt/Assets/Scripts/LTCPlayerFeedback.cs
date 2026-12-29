using System;
using System.Collections;
using System.Text;
using LTC.Identity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

internal sealed class LTCPlayerFeedback : MonoBehaviour
{
    private const int MessageLimit = 1000;
    private const string DefaultApiBaseUrl = "https://staging-hello-8shi.encr.app";
    private const string Title = "問題回饋";
    private Button entry;
    private Button close;
    private Button submit;
    private TMP_InputField input;
    private TMP_Text status;
    private string lastMessage;
    private string requestId;

    [Serializable]
    private sealed class Submission
    {
        public string requestId;
        public string message;
    }

    internal static void AddToTitle(Button titleExitButton)
    {
        Transform parent = titleExitButton.transform.parent;
        var font = titleExitButton.GetComponentInChildren<TMP_Text>(true)?.font;
        var entry = CreateButton(parent, Title, font, LTCWarmUi.Sage, .065f, .10f, .23f, .18f);
        var overlay = Surface(parent, "問題回饋視窗", new Color(.14f, .12f, .09f, .7f), 0, 0, 1, 1);
        var panel = overlay.gameObject.AddComponent<LTCPlayerFeedback>();
        panel.entry = entry;
        panel.BuildForm(font);
        entry.onClick.AddListener(panel.Open);
        overlay.gameObject.SetActive(false);
    }

    private void BuildForm(TMP_FontAsset font)
    {
        var card = Surface(transform, "內容", LTCWarmUi.Paper, .20f, .13f, .80f, .87f);
        LTCWarmUi.Surface(card.GetComponent<Image>(), LTCWarmUi.Paper, true);
        Label(card, Title, font, 38, .07f, .82f, .93f, .96f, TextAlignmentOptions.Center);
        Label(card, "請描述遇到的問題或建議，請勿填寫個人資料。", font, 24,
            .07f, .70f, .93f, .82f, TextAlignmentOptions.Left);

        var field = Surface(card, "意見輸入", Color.white, .07f, .29f, .93f, .70f);
        var background = field.GetComponent<Image>();
        LTCWarmUi.Surface(background, Color.white, true);
        var viewport = new GameObject("文字範圍", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
        viewport.SetParent(field, false);
        LTCWarmUi.Place(viewport, .025f, .08f, .975f, .92f);
        var placeholder = Label(viewport, "輸入意見（最多 1000 字）", font, 26,
            0, 0, 1, 1, TextAlignmentOptions.TopLeft);
        placeholder.color = new Color(.45f, .39f, .34f);
        var content = Label(viewport, "", font, 26, 0, 0, 1, 1, TextAlignmentOptions.TopLeft);
        input = field.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = background;
        input.textViewport = viewport;
        input.textComponent = content;
        input.placeholder = placeholder;
        input.lineType = TMP_InputField.LineType.MultiLineNewline;
        input.characterLimit = MessageLimit;
        input.onValueChanged.AddListener(value => submit.interactable = !string.IsNullOrWhiteSpace(value));

        status = Label(card, "", font, 24, .07f, .19f, .93f, .29f, TextAlignmentOptions.Center);
        close = CreateButton(card, "關閉", font, LTCWarmUi.Peach, .12f, .05f, .46f, .18f);
        submit = CreateButton(card, "送出意見", font, LTCWarmUi.Sage, .54f, .05f, .88f, .18f);
        close.onClick.AddListener(Close);
        submit.onClick.AddListener(Submit);
        LTCLocalizedText.BindTree(entry.transform);
        LTCLocalizedText.BindTree(transform);
    }

    private void Open()
    {
        transform.SetAsLastSibling();
        LTCLocalizedText.Set(status, "");
        submit.interactable = !string.IsNullOrWhiteSpace(input.text);
        gameObject.SetActive(true);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(close.gameObject);
    }

    private void Close()
    {
        gameObject.SetActive(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(entry.gameObject);
    }

    private void Submit()
    {
        string message = input.text.Trim();
        if (!submit.interactable || message.Length == 0) return;
        if (lastMessage != message)
        {
            lastMessage = message;
            requestId = Guid.NewGuid().ToString("D");
        }
        StartCoroutine(Send(message));
    }

    private IEnumerator Send(string message)
    {
        input.interactable = close.interactable = submit.interactable = false;
        LTCLocalizedText.Set(status, "正在送出意見…");
        string url = PlayerPrefs.GetString(PlayerIdentityService.ApiBaseUrlPlayerPrefsKey, DefaultApiBaseUrl)
            .Trim().TrimEnd('/') + "/api/v1/feedback";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)))
        {
            Finish(false, "無法連線至回饋服務，請稍後再試。");
            yield break;
        }

        var payload = new Submission { requestId = requestId, message = message };
        using var request = new UnityWebRequest(endpoint, UnityWebRequest.kHttpVerbPOST);
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload)));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = 15;
        yield return request.SendWebRequest();
        bool success = request.result == UnityWebRequest.Result.Success;
        Finish(success, success ? "意見已送出，謝謝你的回饋。" : "意見尚未送出，請稍後再試。");
    }

    private void Finish(bool success, string message)
    {
        if (success)
        {
            input.text = "";
            lastMessage = null;
        }
        input.interactable = close.interactable = true;
        submit.interactable = !success;
        LTCLocalizedText.Set(status, message);
    }

    private static RectTransform Surface(Transform parent, string name, Color color, float x, float y, float right, float top)
    {
        var item = new GameObject(name, typeof(RectTransform), typeof(Image));
        item.transform.SetParent(parent, false);
        LTCWarmUi.Place(item.transform, x, y, right, top);
        item.GetComponent<Image>().color = color;
        return (RectTransform)item.transform;
    }

    private static Button CreateButton(Transform parent, string title, TMP_FontAsset font, Color color,
        float x, float y, float right, float top)
    {
        var item = Surface(parent, title, color, x, y, right, top);
        var image = item.GetComponent<Image>();
        LTCWarmUi.Surface(image, color, true);
        var button = item.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Label(item, title, font, 28, .05f, .04f, .95f, .96f, TextAlignmentOptions.Center);
        return button;
    }

    private static TMP_Text Label(Transform parent, string value, TMP_FontAsset font, float size,
        float x, float y, float right, float top, TextAlignmentOptions alignment)
    {
        var item = new GameObject("文字", typeof(RectTransform), typeof(TextMeshProUGUI));
        item.transform.SetParent(parent, false);
        LTCWarmUi.Place(item.transform, x, y, right, top);
        var label = item.GetComponent<TMP_Text>();
        if (font != null) label.font = font;
        label.text = value;
        label.fontSize = size;
        label.color = LTCWarmUi.Ink;
        label.alignment = alignment;
        label.raycastTarget = false;
        return label;
    }
}
