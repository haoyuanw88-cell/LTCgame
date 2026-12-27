using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>A looping local video with an always-available close button.</summary>
public sealed class LTCVideoTutorialView : MonoBehaviour
{
    private VideoPlayer player;
    private RenderTexture target;
    private TMP_Text status;
    public VideoPlayer Player => player;

    public static LTCVideoTutorialView Create(Transform parent, string title, string resource, Action close)
    {
        var root = new GameObject("Video Tutorial", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(LTCVideoTutorialView));
        root.transform.SetParent(parent, false);
        var view = root.GetComponent<LTCVideoTutorialView>();
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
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
        Label(card, "Title", title, 42, .12f, .85f, .88f, .985f);

        var videoArea = Panel(card, "Video Area", LTCWarmUi.Paper, .035f, .035f, .965f, .85f);
        var screen = new GameObject("Video Screen", typeof(RectTransform), typeof(RawImage));
        screen.transform.SetParent(videoArea, false);
        var screenFit = screen.AddComponent<AspectRatioFitter>();
        screenFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        screenFit.aspectRatio = 1280f / 714f;
        view.target = new RenderTexture(1280, 714, 0);
        view.target.Create();
        var image = screen.GetComponent<RawImage>();
        image.texture = view.target;
        image.raycastTarget = false;
        view.status = Label(card, "Playback Status", "教學影片載入中…", 30, .12f, .40f, .88f, .60f);

        var button = Panel(card, "Close Tutorial", new Color(.88f, .32f, .26f), .02f, .875f, .075f, .975f);
        LTCWarmUi.Surface(button.GetComponent<Image>(), new Color(.88f, .32f, .26f));
        button.gameObject.AddComponent<Button>().onClick.AddListener(() => close());
        var mark = new GameObject("Close Cross", typeof(RectTransform), typeof(CanvasRenderer), typeof(GopherTutorialMark));
        mark.transform.SetParent(button, false);
        LTCWarmUi.Place(mark.transform, .23f, .23f, .77f, .77f);
        mark.GetComponent<GopherTutorialMark>().color = Color.white;
        mark.GetComponent<GopherTutorialMark>().raycastTarget = false;

        view.player = root.AddComponent<VideoPlayer>();
        view.player.playOnAwake = false;
#if UNITY_WEBGL && !UNITY_EDITOR
        view.player.source = VideoSource.Url;
        view.player.url = Application.streamingAssetsPath + "/Tutorials/" + resource + ".mp4";
#else
        view.player.source = VideoSource.VideoClip;
        view.player.clip = Resources.Load<VideoClip>(resource);
#endif
        view.player.renderMode = VideoRenderMode.RenderTexture;
        view.player.targetTexture = view.target;
        view.player.audioOutputMode = VideoAudioOutputMode.None;
        view.player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        view.player.isLooping = true;
        view.player.waitForFirstFrame = true;
        view.player.prepareCompleted += view.Prepared;
        view.player.errorReceived += view.PlaybackError;
#if UNITY_WEBGL && !UNITY_EDITOR
        view.player.Prepare();
#else
        if (view.player.clip != null) view.player.Prepare();
        else view.PlaybackError(view.player, "Missing tutorial clip: " + resource);
#endif
        return view;
    }

    private void Prepared(VideoPlayer source)
    {
        if (!gameObject.activeInHierarchy) return;
        status.gameObject.SetActive(false);
        source.Play();
    }

    private void PlaybackError(VideoPlayer source, string message)
    {
        status.gameObject.SetActive(true);
        LTCLocalizedText.Set(status, "影片暫時無法播放，請按左上角叉叉開始遊戲。");
        Debug.LogWarning("Tutorial video: " + message);
    }

    public void Hide() => gameObject.SetActive(false);

    private void OnDisable()
    {
        if (player != null) player.Stop();
    }

    private void OnDestroy()
    {
        if (player != null)
        {
            player.prepareCompleted -= Prepared;
            player.errorReceived -= PlaybackError;
            player.targetTexture = null;
        }
        if (target != null)
        {
            target.Release();
            Destroy(target);
        }
    }

    private static Transform Panel(Transform parent, string name, Color color, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        go.GetComponent<Image>().color = color;
        return go.transform;
    }

    private static TMP_Text Label(Transform parent, string name, string value, float size, float x, float y, float xx, float yy)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        LTCWarmUi.Place(go.transform, x, y, xx, yy);
        var text = go.GetComponent<TMP_Text>();
        text.font = Resources.Load<TMP_FontAsset>("Shop/KAIU_Dynamic") ?? TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = LTCWarmUi.Ink;
        text.raycastTarget = false;
        LTCLocalizedText.Set(text, value);
        return text;
    }
}
