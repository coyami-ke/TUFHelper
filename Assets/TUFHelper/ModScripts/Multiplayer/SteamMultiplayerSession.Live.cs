using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TUFHelper.Multiplayer
{
    internal sealed partial class SteamMultiplayerSession
    {
        private readonly Dictionary<ulong, MultiplayerLiveMetric> liveDirty = new();
        private float nextLiveSend, nextLiveHeartbeat, nextLiveFallback;
        private long localLiveSequence;
        private bool localLivePending, liveUrgent;
        public event Action MetricsUpdated;
        private void BindLiveMetrics()
        {
            steam.LivePeerRequested += id => { if (InLobby && players.ContainsKey(id) && (IsHost ? !IsQueued(id) : id == owner)) steam.AcceptLivePeer(id); };
            steam.LivePacket += ReceiveLiveMetrics;
        }
        private void ResetLiveMetrics()
        {
            liveDirty.Clear(); localLiveSequence = 0; localLivePending = liveUrgent = false;
            foreach (var p in players.Values) p.MetricsSequence = 0;
            nextLiveSend = nextLiveHeartbeat = nextLiveFallback = 0; steam.ResetLivePeers();
        }
        public void CaptureLiveMetrics()
        {
            if (!MatchActive || !beginConsumed || localFinished || !ADOBase.isScnGame) return;
            ReadMetrics(out var accuracy, out var misses); var p = LocalPlayer();
            if (p.Accuracy == accuracy && p.Misses == misses && Time.unscaledTime < nextLiveHeartbeat) return;
            var death = misses > p.Misses;
            p.Accuracy = accuracy; p.Misses = misses; p.MetricsSequence = ++localLiveSequence;
            localLivePending = true; nextLiveHeartbeat = Time.unscaledTime + .25f;
            if (IsHost) liveDirty[LocalId] = Metric(p);
            MetricsUpdated?.Invoke();
            if (death) { liveUrgent = true; FlushLiveMetrics(); }
        }
        private static MultiplayerLiveMetric Metric(MultiplayerPlayer p) => new() { Player = p.SteamId, Sequence = p.MetricsSequence, Accuracy = p.Accuracy, Misses = p.Misses };
        private void LateUpdate() { CaptureLiveMetrics(); FlushLiveMetrics(); }
        private void FlushLiveMetrics()
        {
            var publishing = MatchActive && beginConsumed && !localFinished;
            var relaying = InLobby && IsHost && !string.IsNullOrEmpty(state.Round) && MultiplayerAutoRoom.InGame(state.Phase);
            if (!publishing && !relaying) return;
            var now = Time.unscaledTime;
            if (localLivePending && now >= nextLiveFallback)
            {
                nextLiveFallback = now + (steam.HasLiveNetworking ? 1 : .1f);
                var p = LocalPlayer(); Send(new LobbyMessage { Type = "metrics", Round = state.Round, Accuracy = p.Accuracy, Misses = p.Misses, Sequence = p.MetricsSequence });
            }
            if (!liveUrgent && now < nextLiveSend) return;
            nextLiveSend = now + .05f;
            if (IsHost && liveDirty.Count > 0)
            {
                var pending = liveDirty.Values.ToArray();
                for (var offset = 0; offset < pending.Length; offset += MultiplayerLiveMetrics.MaxBatch)
                {
                    var bytes = MultiplayerLiveMetrics.Encode(state.Round, pending.Skip(offset).Take(MultiplayerLiveMetrics.MaxBatch).ToArray());
                    foreach (var peer in RoundPlayers) if (peer.SteamId != LocalId) steam.SendLivePacket(peer.SteamId, bytes, liveUrgent);
                }
                liveDirty.Clear();
            }
            else if (!IsHost && localLivePending)
                steam.SendLivePacket(owner, MultiplayerLiveMetrics.Encode(state.Round, new[] { Metric(LocalPlayer()) }), liveUrgent);
            localLivePending = liveUrgent = false;
        }
        private void ReceiveLiveMetrics(ulong sender, byte[] bytes)
        {
            if (!InLobby || (IsQueuedForNextRound && !IsHost) || !players.ContainsKey(sender) || (IsHost ? IsQueued(sender) : sender != owner)) return;
            if (!MultiplayerLiveMetrics.Decode(bytes, out var round, out var records) || round != state.Round || string.IsNullOrEmpty(round)) return;
            if (IsHost && (records.Count != 1 || records[0].Player != sender)) return;
            var changed = false;
            foreach (var item in records)
            {
                if (item.Player == LocalId || !players.TryGetValue(item.Player, out var p) || IsQueued(item.Player) || HasResult(p) || item.Sequence <= p.MetricsSequence) continue;
                var death = item.Misses > p.Misses;
                p.Accuracy = item.Accuracy; p.Misses = item.Misses; p.MetricsSequence = item.Sequence;
                p.StartedRound = state.Round; p.Result = "PLAYING"; changed = true;
                if (IsHost) { liveDirty[p.SteamId] = item; liveUrgent |= death; }
            }
            if (changed) MetricsUpdated?.Invoke();
            if (liveUrgent) FlushLiveMetrics();
        }
    }
}
