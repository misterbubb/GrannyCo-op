using System;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.UI
{
    /// <summary>
    /// A clickable label or picture that grows slightly under the mouse, like the game's own buttons.
    /// </summary>
    internal sealed class MenuItem
    {
        private const float HoverScale = 1.08f;

        private readonly RectTransform area;
        private readonly Action onClick;
        private readonly Vector3 normalScale;

        private readonly bool grows;

        public MenuItem(RectTransform area, Action onClick, bool grows = true)
        {
            this.grows = grows;
            this.area = area;
            this.onClick = onClick;
            normalScale = area.localScale;
        }

        /// <summary>A text button, centred on its position.</summary>
        public static MenuItem Label(Transform parent, string content, int size, Vector2 anchor, Vector2 position,
            Action onClick)
        {
            Text text = Style.CreateText(parent, content, size, TextAnchor.MiddleCenter);
            Style.Place(text.rectTransform, anchor, position, new Vector2(text.preferredWidth, size * 1.3f));
            return new MenuItem(text.rectTransform, onClick);
        }

        /// <summary>A picture button, centred on its position.</summary>
        public static MenuItem Picture(Transform parent, Sprite sprite, Vector2 anchor, Vector2 position, Vector2 size,
            Action onClick)
        {
            Image image = Style.CreateImage(parent, sprite);
            Style.Place(image.rectTransform, anchor, position, size);
            return new MenuItem(image.rectTransform, onClick);
        }

        /// <summary>For secondary buttons.</summary>
        public void Dim() => Paint(Style.Dim);

        public void Paint(Color color) => area.GetComponent<Text>().color = color;

        public float Width => area.sizeDelta.x;
        public void MoveTo(Vector2 position) => area.anchoredPosition = position;

        /// <summary>Returns true if this item was clicked.</summary>
        public bool Update()
        {
            if (area == null || !area.gameObject.activeInHierarchy) return false;
            bool hovered = RectTransformUtility.RectangleContainsScreenPoint(area, Input.mousePosition, null);
            area.localScale = hovered && grows ? normalScale * HoverScale : normalScale;
            if (!hovered || !Input.GetMouseButtonUp(0)) return false;
            onClick();
            return true;
        }
    }
}
