using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class LTCQuitConfirmation : MonoBehaviour
{
    private Button entry;
    private Button cancel;

    internal static GameObject Ensure(Button entry)
    {
        var parent = entry.transform.parent;
        var dialog = parent.Find("退出遊戲確認");
        if (dialog == null)
        {
            dialog = Panel(parent, "退出遊戲確認", new Color(.14f, .12f, .09f, .7f), 0, 0, 1, 1);
            var card = Panel(dialog, "確認卡片", LTCWarmUi.Paper, .19f, .25f, .81f, .75f);
            LTCWarmUi.Surface(card.GetComponent<Image>(), LTCWarmUi.Paper, true);
            var font = entry.GetComponentInChildren<TMP_Text>(true)?.font;
            Label(card, "標題", "確定要退出遊戲嗎？", font, 38, .06f, .40f, .94f, .91f);
            AddButton(card, "取消", font, LTCWarmUi.Sage, .10f, .46f);
            AddButton(card, "確認退出", font, LTCWarmUi.Peach, .54f, .90f);
            dialog.gameObject.SetActive(false);
        }

        if (!dialog.TryGetComponent<LTCQuitConfirmation>(out var confirmation))
        {
            confirmation = dialog.gameObject.AddComponent<LTCQuitConfirmation>();
            confirmation.Bind(entry);
        }
        return dialog.gameObject;
    }

    private void Bind(Button button)
    {
        entry = button;
        cancel = transform.Find("確認卡片/取消").GetComponent<Button>();
        var confirm = transform.Find("確認卡片/確認退出").GetComponent<Button>();
        entry.onClick.AddListener(Open);
        cancel.onClick.AddListener(Close);
        confirm.onClick.AddListener(SceneManagerScript.QuitApplication);
        cancel.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirm };
        confirm.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = cancel };
        LTCLocalizedText.BindTree(entry.transform);
        LTCLocalizedText.BindTree(transform);
    }

    private void Open()
    {
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(cancel.gameObject);
    }

    private void Close()
    {
        gameObject.SetActive(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(entry.gameObject);
    }

    private static Transform Panel(Transform parent, string name, Color color, float x, float y, float right, float top)
    {
        var item = new GameObject(name, typeof(RectTransform), typeof(Image));
        item.transform.SetParent(parent, false);
        LTCWarmUi.Place(item.transform, x, y, right, top);
        item.GetComponent<Image>().color = color;
        return item.transform;
    }

    private static void AddButton(Transform parent, string title, TMP_FontAsset font, Color color, float left, float right)
    {
        var item = Panel(parent, title, color, left, .12f, right, .37f);
        var image = item.GetComponent<Image>();
        LTCWarmUi.Surface(image, color, true);
        item.gameObject.AddComponent<Button>().targetGraphic = image;
        Label(item, "文字", title, font, 28, .04f, .04f, .96f, .96f);
    }

    private static void Label(Transform parent, string name, string value, TMP_FontAsset font, float size,
        float x, float y, float right, float top)
    {
        var item = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        item.transform.SetParent(parent, false);
        LTCWarmUi.Place(item.transform, x, y, right, top);
        var label = item.GetComponent<TMP_Text>();
        if (font != null) label.font = font;
        label.text = value;
        label.fontSize = size;
        label.fontStyle = FontStyles.Bold;
        label.color = LTCWarmUi.Ink;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
    }
}
