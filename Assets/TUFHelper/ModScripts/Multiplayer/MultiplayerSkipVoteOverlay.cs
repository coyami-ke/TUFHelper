using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UI = TUFHelper.Multiplayer.MultiplayerUI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerSkipVoteOverlay : MonoBehaviour
    {
        private static MultiplayerSkipVoteOverlay instance;
        private Image dim, timer;
        private RectTransform banner;
        private TMP_Text title, detail;
        private string shown = "";
        private bool visible, latched, appFocused = true;
        private float held;
        internal static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("Multiplayer skip vote"); DontDestroyOnLoad(go);
            instance = go.AddComponent<MultiplayerSkipVoteOverlay>();
        }
        private void Awake()
        {
            UI.BindTheme();
            var canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 460;
            var scaler = gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            dim = UI.Panel(transform, "Vote dim", 0, 0, 1920, 1080, Color.clear);
            dim.rectTransform.anchorMin = Vector2.zero; dim.rectTransform.anchorMax = Vector2.one;
            dim.rectTransform.offsetMin = dim.rectTransform.offsetMax = Vector2.zero;
            banner = UI.Panel(transform, "Skip vote notification", 430, -160, 1060, 134, new Color(0, 0, 0, .88f), true).rectTransform;
            title = UI.Text(banner, "", 30, 32, 16, 996, 44, Color.white);
            detail = UI.Text(banner, "", 18, 32, 62, 996, 34, new Color(1, 1, 1, .78f));
            UI.Panel(banner, "Time track", 32, 116, 996, 3, new Color(1, 1, 1, .18f));
            timer = UI.Panel(banner, "Vote time remaining", 32, 116, 996, 3, Color.white);
        }
        private void Update()
        {
            var session = SteamMultiplayerSession.Instance;
            if (session?.MatchActive != true) { Destroy(gameObject); return; }
            if (!appFocused || !Input.GetKey(KeyCode.Escape)) { held = 0; latched = false; }
            else if (!latched && session.CanVoteToSkip && !MultiplayerLobbyView.Visible)
            {
                held += Time.unscaledDeltaTime;
                if (held >= 2) { latched = true; session.VoteToSkip(); }
            }
            else held = 0;
            var show = session.ShowSkipVote && !MultiplayerLobbyView.Visible;
            if (show && (!visible || shown != session.SkipVoteId)) Open(session.SkipVoteId);
            else if (!show && visible) Close();
            if (!show) return;
            title.text = MultiplayerText.Get(session.SkipVoteOutcome == "passed" ? "맵 스킵 투표 통과 · 로비로 이동합니다" : session.SkipVoteOutcome == "failed" ? "맵 스킵 투표 종료 · 플레이를 계속합니다" : "맵 스킵 투표");
            detail.text = session.SkipVoteCount + " / " + session.SkipVoteRequired + MultiplayerText.Get(" 찬성 필요")
                + (session.SkipVoteOutcome == "active" ? "  ·  " + Mathf.CeilToInt(session.SkipVoteSecondsLeft) + MultiplayerText.Get("초")
                    + "  ·  " + MultiplayerText.Get(session.HasVotedToSkip ? "찬성 완료" : "ESC를 2초간 눌러 찬성") : "");
            timer.rectTransform.sizeDelta = new Vector2(996 * Mathf.Clamp01(session.SkipVoteSecondsLeft / 10), 3);
        }
        private void Open(string id)
        {
            var firstAppearance = shown != id;
            visible = true; shown = id; banner.DOKill(); dim.DOKill();
            banner.DOAnchorPosY(-28, .34f).SetEase(Ease.OutCubic).SetUpdate(true);
            dim.DOFade(.22f, .25f).SetUpdate(true);
            if (firstAppearance) scrSfx.instance?.PlaySfx(SfxSound.NotificationIn, MixerGroup.InterfaceParent);
        }
        private void Close()
        {
            visible = false; banner.DOKill(); dim.DOKill();
            banner.DOAnchorPosY(160, .25f).SetEase(Ease.InCubic).SetUpdate(true);
            dim.DOFade(0, .25f).SetUpdate(true);
        }
        private void OnApplicationFocus(bool focus) { appFocused = focus; held = 0; latched = false; }
        private void OnDestroy() { banner?.DOKill(); dim?.DOKill(); if (instance == this) instance = null; }
    }
}
