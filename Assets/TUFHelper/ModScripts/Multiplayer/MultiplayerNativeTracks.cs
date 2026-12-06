using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using DG.Tweening;
using HarmonyLib;
using TMPro;
using TUFHelper.ModScripts.Json;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UI = TUFHelper.Multiplayer.MultiplayerUI;

namespace TUFHelper.Multiplayer
{
    // Mount the scene's real Play controls; restore their hierarchy before leaving the view.
    internal sealed class MultiplayerNativeTracks : MonoBehaviour
    {
        public static MultiplayerNativeTracks Active { get; private set; }
        private SteamMultiplayerSession session;
        private LevelListScript list;
        private TMP_InputField search;
        private Toggle downloaded;
        private Toggle enableQ;
        private int savedMin, savedMax, savedQMin, savedQMax;
        private CanvasGroup qGroup;
        private bool addedQGroup;
        private float savedQAlpha;
        private TMP_Dropdown sort;
        private TMP_Dropdown order;
        private readonly List<Placement> borrowed = new();
        private readonly Dictionary<Behaviour, bool> enabledBefore = new();
        private readonly Dictionary<Selectable, bool> selectableBefore = new();
        private string rowsKey = "", optionsKey = "", remoteKey = "";
        private bool refreshing, reloadAgain;
        private bool lastHost;
        private LevelListInfoElementJson[] playLevels = Array.Empty<LevelListInfoElementJson>();
        private ScrollRect.ScrollbarVisibility scrollbarVisibility;
        private TMP_Text hint;
        private static readonly FieldInfo selected = AccessTools.Field(typeof(LevelPrefabScript), "_isSelected");
        private static readonly FieldInfo loading = AccessTools.Field(typeof(LevelListScript), "isLoading");
        private static readonly FieldInfo cachedRows = AccessTools.Field(typeof(LevelListScript), "cachedPrefabs");
        private LevelPrefabScript[] AllRows => (cachedRows.GetValue(list) as List<LevelPrefabScript>)?.Where(row => row != null).ToArray() ?? Array.Empty<LevelPrefabScript>();
        private bool mounting;
        private Coroutine initialization;
        private GameObject initCanvas;
        private CanvasGroup initGroup;
        private bool initWasActive, initAddedGroup;
        private float initAlpha;
        private string savedQuery;
        public bool OwnsList(LevelListScript value) => list == value;
        internal bool OwnsSlider(DiffSlider value) => list != null && (value == list.diffSliderPGU || value == list.diffSliderQ);
        internal static readonly HashSet<int> StartedLists = new();
        public bool Typing => search?.isFocused == true;
        public bool Owns(LevelPrefabScript row) => Active == this && row != null && list != null && row.transform.IsChildOf(list.levelListParent.transform);
        public LevelListInfoElementJson FindInfo(int id) => list?.ViewModel.LevelPrefabScripts.FirstOrDefault(i => i.ID == id);

