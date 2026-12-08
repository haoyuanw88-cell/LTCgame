using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Replaces printed tutorial captions with text that can change language.</summary>
public sealed class LTCSpriteLanguageCaption : MonoBehaviour
{
    private Canvas overlay;

    public static void Add(SpriteRenderer artwork, Rect area, string source, Color background, Color ink, float size)
    {
        if (artwork == null || artwork.sprite == null) return;
        var captions = artwork.GetComponent<LTCSpriteLanguageCaption>();
        if (captions == null) captions = artwork.gameObject.AddComponent<LTCSpriteLanguageCaption>();
        if (captions.overlay == null)
        {
            var canvasObject = new GameObject("Translated Tutorial Captions", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(artwork.transform, false);
            captions.overlay = canvasObject.GetComponent<Canvas>();
            captions.overlay.renderMode = RenderMode.WorldSpace;
            captions.overlay.overrideSorting = true;
            captions.overlay.sortingLayerID = artwork.sortingLayerID;
            captions.overlay.sortingOrder = artwork.sortingOrder + 1;
            var rect = (RectTransform)canvasObject.transform;
            rect.sizeDelta = artwork.sprite.rect.size;
            rect.localScale = Vector3.one / artwork.sprite.pixelsPerUnit;
            rect.localPosition = artwork.sprite.bounds.center;
        }
        if (captions.overlay.transform.Find(source) != null) return;
        var patch = new GameObject(source, typeof(RectTransform), typeof(Image));
        patch.transform.SetParent(captions.overlay.transform, false);
        var bounds = (RectTransform)patch.transform;
        bounds.anchorMin = area.min;
        bounds.anchorMax = area.max;
        bounds.offsetMin = bounds.offsetMax = Vector2.zero;
        var image = patch.GetComponent<Image>();
        image.color = background;
        image.raycastTarget = false;
        var labelObject = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(patch.transform, false);
        var label = labelObject.GetComponent<TextMeshProUGUI>();
        label.font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic") ?? TMP_Settings.defaultFontAsset;
        label.color = ink;
        label.fontSize = size;
        label.enableAutoSizing = true;
        label.fontSizeMax = size;
        label.fontSizeMin = size * .45f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.rectTransform.anchorMin = new Vector2(.02f, .02f);
        label.rectTransform.anchorMax = new Vector2(.98f, .98f);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        LTCLocalizedText.Set(label, source);
        captions.Refresh();
    }

    private void OnEnable()
    {
        LTCGameLanguage.Changed += Refresh;
        Refresh();
    }

    private void OnDisable() => LTCGameLanguage.Changed -= Refresh;

    private void Refresh()
    {
        if (overlay != null) overlay.gameObject.SetActive(LTCGameLanguage.Current != LTCGameLanguageMode.Mandarin);
    }
}
