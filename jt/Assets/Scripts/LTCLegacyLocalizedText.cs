using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Displays the same localized typography for older uGUI Text labels.</summary>
[DisallowMultipleComponent]
public sealed class LTCLegacyLocalizedText : MonoBehaviour
{
    private Text source;
    private TextMeshProUGUI localized;
    private string lastSource;
    private bool sourceWasEnabled;

    private void Awake()
    {
        source = GetComponent<Text>();
        sourceWasEnabled = source.enabled;
    }

    private void LateUpdate()
    {
        bool useLocalized = LTCGameLanguage.Current != LTCGameLanguageMode.Mandarin;
        if (useLocalized && localized == null)
        {
            var font = TMP_Settings.defaultFontAsset;
            foreach (var candidate in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (candidate.name.Contains("KAIU")) { font = candidate; break; }
            if (font == null) return;
            var child = new GameObject("Localized Legacy Label", typeof(RectTransform));
            child.transform.SetParent(transform, false);
            localized = child.AddComponent<TextMeshProUGUI>();
            localized.font = font;
            localized.raycastTarget = false;
            var rect = localized.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            localized.enableAutoSizing = true;
            localized.fontSizeMin = Mathf.Min(source.resizeTextMinSize, source.fontSize * .5f);
            localized.fontSizeMax = source.fontSize;
            localized.fontSize = source.fontSize;
            localized.richText = source.supportRichText;
            localized.fontStyle = source.fontStyle switch
            {
                FontStyle.Bold => FontStyles.Bold,
                FontStyle.Italic => FontStyles.Italic,
                FontStyle.BoldAndItalic => FontStyles.Bold | FontStyles.Italic,
                _ => FontStyles.Normal
            };
            localized.alignment = source.alignment switch
            {
                TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
                TextAnchor.UpperCenter => TextAlignmentOptions.Top,
                TextAnchor.UpperRight => TextAlignmentOptions.TopRight,
                TextAnchor.MiddleLeft => TextAlignmentOptions.Left,
                TextAnchor.MiddleRight => TextAlignmentOptions.Right,
                TextAnchor.LowerLeft => TextAlignmentOptions.BottomLeft,
                TextAnchor.LowerCenter => TextAlignmentOptions.Bottom,
                TextAnchor.LowerRight => TextAlignmentOptions.BottomRight,
                _ => TextAlignmentOptions.Center
            };
        }
        if (localized == null) return;
        source.enabled = useLocalized ? false : sourceWasEnabled;
        localized.gameObject.SetActive(useLocalized);
        localized.color = source.color;
        if (lastSource == source.text) return;
        lastSource = source.text;
        LTCLocalizedText.Set(localized, source.text);
    }

    private void OnDisable()
    {
        if (source != null) source.enabled = sourceWasEnabled;
    }
}
