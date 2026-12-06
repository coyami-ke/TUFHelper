using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TUFHelper.Multiplayer
{
    // The same font, sprites and restrained translucent colors as TUFLevelSelect.
    internal static class MultiplayerUI
    {
        public static readonly Color Ink = new Color(.94f, .95f, 1f);
        public static readonly Color Muted = new Color(.65f, .7f, .81f);
        public static readonly Color Blue = new Color(.608f, .781f, 1f);
        public static readonly Color Green = new Color(.56f, .87f, .75f);
        public static readonly Color Surface = new Color(.647f, .718f, 1f, .06f);
        public static readonly Color LineColor = new Color(.647f, .718f, 1f, .16f);
        private static TMP_FontAsset font;
        public static TMP_FontAsset Font => font;
        private static readonly Dictionary<string, Sprite> sprites = new();

        public static void BindTheme()
        {
            if (font != null) return;
            var source = TufFontTheme.Font;
            // Missing font data is logged explicitly by TufFontTheme. Keep the
            // screen usable with a legacy installation instead of failing Awake.
            source ??= AccountScript.instance?.nicknameText?.font ?? TMP_Settings.defaultFontAsset;
            if (source == null) return;
            // Share TUFHelper's font and its configured fallbacks. Cloning a
            // dynamic font would split glyph caches while sharing atlas textures.
            font = source;
        }
        public static void ReleaseTheme() { font = null; sprites.Clear(); }
        public static Sprite Sprite(string file)
        {
            if (sprites.TryGetValue(file, out var cached) && cached != null) return cached;
            return sprites[file] = Main.GetSpriteFromAssets("Assets/TUFHelper/Assets/Sprites/" + file);
        }
        public static RectTransform Rect(GameObject go, Transform parent, float x, float y, float w, float h)
        {
            go.transform.SetParent(parent, false); var rect = go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h); return rect;
        }
        public static Image Panel(Transform parent, string name, float x, float y, float w, float h, Color color, bool rounded = false)
        {
            var go = new GameObject(name); Rect(go, parent, x, y, w, h); var image = go.AddComponent<Image>(); image.color = color;
            if (rounded) { image.sprite = Sprite("UI/Button.psd"); image.type = Image.Type.Sliced; }
            image.raycastTarget = false; return image;
        }
        public static Image Icon(Transform parent, string file, float x, float y, float size, Color color)
        {
            var image = Panel(parent, file, x, y, size, size, color); image.sprite = Sprite(file); image.preserveAspect = true; return image;
        }
        public static TextMeshProUGUI Text(Transform parent, string value, float size, float x, float y, float w, float h, Color? color = null)
        {
            var go = new GameObject("Text"); Rect(go, parent, x, y, w, h); var text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.text = value; text.fontSize = size; text.color = color ?? Ink; text.richText = false; text.raycastTarget = false;
            text.alignment = TextAlignmentOptions.MidlineLeft; text.overflowMode = TextOverflowModes.Ellipsis;
            text.enableWordWrapping = false; return text;
        }
        public static void Rule(Transform parent, float x, float y, float w) => Panel(parent, "Divider", x, y, w, 1, LineColor);
        public static Button Button(Transform parent, string title, float x, float y, float w, float h, UnityEngine.Events.UnityAction action, bool primary = false, string icon = null)
        {
            var background = Panel(parent, title, x, y, w, h, primary ? new Color(.608f, .781f, 1f, .16f) : Surface, true); background.raycastTarget = true;
            var button = background.gameObject.AddComponent<Button>(); button.targetGraphic = background;
            var colors = button.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(1, 1, 1, 1.65f);
            colors.pressedColor = new Color(.72f, .8f, 1f, 1.8f); colors.disabledColor = new Color(.55f, .6f, .7f, .28f); colors.fadeDuration = .16f; button.colors = colors;
            var label = Text(background.transform, title, 20, icon == null ? 16 : 54, 0, Mathf.Max(0, w - (icon == null ? 32 : 70)), h, primary ? Blue : Ink);
            label.alignment = icon == null ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            if (icon != null) Icon(background.transform, icon, string.IsNullOrEmpty(title) ? (w - 24) / 2 : 18, (h - 24) / 2, 24, primary ? Blue : Muted);
            var hover = background.gameObject.AddComponent<MultiplayerButtonMotion>(); hover.Label = label;
            button.onClick.AddListener(action); return button;
        }
        public static TMP_InputField Input(Transform parent, string placeholder, float x, float y, float w, float h)
        {
            var image = Panel(parent, "Input", x, y, w, h, new Color(.647f, .718f, 1f, .045f), true); image.raycastTarget = true;
            var input = image.gameObject.AddComponent<TMP_InputField>(); input.targetGraphic = image;
            var viewport = new GameObject("Viewport"); input.textViewport = Rect(viewport, image.transform, 18, 4, w - 36, h - 8); viewport.AddComponent<RectMask2D>();
            input.textComponent = Text(viewport.transform, "", 18, 0, 0, w - 36, h - 8);
            input.placeholder = Text(viewport.transform, placeholder, 18, 0, 0, w - 36, h - 8, Muted);
            input.caretColor = Blue; input.customCaretColor = true; input.selectionColor = new Color(.608f, .781f, 1f, .2f);
            return input;
        }
        public static ScrollRect Scroll(Transform parent, float x, float y, float w, float h, out RectTransform content)
        {
            var viewport = Panel(parent, "Viewport", x, y, w, h, Color.clear); viewport.raycastTarget = true; viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); content = Rect(new GameObject("Content"), viewport.transform, 0, 0, w, h);
            content.anchorMax = new Vector2(1, 1); content.sizeDelta = new Vector2(0, h);
            scroll.content = content; scroll.viewport = viewport.rectTransform; scroll.horizontal = false; scroll.scrollSensitivity = 32; scroll.movementType = ScrollRect.MovementType.Clamped; return scroll;
        }
    }
    internal sealed class MultiplayerButtonMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public TMP_Text Label;
        private CanvasGroup group;
        private void Awake() { group = gameObject.AddComponent<CanvasGroup>(); }
        private void LateUpdate() { group.alpha = GetComponent<Button>().IsInteractable() ? 1 : .35f; }
        public void OnPointerEnter(PointerEventData e)
        {
            if (!GetComponent<Button>().IsInteractable()) return;
            Label.transform.DOKill(); Label.transform.DOScale(1.035f, .18f).SetEase(Ease.OutCubic).SetUpdate(true);
        }
        public void OnPointerExit(PointerEventData e) { Label.transform.DOKill(); Label.transform.DOScale(1, .16f).SetUpdate(true); }
        private void OnDisable() { if (Label == null) return; Label.transform.DOKill(); Label.transform.localScale = Vector3.one; }
    }
}
