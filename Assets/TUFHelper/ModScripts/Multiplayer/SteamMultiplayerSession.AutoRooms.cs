using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TUFHelper.ModScripts.Json;
using UnityEngine;

namespace TUFHelper.Multiplayer
{
    internal sealed partial class SteamMultiplayerSession
    {
        private CancellationTokenSource autoCancellation;
        private int autoGeneration;
        private bool autoTaskBusy;
        private List<LevelListInfoElementJson> autoCatalogue;
        private string autoCatalogueKind;
        private long autoCatalogueAt, nextAutoAttempt;
        private string automaticDownloadRevision = "";
        private MultiplayerMap automaticCandidate;
        public bool IsAutomatic => MultiplayerAutoRoom.Find(state.AutoKind) != null;
        public MultiplayerAutoRoom AutomaticRoom => MultiplayerAutoRoom.Find(state.AutoKind);
        public int PlayerLimit => IsAutomatic ? 250 : 8;
        public IReadOnlyDictionary<string, MultiplayerRoomSummary> AutomaticRooms => automaticRooms;
        private readonly Dictionary<string, MultiplayerRoomSummary> automaticRooms = new();
        private async Task RefreshAutomaticDirectory()
        {
            var kinds = MultiplayerAutoRoom.All.Select(r => r.Kind).ToArray();
            var summaries = await Task.WhenAll(kinds.Select(kind => steam.FindAutomaticRooms(kind, true)));
            automaticRooms.Clear();
            for (var i = 0; i < kinds.Length; i++)
            {
                var selected = summaries[i].OrderBy(r => r.Members >= r.Capacity).ThenBy(r => r.Id).FirstOrDefault();
                if (selected != null) automaticRooms[kinds[i]] = selected;
            }
        }
        public long NetworkNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (IsHost ? 0 : clockOffset);
        public long SpinBegin => state.AutoSpinAt;
        public long SpinEnd => state.AutoSpinUntil;
        private long LocalDownloadUntil => LocalPlayer().DownloadUntil > 0 ? LocalPlayer().DownloadUntil : state.AutoDeadline;
        public int AutoSecondsLeft => (int)Math.Max(0, Math.Ceiling(((state.Phase == "results" ? state.AutoNextAt : state.AutoDeadline) - NetworkNow) / 1000d));
        public async Task JoinAutomaticRoom(string kind)
        {
            var definition = MultiplayerAutoRoom.Find(kind);
            if (definition == null || !RequireLogin() || !IsSteamAvailable || busy || MatchActive) return;
            LeaveLobby(); busy = true; SetStatus(MultiplayerText.Get("자동 방에 연결하는 중…"));
            ulong pendingLobby = 0;
            try
            {
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    var rooms = await steam.FindAutomaticRooms(kind);
                    if (!Authenticated || this == null) return;
                    foreach (var room in rooms.OrderBy(r => r.Id))
                    {
                        if (!await steam.JoinLobbyAsync(room.Id)) continue;
                        pendingLobby = room.Id;
                        var remote = ReadLobbyState(room.Id);
                        if (remote?.Protocol == 9 && remote.AutoKind == kind && MultiplayerAutoRoom.CanEnter(remote.Phase) && !remote.AutoExcluded.Contains(LocalId))
                        { state = remote; lobbyId = pendingLobby; pendingLobby = 0; owner = steam.Owner(lobbyId); RefreshIdentity(); RefreshLobby(); SetStatus(IsQueuedForNextRound ? MultiplayerText.Get("다음 판 참가 예약 완료") : MultiplayerText.Get("자동 방 · 다음 곡을 기다리는 중")); return; }
                        steam.Leave(pendingLobby); pendingLobby = 0;
                    }
                    pendingLobby = await steam.CreateLobbyAsync(250);
                    if (pendingLobby == 0) continue;
                    if (!Authenticated || this == null) return;
                    lobbyId = pendingLobby; pendingLobby = 0; owner = LocalId;
                    state = new LobbyState { AutoKind = kind, Name = definition.Name, Public = true };
                    steam.SetVisibility(lobbyId, true); steam.SetJoinable(lobbyId, true); PublishState(); RefreshIdentity(); RefreshLobby();
                    // Simultaneous first entrants converge on the oldest discoverable lobby.
                    await Task.Delay(750);
                    if (!InLobby || !Authenticated || this == null) return;
                    var older = (await steam.FindAutomaticRooms(kind)).Where(r => r.Id < lobbyId).OrderBy(r => r.Id).FirstOrDefault();
                    if (older == null || players.Count > 1) return;
                    if (await steam.JoinLobbyAsync(older.Id))
                    {
                        var remote = ReadLobbyState(older.Id);
                        if (remote?.Protocol == 9 && remote.AutoKind == kind && MultiplayerAutoRoom.CanEnter(remote.Phase) && !remote.AutoExcluded.Contains(LocalId))
                        { steam.Leave(lobbyId); lobbyId = older.Id; state = remote; owner = steam.Owner(lobbyId); players.Clear(); RefreshIdentity(); RefreshLobby(); return; }
                        steam.Leave(older.Id);
                    }
                    return;
                }
                SetStatus(MultiplayerText.Get("자동 방 연결 실패 · 다시 참가하세요"));
            }
            catch (Exception ex) { Main.Logger?.Error("Automatic room join: " + ex.GetBaseException().Message); if (InLobby) LeaveLobby(); SetStatus(MultiplayerText.Get("자동 방 연결 실패 · 다시 참가하세요")); }
            finally { if (pendingLobby != 0) steam.Leave(pendingLobby); busy = false; }
        }
        private void TickAutomaticRoom()
        {
            if (!IsAutomatic) return;
            var now = NetworkNow;
            if (state.AutoExcluded.Contains(LocalId)) { ExitAutomaticTimeout(); return; }
            if (state.Phase == "preparing" || state.Phase == "lobby" && state.Map != null)
            {
                RefreshAutomaticDownload();
                if (LocalDownloadUntil > 0 && now >= LocalDownloadUntil && automaticCandidate == null) { ExitAutomaticTimeout(); return; }
                if (IsHost && automaticCandidate != null && state.Map == null)
                {
                    state.Map = automaticCandidate; state.Preview = state.Map; state.Phase = "lobby";
                    PublishState(); VerifyAutomaticCandidate();
                }
            }
            if (state.Phase == "lobby" && state.Map != null)
            {
                if (LocalDownloadUntil > 0 && now >= LocalDownloadUntil && !IsMapAvailable) { ExitAutomaticTimeout(); return; }
                var player = LocalPlayer();
                if (IsMapAvailable && !player.Ready && Authenticated && (IsHost || clockReady))
                { player.Ready = true; PublishPlayer(); Changed?.Invoke(); }
                if (IsHost && state.AutoDeadline > 0 && now >= state.AutoDeadline)
                {
                    var expired = players.Values.Where(p => (p.DownloadUntil <= 0 || now >= Math.Min(p.DownloadUntil, state.AutoDeadline + 60000)) && (p.Revision != state.Revision || p.Hash != state.Map.Hash || p.MapStatus != "AVAILABLE" || string.IsNullOrWhiteSpace(p.TufId))).Select(p => p.SteamId).ToArray();
                    foreach (var id in expired) { if (!state.AutoExcluded.Contains(id)) state.AutoExcluded.Add(id); players.Remove(id); }
                    state.AutoExcluded = state.AutoExcluded.TakeLast(250).ToList();
                    if (expired.Length > 0) { PublishState(); Changed?.Invoke(); }
                }
                if (CanStartCore) StartMatchCore();
            }
            if (!IsHost || busy || autoTaskBusy || now < nextAutoAttempt) return;
            if (state.Phase == "lobby" && state.Map == null) BeginAutomaticSpin();
            else if (state.Phase == "roulette" && now >= state.AutoSpinUntil) PrepareAutomaticMap();
            else if (state.Phase == "results" && ResultsReady && now >= state.AutoNextAt)
            {
                NewRoundCore(); state.Map = null; state.Preview = null; state.AutoDeadline = 0; PublishState();
                BeginAutomaticSpin();
            }
        }
        private void ExitAutomaticTimeout()
        {
            if (MatchActive) ReturnToLobby(); LeaveLobby(); SetStatus(MultiplayerText.Get("자동 방 다운로드 제한 시간 초과 · 다시 참가하세요"));
        }
        private async void BeginAutomaticSpin()
        {
            if (autoTaskBusy || !IsHost || !IsAutomatic) return;
            autoTaskBusy = true; var generation = autoGeneration; var lobby = lobbyId; var kind = state.AutoKind;
            autoCancellation?.Cancel(); autoCancellation = new CancellationTokenSource(); autoCancellation.CancelAfter(60000); var token = autoCancellation.Token;
            try
            {
                SetStatus(MultiplayerText.Get("자동 맵 큐를 불러오는 중…"));
                if (autoCatalogue == null || autoCatalogueKind != kind || NetworkNow - autoCatalogueAt > 300000)
                { autoCatalogue = await AutomaticRoom.Load(token); autoCatalogueKind = kind; autoCatalogueAt = NetworkNow; }
                if (!IsHost || lobby != lobbyId || generation != autoGeneration) return;
                var available = autoCatalogue.ToDictionary(l => l.ID);
                state.AutoQueue = state.AutoQueue.Where(available.ContainsKey).ToList();
                if (state.AutoQueue.Count == 0) state.AutoQueue = MultiplayerAutoRoom.Queue(autoCatalogue, state.AutoRecent, new System.Random(Guid.NewGuid().GetHashCode()));
                if (state.AutoQueue.Count == 0) throw new InvalidOperationException("No eligible downloadable charts");
                var id = state.AutoQueue[0]; state.AutoQueue.RemoveAt(0);
                state.AutoRecent.Add(id); state.AutoRecent = state.AutoRecent.TakeLast(32).ToList();
                state.Preview = MultiplayerMap.Preview(available[id]);
                state.PreviewTracks = new[] { id }.Concat(state.AutoQueue).Distinct().Take(7).Select(i => MultiplayerMap.Preview(available[i])).ToList();
                state.AutoSpinAt = NetworkNow + 750; state.AutoSpinUntil = state.AutoSpinAt + 3800; state.AutoDownloadAt = state.AutoDeadline = 0;
                state.Phase = "roulette"; PublishState(); SetStatus(MultiplayerText.Get("룰렛으로 다음 곡을 선택합니다"));
            }
            catch (Exception ex)
            {
                if (lobby == lobbyId && generation == autoGeneration) { nextAutoAttempt = NetworkNow + 15000; SetStatus(MultiplayerText.Get("자동 큐를 불러오지 못했습니다 · 잠시 후 재시도") + " (" + ex.GetBaseException().Message + ")"); }
            }
            finally { if (generation == autoGeneration) autoTaskBusy = false; }
        }
        private void PrepareAutomaticMap()
        {
            if (autoTaskBusy || !IsHost || !IsAutomatic || state.Preview == null) return;
            // Publish the confirmed level and a common future download time first.
            // Every participant, including the internal coordinator, uses this request.
            state.Map = null; state.Revision = Guid.NewGuid().ToString("N"); state.Round = ""; state.StartAt = 0;
            state.AutoDownloadAt = NetworkNow + 1500; state.AutoDeadline = state.AutoDownloadAt + 60000; state.Phase = "preparing";
            steam.SetJoinable(lobbyId, true); PublishState(); RefreshAutomaticDownload();
            SetStatus(MultiplayerText.Get("모두 함께 맵 다운로드를 시작합니다"));
        }
        private void RefreshAutomaticDownload()
        {
            if (!IsAutomatic || state.Preview == null || string.IsNullOrEmpty(state.Revision) || state.AutoDownloadAt <= 0) return;
            if (automaticDownloadRevision != state.Revision)
            {
                mapDownload?.Cancel(); downloadingRevision = "";
                automaticDownloadRevision = state.Revision; automaticCandidate = null; verifiedRevision = ""; localPath = "";
                var p = LocalPlayer(); p.Ready = false; p.Revision = state.Revision; p.Hash = ""; p.MapStatus = "QUEUED"; p.DownloadProgress = 0;
                p.DownloadUntil = NetworkNow > state.AutoDownloadAt ? Math.Max(state.AutoDeadline, NetworkNow + 60000) : state.AutoDeadline;
                PublishPlayer(); Changed?.Invoke();
            }
            VerifyAutomaticCandidate();
            if (NetworkNow < state.AutoDownloadAt || NetworkNow >= LocalDownloadUntil || automaticCandidate != null || downloadingRevision == state.Revision || LocalPlayer().MapStatus == "ERROR") return;
            DownloadAutomaticCandidate();
        }
        private void VerifyAutomaticCandidate()
        {
            if (automaticCandidate == null || state.Map == null || verifiedRevision == state.Revision) return;
            if (automaticDownloadRevision != state.Revision || automaticCandidate.Id != state.Map.Id) return;
            verifiedRevision = state.Revision;
            var found = MultiplayerMap.TryResolve(state.Map, out localPath);
            var p = LocalPlayer(); p.Ready = false; p.Hash = found ? state.Map.Hash : "";
            p.MapStatus = found ? "AVAILABLE" : "ERROR"; p.DownloadProgress = 100; PublishPlayer(); Changed?.Invoke();
        }
        private async void DownloadAutomaticCandidate()
        {
            var lobby = lobbyId; var revision = state.Revision; var id = state.Preview.Id; var definition = AutomaticRoom;
            mapDownload?.Cancel(); mapDownload = new CancellationTokenSource();
            mapDownload.CancelAfter((int)Math.Max(1, Math.Min(60000, LocalDownloadUntil - NetworkNow))); var token = mapDownload.Token;
            downloadingRevision = revision;
            var p = LocalPlayer(); p.MapStatus = "DOWNLOADING"; p.DownloadProgress = 0; PublishPlayer(); Changed?.Invoke();
            try
            {
                SetStatus(MultiplayerText.Get("모두 함께 맵 다운로드 중…"));
                var info = await MultiplayerMapDownload.Metadata(id, token);
                if (lobby != lobbyId || revision != state.Revision) return;
                if (!definition.Accepts(info)) throw new InvalidOperationException("Chart no longer meets the room rules");
                var progress = 0;
                var task = MultiplayerMapDownload.Download(id, "", n => Interlocked.Exchange(ref progress, n), token);
                while (!task.IsCompleted)
                {
                    await Task.Delay(250, token);
                    if (lobby != lobbyId || revision != state.Revision) return;
                    LocalPlayer().DownloadProgress = Volatile.Read(ref progress); PublishPlayer(); Changed?.Invoke();
                }
                info = await task;
                token.ThrowIfCancellationRequested();
                if (lobby != lobbyId || revision != state.Revision) return;
                if (!definition.Accepts(info)) throw new InvalidOperationException("Chart no longer meets the room rules");
                Main.DownloadedLevels.SaveLevel(info);
                automaticCandidate = MultiplayerMap.Create(info, MultiplayerMap.Files(info).FirstOrDefault());
                p = LocalPlayer(); p.Hash = automaticCandidate.Hash; p.MapStatus = "DOWNLOADED"; p.DownloadProgress = 100;
                PublishPlayer(); VerifyAutomaticCandidate();
                SetStatus(MultiplayerText.Get("다운로드 완료 · 모든 플레이어의 파일 확인을 기다리는 중"));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (lobby == lobbyId && revision == state.Revision)
                {
                    p = LocalPlayer(); p.Ready = false; p.MapStatus = "ERROR"; p.Hash = ""; PublishPlayer();
                    SetStatus(MultiplayerText.Get("맵 다운로드 실패: ") + ex.GetBaseException().Message);
                }
            }
            finally { if (downloadingRevision == revision) downloadingRevision = ""; }
        }
    }
}
