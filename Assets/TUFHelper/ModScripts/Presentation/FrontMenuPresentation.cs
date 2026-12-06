using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using HarmonyLib;
using TMPro;
using TUFHelper.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TUFHelper.Presentation
{
    internal sealed class FrontMenuPresentation : MonoBehaviour
    {
        private FrontPageScript front;
        private FrontPageButton[] buttons;
        private readonly List<Action> restore = new();
        private readonly List<GameObject> additions = new();
        private readonly List<CanvasGroup> rowGroups = new();
        private readonly List<RectTransform> artwork = new();
        private readonly List<FrontMenuRibbonGraphic> ribbons = new();
        private readonly float[] hover = new float[5], sweep = new float[5], drawn = new float[5];
        private Color[] colors, surfaces;
        private Transform profileFrame;
        private Sequence entry;
        private Coroutine pendingEntry, pendingClick;
        private int focused, hovered = -1, pressed = -1;
        private bool keyboardFocus;
        private bool installed, removed;
        internal static void Install(FrontPageScript owner)
        {
            if (owner?.frontPageObject == null || owner.GetComponent<FrontMenuPresentation>() != null) return;
            owner.gameObject.AddComponent<FrontMenuPresentation>().front = owner;
        }
        private void Start()
        {
            if (front?.frontPageObject == null) return;
            var root = (RectTransform)front.frontPageObject.transform;
            var native = root.GetComponentsInChildren<FrontPageButton>(true);
            var play = native.FirstOrDefault(b => b.showableCanvas == front.playCanvasObject);
            var multi = native.FirstOrDefault(b => b.GetComponent<MultiplayerFrontMenuEntry>() != null);
            var packs = native.FirstOrDefault(b => b.showableCanvas == front.packsCanvasObject);
            var settings = native.FirstOrDefault(b => b.name.Equals("Settings", StringComparison.OrdinalIgnoreCase));
            var credits = native.FirstOrDefault(b => b.name.Equals("Credits", StringComparison.OrdinalIgnoreCase));
            if (play == null || multi == null || packs == null || settings == null || credits == null) return;
            buttons = new[] { play, multi, packs, settings, credits };
            // Read the original menu palette rather than painting every entry blue.
            colors = buttons.Select(b => { var c = b.icon.color; c.a = 1; return c; }).ToArray();
            surfaces = buttons.Select(b => b.GetComponent<Image>().color).ToArray();
            SaveRect(root); root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero; root.localScale = Vector3.one;
            for (var i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i]; var rect = (RectTransform)button.transform;
                SaveRect(rect); SaveGraphic(button.GetComponent<Image>()); SaveGraphic(button.lineImage);
                SaveRect(button.icon.rectTransform); SaveGraphic(button.icon);
                SaveRect(button.text.rectTransform); SaveGraphic(button.text);
                var label = button.text; var size = label.fontSize; var auto = label.enableAutoSizing;
                var align = label.alignment; var wrap = label.textWrappingMode; var overflow = label.overflowMode;
                restore.Add(() => { if (label == null) return; label.fontSize = size; label.enableAutoSizing = auto;
                    label.alignment = align; label.textWrappingMode = wrap; label.overflowMode = overflow; });
                var bounds = new Vector2(FrontMenuLayout.Width, FrontMenuLayout.Height(i));
                Centre(rect, new Vector2(FrontMenuLayout.X(i), FrontMenuLayout.Y[i]),
                    new Vector2(bounds.x + FrontMenuLayout.Slant * bounds.y, bounds.y));
                // Only this child scales; the native pointer target never moves under the cursor.
                var visual = new GameObject("Menu ribbon artwork", typeof(RectTransform));
                visual.transform.SetParent(rect, false); additions.Add(visual);
                var visualRect = (RectTransform)visual.transform; Centre(visualRect, Vector2.zero, bounds); artwork.Add(visualRect);
                var ribbon = visual.AddComponent<FrontMenuRibbonGraphic>(); ribbon.raycastTarget = false; ribbons.Add(ribbon);
                Reparent(button.icon.rectTransform, visualRect); Reparent(label.rectTransform, visualRect);
                Centre(button.icon.rectTransform, new Vector2(-FrontMenuLayout.Width / 2 + 92, 0), Vector2.one * FrontMenuLayout.IconSize(i));
                button.icon.preserveAspect = true; button.icon.raycastTarget = false;
                Centre(label.rectTransform, new Vector2(55, 0), new Vector2(FrontMenuLayout.Width - 180, FrontMenuLayout.Height(i)));
                label.enableAutoSizing = false; label.fontSize = FrontMenuLayout.FontSize(i); label.alignment = TextAlignmentOptions.MidlineLeft;
                label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Overflow; label.raycastTarget = false;
                drawn[i] = sweep[i] = 1;
                var item = button.gameObject.AddComponent<FrontMenuItem>(); item.Owner = this; item.Index = i;
                var group = button.GetComponent<CanvasGroup>();
                if (group == null) { group = button.gameObject.AddComponent<CanvasGroup>(); var added = group; restore.Add(() => { if (added != null) Destroy(added); }); }
                else { var oldAlpha = group.alpha; var oldBlocks = group.blocksRaycasts; var oldInteract = group.interactable; var saved = group;
                    restore.Add(() => { if (saved != null) { saved.alpha = oldAlpha; saved.blocksRaycasts = oldBlocks; saved.interactable = oldInteract; } }); }
                rowGroups.Add(group);
            }
            ArrangeAccount(root);
            LanguageManager.RememberCurrentFonts(root.gameObject);
            var reveal = root.gameObject.AddComponent<FrontMenuReveal>(); reveal.Owner = this;
            restore.Add(() => { if (reveal != null) Destroy(reveal); });
            installed = true; Focus(0, true); Reveal();
        }
        private void ArrangeAccount(RectTransform root)
        {
            var account = root.GetComponentInChildren<AccountScript>(true); if (account == null) return;
            var rect = account.transform as RectTransform; var wasActive = account.gameObject.activeSelf;
            restore.Add(() => { if (account != null) account.gameObject.SetActive(wasActive); });
            SaveRect(rect); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(36, -28); rect.sizeDelta = new Vector2(460, 72);
            var background = account.GetComponent<Image>(); SaveGraphic(background); if (background != null) background.color = Color.clear;
            profileFrame = account.transform.Find("Icon");
            if (profileFrame != null) { SaveRect((RectTransform)profileFrame); AccountRect((RectTransform)profileFrame, 32, 0, 56, 56); var active = profileFrame.gameObject.activeSelf;
                restore.Add(() => { if (profileFrame != null) profileFrame.gameObject.SetActive(active); }); }
            if (account.nicknameText != null) { SaveRect(account.nicknameText.rectTransform); AccountRect(account.nicknameText.rectTransform, 170, 13, 196, 28); }
            if (account.tagText != null) { SaveRect(account.tagText.rectTransform); AccountRect(account.tagText.rectTransform, 170, -15, 196, 22); }
            if (account.logOutButton != null) { var r = (RectTransform)account.logOutButton.transform; SaveRect(r); AccountRect(r, 354, 0, 156, 46); }
            if (account.signInButton != null) { var r = (RectTransform)account.signInButton.transform; SaveRect(r); AccountRect(r, 118, 0, 236, 46); }
            account.gameObject.SetActive(true);
        }
        private static void AccountRect(RectTransform rect, float x, float y, float width, float height)
        { rect.DOKill(); rect.anchorMin = rect.anchorMax = new Vector2(0, .5f); rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(width, height); }
        private void Reparent(RectTransform rect, Transform parent)
        {
            var previous = rect.parent; var sibling = rect.GetSiblingIndex();
            restore.Add(() => { if (rect != null) { rect.SetParent(previous, false); rect.SetSiblingIndex(sibling); } });
            rect.SetParent(parent, false);
        }
        private static void Centre(RectTransform rect, Vector2 position, Vector2 size)
        { rect.DOKill(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity; }
        private void SaveRect(RectTransform rect)
        {
            if (rect == null) return;
            var min = rect.anchorMin; var max = rect.anchorMax; var pivot = rect.pivot; var position = rect.anchoredPosition;
            var size = rect.sizeDelta; var scale = rect.localScale; var rotation = rect.localRotation;
            restore.Add(() => { if (rect == null) return; rect.DOKill(); rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot;
                rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = scale; rect.localRotation = rotation; });
        }
        private void SaveGraphic(Graphic graphic)
        {
            if (graphic == null) return; var color = graphic.color; var raycast = graphic.raycastTarget;
            restore.Add(() => { if (graphic != null) { graphic.DOKill(); graphic.color = color; graphic.raycastTarget = raycast; } });
        }
        internal void Focus(int index, bool immediate = false)
        {
            if (!installed) return; focused = FrontMenuLayout.Wrap(index);
            if (!immediate) sweep[focused] = 0;
        }
        internal void Hover(int index)
        {
            if (!installed || pendingClick != null || hovered == index) return;
            keyboardFocus = false; hovered = index; if (index >= 0) Focus(index);
        }
        internal void Leave(int index)
        {
            if (hovered == index) hovered = -1;
        }
        internal void Reveal()
        {
            if (!installed || !front.frontPageObject.activeInHierarchy) return;
            FinishReveal();
            foreach (var group in rowGroups) { group.alpha = 0; group.blocksRaycasts = false; }
            for (var i = 0; i < drawn.Length; i++) drawn[i] = 0;
            pendingEntry = StartCoroutine(RevealAfterWipe());
        }
        private IEnumerator RevealAfterWipe()
        {
            // Start order is undefined: let UIScript.Start begin its scene wipe.
            yield return null;
            while (front != null && front.frontPageObject.activeInHierarchy &&
                (UIScript.instance?.isDuringTransition == true || CoversScreen(scrUIController.instance?.transitionPanel) || CoversScreen(scrLoader.instance?.transitionPanel)))
                yield return null;
            pendingEntry = null;
            if (!installed || front == null || !front.frontPageObject.activeInHierarchy) yield break;
            PlayReveal();
        }
        private static bool CoversScreen(Image panel)
        {
            if (panel == null || !panel.isActiveAndEnabled || panel.canvas == null || !panel.canvas.isActiveAndEnabled || panel.color.a <= .01f) return false;
            var rect = panel.rectTransform;
            return Mathf.Abs(rect.rect.width * rect.lossyScale.x) > 1 && Mathf.Abs(rect.rect.height * rect.lossyScale.y) > 1;
        }
        private void PlayReveal()
        {
            entry = DOTween.Sequence().SetUpdate(true);
            for (var i = 0; i < buttons.Length; i++)
            {
                var group = rowGroups[i]; var rect = (RectTransform)buttons[i].transform;
                var index = i; var at = i * FrontMenuLayout.EntryStagger;
                rect.anchoredPosition = new Vector2(FrontMenuLayout.X(i) - 76, FrontMenuLayout.Y[i] - 10);
                group.alpha = drawn[i] = 0; group.blocksRaycasts = false;
                entry.Insert(at, rect.DOAnchorPos(new Vector2(FrontMenuLayout.X(i), FrontMenuLayout.Y[i]), .48f).SetEase(Ease.OutQuart));
                entry.Insert(at, group.DOFade(1, .27f));
                entry.Insert(at, DOTween.To(() => drawn[index], value => drawn[index] = value, 1, .46f).SetEase(Ease.OutCubic));
            }
            // Enable all targets together: moving rows must not trigger accidental hover/clicks.
            entry.OnComplete(() => { foreach (var group in rowGroups) if (group != null) group.blocksRaycasts = true; entry = null; });
        }
        internal void FinishReveal()
        {
            if (pendingEntry != null) { StopCoroutine(pendingEntry); pendingEntry = null; }
            if (pendingClick != null) { StopCoroutine(pendingClick); pendingClick = null; }
            entry?.Kill(); entry = null; if (!installed) return;
            for (var i = 0; i < buttons.Length; i++) if (buttons[i] != null)
            {
                ((RectTransform)buttons[i].transform).anchoredPosition = new Vector2(FrontMenuLayout.X(i), FrontMenuLayout.Y[i]);
                rowGroups[i].alpha = 1; rowGroups[i].blocksRaycasts = true; drawn[i] = sweep[i] = 1; hover[i] = 0;
                artwork[i].localScale = Vector3.one; artwork[i].anchoredPosition = Vector2.zero;
            }
            hovered = pressed = -1; keyboardFocus = false;
        }
        internal void Activate(int index)
        {
            if (!installed || !front.frontPageObject.activeInHierarchy || pendingEntry != null || entry != null || pendingClick != null) return;
            pressed = index; pendingClick = StartCoroutine(PressAndActivate(index));
        }
        private IEnumerator PressAndActivate(int index)
        {
            yield return new WaitForSecondsRealtime(.10f);
            pendingClick = null; pressed = -1;
            if (!installed || front == null || !front.frontPageObject.activeInHierarchy) yield break;
            if (index == 1) { MultiplayerLobbyView.Open(); yield break; }
            var button = buttons[index]; if (button.showableCanvas == null) yield break;
            UITransition.ShowFront(button.showableCanvas); front.frontPageObject.SetActive(false);
        }
        private void Update()
        {
            if (!installed || !front.frontPageObject.activeInHierarchy) return;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && (selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<Button>() != null)) return;
            if (pendingEntry != null || entry != null || pendingClick != null) return;
            if (Input.GetKeyDown(KeyCode.DownArrow)) { hovered = -1; keyboardFocus = true; Focus(focused + 1); }
            if (Input.GetKeyDown(KeyCode.UpArrow)) { hovered = -1; keyboardFocus = true; Focus(focused - 1); }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Activate(focused);
        }
        private void LateUpdate()
        {
            if (!installed || !front.frontPageObject.activeInHierarchy) return;
            if (profileFrame != null) profileFrame.gameObject.SetActive(TufOAuthService.IsSignedIn);
            for (var i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i]; if (button == null) continue;
                var background = button.GetComponent<Image>(); background.color = Color.clear; background.raycastTarget = true;
                if (button.lineImage != null) { button.lineImage.color = Color.clear; button.lineImage.raycastTarget = false; }
                var target = hovered == i || (keyboardFocus && focused == i) ? 1f : 0f;
                hover[i] = Mathf.Lerp(hover[i], target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * (target > hover[i] ? 17 : 13)));
                // Repeat only while hovered/keyboard-focused; use unscaled time during menu pauses.
                sweep[i] = target > 0 ? Mathf.Repeat(sweep[i] + Time.unscaledDeltaTime / FrontMenuLayout.SweepPeriod, 1) : 1;
                var pressedScale = pressed == i ? .975f : 1;
                var scale = pressedScale * (1 + hover[i] * .045f);
                artwork[i].localScale = new Vector3(scale, pressedScale * (1 + hover[i] * .025f), 1);
                artwork[i].anchoredPosition = new Vector2(hover[i] * 9, 0);
                var emphasis = Mathf.Max(hover[i], focused == i ? .42f : 0);
                ribbons[i].Paint(colors[i], surfaces[i], emphasis, drawn[i], DOVirtual.EasedValue(0, 1, sweep[i], Ease.InOutCirc));
                var tint = colors[i]; tint.a = i == focused || i < 2 ? 1 : .84f;
                button.text.color = tint; button.icon.color = tint;
                // Native OnDisable resets these; hover scaling belongs to their shared parent.
                button.text.rectTransform.localScale = button.icon.rectTransform.localScale = Vector3.one;
            }
        }
        private void Restore()
        {
            if (removed) return; removed = true; FinishReveal(); installed = false;
            foreach (var action in restore.AsEnumerable().Reverse()) action(); restore.Clear();
            if (front?.frontPageObject != null) LanguageManager.RememberCurrentFonts(front.frontPageObject);
            if (buttons != null) foreach (var button in buttons) if (button != null) { var item = button.GetComponent<FrontMenuItem>(); if (item != null) Destroy(item); }
            foreach (var go in additions) if (go != null) Destroy(go); additions.Clear();
        }
        internal static void RemoveAll()
        { foreach (var view in FindObjectsByType<FrontMenuPresentation>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { view.Restore(); Destroy(view); } }
        private void OnDestroy() => Restore();
    }
    internal sealed class FrontMenuReveal : MonoBehaviour
    { internal FrontMenuPresentation Owner; private void OnEnable() => Owner?.Reveal(); private void OnDisable() => Owner?.FinishReveal(); }
    internal sealed class FrontMenuItem : MonoBehaviour, ICanvasRaycastFilter
    {
        internal FrontMenuPresentation Owner; internal int Index;
        internal void Activate() => Owner?.Activate(Index);
        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screenPoint, eventCamera, out var point)
            && FrontMenuLayout.Contains(Index, point.x, point.y);
    }
    [HarmonyPatch(typeof(FrontPageButton), nameof(FrontPageButton.OnPointerEnter))]
    internal static class FrontMenuFocusPatch
    { private static bool Prefix(FrontPageButton __instance) { var item = __instance.GetComponent<FrontMenuItem>(); if (item == null) return true; item.Owner?.Hover(item.Index); return false; } }
    [HarmonyPatch(typeof(FrontPageButton), nameof(FrontPageButton.OnPointerExit))]
    internal static class FrontMenuExitPatch
    { private static bool Prefix(FrontPageButton __instance) { var item = __instance.GetComponent<FrontMenuItem>(); if (item == null) return true; item.Owner?.Leave(item.Index); return false; } }
}
