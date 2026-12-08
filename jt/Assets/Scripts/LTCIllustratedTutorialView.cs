using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Warm-paper chrome around existing tutorial artwork and unchanged captions.</summary>
public sealed class LTCIllustratedTutorialView : MonoBehaviour
{
    public SpriteRenderer[] Sources { get; private set; }
    public TMP_Text Caption { get; private set; }
    public Button CloseButton { get; private set; }
    public Button NextButton { get; private set; }
    public Button PreviousButton { get; private set; }
    private GameObject[] pages;
    private GameObject[] translations;
    private string[] captions;
    private Func<string> readCaption;
    private TMP_Text pageNumber;

    public static LTCIllustratedTutorialView Create(Transform originalRoot, string title,
        SpriteRenderer[] sources, Rect[] crops, string[] captions, Func<string> readCaption,
        Action close, Action next = null, Action previous = null)
    {
        // The source objects still drive visibility/page state. Only their old rendering/input is hidden.
        foreach (var sprite in originalRoot.GetComponentsInChildren<SpriteRenderer>(true)) sprite.enabled = false;
        foreach (var canvas in originalRoot.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
        foreach (var text in originalRoot.GetComponentsInChildren<TMP_Text>(true)) text.enabled = false;
        foreach (var collider in originalRoot.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var collider in originalRoot.GetComponentsInChildren<Collider2D>(true)) collider.enabled = false;

        var root = new GameObject("Illustrated Tutorial", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(LTCIllustratedTutorialView));
        root.transform.SetParent(originalRoot, false);
        var view = root.GetComponent<LTCIllustratedTutorialView>();
        view.Sources = sources;
        view.captions = captions;
        view.readCaption = readCaption;
        var overlay = root.GetComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 32767;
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
        Label(card, "Title", title, 42, .12f, .88f, .88f, .99f);
        bool separateCaption = readCaption != null || captions != null;
        bool multiplePages = sources.Length > 1;
        var pictureArea = new GameObject("Picture Area", typeof(RectTransform)).transform;
        pictureArea.SetParent(card, false);
        LTCWarmUi.Place(pictureArea, .035f, separateCaption ? .31f : .035f, .965f, .865f);
        view.pages = new GameObject[sources.Length];
        view.translations = new GameObject[sources.Length];
        for (int i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            var page = new GameObject("Original Page " + (i + 1), typeof(RectTransform), typeof(RawImage));
            page.transform.SetParent(pictureArea, false);
            view.pages[i] = page;
            if (source == null || source.sprite == null) continue;
            source.enabled = false;
            var crop = crops != null ? crops[i] : new Rect(0, 0, 1, 1);
            var sprite = source.sprite;
            var rect = sprite.rect;
            var image = page.GetComponent<RawImage>();
            image.texture = sprite.texture;
            image.uvRect = new Rect((rect.x + crop.x * rect.width) / sprite.texture.width,
                (rect.y + crop.y * rect.height) / sprite.texture.height,
                rect.width * crop.width / sprite.texture.width, rect.height * crop.height / sprite.texture.height);
            image.raycastTarget = false;
            var pageFit = page.AddComponent<AspectRatioFitter>();
            pageFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            pageFit.aspectRatio = rect.width * crop.width / (rect.height * crop.height);
            view.translations[i] = CopyTranslations(source, page.transform, crop);
        }
        view.Caption = Label(card, "Original Caption", "", 38, .08f, .145f, .92f, .30f);
        view.Caption.gameObject.SetActive(separateCaption);
        view.CloseButton = Button(card, "Close Tutorial", "", new Color(.88f, .32f, .26f), .02f, .89f, .075f, .985f, close);
        var mark = new GameObject("Close Cross", typeof(RectTransform), typeof(CanvasRenderer), typeof(GopherTutorialMark));
        mark.transform.SetParent(view.CloseButton.transform, false);
        LTCWarmUi.Place(mark.transform, .23f, .23f, .77f, .77f);
        mark.GetComponent<GopherTutorialMark>().color = Color.white;
        mark.GetComponent<GopherTutorialMark>().raycastTarget = false;
        if (multiplePages)
        {
            view.PreviousButton = Button(card, "Previous Page", "←", LTCWarmUi.Sage, .32f, .025f, .43f, .12f, previous);
            view.NextButton = Button(card, "Next Page", "→", LTCWarmUi.Sage, .57f, .025f, .68f, .12f, next);
            view.pageNumber = Label(card, "Page Number", "", 28, .44f, .025f, .56f, .12f);
        }
        view.Refresh();
        return view;
    }

    void LateUpdate() => Refresh();

    public void Refresh()
    {
        if (Sources == null) return;
        int current = 0;
        for (int i = 0; i < Sources.Length; i++)
        {
            bool visible = Sources[i] != null && Sources[i].gameObject.activeSelf;
            pages[i].SetActive(visible);
            if (visible) current = i;
            if (translations[i] != null) translations[i].SetActive(LTCGameLanguage.Current != LTCGameLanguageMode.Mandarin);
        }
        string value = readCaption != null ? readCaption() : captions != null ? captions[current] : "";
        if (Caption.text != value) LTCLocalizedText.Set(Caption, value);
        if (pageNumber != null) pageNumber.text = (current + 1) + " / " + Sources.Length;
        if (PreviousButton != null) PreviousButton.interactable = current > 0;
        if (NextButton != null) NextButton.interactable = current < Sources.Length - 1;
    }

    static GameObject CopyTranslations(SpriteRenderer source, Transform destination, Rect crop)
    {
        if (source.GetComponent<LTCSpriteLanguageCaption>() == null) return null;
        var sourceCanvas = source.GetComponentInChildren<Canvas>(true);
        if (sourceCanvas == null) return null;
        var layer = new GameObject("Original Translations", typeof(RectTransform), typeof(RectMask2D));
        layer.transform.SetParent(destination, false);
        LTCWarmUi.Place(layer.transform, 0, 0, 1, 1);
        foreach (Transform patch in sourceCanvas.transform)
        {
            var original = patch as RectTransform;
            if (original == null || !crop.Overlaps(new Rect(original.anchorMin, original.anchorMax - original.anchorMin))) continue;
            var copy = Instantiate(patch.gameObject, layer.transform, false);
            foreach (var text in copy.GetComponentsInChildren<TMP_Text>(true)) text.enabled = true;
            var rect = (RectTransform)copy.transform;
            rect.anchorMin = new Vector2((original.anchorMin.x - crop.x) / crop.width, (original.anchorMin.y - crop.y) / crop.height);
            rect.anchorMax = new Vector2((original.anchorMax.x - crop.x) / crop.width, (original.anchorMax.y - crop.y) / crop.height);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        return layer;
    }

    static Transform Panel(Transform parent, string name, Color color, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        go.GetComponent<Image>().color = color;
        return go.transform;
    }

    static Button Button(Transform parent, string name, string value, Color color, float x, float y, float xx, float yy, Action action)
    {
        var panel = Panel(parent, name, color, x, y, xx, yy);
        LTCWarmUi.Surface(panel.GetComponent<Image>(), color);
        var button = panel.gameObject.AddComponent<Button>();
        if (action != null) button.onClick.AddListener(() => action());
        if (value.Length > 0) Label(panel, "Label", value, 38, .03f, .03f, .97f, .97f);
        return button;
    }

    static TMP_Text Label(Transform parent, string name, string value, float size, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        var text = go.GetComponent<TMP_Text>();
        text.font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic") ?? TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 28;
        text.fontSizeMax = size;
        text.color = LTCWarmUi.Ink;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        LTCLocalizedText.Set(text, value);
        return text;
    }
}
