using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DG.Tweening;
using TMPro;
using TUFHelper.Utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UI = TUFHelper.Multiplayer.MultiplayerUI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerLobbyView : MonoBehaviour
    {
        private static MultiplayerLobbyView instance;
        private SteamMultiplayerSession session;
        private GameObject root, room, welcome, picker, roomTools;
        private TMP_Text status, identity, phase, roomCode, members, readyCount, footerHint;
        private TMP_Text song, artist, creator, difficulty, mapCheck, coverHint, mapStats;
        private TMP_Text welcomeStatus;
        private MultiplayerResultsView results;
        public static bool ShowingResults => Visible && instance.results != null && instance.results.gameObject.activeSelf;
        private Image cover, diffIcon, difficultyLine;
        private TMP_InputField lobbyCode, chatInput;
        private RectTransform chatContent, playerContent;
        private ScrollRect chatScroll;
        private Button readyButton, startButton, selectButton, createButton, joinButton, loginButton, verifyButton;
        private readonly Dictionary<ulong, PlayerRow> rows = new();
        private readonly List<GameObject> emptySlots = new();
        private string previousChat = "", previousMap = "", previousPhase = "";
        private bool previousInLobby;
        private Texture2D coverTexture;
        private Sprite coverSprite;
        private Image backdrop;
        private Image automaticRoomLine;
        private Image nativeBar;
        private MultiplayerTrackPreview trackPreview;
        private MultiplayerNativeTracks nativeTracks;
        private MultiplayerAutoTracks autoTracks;
        private readonly List<Button> autoRoomButtons = new();
        private readonly List<TMP_Text> autoRoomCounts = new(), autoRoomStatuses = new();
        private GameObject nativeBottom, originalBottom;
        private readonly List<MultiplayerNativeTracks.Placement> footerPlacements = new();
        private readonly List<(GameObject Object, bool Active)> footerChildren = new();
        private readonly List<Action> restoreFooterVisuals = new();
        private Button nativeBack;
        private Button.ButtonClickedEvent nativeBackEvent;
        private Canvas footerCanvas;
        private bool footerOverrideSorting;
        private Button copyButton, inviteButton, leaveButton, refreshRoomsButton, backButton;
        private TMP_InputField roomName;
        private Toggle publicToggle;
        private RectTransform roomsContent;
        private TMP_Text roomsStatus;
        private string roomsSignature = "";
        private float nextRoomSearch;
        private TUFHelperLanguage builtLanguage;
        private static int lastBackFrame = -1;
        public static bool Visible => instance != null && instance.root.activeSelf;
        public static bool CanCaptureReadyInput => !Visible && lastBackFrame != Time.frameCount;
        public static bool RouteBack()
        {
            if (lastBackFrame == Time.frameCount) return true;
            if (SteamMultiplayerSession.Instance?.MatchActive == true && ADOBase.isScnGame) return true;
            if (!Visible) return false;
            if (instance.nativeTracks.CloseChartPicker()) { lastBackFrame = Time.frameCount; return true; }
            instance.BackToMenu(); return true;
        }

        public static void Open()
        {
            SteamMultiplayerSession.Initialize();
            if (instance == null)
            {
                var go = new GameObject("TUFHelper Multiplayer"); DontDestroyOnLoad(go);
                instance = go.AddComponent<MultiplayerLobbyView>();
            }
            if (instance.builtLanguage != LanguageManager.CurrentLanguage) instance.RebuildLanguage();
            var front = FrontPageScript.instance;
            if (front != null)
            {
                front.frontPageObject?.SetActive(false); front.playCanvasObject?.SetActive(false); front.packsCanvasObject?.SetActive(false);
            }
            if (instance.session.InLobby && instance.session.Phase == "lobby" && !instance.session.IsMapAvailable) instance.session.RecheckMap();
            instance.BindNativeScene(); instance.Refresh();
            if (!instance.root.activeSelf)
            {
                instance.root.SetActive(true);
                var group = instance.root.GetComponent<CanvasGroup>(); group.DOKill(); group.alpha = 0;
                group.DOFade(1, .26f).SetEase(Ease.OutCubic).SetUpdate(true);
                instance.Refresh();
            }
        }
        public static void Hide()
        {
            if (instance == null) return;
            instance.root.GetComponent<CanvasGroup>().DOKill(); instance.root.SetActive(false);
            if (instance.picker != null) Destroy(instance.picker);
            instance.trackPreview.Stop();
            try { instance.nativeTracks.Unmount(); }
            finally { instance.ReleaseNativeBar(); }
        }
        public static void Close() { if (instance != null) Destroy(instance.gameObject); }
        private void Awake()
        {
            instance = this; session = SteamMultiplayerSession.Instance;
            UI.BindTheme(); builtLanguage = LanguageManager.CurrentLanguage; Build(); trackPreview = root.AddComponent<MultiplayerTrackPreview>(); root.SetActive(false); session.Changed += Refresh;
        }
        private void RebuildLanguage()
        {
            Hide(); ReleaseCover(); Destroy(root.transform.parent.gameObject);
            rows.Clear(); emptySlots.Clear(); autoRoomButtons.Clear(); autoRoomCounts.Clear(); autoRoomStatuses.Clear(); previousChat = previousMap = previousPhase = ""; roomsSignature = ""; previousInLobby = false;
            builtLanguage = LanguageManager.CurrentLanguage; Build(); trackPreview = root.AddComponent<MultiplayerTrackPreview>(); root.SetActive(false);
        }
        private void OnDestroy()
        {
            if (session != null) session.Changed -= Refresh;
            foreach (var tweenTarget in GetComponentsInChildren<Transform>(true)) tweenTarget.DOKill();
            foreach (var graphic in GetComponentsInChildren<Graphic>(true)) graphic.DOKill();
            nativeTracks?.Unmount(); ReleaseNativeBar(); ReleaseCover(); UI.ReleaseTheme(); if (instance == this) instance = null;
        }
        private void Update()
        {
            if (root.activeSelf)
            {
                if (originalBottom == null && FrontPageScript.instance != null) BindNativeScene();
                foreach (var child in footerChildren)
                    if (child.Object != null && child.Object.name != "ExitButton" && child.Object.activeSelf) child.Object.SetActive(false);
                nativeTracks.Tick();
                if (!session.InLobby && session.IsSteamAvailable && Time.unscaledTime >= nextRoomSearch)
                { nextRoomSearch = Time.unscaledTime + 3; session.RefreshPublicRooms(); }
            }
            if (root.activeSelf && session.InLobby && !session.IsAutomatic && session.IsHost && session.Phase == "lobby" && !chatInput.isFocused && !nativeTracks.Typing)
            {
                if (UnityEngine.Input.GetKeyDown(KeyCode.DownArrow)) nativeTracks.Navigate(1);
                if (UnityEngine.Input.GetKeyDown(KeyCode.UpArrow)) nativeTracks.Navigate(-1);
            }
            if (root.activeSelf && session.InLobby && !session.IsAutomatic && session.Phase == "lobby" && !chatInput.isFocused && !nativeTracks.Typing && UnityEngine.Input.GetKeyDown(KeyCode.F5))
            { if (session.IsHost && session.CanStart) session.StartMatch(); else session.ToggleReady(); }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F8))
            { if (root.activeSelf) BackToMenu(); else if (session.InLobby) Open(); }
            if (root.activeSelf && !session.MatchActive && UnityEngine.Input.GetKeyDown(KeyCode.Escape) && FrontPageScript.instance == null)
            {
                if (picker != null) Destroy(picker);
                else if (!chatInput.isFocused && !lobbyCode.isFocused) BackToMenu();
            }
        }
        private void BackToMenu()
        {
            lastBackFrame = Time.frameCount;
            if (session.InLobby)
            {
                if (session.MatchActive) { FrontPageScript.isFirstRun = true; session.ReturnToLobby(); session.LeaveLobby(); return; }
                session.LeaveLobby();
            }
            Hide(); var front = FrontPageScript.instance;
            if (front != null) UITransition.ShowFront(front.frontPageObject);
        }
        private void Build()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 400;
            var scaler = canvasGo.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (EventSystem.current == null) new GameObject("Multiplayer EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform);
            root = UI.Panel(canvasGo.transform, "Multiplayer", 0, 0, 1920, 1080, Color.clear).gameObject;
            var rootRect = (RectTransform)root.transform; rootRect.anchorMin = rootRect.anchorMax = rootRect.pivot = new Vector2(.5f, .5f); rootRect.anchoredPosition = Vector2.zero;
            root.AddComponent<CanvasGroup>();
            backdrop = UI.Panel(root.transform, "Backdrop", 0, 0, 1920, 1080, new Color(.094f, .102f, .133f, .22f)); backdrop.raycastTarget = true;
            // Stretch only the backdrop. The content always fits the original 1920x1080 canvas.
            var backdropRect = backdrop.rectTransform; backdropRect.anchorMin = Vector2.zero; backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = new Vector2(-10000, -10000); backdropRect.offsetMax = new Vector2(10000, 10000);
            var shape = UI.Icon(root.transform, "Background/rombus.png", 1320, -290, 1100, new Color(.647f, .718f, 1f, .018f)); shape.rectTransform.localRotation = Quaternion.Euler(0, 0, 12);
            UI.Text(root.transform, "Multiplayer", 46, 64, 57, 650, 68);
            identity = UI.Text(root.transform, "", 20, 1300, 58, 556, 32); identity.alignment = TextAlignmentOptions.MidlineRight;
            phase = UI.Text(root.transform, "", 14, 1370, 104, 486, 26, UI.Blue); phase.alignment = TextAlignmentOptions.MidlineRight;
            UI.Rule(root.transform, 64, 180, 1792);
            roomTools = Container(root.transform, "Room controls", 0, 0, 1920, 1080);
            roomCode = UI.Text(roomTools.transform, "", 15, 64, 198, 1792, 34, UI.Muted);
            automaticRoomLine = UI.Panel(roomTools.transform, "Automatic room color", 64, 238, 1792, 3, Color.clear);
            BuildWelcome(); BuildRoom();
            var resultsRoot = Container(root.transform, "Multiplayer results", 0, 0, 1920, 940); results = resultsRoot.AddComponent<MultiplayerResultsView>(); resultsRoot.SetActive(false);
            UI.Rule(root.transform, 64, 940, 1792);
            nativeBar = UI.Panel(root.transform, "TUF bottom bar", 0, 1000, 1920, 80, new Color(.08f, .09f, .12f, .8f));
            status = UI.Text(root.transform, "", 16, 64, 952, 1792, 28, UI.Ink);
            backButton = UI.Button(root.transform, "Back", 36, 1012, 174, 56, BackToMenu, false, "back_arrow.png");
            copyButton = UI.Button(root.transform, MultiplayerText.Get("ID 복사"), 230, 1012, 156, 56, () => { GUIUtility.systemCopyBuffer = session.LobbyCode; session.SetStatus(MultiplayerText.Get("로비 ID를 복사했습니다")); }, false, "copy_link.png");
            inviteButton = UI.Button(root.transform, MultiplayerText.Get("친구 초대"), 400, 1012, 174, 56, session.InviteFriends, false, "network.png");
            leaveButton = UI.Button(root.transform, MultiplayerText.Get("방 나가기"), 588, 1012, 174, 56, () => { if (session.MatchActive) session.ReturnToLobby(); session.LeaveLobby(); });
            footerHint = UI.Text(root.transform, "", 13, 782, 1020, 290, 42, UI.Muted);
            selectButton = UI.Button(root.transform, MultiplayerText.Get("맵 확정"), 1088, 1012, 206, 56, ConfirmTrack, true, "checkmark.png");
            readyButton = UI.Button(root.transform, MultiplayerText.Get("준비"), 1310, 1012, 218, 56, session.ToggleReady, false, "checkmark.png");
            startButton = UI.Button(root.transform, MultiplayerText.Get("시작"), 1544, 1012, 312, 56, () => { if (session.ResultsReady && session.IsHost) session.NewRound(); else if (ADOBase.isScnGame && session.MatchActive) session.ReturnToLobby(); else session.StartMatch(); }, true, "play.png");
        }
        private static GameObject Container(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name); UI.Rect(go, parent, x, y, w, h); return go;
        }
        private void BuildWelcome()
        {
            welcome = Container(root.transform, "Multiplayer entrance", 0, 0, 1920, 1080);
            for (var i = 0; i < MultiplayerAutoRoom.All.Length; i++)
            {
                var definition = MultiplayerAutoRoom.All[i];
                var button = UI.Button(welcome.transform, "", 64 + i * 604, 204, 584, 112, () => { _ = session.JoinAutomaticRoom(definition.Kind); });
                ColorUtility.TryParseHtmlString(definition.LineColor, out var line);
                UI.Panel(button.transform, "Room line", 0, 0, 584, 4, line);
                UI.Icon(button.transform, "network.png", 22, 28, 28, UI.Blue);
                UI.Text(button.transform, definition.Name, 26, 66, 19, 358, 42);
                autoRoomCounts.Add(RightText(button.transform, "0/250", 20, 430, 20, 130, 40, UI.Ink));
                autoRoomStatuses.Add(UI.Text(button.transform, "", 14, 66, 67, 494, 30, UI.Muted));
                autoRoomButtons.Add(button);
            }
            Section(welcome.transform, "network.png", MultiplayerText.Get("방 목록"), 64, 348, 940);
            roomsStatus = UI.Text(welcome.transform, "", 15, 64, 405, 720, 34, UI.Muted);
            refreshRoomsButton = UI.Button(welcome.transform, MultiplayerText.Get("새로고침"), 820, 394, 204, 52, session.RefreshPublicRooms);
            UI.Text(welcome.transform, "ROOM / TRACK", 12, 92, 460, 740, 25, UI.Muted);
            UI.Text(welcome.transform, "PLAYERS", 12, 878, 460, 122, 25, UI.Muted);
            UI.Scroll(welcome.transform, 64, 500, 960, 414, out roomsContent);
            var card = UI.Panel(welcome.transform, "Join room", 1060, 348, 796, 566, UI.Surface, true);
            UI.Text(card.transform, MultiplayerText.Get("방 만들기"), 30, 40, 24, 716, 50);
            welcomeStatus = UI.Text(card.transform, "", 16, 40, 79, 716, 45, UI.Muted);
            roomName = UI.Input(card.transform, MultiplayerText.Get("방 이름"), 40, 126, 716, 48); roomName.characterLimit = 48;
            var toggleGo = new GameObject("Public room", typeof(RectTransform), typeof(Toggle)); UI.Rect(toggleGo, card.transform, 40, 186, 716, 40);
            publicToggle = toggleGo.GetComponent<Toggle>();
            var toggleBackground = UI.Panel(toggleGo.transform, "Checkbox", 0, 5, 30, 30, UI.Surface, true);
            var check = UI.Icon(toggleBackground.transform, "checkmark.png", 5, 5, 20, UI.Blue);
            publicToggle.targetGraphic = toggleBackground; publicToggle.graphic = check; publicToggle.isOn = true;
            var visibilityText = UI.Text(toggleGo.transform, MultiplayerText.Get("공개 방 · 방 목록에 표시"), 17, 44, 0, 660, 40, UI.Blue);
            publicToggle.onValueChanged.AddListener(v => visibilityText.text = v ? MultiplayerText.Get("공개 방 · 방 목록에 표시") : MultiplayerText.Get("비공개 방 · 초대 또는 ID로 참가"));
            createButton = UI.Button(card.transform, MultiplayerText.Get("새로운 방 만들기"), 40, 240, 716, 54, () => session.CreateLobby(roomName.text, publicToggle.isOn), true, "network.png");
            UI.Rule(card.transform, 40, 316, 716);
            UI.Text(card.transform, MultiplayerText.Get("초대 ID로 참가"), 20, 40, 330, 716, 40);
            lobbyCode = UI.Input(card.transform, MultiplayerText.Get("로비 ID 붙여넣기"), 40, 384, 508, 54); lobbyCode.characterLimit = 20; lobbyCode.contentType = TMP_InputField.ContentType.IntegerNumber;
            joinButton = UI.Button(card.transform, MultiplayerText.Get("참가"), 564, 384, 192, 54, () => session.JoinLobby(lobbyCode.text), false, "play.png");
            lobbyCode.onSubmit.AddListener(_ => { if (session.IsSteamAvailable) session.JoinLobby(lobbyCode.text); });
            loginButton = UI.Button(card.transform, MultiplayerText.Get("TUF 로그인"), 40, 480, 244, 46, () => { if (TufOAuthService.IsSignedIn) TufOAuthService.Logout(); else _ = TufOAuthService.LoginAsync(session.SetStatus); });
        }
        private void BindNativeScene()
        {
            var front = FrontPageScript.instance;
            // Search the scene so sibling canvases and reparented UI are handled.
            var source = front == null ? null : front.gameObject.scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "BottomPanel");
            if (source != null && originalBottom != source.gameObject)
            {
                ReleaseNativeBar(); originalBottom = nativeBottom = source.gameObject;
                footerPlacements.Add(new MultiplayerNativeTracks.Placement((RectTransform)source));
                footerCanvas = source.GetComponent<Canvas>();
                if (footerCanvas != null) { footerOverrideSorting = footerCanvas.overrideSorting; footerCanvas.overrideSorting = false; }
                nativeBack = source.Find("ExitButton")?.GetComponent<Button>();
                foreach (Transform child in source)
                {
                    footerChildren.Add((child.gameObject, child.gameObject.activeSelf));
                    if (child.name != "ExitButton")
                    {
                        var group = child.GetComponent<CanvasGroup>(); var added = group == null;
                        group ??= child.gameObject.AddComponent<CanvasGroup>();
                        var alpha = group.alpha; var blocks = group.blocksRaycasts; var interactable = group.interactable;
                        restoreFooterVisuals.Add(() => { if (group == null) return; group.alpha = alpha; group.blocksRaycasts = blocks; group.interactable = interactable; if (added) Destroy(group); });
                        group.alpha = 0; group.blocksRaycasts = group.interactable = false;
                    }
                    child.gameObject.SetActive(child.name == "ExitButton");
                }
                UI.Rect(nativeBottom, root.transform, 0, 1000, 1920, 80); nativeBottom.transform.SetAsLastSibling(); nativeBottom.SetActive(true);
                // Native buttons may use EventTrigger rather than UI.Button;
                // their existing MiscScript callback routes through RouteBack.
                if (source.Find("ExitButton") != null) backButton.gameObject.SetActive(false);
                if (nativeBack != null)
                {
                    nativeBackEvent = nativeBack.onClick; nativeBack.onClick = new Button.ButtonClickedEvent(); nativeBack.onClick.AddListener(BackToMenu);
                    backButton.gameObject.SetActive(false);
                }
                // The live native bar owns the multiplayer actions; restore its
                // hierarchy and original events before returning to Play/menu.
                foreach (var button in new[] { copyButton, inviteButton, leaveButton, selectButton, readyButton, startButton })
                {
                    var rect = (RectTransform)button.transform; footerPlacements.Add(new MultiplayerNativeTracks.Placement(rect));
                    var position = rect.anchoredPosition; var size = rect.sizeDelta;
                    UI.Rect(button.gameObject, nativeBottom.transform, position.x, -position.y - 1000, size.x, size.y);
                    if (nativeBack != null)
                    {
                        var image = button.GetComponent<Image>(); var original = nativeBack.targetGraphic as Image;
                        if (original != null) { image.sprite = original.sprite; image.type = original.type; image.material = original.material; }
                        var palette = nativeBack.colors; palette.disabledColor = button.colors.disabledColor; button.colors = palette;
                    }
                }
                nativeBar.gameObject.SetActive(false);
                Main.Logger?.Log("[Multiplayer UI] Bound native bottom bar; menu-only actions hidden.");
            }
            backdrop.color = new Color(.094f, .102f, .133f, front == null ? .95f : .22f);
        }
        private void ReleaseNativeBar()
        {
            if (nativeBack != null && nativeBackEvent != null) nativeBack.onClick = nativeBackEvent;
            foreach (var placement in footerPlacements.AsEnumerable().Reverse()) placement.Restore(); footerPlacements.Clear();
            if (footerCanvas != null) footerCanvas.overrideSorting = footerOverrideSorting; footerCanvas = null;
            foreach (var child in footerChildren) if (child.Object != null) child.Object.SetActive(child.Active); footerChildren.Clear();
            foreach (var restore in restoreFooterVisuals) restore(); restoreFooterVisuals.Clear();
            nativeBack = null; nativeBackEvent = null; nativeBottom = originalBottom = null;
            if (backButton != null) backButton.gameObject.SetActive(true);
            if (nativeBar != null) nativeBar.gameObject.SetActive(true);
        }
        private void RenderRooms()
        {
            roomsStatus.text = MultiplayerText.Get(session.RoomSearchStatus); refreshRoomsButton.interactable = session.IsSteamAvailable && !session.SearchingRooms;
            var key = session.Authenticated + "|" + string.Join("|", session.PublicRooms.Select(r => r.Id + "/" + r.Name + "/" + r.Track + "/" + r.Members));
            if (key == roomsSignature) return; roomsSignature = key;
            foreach (Transform child in roomsContent) Destroy(child.gameObject);
            for (var i = 0; i < session.PublicRooms.Count; i++)
            {
                var item = session.PublicRooms[i];
                var button = UI.Button(roomsContent, "", 0, i * 94, 960, 82, () => session.JoinLobby(item.Id.ToString())); button.interactable = session.Authenticated;
                UI.Icon(button.transform, "network.png", 20, 26, 28, UI.Blue);
                UI.Text(button.transform, item.Name, 23, 70, 9, 690, 34);
                UI.Text(button.transform, item.Host + "  /  " + item.Track, 14, 70, 47, 690, 25, UI.Muted);
                var count = UI.Text(button.transform, item.Members + " / " + item.Capacity, 23, 784, 8, 150, 66, UI.Blue); count.alignment = TextAlignmentOptions.Center;
            }
            roomsContent.sizeDelta = new Vector2(0, Mathf.Max(414, session.PublicRooms.Count * 94));
        }
        private void BuildRoom()
        {
            room = Container(root.transform, "Room", 0, 0, 1920, 940);
            UI.Panel(room.transform, "Map divider", 550, 276, 1, 638, UI.LineColor);
            UI.Panel(room.transform, "Players divider", 1340, 276, 1, 638, UI.LineColor);
            Section(room.transform, "music_icon.png", "Level", 64, 260, 450);
            var shell = UI.Panel(room.transform, "Level and chat", 64, 324, 450, 590, new Color(.647f,.718f,1,.035f), true);
            var hero = UI.Panel(room.transform, "Selected level cover", 64, 324, 450, 150, UI.Surface, true); hero.gameObject.AddComponent<RectMask2D>();
            cover = UI.Panel(hero.transform, "Cover", 0, 0, 450, 150, new Color(1, 1, 1, .85f)); cover.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.rectTransform.anchorMin = cover.rectTransform.anchorMax = cover.rectTransform.pivot = new Vector2(.5f,.5f); cover.rectTransform.anchoredPosition = Vector2.zero;
            var shade = UI.Panel(hero.transform, "Cover shade", 0, 0, 450, 150, new Color(.094f,.102f,.133f,.65f)); shade.sprite = UI.Sprite("Gradient.png");
            coverHint = UI.Text(hero.transform, "SELECT YOUR NEXT LEVEL", 17, 24, 12, 402, 82, UI.Muted); coverHint.alignment = TextAlignmentOptions.Center;
            diffIcon = UI.Icon(hero.transform, "DiffIcons/Unknown.png", 20, 102, 34, Color.white);
            difficulty = UI.Text(hero.transform, "", 18, 68, 102, 358, 34);
            difficultyLine = UI.Panel(room.transform, "Difficulty accent", 64, 474, 450, 3, UI.Blue);
            song = UI.Text(room.transform, MultiplayerText.Get("방장이 레벨을 선택하세요"), 26, 82, 489, 414, 50); song.enableWordWrapping = true; song.alignment = TextAlignmentOptions.TopLeft;
            song.enableAutoSizing = true; song.fontSizeMin = 20; song.fontSizeMax = 26;
            artist = UI.Text(room.transform, "", 18, 82, 545, 414, 26, UI.Muted);
            creator = UI.Text(room.transform, "", 13, 82, 575, 414, 21, UI.Muted);
            mapStats = UI.Text(room.transform, "", 12, 82, 600, 414, 21, UI.Muted);
            verifyButton = UI.Button(room.transform, "", 82, 625, 414, 30, session.RecheckMap, false, "checkmark.png"); verifyButton.GetComponent<Image>().color = Color.clear;
            mapCheck = verifyButton.GetComponentInChildren<TMP_Text>(); mapCheck.fontSize = 12; mapCheck.alignment = TextAlignmentOptions.MidlineLeft;
            UI.Rule(shell.transform, 18, 340, 414);
            UI.Icon(shell.transform, "discord.png", 18, 355, 20, UI.Blue); UI.Text(shell.transform, "Room chat", 18, 52, 347, 362, 36);
            chatScroll = UI.Scroll(room.transform, 82, 716, 414, 128, out chatContent);
            chatInput = UI.Input(room.transform, MultiplayerText.Get("메시지 입력…"), 82, 856, 354, 44); chatInput.characterLimit = 180; chatInput.onSubmit.AddListener(_ => SendChat());
            UI.Button(room.transform, "", 448, 856, 48, 44, SendChat, true, "play.png");
            Section(room.transform, "list.png", "Tracks", 584, 260, 720);
            var trackArea = Container(room.transform, "Native Play tracks", 584, 324, 720, 606); nativeTracks = trackArea.AddComponent<MultiplayerNativeTracks>();
            var autoArea = Container(room.transform, "Automatic track roulette", 584, 324, 720, 606); autoTracks = autoArea.AddComponent<MultiplayerAutoTracks>(); autoArea.SetActive(false);
            Section(room.transform, "leaderboard.png", "Players", 1374, 260, 482);
            members = UI.Text(room.transform, "", 14, 1666, 264, 190, 36, UI.Muted); members.alignment = TextAlignmentOptions.MidlineRight;
            UI.Scroll(room.transform, 1374, 360, 482, 552, out playerContent);
            readyCount = UI.Text(room.transform, "", 13, 1374, 916, 482, 24, UI.Muted);
        }

        private static void Section(Transform parent, string icon, string title, float x, float y, float w)
        { UI.Icon(parent, icon, x, y + 7, 24, UI.Blue); UI.Text(parent, title, 24, x + 42, y, w - 42, 42); }
        private static TMP_Text RightText(Transform parent, string value, float size, float x, float y, float w, float h, Color color)
        { var text = UI.Text(parent, value, size, x, y, w, h, color); text.alignment = TextAlignmentOptions.MidlineRight; return text; }
        private void SendChat()
        {
            if (string.IsNullOrWhiteSpace(chatInput.text)) return;
            session.SendChat(chatInput.text); chatInput.text = ""; chatInput.ActivateInputField();
        }
        private void Refresh()
        {
            if (root == null || session == null) return;
            var joined = session.InLobby;
            var showingResults = session.ResultsReady;
            var automatic = session.IsAutomatic;
            automaticRoomLine.gameObject.SetActive(automatic);
            if (automatic && ColorUtility.TryParseHtmlString(session.AutomaticRoom.LineColor, out var roomColor)) automaticRoomLine.color = roomColor;
            welcome.SetActive(!joined); room.SetActive(joined && !showingResults); results.gameObject.SetActive(showingResults); roomTools.SetActive(joined);
            readyButton.gameObject.SetActive(joined && !showingResults && !automatic); startButton.gameObject.SetActive(joined && !automatic);
            selectButton.gameObject.SetActive(joined && !showingResults && !automatic); copyButton.gameObject.SetActive(joined && !showingResults); inviteButton.gameObject.SetActive(joined && !showingResults); leaveButton.gameObject.SetActive(joined);
            autoTracks.gameObject.SetActive(joined && !showingResults && automatic);
            nativeTracks.gameObject.SetActive(!automatic);
            for (var i = 0; i < autoRoomButtons.Count; i++)
            {
                autoRoomButtons[i].interactable = session.IsSteamAvailable && session.Authenticated;
                session.AutomaticRooms.TryGetValue(MultiplayerAutoRoom.All[i].Kind, out var summary);
                autoRoomCounts[i].text = (summary?.Members ?? 0) + "/250";
                autoRoomStatuses[i].text = MultiplayerAutoRoom.StatusText(summary?.Phase) + (MultiplayerAutoRoom.InGame(summary?.Phase) ? " · " + MultiplayerText.Get("다음 판 예약") : "");
            }
            identity.text = session.Authenticated ? session.LocalName + "  /  TUF" : "";
            phase.text = !joined ? "" : session.IsQueuedForNextRound ? MultiplayerText.Get("게임 진행중..") : showingResults ? "ROUND RESULTS" : automatic && MultiplayerAutoRoom.InGame(session.Phase) ? MultiplayerText.Get("게임 진행중..") : session.Phase switch { "roulette" => "SELECTING NEXT TRACK", "preparing" => "PREPARING TRACK", "results" => "ROUND RESULTS", "playing" => "NOW PLAYING", "loading" => "LOADING LEVEL", "waiting" => "PRESS A KEY TO READY", "countdown" => "GET READY", _ => "WAITING ROOM" };
            status.text = MultiplayerText.Get(session.Status); welcomeStatus.text = !session.Authenticated ? MultiplayerText.Get("멀티플레이를 하려면 TUF 계정에 로그인하세요.") : session.IsSteamAvailable ? MultiplayerText.Get("새로운 방을 만들거나 친구의 로비 ID로 참가하세요.") : MultiplayerText.Get("Steam에서 게임을 실행한 뒤 이용할 수 있습니다.");
            createButton.interactable = joinButton.interactable = session.IsSteamAvailable && session.Authenticated;
            loginButton.interactable = !TufOAuthService.IsBusy; SetButtonText(loginButton, TufOAuthService.IsSignedIn ? MultiplayerText.Get("로그아웃") : MultiplayerText.Get("TUF 로그인"));
            footerHint.text = session.IsQueuedForNextRound ? MultiplayerText.Get("다음 판 참가 예약 완료") : automatic ? (showingResults ? MultiplayerText.Get("다음 룰렛까지 ") + session.AutoSecondsLeft + "s" : MultiplayerText.Get("자동 선곡 · 자동 준비 · 자동 시작")) : showingResults ? MultiplayerText.Get("플레이어 선택 · 판정 보기") : joined ? "" : MultiplayerText.Get("공개 방 목록 · 비공개 방 초대 / ID");
            if (previousInLobby != joined && picker != null) Destroy(picker);
            if (!joined) { trackPreview?.Stop(); nativeTracks.Unmount(); RenderRooms(); previousInLobby = false; return; }
            if (showingResults) { nativeTracks.Unmount(); trackPreview.Stop(); results.Refresh(session); }
            else if (automatic) { nativeTracks.Unmount(); autoTracks.Bind(session); }
            else if (root.activeSelf && !ADOBase.isScnGame) nativeTracks.Mount(session);
            roomCode.text = session.RoomName + "  /  " + (session.PublicRoom ? MultiplayerText.Get("공개") : MultiplayerText.Get("비공개")) + "  /  " + session.LobbyCode;
            members.text = session.Players.Count + (automatic ? "/250" : " / 8 PLAYERS");
            readyCount.text = session.Phase == "lobby" ? session.Players.Values.Count(p => p.Ready) + " / " + session.Players.Count + MultiplayerText.Get(" 준비 완료") : session.Phase == "results" ? MultiplayerText.Get("라운드 종료 · 최종 기록") : MultiplayerText.Get("실시간 정확도 · X-Accuracy");
            readyButton.interactable = session.CanReady; SetButtonText(readyButton, session.LocalReady ? MultiplayerText.Get("준비 완료") : MultiplayerText.Get("준비"));
            readyButton.GetComponent<Image>().color = session.LocalReady ? new Color(.56f, .87f, .75f, .14f) : UI.Surface;
            var inGame = ADOBase.isScnGame && session.MatchActive;
            startButton.interactable = session.Phase == "results" ? showingResults && session.IsHost : inGame || session.CanStart;
            SetButtonText(startButton, session.Phase == "results" ? (session.IsHost ? MultiplayerText.Get("다음 라운드") : MultiplayerText.Get("방장 시작 대기")) : showingResults && !inGame ? MultiplayerText.Get("다른 플레이어 대기") : inGame ? MultiplayerText.Get("로비 복귀") : session.IsHost ? MultiplayerText.Get("시작") : MultiplayerText.Get("방장 시작 대기"));
            selectButton.interactable = session.IsHost && session.Phase == "lobby";
            if (picker != null && !selectButton.interactable) Destroy(picker);
            if (!showingResults) { if (!automatic) nativeTracks.Tick(); UpdateMap(); UpdatePlayers(); UpdateChat(); }
            if (root.activeSelf && (!previousInLobby || previousPhase != session.Phase))
            { var group = room.GetComponent<CanvasGroup>() ?? room.AddComponent<CanvasGroup>(); group.DOKill(); group.alpha = .35f; group.DOFade(1, .24f).SetUpdate(true); }
            previousInLobby = true; previousPhase = session.Phase;
        }
        private static void SetButtonText(Button button, string value) => button.GetComponentInChildren<TMP_Text>().text = value;
        private void UpdateMap()
        {
            var selected = session.BrowsingMap; var key = selected == null ? "none" : selected.Id + "/" + selected.File + "/" + selected.Hash + "/" + session.IsMapAvailable;
            if (session.IsAutomatic && session.Phase == "roulette") trackPreview.Stop();
            else if (root.activeSelf && !ADOBase.isScnGame && selected != null) trackPreview.Select(MultiplayerMap.FindInfo(selected.Id) ?? nativeTracks.FindInfo(selected.Id) ?? selected.DisplayInfo());
            if (previousMap != key)
            {
                previousMap = key; ReleaseCover();
                var info = selected == null ? null : MultiplayerMap.FindInfo(selected.Id) ?? nativeTracks.FindInfo(selected.Id);
                song.text = selected?.Song ?? MultiplayerText.Get("방장이 레벨을 선택하세요"); artist.text = selected?.Artist ?? MultiplayerText.Get("모두 준비하면 함께 시작할 수 있습니다.");
                creator.text = selected == null ? "" : "MAPPED BY  " + selected.Creator;
                difficulty.text = selected?.Difficulty ?? "NO LEVEL SELECTED";
                mapStats.text = selected == null ? "" : "ID " + selected.Id + (info?.BPM != null ? "   /   " + info.BPM.Value.ToString("0.#") + " BPM" : "") + (info?.TileCount != null ? "   /   " + info.TileCount + " TILES" : "");
                var color = UI.Blue; if (info?.Difficulty?.Color != null && ColorUtility.TryParseHtmlString(info.Difficulty.Color, out var parsed)) color = parsed;
                difficulty.color = difficultyLine.color = color;
                diffIcon.sprite = info != null ? Main.GetSpriteFromAssets(DiffSpriteHelper.GetSpriteFromId(info.DiffId)) : selected == null ? UI.Sprite("DiffIcons/Unknown.png") : UI.Sprite(selected.DifficultyIconPath) ?? UI.Sprite("DiffIcons/Unknown.png");
                LoadCover(info); coverHint.gameObject.SetActive(coverSprite == null);
                coverHint.text = selected == null ? "SELECT YOUR NEXT LEVEL" : "";
                if (root.activeSelf) UITransition.AnimateDetailLoaded(cover.transform.parent.GetComponent<Image>());
            }
            mapCheck.text = session.IsQueuedForNextRound ? MultiplayerText.Get("다음 판 참가 예약 완료") : automaticSelectionText();
            string automaticSelectionText() => session.IsAutomatic && session.Phase == "preparing" ? MultiplayerText.Get("룰렛 종료 · 다운로드 중") : session.IsBrowsing && !session.IsAutomatic ? MultiplayerText.Get("방장 탐색 중 · 확정 후 자동 다운로드") : selected == null ? "" : session.IsMapAvailable ? MultiplayerText.Get("레벨 확인 완료 · 다시 확인") : MultiplayerText.Get("자동 다운로드 / 실패 시 재시도");
            mapCheck.color = session.IsMapAvailable ? UI.Green : new Color(1, .72f, .5f);
            verifyButton.gameObject.SetActive(session.SelectedMap != null); verifyButton.interactable = session.Phase == "lobby";
        }
        private void LoadCover(TUFHelper.ModScripts.Json.LevelListInfoElementJson info)
        {
            cover.enabled = false; if (info == null) return;
            try
            {
                var folder = DirectLevel.LevelDownloader.GetPathToLevelFolder(Main.Setting.LevelSaveFolder, info.Song, info.Artist, info.ID);
                var path = new[] { Path.Combine(folder, "bg.png"), Path.Combine(folder, "bg.jpg") }.FirstOrDefault(File.Exists);
                if (path == null || new FileInfo(path).Length > 16 * 1024 * 1024) return;
                coverTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(coverTexture, File.ReadAllBytes(path), true)) { ReleaseCover(); return; }
                coverSprite = UnityEngine.Sprite.Create(coverTexture, new Rect(0, 0, coverTexture.width, coverTexture.height), new Vector2(.5f, .5f));
                cover.sprite = coverSprite; cover.GetComponent<AspectRatioFitter>().aspectRatio = (float)coverTexture.width / coverTexture.height; cover.enabled = true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { ReleaseCover(); }
        }
        private void ReleaseCover()
        {
            if (cover != null) cover.sprite = null;
            if (coverSprite != null) Destroy(coverSprite); if (coverTexture != null) Destroy(coverTexture);
            coverSprite = null; coverTexture = null;
        }
        private void UpdatePlayers()
        {
            var ranking = session.Players.Values.OrderByDescending(p => p.Accuracy).ThenBy(p => p.Misses).ThenBy(p => p.SteamId).ToArray();
            foreach (var id in rows.Keys.Where(id => !session.Players.ContainsKey(id)).ToArray()) { Destroy(rows[id].Root.gameObject); rows.Remove(id); }
            for (var i = 0; i < ranking.Length; i++)
            {
                var player = ranking[i]; var isNew = !rows.TryGetValue(player.SteamId, out var row);
                if (isNew) { row = new PlayerRow(playerContent); rows[player.SteamId] = row; }
                row.Update(player, i, session);
                var position = new Vector2(0, -i * 70);
                if (isNew) { row.Root.anchoredPosition = position; if (root.activeSelf) UITransition.AnimateLeaderboardItem(row.Root.gameObject); }
                else if (row.Slot != i) { row.Root.DOKill(); row.Root.DOAnchorPos(position, .28f).SetEase(Ease.OutCubic).SetUpdate(true); }
                row.Slot = i;
            }
            if (emptySlots.Count != Math.Max(0, 8 - ranking.Length))
            {
                foreach (var slot in emptySlots) Destroy(slot); emptySlots.Clear();
                for (var i = ranking.Length; i < 8; i++)
                {
                    var slot = UI.Panel(playerContent, "Available player slot", 0, i * 70, 482, 62, new Color(.647f, .718f, 1f, .018f), true);
                    UI.Text(slot.transform, (i + 1).ToString("00"), 18, 12, 0, 36, 64, new Color(.65f, .7f, .81f, .35f));
                    UI.Text(slot.transform, "Waiting for a player…", 16, 64, 0, 402, 64, new Color(.65f, .7f, .81f, .35f)); emptySlots.Add(slot.gameObject);
                }
            }
            playerContent.sizeDelta = new Vector2(0, Math.Max(8, ranking.Length) * 70 - 8);
        }
        private sealed class PlayerRow
        {
            public readonly RectTransform Root;
            public int Slot = -1;
            private readonly Image background, accent;
            private readonly TMP_Text rank, initial, name, role, accuracy, misses, state;
            private readonly MultiplayerAvatar avatar;
            private readonly MultiplayerDownloadBorder downloadBorder;
            public PlayerRow(Transform parent)
            {
                background = UI.Panel(parent, "Player", 0, 0, 482, 62, UI.Surface, true); Root = background.rectTransform;
                accent = UI.Panel(Root, "Player accent", 0, 10, 2, 44, UI.Blue);
                rank = UI.Text(Root, "", 20, 12, 0, 36, 64, UI.Muted);
                var badge = UI.Panel(Root, "Profile picture", 52, 14, 34, 34, UI.Surface, true); badge.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                initial = UI.Text(Root, "", 17, 52, 14, 34, 34, UI.Blue); initial.alignment = TextAlignmentOptions.Center;
                avatar = MultiplayerAvatar.Attach(UI.Panel(badge.transform, "TUF avatar", 0, 0, 34, 34, Color.white), initial);
                name = UI.Text(Root, "", 18, 100, 8, 237, 29);
                role = UI.Text(Root, "", 11, 100, 39, 237, 18, UI.Muted);
                accuracy = RightText(Root, "", 22, 344, 4, 124, 30, UI.Ink);
                misses = RightText(Root, "", 12, 344, 36, 58, 24, UI.Muted);
                state = UI.Text(Root, "", 11, 402, 36, 68, 24, UI.Muted); state.alignment = TextAlignmentOptions.Center;
                var outline = new GameObject("Download perimeter", typeof(RectTransform), typeof(CanvasRenderer)); UI.Rect(outline, Root, 0, 0, 482, 62); downloadBorder = outline.AddComponent<MultiplayerDownloadBorder>();
            }
            public void Update(MultiplayerPlayer player, int index, SteamMultiplayerSession session)
            {
                var local = player.SteamId == session.LocalId;
                background.color = local ? new Color(.608f, .781f, 1f, .10f) : UI.Surface;
                accent.color = local ? UI.Blue : new Color(.647f, .718f, 1f, .16f);
                rank.text = (index + 1).ToString("00"); rank.color = index == 0 ? UI.Blue : UI.Muted;
                name.text = player.Name; initial.text = string.IsNullOrEmpty(player.Name) ? "?" : System.Globalization.StringInfo.GetNextTextElement(player.Name).ToUpperInvariant();
                role.text = (!session.IsAutomatic && player.SteamId == session.HostId ? "HOST" : "PLAYER") + (local ? "  /  YOU" : "");
                var queued = session.IsAutomatic && !string.IsNullOrEmpty(session.Phase) && session.IsQueued(player.SteamId);
                if (queued) role.text = MultiplayerText.Get("다음 판 예약") + (local ? "  /  YOU" : "");
                avatar.SetProfile(player.TufId, player.AvatarUrl);
                downloadBorder.SetDownload(player.MapStatus, player.DownloadProgress);
                var waiting = session.Phase == "lobby" || session.Phase == "preparing" || session.Phase == "roulette";
                var scoring = session.AllGameStarted;
                accuracy.text = scoring && !queued ? player.Accuracy.ToString("0.00") + "%" : "—"; misses.text = scoring && !queued ? player.Misses.ToString() + " MISS" : "";
                state.text = waiting ? player.Ready ? "READY" : player.MapStatus == "DOWNLOADING" ? (player.DownloadProgress < 0 ? "DL…" : player.DownloadProgress + "%") : player.MapStatus == "DOWNLOADED" ? "VERIFY" : player.MapStatus == "ERROR" ? "RETRY" : player.MapStatus == "AVAILABLE" || player.MapStatus == "QUEUED" ? "WAIT" : "NO MAP" : scoring ? "" : player.Result;
                state.color = waiting ? (player.Ready ? UI.Green : player.MapStatus == "ERROR" ? new Color(1, .72f, .5f) : UI.Muted) : player.Result == "CLEAR" ? UI.Green : player.Result == "DNF" ? new Color(1, .72f, .5f) : UI.Muted;
                if (queued) state.text = "NEXT";
            }
        }
        private void UpdateChat()
        {
            var log = string.Join("\n", session.Chat); if (log == previousChat) return;
            previousChat = log; var stick = chatScroll.verticalNormalizedPosition < .08f || chatContent.rect.height <= chatScroll.viewport.rect.height;
            var oldPosition = chatScroll.verticalNormalizedPosition;
            foreach (Transform child in chatContent) Destroy(child.gameObject);
            var y = 0f;
            foreach (var message in session.Chat)
            {
                var split = message.IndexOf(": ", StringComparison.Ordinal); var speaker = split < 0 ? "ROOM" : message.Substring(0, split);
                var body = split < 0 ? message : message.Substring(split + 2);
                var author = UI.Text(chatContent, speaker, 12, 0, y, 414, 20, speaker == session.LocalName ? UI.Green : UI.Blue);
                var text = UI.Text(chatContent, body, 16, 0, y + 23, 414, 28); text.enableWordWrapping = true; text.alignment = TextAlignmentOptions.TopLeft; text.overflowMode = TextOverflowModes.Overflow;
                var height = Mathf.Max(28, text.GetPreferredValues(body, 414, float.PositiveInfinity).y + 4); text.rectTransform.sizeDelta = new Vector2(414, height);
                y += height + 39;
            }
            chatContent.sizeDelta = new Vector2(0, Mathf.Max(128, y));
            Canvas.ForceUpdateCanvases(); chatScroll.verticalNormalizedPosition = stick ? 0 : oldPosition;
        }
        private void ConfirmTrack() => nativeTracks.Confirm();
    }
    [HarmonyLib.HarmonyPatch(typeof(MiscScript), nameof(MiscScript.ExitButtonClick))]
    internal static class MultiplayerBottomBack
    { static bool Prefix() => !MultiplayerLobbyView.RouteBack(); }
}
