using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class LTCTitleReleaseNotes : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void LTCWebSetReleaseNotesOpen(int open);
#endif

    private Button entry;
    private Button close;
    private ScrollRect scroll;

    internal static void AddToTitle(Button titleExitButton)
    {
        Transform parent = titleExitButton.transform.parent;
        var font = titleExitButton.GetComponentInChildren<TMP_Text>(true)?.font;
        var button = CreateButton(parent, "版本更新紀錄按鈕", "!", font, 36);
        var buttonRect = (RectTransform)button.transform;
        buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(1f, 0f);
        buttonRect.pivot = new Vector2(1f, 0f);
        buttonRect.anchoredPosition = new Vector2(-22f, 20f);
        buttonRect.sizeDelta = new Vector2(58f, 58f);

        var overlay = CreateSurface(parent, "版本更新紀錄", new Color(.14f, .12f, .09f, .70f));
        LTCWarmUi.Place(overlay.transform, 0, 0, 1, 1);
        var panel = overlay.gameObject.AddComponent<LTCTitleReleaseNotes>();
        panel.entry = button;
        panel.Build(font);
        button.onClick.AddListener(panel.Open);
        overlay.gameObject.SetActive(false);
    }

    private void Build(TMP_FontAsset font)
    {
        Image card = CreateSurface(transform, "內容", LTCWarmUi.Paper);
        LTCWarmUi.Place(card.transform, .19f, .11f, .81f, .89f);
        LTCWarmUi.Surface(card, LTCWarmUi.Paper, true);

        var title = CreateLabel(card.transform, "標題", "版本更新紀錄", font, 38, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        LTCWarmUi.Place(title.transform, .07f, .83f, .93f, .97f);

        var viewport = CreateSurface(card.transform, "紀錄捲動區", Color.clear);
        LTCWarmUi.Place(viewport.transform, .08f, .17f, .92f, .82f);
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport.rectTransform;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 36;

        var notes = Resources.Load<TextAsset>("LTCReleaseNotes");
        var content = CreateLabel(viewport.transform, "版本內容", notes != null ? notes.text : "目前沒有版本更新紀錄。",
            font, 26, TextAlignmentOptions.TopLeft);
        RectTransform contentRect = content.rectTransform;
        LTCWarmUi.Place(contentRect, 0, 1, 1, 1);
        contentRect.pivot = new Vector2(.5f, 1f);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = contentRect;

        close = CreateButton(card.transform, "關閉", "關閉", font, 26);
        LTCWarmUi.Place(close.transform, .37f, .045f, .63f, .145f);
        close.navigation = new Navigation { mode = Navigation.Mode.None };
        close.onClick.AddListener(Close);
    }

    private void Open()
    {
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(close.gameObject);
#if UNITY_WEBGL && !UNITY_EDITOR
        LTCWebSetReleaseNotesOpen(1);
#endif
    }

    private void Close()
    {
        gameObject.SetActive(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(entry.gameObject);
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    private void OnDisable() => LTCWebSetReleaseNotesOpen(0);
#endif

    private static Image CreateSurface(Transform parent, string name, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        return image;
    }

    private static Button CreateButton(Transform parent, string name, string text, TMP_FontAsset font, float size)
    {
        Image image = CreateSurface(parent, name, LTCWarmUi.Sage);
        LTCWarmUi.Surface(image, LTCWarmUi.Sage, true);
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var label = CreateLabel(image.transform, "文字", text, font, size, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        LTCWarmUi.Place(label.transform, 0, 0, 1, 1);
        return button;
    }

    private static TMP_Text CreateLabel(Transform parent, string name, string text, TMP_FontAsset font, float size,
        TextAlignmentOptions alignment)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        label.transform.SetParent(parent, false);
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = size;
        label.color = LTCWarmUi.Ink;
        label.alignment = alignment;
        label.raycastTarget = false;
        return label;
    }
}
