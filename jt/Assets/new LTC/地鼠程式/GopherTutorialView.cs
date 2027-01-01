using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One combined teaching panel using the supplied normal/bomb screenshots.</summary>
public static class GopherTutorialView
{
    public static GameObject Create(Transform parent, Action close, Action practice = null)
    {
        var root = new GameObject("Gopher Tutorial", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(parent, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 2000;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1440, 810);
        scaler.matchWidthOrHeight = .5f;

        var shade = Panel(root.transform, "Input Blocker", new Color(0, 0, 0, .72f), 0, 0, 1, 1);
        var area = new GameObject("Safe Area", typeof(RectTransform)).transform;
        area.SetParent(shade, false);
        LTCWarmUi.Place(area, .035f, .035f, .965f, .965f);
        var card = Panel(area, "Teaching Card", LTCWarmUi.Paper, 0, 0, 1, 1);
        LTCWarmUi.Surface(card.GetComponent<Image>(), LTCWarmUi.Paper, true);
        var fit = card.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = 16f / 9f;

        Label(card, "Title", "地鼠遊戲教學", 44, .12f, .85f, .88f, .98f);
        Picture(card, "Normal Example", "GopherTutorialNormal", .045f, .27f, .485f, .84f);
        Picture(card, "Bomb Example", "GopherTutorialBomb", .515f, .27f, .955f, .84f);
        Mark(card, "Green Check", true, new Color(.16f, .58f, .26f), .21f, .13f, .32f, .26f);
        Mark(card, "Red Cross", false, new Color(.82f, .18f, .16f), .68f, .13f, .79f, .26f);
#if UNITY_WEBGL && !UNITY_EDITOR
        Label(card, "Normal Caption", "點擊地鼠", 32, .05f, .035f, .48f, .13f);
#else
        Label(card, "Normal Caption", "抓住地鼠", 32, .05f, .035f, .48f, .13f);
#endif
        Label(card, "Bomb Caption", "避開炸彈", 32, .52f, .035f, .95f, .13f);

        var button = Panel(card, "Close Tutorial", new Color(.88f, .32f, .26f), .02f, .875f, .075f, .975f);
        LTCWarmUi.Surface(button.GetComponent<Image>(), new Color(.88f, .32f, .26f));
        button.gameObject.AddComponent<Button>().onClick.AddListener(() => close());
        Mark(button, "Close Cross", false, Color.white, .23f, .23f, .77f, .77f);
        Label(card, "TitleMode", "60 秒　命中 +10　炸彈 −10", 25, .10f,.855f,.37f,.98f);
        if (practice != null)
        {
            var option = Panel(card, "Practice", new Color(.78f,.88f,.65f),.70f,.87f,.98f,.98f);
            option.gameObject.AddComponent<Button>().onClick.AddListener(() => practice());
            Label(option,"PracticeLabel","練習至 100 分",28,0,0,1,1);
        }
        return root;
    }

    static Transform Panel(Transform parent, string name, Color color, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        go.GetComponent<Image>().color = color;
        return go.transform;
    }

    static void Picture(Transform parent, string name, string resource, float x, float y, float xx, float yy)
    {
        var frame = Panel(parent, name, Color.white, x, y, xx, yy);
        var image = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
        image.transform.SetParent(frame, false);
        var texture = Resources.Load<Texture2D>(resource);
        var raw = image.GetComponent<RawImage>();
        raw.texture = texture;
        raw.raycastTarget = false;
        var fit = image.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = texture != null ? (float)texture.width / texture.height : 1.3f;
    }

    static void Label(Transform parent, string name, string value, float size, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        var text = go.GetComponent<TMP_Text>();
        text.font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic") ?? TMP_Settings.defaultFontAsset;
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = LTCWarmUi.Ink;
        text.raycastTarget = false;
        LTCLocalizedText.Set(text, value);
    }

    static void Mark(Transform parent, string name, bool check, Color color, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(GopherTutorialMark));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        var graphic = go.GetComponent<GopherTutorialMark>();
        graphic.isCheck = check;
        graphic.color = color;
        graphic.raycastTarget = false;
    }
}
