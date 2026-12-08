using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LTC.DesktopAssistant
{
    /// <summary>
    /// 使用 Input System UI 事件拖曳助理，並把位置限制在 Canvas 可視範圍內。
    /// 點擊輸入框、按鈕或下拉選單時不會誤觸拖曳。
    /// </summary>
    public sealed class AssistantDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] RectTransform dragTarget;
        [SerializeField] RectTransform canvasRect;
        [SerializeField] Canvas canvas;
        [SerializeField, Range(0f, 100f)] float margin = 18f;

        bool dragging;

        void Start()
        {
            // The transparent anchor is larger than the character and can cover game buttons.
            // Child graphics still receive pointer events and bubble drag events to this handler.
            Image anchorImage = GetComponent<Image>();
            if (anchorImage != null) anchorImage.raycastTarget = false;

            if (dragTarget == null) dragTarget = transform as RectTransform;
            if (canvas == null) canvas = GetComponentInParent<Canvas>();
            if (canvasRect == null && canvas != null) canvasRect = canvas.transform as RectTransform;

            if (AssistantPreferences.TryLoadPosition(out Vector2 position))
            {
                dragTarget.anchoredPosition = position;
            }
            KeepOnScreen();
        }

        public void Configure(RectTransform target, RectTransform bounds, Canvas ownerCanvas)
        {
            dragTarget = target;
            canvasRect = bounds;
            canvas = ownerCanvas;
        }

        public void SetMargin(float value)
        {
            margin = Mathf.Max(0f, value);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            dragging = eventData.button == PointerEventData.InputButton.Left && !IsInteractiveControl(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging || dragTarget == null) return;
            float scale = canvas == null ? 1f : Mathf.Max(0.01f, canvas.scaleFactor);
            dragTarget.anchoredPosition += eventData.delta / scale;
            KeepOnScreen();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!dragging || dragTarget == null) return;
            dragging = false;
            KeepOnScreen();
            AssistantPreferences.SavePosition(dragTarget.anchoredPosition);
        }

        bool IsInteractiveControl(PointerEventData eventData)
        {
            GameObject pressed = eventData.pointerPressRaycast.gameObject;
            var control = pressed == null ? null : pressed.GetComponentInParent<Selectable>();
            return control != null && control.gameObject.name != "CharacterImage";
        }

        public void KeepOnScreen()
        {
            if (dragTarget == null || canvasRect == null) return;
            Rect bounds = canvasRect.rect;
            Rect target = dragTarget.rect;
            Vector2 pivot = dragTarget.pivot;

            float width = target.width * dragTarget.localScale.x;
            float height = target.height * dragTarget.localScale.y;
            float minX = bounds.xMin + margin + width * pivot.x;
            float maxX = bounds.xMax - margin - width * (1f - pivot.x);
            float minY = bounds.yMin + margin + height * pivot.y;
            float maxY = bounds.yMax - margin - height * (1f - pivot.y);

            Vector2 localPosition = dragTarget.localPosition;
            localPosition.x = minX > maxX ? 0f : Mathf.Clamp(localPosition.x, minX, maxX);
            localPosition.y = minY > maxY ? minY : Mathf.Clamp(localPosition.y, minY, maxY);
            dragTarget.localPosition = localPosition;
        }
    }
}
