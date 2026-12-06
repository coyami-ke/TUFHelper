using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UI = TUFHelper.Multiplayer.MultiplayerUI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerAutoTracks : MonoBehaviour
    {
        private SteamMultiplayerSession session;
        private TMP_Text heading, detail;
        private Image top, bottom;
        private readonly RectTransform[] roots = new RectTransform[7];
        private readonly TMP_Text[] titles = new TMP_Text[7], artists = new TMP_Text[7];
        private readonly Image[] panels = new Image[7], difficulties = new Image[7];
        private void Awake()
        {
            heading = UI.Text(transform, "AUTOMATIC QUEUE", 20, 0, 0, 480, 40);
            detail = UI.Text(transform, "", 14, 0, 570, 720, 36, UI.Muted);
            var clip = UI.Panel(transform, "Roulette viewport", 0, 54, 720, 504, Color.clear); clip.gameObject.AddComponent<RectMask2D>();
            for (var i = 0; i < 7; i++)
            {
                panels[i] = UI.Panel(clip.transform, "Queue item", 16, 0, 688, 76, UI.Surface, true); roots[i] = panels[i].rectTransform;
                difficulties[i] = UI.Icon(roots[i], "DiffIcons/Unknown.png", 26, 8, 60, Color.white);
                titles[i] = UI.Text(roots[i], "", 22, 112, 7, 554, 34);
                artists[i] = UI.Text(roots[i], "", 14, 112, 43, 554, 26, UI.Muted);
            }
            top = UI.Panel(transform, "Centre selection top", 0, 268, 720, 3, UI.Blue);
            bottom = UI.Panel(transform, "Centre selection bottom", 0, 344, 720, 3, UI.Blue);
            UI.Icon(transform, "play.png", 0, 294, 24, UI.Ink);
        }
        public void Bind(SteamMultiplayerSession value) { session = value; Tick(); }
        private void Update() => Tick();
        private void Tick()
        {
            if (session?.IsAutomatic != true) return;
            var tracks = session.PreviewTracks; var count = tracks.Count;
            ColorUtility.TryParseHtmlString(session.AutomaticRoom.LineColor, out var line); top.color = bottom.color = line;
            heading.text = session.AutomaticRoom.Range + "  /  AUTO QUEUE";
            detail.text = session.IsQueuedForNextRound ? MultiplayerText.Get("게임 진행중..") + " · " + MultiplayerText.Get("다음 판 참가 예약 완료") : session.Phase == "roulette" && session.NetworkNow < session.SpinEnd ? MultiplayerText.Get("룰렛으로 다음 곡을 선택합니다") : session.Phase == "roulette" || session.Phase == "preparing" ? MultiplayerText.Get("룰렛 종료 · 다운로드 중") : session.Phase == "lobby" ? MultiplayerText.Get("다운로드 후 자동 준비 · 동시 시작") + (session.AutoSecondsLeft > 0 ? "  ·  " + session.AutoSecondsLeft + "s" : "") : MultiplayerText.Get("자동 방 · 다음 곡을 기다리는 중");
            var position = session.Phase == "roulette" ? MultiplayerAutoRoom.SpinPosition(session.NetworkNow, session.SpinBegin, session.SpinEnd, count) : count * 5;
            var index = (int)Math.Floor(position); var fraction = (float)(position - index);
            for (var i = 0; i < 7; i++)
            {
                roots[i].gameObject.SetActive(count > 0); if (count == 0) continue;
                var track = tracks[((index + i - 3) % count + count) % count];
                roots[i].anchoredPosition = new Vector2(16, -(214 + (i - 3 - fraction) * 84));
                var focus = Math.Abs(i - 3 - fraction) < .5f;
                panels[i].color = focus ? new Color(.608f, .781f, 1, .17f) : UI.Surface;
                titles[i].text = track.Song; artists[i].text = track.Artist + "  ·  " + track.Creator;
                difficulties[i].sprite = UI.Sprite(track.DifficultyIconPath) ?? UI.Sprite("DiffIcons/Unknown.png");
                titles[i].color = focus ? UI.Ink : UI.Muted;
            }
        }
    }
}
