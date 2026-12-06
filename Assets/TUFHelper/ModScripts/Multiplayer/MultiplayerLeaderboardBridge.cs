using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TUFHelper.Multiplayer
{
    // Isolated from the new solo leaderboard's immutable JSON model and scoring.
    internal sealed class MultiplayerLeaderboardBridge : MonoBehaviour
    {
        private IngameLeaderboardScript board;
        private SteamMultiplayerSession session;
        private readonly Dictionary<ulong, IngamerankPrefabScript> rows = new();
        private bool dirty;
        private void MarkDirty() => dirty = true;
        internal void Begin(IngameLeaderboardScript owner)
        {
            Clear(); board = owner; session = SteamMultiplayerSession.Instance;
            if (session == null) return;
            foreach (Transform child in board.parentList.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            session.MetricsUpdated += MarkDirty; session.Changed += MarkDirty; dirty = true;
        }
        private void LateUpdate()
        {
            if (session?.MatchActive != true || board == null || !dirty) return;
            dirty = false;
            var ordered = session.RoundPlayers.OrderByDescending(p => p.Accuracy).ThenBy(p => p.Misses).ThenBy(p => p.SteamId).ToArray();
            var local = System.Array.FindIndex(ordered, p => p.SteamId == session.LocalId);
            var start = Mathf.Clamp(local - 2, 0, Mathf.Max(0, ordered.Length - 5));
            var visible = new HashSet<ulong>(ordered.Skip(start).Take(5).Select(p => p.SteamId));
            foreach (var id in rows.Keys.Where(id => !visible.Contains(id)).ToArray()) { if (rows[id] != null) Destroy(rows[id].gameObject); rows.Remove(id); }
            for (var i = start; i < Mathf.Min(start + 5, ordered.Length); i++)
            {
                var player = ordered[i];
                if (!rows.TryGetValue(player.SteamId, out var row) || row == null)
                {
                    row = Instantiate(board.prefab, board.parentList.transform).GetComponent<IngamerankPrefabScript>();
                    TufFontTheme.ApplyTo(row.gameObject); row.gameObject.AddComponent<MultiplayerGameplayRow>().Bind(row); rows[player.SteamId] = row;
                    row.nicknameText.richText = false;
                }
                row.SetRank(i + 1); row.SetPosition(i - start);
                row.nicknameText.text = player.Name;
                row.nicknameText.color = player.SteamId == session.LocalId ? MultiplayerUI.Blue : Color.white;
                var scoring = session.AllGameStarted; row.GetComponent<MultiplayerGameplayRow>().Set(player, scoring);
                row.accuracyText.enabled = scoring; if (scoring) row.accuracyText.text = player.Accuracy.ToString("0.00") + "%";
                row.gameObject.SetActive(true);
            }
        }
        internal void Clear()
        {
            if (session != null) { session.MetricsUpdated -= MarkDirty; session.Changed -= MarkDirty; } session = null;
            foreach (var row in rows.Values) if (row != null) { row.gameObject.SetActive(false); Destroy(row.gameObject); } rows.Clear();
        }
        private void OnDestroy() => Clear();
    }
    [HarmonyPatch(typeof(IngameLeaderboardScript), "OnPlay")]
    internal static class MultiplayerLeaderboardPlayPatch
    {
        private static bool Prefix(IngameLeaderboardScript __instance)
        {
            var bridge = __instance.GetComponent<MultiplayerLeaderboardBridge>();
            if (SteamMultiplayerSession.Instance?.MatchActive != true) { bridge?.Clear(); return true; }
            (bridge ?? __instance.gameObject.AddComponent<MultiplayerLeaderboardBridge>()).Begin(__instance); return false;
        }
    }
    [HarmonyPatch(typeof(IngameLeaderboardScript), "OnHit")]
    internal static class MultiplayerLeaderboardHitPatch
    { private static bool Prefix() => SteamMultiplayerSession.Instance?.MatchActive != true; }
}
