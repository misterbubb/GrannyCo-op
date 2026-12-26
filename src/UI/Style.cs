using System;
using System.IO;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Bindings;
using UnityEngine.UI;

namespace GrannyCoop.UI
{
    /// <summary>
    /// UI building blocks that match the game's menus: Constantia Italic, white, on a dark background.
    /// </summary>
    internal static class Style
    {
        private const int FontAtlasSize = 64;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void CreateDynamicFont(IntPtr self, IntPtr names, int size);

        private static Font font;

        public static readonly Color Bright = new Color(0.92f, 0.92f, 0.92f);
        public static readonly Color Dim = new Color(0.6f, 0.6f, 0.6f);
        public static readonly Color Danger = new Color(0.86f, 0.16f, 0.11f);

        /// <summary>The name of someone who is talking.</summary>
        public static readonly Color Talking = new Color(0.95f, 0.76f, 0.38f);

        /// <summary>The typeface of the game's option labels. It comes with Windows.</summary>
        public static Font Font
        {
            get
            {
                if (font != null) return font;
                var create = Marshal.GetDelegateForFunctionPointer<CreateDynamicFont>(
                    IL2CPP.il2cpp_resolve_icall("UnityEngine.Font::Internal_CreateDynamicFont"));
                font = new Font(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<Font>.NativeClassPtr));
                create(font.Pointer, new Il2CppStringArray(new[] { "Constantia", "Georgia" }).Pointer, FontAtlasSize);
                font.hideFlags = HideFlags.HideAndDontSave;
                return font;
            }
        }

        public static Text CreateText(Transform parent, string content, int size, TextAnchor alignment)
        {
            GameObject holder = new GameObject("Text");
            holder.transform.SetParent(parent, false);
            Text text = holder.AddComponent<Text>();
            text.font = Font;
            text.fontStyle = FontStyle.Italic;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Bright;
            text.text = content;
            text.raycastTarget = false;
            text.supportRichText = false; // Names come from other players.
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Shadow shadow = holder.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.8f);
            shadow.effectDistance = new Vector2(2, -2);
            return text;
        }

        /// <summary>A picture, or a white rectangle without one.</summary>
        public static Image CreateImage(Transform parent, Sprite sprite)
        {
            GameObject holder = new GameObject("Image");
            holder.transform.SetParent(parent, false);
            Image image = holder.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A picture used by the game's own menu.</summary>
        public static Sprite GameSprite(string name)
        {
            foreach (Image image in Resources.FindObjectsOfTypeAll<Image>())
                if (image.sprite != null && image.sprite.name == name) return image.sprite;
            throw new InvalidOperationException($"The menu has no picture called {name}");
        }

        /// <summary>A full-screen canvas with the same scaling as the game's main menu.</summary>
        public static GameObject CreateCanvas(string name, int order)
        {
            GameObject holder = new GameObject(name);
            Canvas canvas = holder.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            CanvasScaler scaler = holder.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1200);
            scaler.matchWidthOrHeight = 0.5f;
            return holder;
        }

        public static void Place(RectTransform area, Vector2 anchor, Vector2 position, Vector2 size)
        {
            area.anchorMin = anchor;
            area.anchorMax = anchor;
            area.anchoredPosition = position;
            area.sizeDelta = size;
        }

        public static void Stretch(RectTransform area)
        {
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = Vector2.zero;
            area.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// ImageConversion.LoadImage was stripped from the game, so this calls the engine directly.
        /// </summary>
        private static unsafe void LoadImage(Texture2D texture, byte[] data)
        {
            fixed (byte* bytes = data)
            {
                ManagedSpanWrapper span = new ManagedSpanWrapper(bytes, data.Length);
                if (!ImageConversion.LoadImage_Injected(texture.m_CachedPtr, ref span, false))
                    throw new InvalidDataException("The engine could not read the picture");
            }
        }

        public static Sprite LoadSprite(string resource)
        {
            using Stream stream = typeof(Style).Assembly.GetManifestResourceStream(resource);
            using MemoryStream memory = new MemoryStream();
            stream.CopyTo(memory);
            // No mipmaps, so the picture stays as grainy as the game's own buttons.
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            LoadImage(texture, memory.ToArray());
            texture.hideFlags = HideFlags.HideAndDontSave;
            Sprite sprite =
                Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