        public void Mount(SteamMultiplayerSession value)
        {
            if (Active == this || mounting) return;
            var front = FrontPageScript.instance;
            list = front?.playCanvasObject.GetComponentInChildren<LevelListScript>(true);
            if (front == null || list == null) { hint.text = MultiplayerText.Get("Play 레벨 목록을 불러올 수 없습니다"); return; }
            session = value;
            if (!StartedLists.Contains(list.GetInstanceID())) { initialization = StartCoroutine(InitializeNativeList(front.playCanvasObject)); return; }
            CompleteMount();
        }
        private IEnumerator InitializeNativeList(GameObject canvas)
        {
            mounting = true; initCanvas = canvas; initWasActive = canvas.activeSelf;
            initGroup = canvas.GetComponent<CanvasGroup>(); initAddedGroup = initGroup == null;
            initGroup ??= canvas.AddComponent<CanvasGroup>(); initAlpha = initGroup.alpha; initGroup.alpha = 0;
            canvas.SetActive(true);
            yield return null; // Native Start binds its new direct Toggle/Dropdown/InputField events.
            RestoreInitializingCanvas(); mounting = false; initialization = null;
            if (this != null && session?.InLobby == true && !session.IsAutomatic && list != null) CompleteMount();
        }
        private void RestoreInitializingCanvas()
        {
            if (initCanvas != null) initCanvas.SetActive(initWasActive);
            if (initGroup != null) { initGroup.alpha = initAlpha; if (initAddedGroup) Destroy(initGroup); }
            initCanvas = null; initGroup = null;
        }
        private void CompleteMount()
        {
            if (list == null || session == null) return;
            // In the shipped scene these controls may start under inactive
            // containers. LevelList.Start alone does not initialize their handles.
            if (!MultiplayerSliderLifecycle.EnsureReady(list.diffSliderPGU) || !MultiplayerSliderLifecycle.EnsureReady(list.diffSliderQ))
            { hint.text = MultiplayerText.Get("난이도 범위를 불러오는 중…"); return; }
            Active = this; lastHost = session.IsHost;
            playLevels = list.ViewModel.LevelPrefabScripts.ToArray();
            search = list.searchField; downloaded = list.showOnlyDownloadedToggle; sort = list.sortByDropdown; order = list.sortOrderDropdown;
            enableQ = list.enableQRangeToggle;
            savedMin = list.diffSliderPGU.SelectedMinDiff; savedMax = list.diffSliderPGU.SelectedMaxDiff;
            savedQMin = list.diffSliderQ.SelectedMinDiff; savedQMax = list.diffSliderQ.SelectedMaxDiff;
            savedQuery = search.text;
            CancelRequest();
            Borrow(search.gameObject, 0, 0, 720, 48);
            Borrow(downloaded.gameObject, 0, 58, 320, 36);
            Borrow(enableQ.gameObject, 370, 58, 350, 36);
            BorrowSlider(list.diffSliderPGU, 96); BorrowSlider(list.diffSliderQ, 144);
            qGroup = list.diffSliderQ.GetComponent<CanvasGroup>(); addedQGroup = qGroup == null;
            qGroup ??= list.diffSliderQ.gameObject.AddComponent<CanvasGroup>(); savedQAlpha = qGroup.alpha;
            Borrow(sort.gameObject, 0, 208, 436, 44); Borrow(order.gameObject, 452, 208, 268, 44);
            Borrow(list.verticalScroll, 0, 268, 720, MultiplayerTrackLayout.ViewportHeight);
            borrowed.Add(new Placement(list.VerticalScrollComponent.viewport));
            borrowed.Add(new Placement((RectTransform)list.levelListParent.transform));
            scrollbarVisibility = list.VerticalScrollComponent.verticalScrollbarVisibility;
            list.VerticalScrollComponent.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            Stretch(list.VerticalScrollComponent.viewport);
            // Scrollbars remain usable for guests; only the host edits filters.
            foreach (var control in new[] { search as Selectable, downloaded, enableQ, sort, order }) if (control != null) selectableBefore[control] = control.interactable;
            session.ChooseChart += ChooseChart; rowsKey = optionsKey = ""; remoteKey = "__unset";
            list.ViewModel.Cleared += ResetRowsLayout;
            if (session.IsHost) { list.ClearLevels(); Reload(); } else SyncGuest();
            Tick();
        }
        private void Awake()
        {
            hint = UI.Text(transform, "", 13, 0, 580, 720, 26, UI.Muted);
            UI.Text(transform, MultiplayerText.Get("난이도 범위"), 14, 0, 96, 160, 44, UI.Muted);
            UI.Text(transform, MultiplayerText.Get("Q 범위"), 14, 0, 144, 160, 44, UI.Muted);
        }
        private readonly List<Action> restoreSliders = new();
        private void ResetRowsLayout() => rowsKey = "__recreated";
        private void BorrowSlider(DiffSlider slider, float y)
        {
            Borrow(slider.gameObject, 180, y, 500, 44);
            enabledBefore[slider] = slider.enabled;
            foreach (var rect in new[] { slider.targetRectTransform, slider.minDiffImage.rectTransform, slider.maxDiffImage.rectTransform })
            {
                borrowed.Add(new Placement(rect)); rect.SetParent(slider.transform, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = rect == slider.targetRectTransform ? new Vector2(slider.MaxWidth, 16) : new Vector2(36, 36);
            }
            var position = slider.minSliderPositionX; var min = slider.SelectedMinDiff; var max = slider.SelectedMaxDiff;
            restoreSliders.Add(() => { if (slider != null) { slider.minSliderPositionX = position; slider.SelectedMaxDiff = 0; slider.Init(slider.diffPairs); slider.SelectedMinDiff = min; slider.SelectedMaxDiff = max; } });
            slider.minSliderPositionX = -slider.MaxWidth * .5f; slider.SelectedMaxDiff = 0; slider.Init(slider.diffPairs);
            slider.SelectedMinDiff = min; slider.SelectedMaxDiff = max;
        }
        private void Borrow(GameObject go, float x, float y, float w, float h)
        {
            if (go == null || borrowed.Any(p => p.Rect == go.transform)) return;
            borrowed.Add(new Placement((RectTransform)go.transform));
            go.transform.DOKill(); UI.Rect(go, transform, x, y, w, h); go.SetActive(true);
        }
        public void Unmount()
        {
            if (mounting) { if (initialization != null) StopCoroutine(initialization); mounting = false; initialization = null; RestoreInitializingCanvas(); }
            if (Active != this) return;
            CancelRequest(); session.ChooseChart -= ChooseChart;
            if (list == null) { Active = null; borrowed.Clear(); selectableBefore.Clear(); return; }
            var restoredLevels = lastHost ? list.ViewModel.LevelPrefabScripts.ToArray() : playLevels;
            list.ViewModel.Cleared -= ResetRowsLayout;
            if (LevelSelector.instance != null) LevelSelector.instance.Hide();
            list.ClearLevels();
            foreach (var pair in selectableBefore) if (pair.Key != null) pair.Key.interactable = pair.Value;
            foreach (var pair in enabledBefore) if (pair.Key != null) pair.Key.enabled = pair.Value;
            foreach (var placement in borrowed.AsEnumerable().Reverse()) placement.Restore();
            foreach (var restore in restoreSliders) restore(); restoreSliders.Clear();
            if (qGroup != null) { qGroup.alpha = savedQAlpha; if (addedQGroup) Destroy(qGroup); qGroup = null; }
            // Host changes are Play settings too; guests only restore their own view.
            list.diffSliderPGU.SelectedMinDiff = lastHost ? Main.Setting.MinDiff - 1 : savedMin;
            list.diffSliderPGU.SelectedMaxDiff = lastHost ? Main.Setting.MaxDiff - 1 : savedMax;
            list.diffSliderQ.SelectedMinDiff = lastHost ? Main.Setting.MinQDiff - 1 : savedQMin;
            list.diffSliderQ.SelectedMaxDiff = lastHost ? Main.Setting.MaxQDiff - 1 : savedQMax;
            list.VerticalScrollComponent.verticalScrollbarVisibility = scrollbarVisibility;
            downloaded.SetIsOnWithoutNotify(Main.Setting.ShowOnlyDownloaded);
            enableQ.SetIsOnWithoutNotify(Main.Setting.EnableQRange);
            search.SetTextWithoutNotify(lastHost ? list.DefaultRequest.Query : savedQuery);
            sort.SetValueWithoutNotify(Main.Setting.SortBy); order.SetValueWithoutNotify((int)Main.Setting.SortOrder);
            borrowed.Clear(); enabledBefore.Clear(); selectableBefore.Clear(); Active = null;
            list.ViewModel.AddRange(restoredLevels); list = null;
        }
        public bool CloseChartPicker()
        { if (LevelSelector.instance == null || !LevelSelector.instance.IsShow) return false; LevelSelector.instance.Hide(); return true; }
        private void OnDestroy() => Unmount();
        private void CancelRequest()
        {
            var field = AccessTools.Field(typeof(LevelListScript), "requestCancelToken");
            (field?.GetValue(list) as CancellationTokenSource)?.Cancel();
        }
        public async void Reload()
        {
            if (Active != this || !session.IsHost || session.Phase != "lobby") return;
            if (refreshing) { reloadAgain = true; return; }
            refreshing = true;
            try { await list.UpdateLevelListAsync(); }
            finally
            {
                refreshing = false;
                if (Active == this) { if (reloadAgain) { reloadAgain = false; Reload(); } else Tick(); }
            }
        }
        public void Tick()
        {
            if (Active != this || list == null) return;
            var host = session.IsHost;
            if (lastHost != host)
            {
                lastHost = host; CancelRequest(); rowsKey = optionsKey = ""; remoteKey = "__unset";
                if (host) { list.ClearLevels(); Reload(); }
            }
            var editable = host && session.Phase == "lobby";
            foreach (var component in enabledBefore.Keys) if (component != null) component.enabled = editable && enabledBefore[component];
            foreach (var control in selectableBefore.Keys) if (control != null) control.interactable = editable && selectableBefore[control];
            list.diffSliderQ.enabled = editable && enableQ.isOn && enabledBefore.TryGetValue(list.diffSliderQ, out var qEnabled) && qEnabled;
            if (qGroup != null) qGroup.alpha = enableQ.isOn ? 1 : .35f;
            if (!host) SyncGuest();
            else
            {
                var min = list.diffSliderPGU.SelectedMinDiff + 1; var max = list.diffSliderPGU.SelectedMaxDiff + 1;
                var qMin = list.diffSliderQ.SelectedMinDiff + 1; var qMax = list.diffSliderQ.SelectedMaxDiff + 1;
                var key = list.DefaultRequest.Query + "/" + sort.value + "/" + order.value + "/" + downloaded.isOn + "/" + min + "/" + max + "/" + enableQ.isOn + "/" + qMin + "/" + qMax;
                if (key != optionsKey)
                { optionsKey = key; session.SetBrowseOptions(list.DefaultRequest.Query, sort.value, order.value, downloaded.isOn, min, max, enableQ.isOn, qMin, qMax); }
                var scroll = list.VerticalScrollComponent;
                if (!refreshing && loading?.GetValue(list) is not true && editable && list.HasMore && !downloaded.isOn && scroll.verticalNormalizedPosition <= .03f)
                { list.DefaultRequest.Offset = list.ViewModel.LevelPrefabScripts.Count; Reload(); }
            }
            var rowKey = string.Join(",", list.ViewModel.LevelPrefabScripts.Select(i => i.ID));
            if (rowKey != rowsKey)
            {
                rowsKey = rowKey; CompactRows();
            }
            Highlight();
            RefreshVisibility();
            if (host && editable)
            {
                var content = (RectTransform)list.levelListParent.transform;
                var first = MultiplayerTrackLayout.FirstIndex(content.anchoredPosition.y);
                session.SetTrackWindow(list.ViewModel.LevelPrefabScripts.Skip(first).Take(7).Select(i => MultiplayerMap.Preview(i)));
            }
            hint.text = host ? MultiplayerText.Get("↑ ↓ 탐색 · 다시 클릭 / Enter 확정") : MultiplayerText.Get("방장 목록 · 검색 / 정렬 / 선택 동기화");
        }
        private void SyncGuest()
        {
            var options = session.BrowseOptions;
            search.SetTextWithoutNotify(options.Query);
            downloaded.SetIsOnWithoutNotify(options.Downloaded);
            sort.SetValueWithoutNotify(options.SortBy);
            order.SetValueWithoutNotify(options.SortOrder);
            enableQ.SetIsOnWithoutNotify(options.EnableQ);
            list.diffSliderPGU.SelectedMinDiff = Math.Max(0, options.MinDiff - 1); list.diffSliderPGU.SelectedMaxDiff = Math.Max(0, options.MaxDiff - 1);
            list.diffSliderQ.SelectedMinDiff = Math.Max(0, options.MinQ - 1); list.diffSliderQ.SelectedMaxDiff = Math.Max(0, options.MaxQ - 1);
            var key = string.Join("|", session.PreviewTracks.Select(t => t.Id + "/" + t.File));
            if (key == remoteKey) return;
            remoteKey = key; CancelRequest(); list.ViewModel.Clear();
            list.ViewModel.AddRange(session.PreviewTracks.Select(p => MultiplayerMap.FindInfo(p.Id) ?? p.DisplayInfo()).ToArray());
        }
        private void CompactRows()
        {
            var rows = AllRows;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i]; row.transform.DOKill();
                UI.Rect(row.gameObject, list.levelListParent.transform, 0, i * 84, 720, 76);
                var visual = row.visualContainer != null ? row.visualContainer.transform : row.transform;
                if (visual != row.transform) Stretch((RectTransform)visual);
                if (row.background != null) { if (row.background.transform != visual) row.background.transform.SetParent(visual, false); Stretch(row.background.rectTransform); row.background.transform.SetAsFirstSibling(); }
                if (row.leftRectangleImage != null) UI.Rect(row.leftRectangleImage.gameObject, visual, 0, 9, 3, 58);
                if (row.difficultyIcon != null) UI.Rect(row.difficultyIcon.gameObject, visual, 12, 15, 46, 46);
                CompactText(row.artistAndSongText, visual, 70, 7, 638, 32, 19);
                CompactText(row.creatorText, visual, 70, 40, 420, 25, 13);
                CompactText(row.totalClearsT, visual, 550, 47, 36, 20, 10);
                CompactText(row.totalClearsText, visual, 594, 44, 44, 23, 12);
                CompactText(row.totalLikesText, visual, 667, 44, 40, 23, 12);
                if (row.likeImage != null) UI.Rect(row.likeImage.gameObject, visual, 649, 48, 13, 13);
                foreach (var button in new[] { row.folderButton, row.favoriteButton, row.addToFolderButton, row.removeLevelButton }) button?.SetActive(false);
                var allowed = new HashSet<Image>(new[] { row.background, row.difficultyIcon, row.leftRectangleImage, row.likeImage }.Where(i => i != null));
                foreach (var icon in row.curationIcons ?? Array.Empty<Image>()) if (icon != null && icon.sprite != null) allowed.Add(icon);
                foreach (var image in row.GetComponentsInChildren<Image>(true)) if (!allowed.Contains(image)) image.enabled = false;
                foreach (var selectable in row.GetComponentsInChildren<Selectable>(true)) selectable.interactable = false;
                for (var c = 0; row.curationIcons != null && c < row.curationIcons.Length; c++) if (row.curationIcons[c] != null) UI.Rect(row.curationIcons[c].gameObject, visual, 500 + c * 19, 47, 16, 16);
            }
            var content = (RectTransform)list.levelListParent.transform;
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = new Vector2(0, MultiplayerTrackLayout.ContentHeight(rows.Length));
            RefreshVisibility();
        }
        internal void RefreshVisibility()
        {
            if (list == null || Active != this) return;
            var content = (RectTransform)list.levelListParent.transform;
            var scrollY = Mathf.Max(0, content.anchoredPosition.y); var height = list.VerticalScrollComponent.viewport.rect.height;
            var rows = AllRows;
            for (var i = 0; i < rows.Length; i++)
            { var visible = MultiplayerTrackLayout.Visible(i, scrollY, height); if (rows[i].gameObject.activeSelf != visible) rows[i].gameObject.SetActive(visible); }
        }
        private static void CompactText(TMP_Text text, Transform parent, float x, float y, float w, float h, float size)
        { if (text == null) return; UI.Rect(text.gameObject, parent, x, y, w, h); text.fontSize = size; text.enableAutoSizing = false; text.enableWordWrapping = false; text.overflowMode = TextOverflowModes.Ellipsis; text.alignment = TextAlignmentOptions.MidlineLeft; }
        private static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f); rect.offsetMin = rect.offsetMax = Vector2.zero; rect.localScale = Vector3.one; }
        public void Click(LevelPrefabScript row)
        {
            if (!session.IsHost || session.Phase != "lobby") return;
            if (session.BrowsingMap?.Id == row.levelInfo.ID) session.ConfirmLevel(row.levelInfo);
            else PublishFocus(row.levelInfo.ID);
        }
        private void PublishFocus(int id)
        {
            var levels = list.ViewModel.LevelPrefabScripts; var index = levels.FindIndex(i => i.ID == id);
            if (index < 0) return;
            var file = session.BrowsingMap?.Id == id ? session.BrowsingMap.File : "";
            session.PreviewLevel(levels[index], file, levels.Skip(Math.Max(0, index - 3)).Take(7).Select(i => MultiplayerMap.Preview(i)));
        }
        private int highlightedId = -1;
        private void Highlight()
        {
            var id = session.BrowsingMap?.Id ?? -1;
            var rows = AllRows;
            var focusIndex = -1;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i]; var isSelected = row.levelInfo.ID == id;
                if ((bool)selected.GetValue(row) != isSelected)
                {
                    selected.SetValue(row, isSelected);
                    if (row.background != null) { var color = row.background.color; color.a = isSelected ? 75f / 255f : 20f / 255f; row.background.DOKill(); row.background.DOColor(color, .22f).SetUpdate(true); }
                }
                if (isSelected) focusIndex = i;
            }
            if (highlightedId != id && focusIndex >= 0)
            {
                highlightedId = id; var content = (RectTransform)list.levelListParent.transform;
                var max = Mathf.Max(0, content.rect.height - list.VerticalScrollComponent.viewport.rect.height);
                content.DOKill(); content.DOAnchorPosY(Mathf.Clamp(focusIndex * 84 - 155, 0, max), .22f).SetUpdate(true);
            }
        }
        public void Navigate(int delta)
        {
            if (!session.IsHost || session.Phase != "lobby") return;
            var levels = list.ViewModel.LevelPrefabScripts; if (levels.Count == 0) return;
            var index = levels.FindIndex(i => i.ID == session.BrowsingMap?.Id);
            PublishFocus(levels[(index + delta + levels.Count) % levels.Count].ID);
        }
        public void Confirm()
        {
            var info = session.BrowsingMap == null ? null : FindInfo(session.BrowsingMap.Id);
            if (info != null) session.ConfirmLevel(info); else session.SetStatus(MultiplayerText.Get("목록에서 맵을 먼저 고르세요"));
        }
        private void ChooseChart(LevelListInfoElementJson info, string[] files)
        {
            var selector = LevelSelector.instance;
            if (selector == null) { session.SetStatus(MultiplayerText.Get("채보 선택 창을 찾을 수 없습니다")); return; }
            if (!borrowed.Any(p => p.Rect == selector.transform)) borrowed.Add(new Placement((RectTransform)selector.transform));
            selector.transform.SetParent(transform.root.GetComponentInChildren<Canvas>().transform, false);
            selector.transform.SetAsLastSibling(); selector.LevelInfo = info; selector.LoadLevels(files.Select(file => new DirectLevel.LevelDownloader.DownloadedLevel(new System.IO.FileInfo(file).Length, file)).ToList(), info);
        }
        internal sealed class Placement
        {
            public readonly RectTransform Rect;
            private readonly Transform parent;
            private readonly bool hadParent;
            private readonly Scene scene;
            private readonly int sibling;
            private readonly Vector2 min, max, pivot, size, position;
            private readonly Vector3 scale;
            private readonly bool active;
            public Placement(RectTransform rect)
            { Rect = rect; parent = rect.parent; hadParent = parent != null; scene = rect.gameObject.scene; sibling = rect.GetSiblingIndex(); min = rect.anchorMin; max = rect.anchorMax; pivot = rect.pivot; size = rect.sizeDelta; position = rect.anchoredPosition; scale = rect.localScale; active = rect.gameObject.activeSelf; }
            public void Restore()
            {
                if (Rect == null || hadParent && parent == null) return;
                Rect.DOKill(); Rect.SetParent(parent, false);
                if (!hadParent && scene.IsValid() && scene.isLoaded) SceneManager.MoveGameObjectToScene(Rect.gameObject, scene);
                Rect.SetSiblingIndex(sibling); Rect.anchorMin = min; Rect.anchorMax = max; Rect.pivot = pivot; Rect.sizeDelta = size; Rect.anchoredPosition = position; Rect.localScale = scale; Rect.gameObject.SetActive(active);
            }
        }
    }
    [HarmonyPatch(typeof(LevelPrefabScript), nameof(LevelPrefabScript.InfoButtonClick))]
    internal static class MultiplayerNativeTrackClick
    { static bool Prefix(LevelPrefabScript __instance) { var bridge = MultiplayerNativeTracks.Active; if (bridge == null || !bridge.Owns(__instance)) return true; bridge.Click(__instance); return false; } }
    [HarmonyPatch(typeof(LevelPrefabScript), nameof(LevelPrefabScript.PlayButtonClick))]
    internal static class MultiplayerNativeTrackPlay
    { static bool Prefix(LevelPrefabScript __instance) { var bridge = MultiplayerNativeTracks.Active; if (bridge == null || !bridge.Owns(__instance)) return true; bridge.Confirm(); return false; } }
    [HarmonyPatch(typeof(LevelListScript), "Update")]
    internal static class MultiplayerNativeListUpdate
    { static bool Prefix(LevelListScript __instance) => MultiplayerNativeTracks.Active == null || !MultiplayerNativeTracks.Active.OwnsList(__instance); }
    [HarmonyPatch(typeof(LevelListScript), nameof(LevelListScript.Start))]
    internal static class MultiplayerNativeListStarted
    { static void Postfix(LevelListScript __instance) => MultiplayerNativeTracks.StartedLists.Add(__instance.GetInstanceID()); }
    [HarmonyPatch]
    internal static class MultiplayerNativeSliderStarted
    {
        static IEnumerable<MethodBase> TargetMethods()
        { yield return AccessTools.Method(typeof(DiffSliderPGU), nameof(DiffSliderPGU.Start)); yield return AccessTools.Method(typeof(DiffSliderQuantum), nameof(DiffSliderQuantum.Start)); }
        static bool Prefix(DiffSlider __instance) => MultiplayerSliderLifecycle.RunNativeStart(__instance, MultiplayerNativeTracks.Active?.OwnsSlider(__instance) == true);
    }
    [HarmonyPatch(typeof(LevelListScript), "OnScrollRectChanged")]
    internal static class MultiplayerNativeScrollVisibility
    {
        static bool Prefix(LevelListScript __instance)
        { var bridge = MultiplayerNativeTracks.Active; if (bridge == null || !bridge.OwnsList(__instance)) return true; bridge.RefreshVisibility(); return false; }
    }
    [HarmonyPatch(typeof(SelectLevelPrefabScript), nameof(SelectLevelPrefabScript.OnPointerClick))]
    internal static class MultiplayerChartClick
    {
        static bool Prefix(LevelListInfoElementJson ____levelInfo, string ____fullPath)
        { if (MultiplayerNativeTracks.Active == null) return true; var session = SteamMultiplayerSession.Instance; if (session.IsHost && session.Phase == "lobby") session.SetSelectedLevel(____levelInfo, ____fullPath); LevelSelector.instance.Hide(); return false; }
    }
}
