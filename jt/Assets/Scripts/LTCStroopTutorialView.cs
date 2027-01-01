using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Three supplied examples, comparing the top meaning to the bottom ink.</summary>
public static class LTCStroopTutorialView
{
    public static GameObject Create(Transform parent, Action close)
    {
        var root = new GameObject("Stroop Tutorial", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(parent, false);
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        root.GetComponent<Canvas>().sortingOrder = 30000;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1440, 810);
        scaler.matchWidthOrHeight = .5f;
        var shade = Panel(root.transform, "Input Blocker", new Color(0, 0, 0, .8f), 0, 0, 1, 1);
        var area = new GameObject("Safe Area", typeof(RectTransform)).transform;
        area.SetParent(shade, false);
        LTCWarmUi.Place(area, .035f, .035f, .965f, .965f);
        var card = Panel(area, "Teaching Card", LTCWarmUi.Paper, 0, 0, 1, 1);
        LTCWarmUi.Surface(card.GetComponent<Image>(), LTCWarmUi.Paper, true);
        var fit = card.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = 16f / 9f;
        Label(card, "Title", "顏色文字判斷教學", 42, .12f, .89f, .88f, .99f);
        Label(card, "Rule", "上面看「字義」，下面看「字色」", 34, .08f, .80f, .92f, .89f);
        Example(card, 1, "紅 ≠ 藍", false, .035f, .335f);
        Example(card, 2, "藍 ＝ 藍", true, .35f, .65f);
        Example(card, 3, "黑 ≠ 紅", false, .665f, .965f);
        Label(card, "Ignore Distractors", "答對加 10 分，答錯扣 15 分。整局合計，最低 0 分。", 30, .07f, .015f, .93f, .105f);

        var button = Panel(card, "Close Tutorial", new Color(.88f, .32f, .26f), .02f, .89f, .075f, .985f);
        LTCWarmUi.Surface(button.GetComponent<Image>(), new Color(.88f, .32f, .26f));
        button.gameObject.AddComponent<Button>().onClick.AddListener(() => close());
        Mark(button, "Close Cross", false, Color.white, .23f, .23f, .77f, .77f);
        return root;
    }

    static void Example(Transform card, int index, string comparison, bool matches, float left, float right)
    {
        var panel = Panel(card, "Example " + index, new Color(1, .99f, .94f), left, .12f, right, .79f);
        LTCWarmUi.Surface(panel.GetComponent<Image>(), new Color(1, .99f, .94f), true);
        Label(panel, "Example Title", "示範 " + index, 26, .05f, .91f, .95f, .995f);
        var holder = new GameObject("Picture Area", typeof(RectTransform)).transform;
        holder.SetParent(panel, false);
        LTCWarmUi.Place(holder, .10f, .30f, .90f, .91f);
        var picture = new GameObject("Example Picture", typeof(RectTransform), typeof(RawImage));
        picture.transform.SetParent(holder, false);
        var raw = picture.GetComponent<RawImage>();
        var texture = Resources.Load<Texture2D>("StroopTutorial" + index);
        raw.texture = texture;
        // Show the two original hexagons, without the screenshot's HUD/buttons.
        raw.uvRect = new Rect(.40f, .24f, .24f, .55f);
        raw.raycastTarget = false;
        var fit = picture.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = texture != null ? texture.width * .24f / (texture.height * .55f) : .53f;
        Label(panel, "Comparison", comparison, 34, .03f, .17f, .97f, .30f);
        Mark(panel, "Answer Mark", matches,
            matches ? new Color(.15f, .55f, .25f) : new Color(.8f, .18f, .15f),
            .37f, .025f, .63f, .17f);
    }

    static Transform Panel(Transform parent, string name, Color color, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        go.GetComponent<Image>().color = color;
        return go.transform;
    }

    static void Label(Transform parent, string name, string value, float size, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        var text = go.GetComponent<TMP_Text>();
        text.font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic") ?? TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.color = LTCWarmUi.Ink;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        LTCLocalizedText.Set(text, value);
    }

    static void Mark(Transform parent, string name, bool check, Color color, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(GopherTutorialMark));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        var mark = go.GetComponent<GopherTutorialMark>();
        mark.isCheck = check;
        mark.color = color;
        mark.raycastTarget = false;
    }
}
