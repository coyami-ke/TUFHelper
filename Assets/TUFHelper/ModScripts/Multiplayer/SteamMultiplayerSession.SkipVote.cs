using System;
using System.Linq;
using UnityEngine.SceneManagement;

namespace TUFHelper.Multiplayer
{
    internal sealed partial class SteamMultiplayerSession
    {
        private bool pendingSkipVote;
        public string SkipVoteId => state.SkipVoteId;
        public string SkipVoteOutcome => state.SkipVoteOutcome;
        public int SkipVoteRequired => Math.Max(1, (RoundPlayerCount + 1) / 2);
        public int SkipVoteCount => state.SkipVoters.Count(id => RoundPlayers.Any(p => p.SteamId == id));
        public float SkipVoteSecondsLeft => Math.Max(0, (state.SkipVoteUntil - NetworkNow) / 1000f);
        public bool HasVotedToSkip => state.SkipVoteOutcome == "active" && (state.SkipVoters.Contains(LocalId) || pendingSkipVote);
        public bool CanVoteToSkip => MatchActive && Authenticated && !returning && ADOBase.isScnGame && !IsQueuedForNextRound
            && state.Phase == "playing" && !HasVotedToSkip && NetworkNow >= state.SkipRetryAt
            && (state.SkipVoteOutcome != "active" || NetworkNow < state.SkipVoteUntil)
            && players.TryGetValue(LocalId, out var p) && p.StartedRound == state.Round;
        public bool ShowSkipVote => MatchActive && ADOBase.isScnGame && !string.IsNullOrEmpty(state.SkipVoteId)
            && (state.SkipVoteOutcome == "active" && NetworkNow < state.SkipVoteUntil + 1800
                || state.SkipVoteOutcome == "failed" && NetworkNow < state.SkipVoteUntil + 1800
                || state.SkipVoteOutcome == "passed");

        public void VoteToSkip()
        {
            if (!CanVoteToSkip) return;
            if (IsHost) AcceptSkipVote(LocalId, state.SkipVoteOutcome == "active" ? state.SkipVoteId : "");
            else pendingSkipVote = Send(new LobbyMessage { Type = "skip_vote", Round = state.Round, Text = state.SkipVoteOutcome == "active" ? state.SkipVoteId : "" });
        }
        private void AcceptSkipVote(ulong sender, string vote)
        {
            if (!IsHost || state.Phase != "playing" || string.IsNullOrEmpty(state.Round) || NetworkNow < state.SkipRetryAt
                || !RoundPlayers.Any(p => p.SteamId == sender && p.StartedRound == state.Round && !string.IsNullOrWhiteSpace(p.TufId))) return;
            if (state.SkipVoteOutcome == "active")
            { if (NetworkNow >= state.SkipVoteUntil || !string.IsNullOrEmpty(vote) && vote != state.SkipVoteId) return; }
            else
            {
                if (!string.IsNullOrEmpty(vote)) return;
                state.SkipVoteId = Guid.NewGuid().ToString("N"); state.SkipVoteOutcome = "active";
                state.SkipVoteUntil = NetworkNow + 10000; state.SkipReturnAt = 0; state.SkipVoters.Clear();
            }
            if (state.SkipVoters.Contains(sender)) return;
            state.SkipVoters.Add(sender); DecideSkipVote(); PublishState(); Changed?.Invoke();
        }
        private void DecideSkipVote()
        {
            if (state.SkipVoteOutcome != "active" || state.Phase != "playing") return;
            if (NetworkNow >= state.SkipVoteUntil)
            { state.SkipVoteOutcome = "failed"; state.SkipRetryAt = NetworkNow + 10000; return; }
            if (SkipVoteCount < SkipVoteRequired) return;
            state.SkipVoteOutcome = "passed"; state.SkipReturnAt = NetworkNow + 900; state.Phase = "skipping";
            Send(new LobbyMessage { Type = "skip_passed", Round = state.Round, Text = state.SkipVoteId, StartAt = state.SkipReturnAt });
        }
        private void TickSkipVote()
        {
            if (state.SkipVoters.Contains(LocalId) || state.SkipVoteOutcome != "active") pendingSkipVote = false;
            if (IsHost && state.SkipVoteOutcome == "active")
            {
                var previous = state.SkipVoteOutcome; var count = state.SkipVoters.Count;
                state.SkipVoters.RemoveAll(id => !RoundPlayers.Any(p => p.SteamId == id));
                DecideSkipVote();
                if (previous != state.SkipVoteOutcome || count != state.SkipVoters.Count) { PublishState(); Changed?.Invoke(); }
            }
            if (MatchActive && state.SkipVoteOutcome == "passed" && NetworkNow >= state.SkipReturnAt) ReturnToLobby();
            if (!IsHost || state.Phase != "skipping" || MatchActive || SceneManager.GetActiveScene().name != "TUFLevelSelect") return;
            finalResults.Clear(); state.Phase = "lobby"; state.Round = ""; state.StartAt = state.ResultsAt = 0;
            state.Revision = Guid.NewGuid().ToString("N"); state.AutoParticipants.Clear();
            if (IsAutomatic) { state.Map = state.Preview = null; state.AutoDeadline = 0; }
            steam.SetJoinable(lobbyId, true); PublishState(); verifiedRevision = ""; RefreshLobby();
        }
        private void ResetSkipVote()
        {
            state.SkipVoteId = state.SkipVoteOutcome = ""; state.SkipVoteUntil = state.SkipReturnAt = state.SkipRetryAt = 0;
            state.SkipVoters.Clear(); pendingSkipVote = false;
        }
    }
}
