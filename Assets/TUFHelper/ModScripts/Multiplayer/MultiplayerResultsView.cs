using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UI = TUFHelper.Multiplayer.MultiplayerUI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerResultsView : MonoBehaviour
    {
        private readonly Dictionary<ulong, ResultRow> rows = new();
        private RectTransform content;
        private TMP_Text selectedName, track, accuracy, outcome;
        private readonly TMP_Text[] counts = new TMP_Text[9];
        private readonly Image[] distribution = new Image[9];
        private MultiplayerAvatar portrait;
        private ulong selected;
        private SteamMultiplayerSession session;
        private static readonly string[] labels = { "과부하", "매우 빠름", "빠름!", "빠름", "정확", "느림", "느림!", "너무 느림", "놓침" };
        private static readonly Color[] palette = {
            new(.80f,.42f,.94f), new(1,.36f,.44f), new(.97f,.72f,.40f), new(.98f,.91f,.51f), new(.62f,.89f,.60f),
            new(.98f,.91f,.51f), new(.97f,.72f,.40f), new(1,.36f,.44f), new(.80f,.42f,.94f)
        };
        private void Awake()
        {
            UI.Icon(transform, "leaderboard.png", 64, 267, 24, UI.Blue); UI.Text(transform, "Players", 26, 106, 252, 380, 48);
            UI.Text(transform, MultiplayerText.Get("플레이어를 선택해 판정 내역을 확인하세요"), 14, 64, 300, 486, 24, UI.Muted);
            UI.Scroll(transform, 64, 342, 486, 570, out content);
            UI.Panel(transform, "Result divider", 584, 276, 1, 638, UI.LineColor);
            var badge = UI.Panel(transform, "Selected profile", 620, 266, 64, 64, UI.Surface, true); badge.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            portrait = MultiplayerAvatar.Attach(UI.Panel(badge.transform, "Photo", 0, 0, 64, 64, Color.white));
            selectedName = UI.Text(transform, "", 39, 706, 258, 1150, 76);
            track = UI.Text(transform, "", 22, 620, 350, 1236, 40, UI.Muted);
            UI.Rule(transform, 620, 408, 1236);
            UI.Text(transform, "X-ACCURACY", 15, 620, 438, 700, 30, UI.Muted);
            accuracy = UI.Text(transform, "—", 78, 620, 474, 760, 110);
            outcome = UI.Text(transform, "", 25, 1400, 488, 456, 70, UI.Blue); outcome.alignment = TextAlignmentOptions.MidlineRight;
            UI.Text(transform, MultiplayerText.Get("판정 내역"), 23, 620, 596, 1236, 38);
            const float width = (1236 - 8 * 8) / 9f;
            for (var i = 0; i < 9; i++)
            {
                var x = 620 + i * (width + 8);
                var card = UI.Panel(transform, "Judgement " + i, x, 652, width, 126, UI.Surface, true);
                UI.Panel(card.transform, "Category accent", 12, 0, width - 24, 2, palette[i]);
                counts[i] = UI.Text(card.transform, "—", 45, 6, 14, width - 12, 64, palette[i]); counts[i].alignment = TextAlignmentOptions.Center;
                counts[i].enableAutoSizing = true; counts[i].fontSizeMin = 18; counts[i].fontSizeMax = 45;
                var label = UI.Text(card.transform, MultiplayerText.Get(labels[i]), 15, 2, 83, width - 4, 28, UI.Muted); label.alignment = TextAlignmentOptions.Center;
                distribution[i] = UI.Panel(transform, "Distribution " + i, 620, 810, 0, 6, palette[i]);
            }
        }
        public void Refresh(SteamMultiplayerSession value)
        {
            session = value; var players = session.ResultPlayers;
            foreach (var id in rows.Keys.Where(id => players.All(p => p.SteamId != id)).ToArray()) { Destroy(rows[id].Root.gameObject); rows.Remove(id); }
            if (selected == 0 || players.All(p => p.SteamId != selected)) selected = players.Any(p => p.SteamId == session.LocalId) ? session.LocalId : players.FirstOrDefault()?.SteamId ?? 0;
            for (var i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (!rows.TryGetValue(player.SteamId, out var row)) rows[player.SteamId] = row = new ResultRow(content, () => { selected = player.SteamId; Refresh(session); });
                row.Set(player, i, selected == player.SteamId, session.HasResult(player));
            }
            content.sizeDelta = new Vector2(0, Mathf.Max(570, players.Count * 70));
            var chosen = players.FirstOrDefault(p => p.SteamId == selected); if (chosen == null) return;
            var complete = session.HasResult(chosen); var judgements = chosen.Judgements ?? new();
            selectedName.text = chosen.Name; portrait.SetProfile(chosen.TufId, chosen.AvatarUrl);
            track.text = session.SelectedMap == null ? "" : session.SelectedMap.Artist + "  /  " + session.SelectedMap.Song;
            accuracy.text = complete ? chosen.Accuracy.ToString("0.00") + "%" : "—";
            outcome.text = complete ? chosen.Result : MultiplayerText.Get("플레이 중"); outcome.color = chosen.Result == "CLEAR" ? UI.Green : UI.Blue;
            var values = judgements.Counts; var offset = 620f;
            for (var i = 0; i < counts.Length; i++)
            {
                counts[i].text = complete ? values[i].ToString() : "—";
                var segment = complete && judgements.Total > 0 ? 1236f * values[i] / judgements.Total : 0;
                distribution[i].rectTransform.anchoredPosition = new Vector2(offset, -810); distribution[i].rectTransform.sizeDelta = new Vector2(segment, 6); offset += segment;
            }
        }
        private sealed class ResultRow
        {
            public readonly RectTransform Root;
            private readonly Image background;
            private readonly TMP_Text rank, name, number, state;
            private readonly MultiplayerAvatar avatar;
            public ResultRow(Transform parent, UnityEngine.Events.UnityAction select)
            {
                var button = UI.Button(parent, "", 0, 0, 486, 62, select); Root = (RectTransform)button.transform; background = button.GetComponent<Image>();
                rank = UI.Text(Root, "", 21, 14, 0, 38, 62, UI.Blue);
                var badge = UI.Panel(Root, "Avatar clip", 58, 11, 40, 40, UI.Surface, true); badge.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                avatar = MultiplayerAvatar.Attach(UI.Panel(badge.transform, "Photo", 0, 0, 40, 40, Color.white));
                name = UI.Text(Root, "", 20, 112, 6, 224, 34);
                state = UI.Text(Root, "", 12, 112, 40, 224, 18, UI.Muted);
                number = UI.Text(Root, "", 23, 342, 0, 130, 62); number.alignment = TextAlignmentOptions.MidlineRight;
            }
            public void Set(MultiplayerPlayer player, int index, bool selected, bool complete)
            {
                Root.anchoredPosition = new Vector2(0, -index * 70); background.color = selected ? new Color(.608f, .781f, 1, .18f) : UI.Surface;
                rank.text = (index + 1).ToString("00"); name.text = player.Name; state.text = complete ? player.Result : "PLAYING";
                number.text = complete ? player.Accuracy.ToString("0.00") + "%" : "—"; avatar.SetProfile(player.TufId, player.AvatarUrl);
            }
        }
    }
}
