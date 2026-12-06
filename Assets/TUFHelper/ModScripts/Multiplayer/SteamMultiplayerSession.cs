using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using TUFHelper.ModScripts.Json;
using TUFHelper.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerBrowseOptions
    {
        public string Query = "";
        public int SortBy, SortOrder;
        public bool Downloaded;
        public int MinDiff = 1, MaxDiff = 55, MinQ = 1, MaxQ = 128;
        public bool EnableQ;
    }
    internal sealed class MultiplayerPlayer
    {
        public ulong SteamId;
        public string Name = "Steam Player", Revision = "", Hash = "", LoadedRound = "", FinishedRound = "", MapStatus = "WAIT";
        public string TufId = "", AvatarUrl = "", InputReadyRound = "", StartedRound = "";
        public MultiplayerJudgements Judgements = new();
        public int DownloadProgress;
        public long DownloadUntil;
        public bool Ready;
        public float Accuracy;
        public int Misses;
        [JsonIgnore] public long MetricsSequence;
        public string Result = "WAIT";
    }
    internal sealed class LobbyState
    {
        public int Protocol = 9;
        public string Name = "TUF Room";
        public bool Public = true;
        public MultiplayerBrowseOptions Browse = new();
        public string Revision = "", Round = "", Phase = "lobby";
        public MultiplayerMap Map;
        public MultiplayerMap Preview;
        public List<MultiplayerMap> PreviewTracks = new();
        public long StartAt;
        public long ResultsAt;
        public string SkipVoteId = "", SkipVoteOutcome = "";
        public long SkipVoteUntil, SkipReturnAt, SkipRetryAt;
        [JsonIgnore] public List<ulong> SkipVoters = new();
        public string AutoKind = "";
        public List<int> AutoQueue = new(), AutoRecent = new();
        [JsonIgnore] public List<ulong> AutoExcluded = new();
        [JsonIgnore] public List<ulong> AutoParticipants = new();
        public long AutoSpinAt, AutoSpinUntil, AutoDownloadAt, AutoDeadline, AutoNextAt;
    }
    internal sealed class LobbyMessage
    {
        public int Protocol = 9;
        public string Type = "", Round = "", Text = "", Nonce = "";
        public float Accuracy;
        public int Misses;
        public long Sequence;
        public MultiplayerJudgements Judgements;
        public long StartAt;
        public long Echo;
        public ulong Target;
    }
    internal sealed partial class SteamMultiplayerSession : MonoBehaviour
    {
        private const string StateKey = "tufhelper_mp_v9", PlayerKey = "tufhelper_player_v9";
        public IReadOnlyList<MultiplayerRoomSummary> PublicRooms { get; private set; } = new List<MultiplayerRoomSummary>();
        public bool SearchingRooms { get; private set; }
        public string RoomSearchStatus { get; private set; } = MultiplayerText.Get("공개 방을 새로고침하세요");
        public string RoomName => state.Name;
        public bool PublicRoom => state.Public;
        public MultiplayerBrowseOptions BrowseOptions => state.Browse ?? new();
        public event Action<LevelListInfoElementJson, string[]> ChooseChart;
        private readonly Dictionary<ulong, MultiplayerPlayer> players = new();
        private readonly List<string> chat = new();
        private readonly Dictionary<ulong, MultiplayerPlayer> finalResults = new();
        private readonly HashSet<string> seenMessages = new();
        private readonly Queue<string> messageOrder = new();
        private SteamReflection steam;
        private LobbyState state = new();
        private ulong lobbyId, owner;
        private float nextRefresh, nextRetry, loadDeadline, nextChat, nextClock;
        private long clockOffset, pendingClock;
        private bool clockReady;
        private bool busy, sceneArmed, localFinished, loadedSent, beginConsumed, returning, savedNoFail;
        private string localPath = "", verifiedRevision = "", rejectedRound = "";
        private CancellationTokenSource mapDownload;
        private string downloadingRevision = "";
        private float nextPreview;
        public static SteamMultiplayerSession Instance { get; private set; }
        public bool InLobby => lobbyId != 0;
        public bool IsSteamAvailable => steam?.IsAvailable == true;
        public bool IsHost => InLobby && owner == steam.LocalSteamId;
        public ulong HostId => owner;
        public ulong LocalId => steam?.LocalSteamId ?? 0;
        public string LobbyCode => lobbyId.ToString();
        public bool Authenticated => TufOAuthService.IsSignedIn && !string.IsNullOrWhiteSpace(TufOAuthService.Profile.UserId);
        public bool EveryoneAuthenticated => players.Count > 0 && players.Values.All(p => !string.IsNullOrWhiteSpace(p.TufId));
        public IEnumerable<MultiplayerPlayer> RoundPlayers => IsAutomatic && !string.IsNullOrEmpty(state.Round) ? players.Values.Where(p => state.AutoParticipants.Contains(p.SteamId)) : players.Values;
        public int RoundPlayerCount => RoundPlayers.Count();
        public bool IsQueued(ulong id) => IsAutomatic && !string.IsNullOrEmpty(state.Round) && !state.AutoParticipants.Contains(id);
        public bool IsQueuedForNextRound => IsQueued(LocalId);
        public bool AllGameStarted => !string.IsNullOrEmpty(state.Round) && RoundPlayerCount > 0 && RoundPlayers.All(p => p.StartedRound == state.Round);
        public bool LocalGameReady => players.TryGetValue(LocalId, out var p) && !string.IsNullOrEmpty(state.Round) && p.InputReadyRound == state.Round;
        public int InGameReadyCount => RoundPlayers.Count(p => !string.IsNullOrEmpty(state.Round) && p.InputReadyRound == state.Round);
        public float SecondsUntilStart => Math.Max(0, (state.StartAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (IsHost ? 0 : clockOffset)) / 1000f);
        public string ScoreText(MultiplayerPlayer player) => AllGameStarted ? player.Misses + " MISS" : player.Result;
        public string LocalName => Authenticated ? TufOAuthService.Profile.DisplayName : "TUF Login Required";
        public string Status { get; private set; } = MultiplayerText.Get("Steam 연결 확인 중…");
        public string Phase => state.Phase;
        public bool MatchActive => sceneArmed && InLobby;
        public MultiplayerMap SelectedMap => state.Map;
        public MultiplayerMap BrowsingMap => IsAutomatic && state.Phase == "roulette" && state.PreviewTracks.Count > 0
            ? state.PreviewTracks[(int)Math.Round(MultiplayerAutoRoom.SpinPosition(NetworkNow, state.AutoSpinAt, state.AutoSpinUntil, state.PreviewTracks.Count)) % state.PreviewTracks.Count]
            : state.Preview ?? state.Map;
        public IReadOnlyList<MultiplayerMap> PreviewTracks => state.PreviewTracks ?? new();
        public bool IsBrowsing => state.Preview != null && (state.Map == null || state.Preview.Id != state.Map.Id || state.Preview.File != state.Map.File);
        public bool EveryoneHasMap => state.Map != null && players.Count > 0 && players.Values.All(p => p.Revision == state.Revision && p.Hash == state.Map.Hash && p.MapStatus == "AVAILABLE");
        public bool IsMapAvailable => !string.IsNullOrEmpty(localPath);
        public bool LocalReady => players.TryGetValue(LocalId, out var p) && p.Ready;
        public bool CanReady => !IsAutomatic && Authenticated && EveryoneAuthenticated && InLobby && EveryoneHasMap && !string.IsNullOrEmpty(localPath) && state.Phase == "lobby" && (IsHost || clockReady);
        private bool CanStartCore => Authenticated && EveryoneAuthenticated && IsHost && !busy && !IsBrowsing && state.Phase == "lobby" && EveryoneHasMap && players.Values.All(p => p.Ready);
        public bool CanStart => !IsAutomatic && CanStartCore;
        public IReadOnlyDictionary<ulong, MultiplayerPlayer> Players => players;
        public IReadOnlyList<string> Chat => chat;
        public bool HasLocalResult => players.TryGetValue(LocalId, out var p) && HasResult(p);
        public int FinishedPlayerCount => RoundPlayers.Count(HasResult);
        public bool ResultsReady => InLobby && state.Phase == "results" && NetworkNow >= state.ResultsAt && SceneManager.GetActiveScene().name == "TUFLevelSelect";
        public long ResultsTransitionAt => state.ResultsAt;
        public float SecondsUntilResults => Math.Max(0, (state.ResultsAt - NetworkNow) / 1000f);
        public bool BlockGameInput => InLobby && ADOBase.isScnGame && (HasLocalResult || returning);
        public bool HasResult(MultiplayerPlayer player) => !string.IsNullOrEmpty(state.Round) && player.FinishedRound == state.Round;
        public IReadOnlyList<MultiplayerPlayer> ResultPlayers => finalResults.Values.Concat(RoundPlayers.Where(p => !finalResults.ContainsKey(p.SteamId))).OrderByDescending(p => p.Accuracy).ThenBy(p => p.Misses).ThenBy(p => p.SteamId).ToArray();
        private void KeepResult(MultiplayerPlayer player)
        {
            if (!HasResult(player) || finalResults.ContainsKey(player.SteamId)) return;
            var copy = JsonConvert.DeserializeObject<MultiplayerPlayer>(JsonConvert.SerializeObject(player));
            copy.Judgements = player.Judgements?.Copy() ?? new(); finalResults[player.SteamId] = copy;
        }
        public event Action Changed;
        public static void Initialize()
        {
            if (Instance != null) return;
            var go = new GameObject("TUFHelper Steam Multiplayer"); DontDestroyOnLoad(go);
            Instance = go.AddComponent<SteamMultiplayerSession>();
        }
        public static void Shutdown()
        {
            if (Instance == null) return;
            MultiplayerLobbyView.Close(); Instance.LeaveLobby(); Destroy(Instance.gameObject);
        }
        private void Awake()
        {
            steam = new SteamReflection(); steam.Message += Receive; steam.JoinRequested += id => JoinLobby(id.ToString()); BindLiveMetrics();
            SceneManager.sceneLoaded += OnSceneLoaded; TufOAuthService.Initialize(); TryConnect();
        }
        private void OnDestroy()
        {
            mapDownload?.Cancel(); autoCancellation?.Cancel();
            SceneManager.sceneLoaded -= OnSceneLoaded; steam?.Dispose(); if (Instance == this) Instance = null;
        }
        private void TryConnect()
        {
            try { SetStatus(steam.Initialize() ? MultiplayerText.Get("Steam 연결됨 · 방을 만들거나 로비 ID로 참가하세요") : MultiplayerText.Get("Steam에서 실행한 게임에 연결하세요")); }
            catch (Exception ex) { steam.Dispose(); Main.Logger?.Error("Multiplayer Steam binding: " + ex.Message); SetStatus(MultiplayerText.Get("이 게임의 Steam API에 연결하지 못했습니다")); }
        }
        private void Update()
        {
            if (!IsSteamAvailable)
            {
                if (InLobby) LeaveLobby();
                if (Time.unscaledTime >= nextRetry) { nextRetry = Time.unscaledTime + 5; TryConnect(); } return;
            }
            steam.Dispatch(); if (!InLobby) return;
            if (!Authenticated) { if (MatchActive) ReturnToLobby(); LeaveLobby(); SetStatus(MultiplayerText.Get("TUF 로그인이 필요합니다")); return; }
            try
            {
                if (IsHost && nextPreview > 0 && Time.unscaledTime >= nextPreview) { nextPreview = 0; PublishState(); }
                if (!IsHost && (state.Phase == "lobby" || IsAutomatic && (state.Phase == "roulette" || state.Phase == "preparing" || state.Phase == "results")) && Time.unscaledTime >= nextClock)
                {
                    nextClock = Time.unscaledTime + 3;
                    pendingClock = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    Send(new LobbyMessage { Type = "ping", Echo = pendingClock });
                }
                if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.5f; RefreshLobby(); }
                if (!InLobby) return;
                TickAutomaticRoom(); if (!InLobby) return;
                if (MatchActive && !loadedSent && ADOBase.isScnGame && scnGame.instance != null && !scnGame.instance.isLoading)
                { loadedSent = true; LocalPlayer().LoadedRound = state.Round; LocalPlayer().Result = "WAITING"; PublishPlayer(); Changed?.Invoke(); }
                if (MatchActive && loadedSent) MarkGameReady();
                if (IsHost && (state.Phase == "loading" || state.Phase == "waiting"))
                {
                    if (RoundPlayerCount > 0 && RoundPlayers.All(p => p.LoadedRound == state.Round))
                    {
                        if (state.Phase == "loading") { state.Phase = "waiting"; PublishState(); SetStatus(MultiplayerText.Get("게임 키를 눌러 준비하세요 · 모두 준비하면 시작합니다")); }
                        if (RoundPlayers.All(p => !string.IsNullOrWhiteSpace(p.TufId) && p.InputReadyRound == state.Round))
                        {
                            state.Phase = "countdown"; state.StartAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3000;
                            PublishState(); Send(new LobbyMessage { Type = "begin", Round = state.Round, StartAt = state.StartAt });
                        }
                    }
                    else if (Time.unscaledTime > loadDeadline) CancelMatch(MultiplayerText.Get("맵 로딩 시간이 초과되었습니다"));
                }
                TickSkipVote();
                CaptureLiveMetrics(); FlushLiveMetrics();
                if (MatchActive && (state.Phase == "lobby" || state.Phase == "results" && NetworkNow >= state.ResultsAt)) ReturnToLobby();
            }
            catch (Exception ex) { Main.Logger?.Error("Multiplayer update: " + ex.Message); LeaveLobby(); SetStatus(MultiplayerText.Get("Steam 로비 연결 오류")); }
        }
        public void CreateLobby() => CreateLobby("", true);
        public async void RefreshPublicRooms()
        {
            if (!IsSteamAvailable || SearchingRooms) return;
            SearchingRooms = true; RoomSearchStatus = MultiplayerText.Get("공개 방 검색 중…"); Changed?.Invoke();
            try { PublicRooms = await steam.FindPublicRooms(); await RefreshAutomaticDirectory(); RoomSearchStatus = PublicRooms.Count == 0 ? MultiplayerText.Get("대기 중인 공개 방이 없습니다") : PublicRooms.Count + MultiplayerText.Get("개의 공개 방"); }
            catch (Exception ex) { RoomSearchStatus = MultiplayerText.Get("방 검색 실패 · 새로고침으로 재시도"); Main.Logger?.Error("Lobby search: " + ex.GetBaseException().Message); }
            finally { SearchingRooms = false; if (this != null) Changed?.Invoke(); }
        }
        public async void CreateLobby(string name, bool publiclyListed)
        {
            if (!RequireLogin() || !IsSteamAvailable || busy || MatchActive) return;
            LeaveLobby(); busy = true; SetStatus(MultiplayerText.Get("방 생성 중…"));
            try
            {
                var id = await steam.CreateLobbyAsync(8);
                if (this == null || !Authenticated) { if (id != 0) steam.Leave(id); return; }
                if (id == 0) throw new InvalidOperationException(MultiplayerText.Get("Steam 로비 생성 실패"));
                lobbyId = id; owner = LocalId; state = new LobbyState { Name = MultiplayerMap.Limit(string.IsNullOrWhiteSpace(name) ? LocalName + MultiplayerText.Get("의 방") : name.Trim(), 48), Public = publiclyListed }; steam.SetVisibility(id, publiclyListed); steam.SetJoinable(id, true);
                PublishState(); RefreshIdentity(); RefreshLobby(); SetStatus(MultiplayerText.Get("방 생성 완료 · 로비 ID를 친구에게 공유하세요"));
            }
            catch (Exception ex) { SetStatus(ex.GetBaseException().Message); }
            finally { busy = false; }
        }
        public async void JoinLobby(string code)
        {
            if (!IsSteamAvailable || busy || MatchActive) return;
            if (!ulong.TryParse(code?.Trim(), out var id) || id == 0) { SetStatus(MultiplayerText.Get("올바른 Steam 로비 ID를 입력하세요")); return; }
            LeaveLobby(); busy = true; SetStatus(MultiplayerText.Get("로비 참가 중…"));
            try
            {
                if (!await steam.JoinLobbyAsync(id)) throw new InvalidOperationException(MultiplayerText.Get("Steam 로비 참가 실패"));
                if (this == null || !Authenticated) { steam.Leave(id); return; }
                var data = ReadLobbyState(id);
                if (data?.Protocol != 9 || (MultiplayerAutoRoom.Find(data.AutoKind) == null ? data.Phase != "lobby" : !MultiplayerAutoRoom.CanEnter(data.Phase)) || data.AutoExcluded.Contains(LocalId)) { steam.Leave(id); throw new InvalidOperationException(MultiplayerText.Get("같은 버전의 대기 중 로비에 참가하세요")); }
                lobbyId = id; owner = steam.Owner(id); state = data; RefreshIdentity(); RefreshLobby(); SetStatus(IsQueuedForNextRound ? MultiplayerText.Get("다음 판 참가 예약 완료") : MultiplayerText.Get("로비에 참가했습니다"));
            }
            catch (Exception ex) { SetStatus(ex.GetBaseException().Message); }
            finally { busy = false; }
        }
        public void LeaveLobby()
        {
            pendingSkipVote = false;
            autoCancellation?.Cancel(); autoCancellation = null; autoGeneration++; autoTaskBusy = false;
            automaticDownloadRevision = ""; automaticCandidate = null;
            ResetLiveMetrics();
            mapDownload?.Cancel(); downloadingRevision = "";
            if (MatchActive && !localFinished) Finish("DNF");
            if (InLobby && IsSteamAvailable) { try { steam.Leave(lobbyId); } catch { } }
            RestoreGameSettings(); lobbyId = owner = 0; state = new LobbyState(); players.Clear(); finalResults.Clear(); chat.Clear(); seenMessages.Clear(); messageOrder.Clear();
            localPath = verifiedRevision = rejectedRound = ""; clockOffset = pendingClock = 0; clockReady = false; nextClock = 0;
            SetStatus(MultiplayerText.Get("방을 만들거나 로비 ID로 참가하세요"));
        }
        public void InviteFriends() { if (InLobby) steam.Invite(lobbyId); }
        public void SetStatus(string text) { Status = text; Changed?.Invoke(); }
        private bool RequireLogin()
        { if (Authenticated) return true; SetStatus(MultiplayerText.Get("TUF 로그인이 필요합니다")); return false; }
        public void RefreshIdentity()
        {
            if (InLobby && !Authenticated) { if (MatchActive) ReturnToLobby(); LeaveLobby(); SetStatus(MultiplayerText.Get("TUF 로그인이 필요합니다")); }
            if (InLobby) PublishPlayer();
            else if (IsSteamAvailable) Status = Authenticated ? MultiplayerText.Get("방을 만들거나 로비 ID로 참가하세요") : MultiplayerText.Get("TUF 로그인이 필요합니다");
            Changed?.Invoke();
        }
        public void SetSelectedLevel(LevelListInfoElementJson info, string path)
        {
            if (IsAutomatic || !IsHost || state.Phase != "lobby") return;
            try
            {
                state.Map = MultiplayerMap.Create(info, path); state.Preview = state.Map; state.Revision = Guid.NewGuid().ToString("N"); state.Round = ""; state.StartAt = state.ResultsAt = 0;
                verifiedRevision = ""; PublishState(); RefreshLobby(); SetStatus(MultiplayerText.Get("맵 확정 · 참가자 다운로드를 기다리는 중"));
            }
            catch (Exception ex) { SetStatus(MultiplayerText.Get("맵 선택 실패: ") + ex.Message); }
        }
        public void PreviewLevel(LevelListInfoElementJson info, string file = "", IEnumerable<MultiplayerMap> visibleTracks = null)
        {
            if (IsAutomatic || !IsHost || state.Phase != "lobby" || info == null) return;
            var preview = MultiplayerMap.Preview(info, file);
            if (state.Preview?.Id == preview.Id && state.Preview?.File == preview.File && visibleTracks == null) return;
            state.Preview = preview; state.PreviewTracks = visibleTracks?.Take(7).ToList() ?? new() { preview }; Changed?.Invoke();
            // Lobby data retains the latest preview for joining clients.
            // Coalescing fast wheel navigation avoids flooding Steam writes.
            nextPreview = Time.unscaledTime + .12f;
        }
        public void SetBrowseOptions(string query, int sortBy, int sortOrder, bool downloaded, int minDiff = 1, int maxDiff = 55, bool enableQ = false, int minQ = 1, int maxQ = 128)
        {
            if (IsAutomatic || !IsHost || state.Phase != "lobby") return;
            minDiff = Math.Max(1, Math.Min(128, minDiff)); minQ = Math.Max(1, Math.Min(128, minQ));
            state.Browse = new MultiplayerBrowseOptions { Query = MultiplayerMap.Limit(query, 120), SortBy = Math.Max(0, Math.Min(3, sortBy)), SortOrder = Math.Max(0, Math.Min(1, sortOrder)), Downloaded = downloaded,
                MinDiff = minDiff, MaxDiff = Math.Max(minDiff, Math.Min(128, maxDiff)), EnableQ = enableQ, MinQ = minQ, MaxQ = Math.Max(minQ, Math.Min(128, maxQ)) };
            nextPreview = Time.unscaledTime + .12f; Changed?.Invoke();
        }
        public void SetTrackWindow(IEnumerable<MultiplayerMap> tracks)
        {
            if (IsAutomatic || !IsHost || state.Phase != "lobby") return;
            var window = tracks.Take(7).ToList();
            if (string.Join(",", window.Select(m => m.Id)) == string.Join(",", state.PreviewTracks.Select(m => m.Id))) return;
            state.PreviewTracks = window; nextPreview = Time.unscaledTime + .12f; Changed?.Invoke();
        }
        public async void ConfirmLevel(LevelListInfoElementJson info, string file = "")
        {
            if (IsAutomatic || !IsHost || state.Phase != "lobby" || info == null || busy) return;
            if (!string.IsNullOrEmpty(file)) { SetSelectedLevel(info, file); return; }
            busy = true; var lobby = lobbyId; var previewAtRequest = state.Preview;
            mapDownload?.Cancel(); mapDownload = new CancellationTokenSource(); var token = mapDownload.Token;
            try
            {
                var files = MultiplayerMap.Files(info).ToArray();
                if (files.Length == 0)
                {
                    SetStatus(MultiplayerText.Get("방장 맵 다운로드 중…"));
                    var progress = 0; var player = LocalPlayer(); player.MapStatus = "DOWNLOADING"; player.DownloadProgress = 0; PublishPlayer(); Changed?.Invoke();
                    var download = MultiplayerMapDownload.Download(info.ID, "", n => Interlocked.Exchange(ref progress, n), token);
                    while (!download.IsCompleted)
                    {
                        await System.Threading.Tasks.Task.Delay(250);
                        if (InLobby && lobbyId == lobby && IsHost) { LocalPlayer().DownloadProgress = Volatile.Read(ref progress); PublishPlayer(); Changed?.Invoke(); }
                    }
                    info = await download;
                    files = MultiplayerMap.Files(info).ToArray();
                }
                token.ThrowIfCancellationRequested();
                if (InLobby && lobbyId == lobby && IsHost && state.Phase == "lobby" && state.Preview?.Id == previewAtRequest?.Id && state.Preview?.File == previewAtRequest?.File)
                {
                    if (files.Length == 1) SetSelectedLevel(info, files[0]);
                    else { SetStatus(MultiplayerText.Get("플레이할 채보를 선택하세요")); ChooseChart?.Invoke(info, files); Changed?.Invoke(); }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (lobbyId == lobby && InLobby) SetStatus(MultiplayerText.Get("다운로드 실패: ") + ex.GetBaseException().Message); }
            finally { busy = false; if (InLobby && lobbyId == lobby && IsHost) { LocalPlayer().MapStatus = IsMapAvailable ? "AVAILABLE" : "WAIT"; LocalPlayer().DownloadProgress = IsMapAvailable ? 100 : 0; PublishPlayer(); } Changed?.Invoke(); }
        }
        public void RecheckMap()
        {
            verifiedRevision = "";
            if (IsAutomatic && LocalPlayer().MapStatus == "ERROR") { automaticDownloadRevision = ""; automaticCandidate = null; }
            RefreshLobby();
        }
        public void ToggleReady()
        {
            if (IsAutomatic) return;
            if (!CanReady) { SetStatus(MultiplayerText.Get("모든 참가자의 다운로드와 파일 확인이 완료되어야 준비할 수 있습니다")); return; }
            if (!MultiplayerMap.TryResolve(state.Map, out localPath)) { LocalPlayer().Ready = false; LocalPlayer().Hash = ""; LocalPlayer().MapStatus = "ERROR"; PublishPlayer(); SetStatus(MultiplayerText.Get("맵 파일이 변경되었거나 없습니다")); return; }
            LocalPlayer().Ready = !LocalReady; PublishPlayer(); Changed?.Invoke();
        }
        public void StartMatch()
        { if (!IsAutomatic) StartMatchCore(); }
        private void StartMatchCore()
        {
            if (!RequireLogin() || !IsHost) return; RefreshLobby();
            if (!CanStartCore) { SetStatus(MultiplayerText.Get("방장 포함 모두가 같은 맵으로 준비해야 합니다")); return; }
            if (!MultiplayerMap.TryResolve(state.Map, out localPath)) { LocalPlayer().Ready = false; LocalPlayer().Hash = ""; LocalPlayer().MapStatus = "ERROR"; PublishPlayer(); SetStatus(MultiplayerText.Get("방장의 맵 파일이 변경되었거나 없습니다")); return; }
            ResetSkipVote();
            finalResults.Clear(); state.Round = Guid.NewGuid().ToString("N"); state.Phase = "loading"; state.StartAt = state.ResultsAt = 0; loadDeadline = Time.unscaledTime + 90;
            if (IsAutomatic) state.AutoParticipants = players.Keys.OrderBy(id => id).ToList();
            steam.SetJoinable(lobbyId, IsAutomatic); PublishState(); LaunchRound();
        }
        public void SendChat(string value)
        {
            if (!InLobby || Time.unscaledTime < nextChat) return;
            value = MultiplayerMap.Limit(value?.Trim(), 180); if (string.IsNullOrWhiteSpace(value)) return;
            if (Send(new LobbyMessage { Type = "chat", Text = value })) nextChat = Time.unscaledTime + 0.5f;
        }
        private bool Send(LobbyMessage message)
        {
            if (!InLobby) return false; message.Nonce = Guid.NewGuid().ToString("N");
            var ok = steam.Send(lobbyId, JsonConvert.SerializeObject(message)); if (!ok) SetStatus(MultiplayerText.Get("Steam 메시지를 전송하지 못했습니다")); return ok;
        }
        private void Receive(ulong lobby, ulong sender, string json)
        {
            if (lobby != lobbyId || !InLobby || json.Length > 4096) return;
            try
            {
                if (state.AutoExcluded.Contains(sender) || !steam.Members(lobbyId).Any(f => SteamReflection.FriendId(f) == sender)) return;
                if (!players.TryGetValue(sender, out var player)) { RefreshLobby(); if (!players.TryGetValue(sender, out player)) return; }
                var m = JsonConvert.DeserializeObject<LobbyMessage>(json);
                if (m?.Protocol != 9 || string.IsNullOrEmpty(m.Nonce) || m.Nonce.Length != 32 || !seenMessages.Add(m.Nonce)) return;
                messageOrder.Enqueue(m.Nonce); if (messageOrder.Count > 512) seenMessages.Remove(messageOrder.Dequeue());
                switch (m.Type)
                {
                    case "skip_vote":
                        if (IsHost && m.Round == state.Round) AcceptSkipVote(sender, m.Text);
                        break;
                    case "skip_passed":
                        if (!IsHost && sender == steam.Owner(lobbyId) && m.Round == state.Round && !string.IsNullOrEmpty(state.Round) && m.Text?.Length == 32 && m.StartAt > 0 && m.StartAt <= NetworkNow + 5000 && (state.Phase == "playing" || state.Phase == "skipping"))
                        { state.SkipVoteId = m.Text; state.SkipVoteOutcome = "passed"; state.SkipReturnAt = m.StartAt; state.Phase = "skipping"; }
                        break;
                    case "ping":
                        if (IsHost) Send(new LobbyMessage { Type = "pong", Target = sender, Echo = m.Echo, StartAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
                        break;
                    case "pong":
                        if (sender != owner || m.Target != LocalId || m.Echo != pendingClock || pendingClock == 0) break;
                        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        var rtt = now - pendingClock;
                        if (rtt >= 0 && rtt <= 5000) { clockOffset = m.StartAt - (pendingClock + now) / 2; clockReady = true; pendingClock = 0; }
                        break;
                    case "chat": chat.Add(player.Name + ": " + MultiplayerMap.Limit(m.Text, 180)); if (chat.Count > 100) chat.RemoveAt(0); break;
                    case "begin":
                        if (sender != steam.Owner(lobbyId) || m.Round != state.Round || (state.Phase != "loading" && state.Phase != "waiting") || !LocalGameReady || m.StartAt <= 0) break;
                        state.Phase = "countdown"; state.StartAt = m.StartAt; break;
                    case "load_failed":
                        if (IsHost && state.Phase == "loading" && m.Round == state.Round) CancelMatch(MultiplayerText.Get("플레이어의 맵 확인에 실패하여 시작을 취소했습니다"));
                        break;
                    case "results_begin":
                        if (!IsHost && sender == steam.Owner(lobbyId) && m.Round == state.Round && !string.IsNullOrEmpty(state.Round) && state.Phase != "lobby" && state.ResultsAt <= 0 && m.StartAt > 0 && m.StartAt <= NetworkNow + 30000)
                        { state.Phase = "results"; state.ResultsAt = m.StartAt; }
                        break;
                    case "return_lobby":
                        if (IsHost && (state.Phase == "loading" || state.Phase == "waiting" || state.Phase == "countdown") && m.Round == state.Round) CancelMatch(MultiplayerText.Get("플레이어가 준비를 취소했습니다"));
                        break;
                    case "metrics":
                    case "result":
                        if (m.Round != state.Round || string.IsNullOrEmpty(m.Round) || player.FinishedRound == m.Round || IsQueued(sender)) break;
                        if (m.Type == "result" && (m.Judgements?.IsValid != true || (m.Text != "CLEAR" && m.Text != "DNF"))) break;
                        if (float.IsNaN(m.Accuracy) || float.IsInfinity(m.Accuracy) || m.Misses < 0 || m.Misses > 1000000) break;
                        if (m.Type == "metrics" && (IsQueued(sender) || m.Sequence <= player.MetricsSequence)) break;
                        player.Accuracy = Mathf.Clamp(m.Accuracy, 0, 100); player.Misses = m.Misses;
                        if (m.Type == "metrics") { player.Result = "PLAYING"; player.StartedRound = state.Round; player.MetricsSequence = m.Sequence; }
                        if (m.Type == "result" && (m.Text == "CLEAR" || m.Text == "DNF")) { player.Result = m.Text; player.FinishedRound = m.Round; player.Judgements = m.Judgements.Copy(); KeepResult(player); } break;
                }
                if (m.Type == "metrics") MetricsUpdated?.Invoke(); else Changed?.Invoke();
            }
            catch (JsonException) { }
        }
        private void RefreshLobby()
        {
            if (!InLobby) return;
            var newOwner = steam.Owner(lobbyId);
            if (owner != 0 && owner != newOwner)
            {
                owner = newOwner;
                if (IsHost)
                {
                    if (IsAutomatic)
                    {
                        // Ownership can change before this client's next metadata poll.
                        // Read the final published queue before becoming its new writer.
                        var latest = ReadLobbyState(lobbyId);
                        if (latest?.Protocol == 9 && latest.AutoKind == state.AutoKind) state = latest;
                        autoCancellation?.Cancel(); autoGeneration++; autoTaskBusy = false; loadDeadline = Time.unscaledTime + 90;
                        PublishState();
                    }
                    else if (state.Phase == "results") PublishState(); else CancelMatch(MultiplayerText.Get("방장이 변경되어 준비 상태를 초기화했습니다"));
                }
                verifiedRevision = ""; clockReady = false; nextClock = 0;
            }
            owner = newOwner;
            if (!IsHost)
            {
                var remote = ReadLobbyState(lobbyId);
                if (remote?.Protocol != 9) { LeaveLobby(); return; } state = remote;
            }
            var ids = new HashSet<ulong>();
            foreach (var friend in steam.Members(lobbyId))
            {
                var id = SteamReflection.FriendId(friend); if (IsAutomatic && state.AutoExcluded.Contains(id)) continue; ids.Add(id); if (id == LocalId) { LocalPlayer(); continue; }
                var data = steam.GetMemberData(lobbyId, friend, PlayerKey); MultiplayerPlayer p = null;
                try { if (data.Length <= 2048) p = JsonConvert.DeserializeObject<MultiplayerPlayer>(data); } catch (JsonException) { }
                p ??= new MultiplayerPlayer { Name = SteamReflection.FriendName(friend) }; p.SteamId = id; p.Name = MultiplayerMap.Limit(p.Name, 48);
                if (players.TryGetValue(id, out var current) && current.FinishedRound == state.Round && !string.IsNullOrEmpty(state.Round) )
                { p.Accuracy = current.Accuracy; p.Misses = current.Misses; p.Result = current.Result; p.FinishedRound = current.FinishedRound; p.Judgements = current.Judgements?.Copy() ?? new(); }
                else if (current != null && current.StartedRound == state.Round && p.StartedRound == state.Round && !string.IsNullOrEmpty(state.Round) && p.FinishedRound != state.Round) { p.Accuracy = current.Accuracy; p.Misses = current.Misses; p.Result = current.Result; }
                p.Judgements = p.Judgements?.IsValid == true ? p.Judgements : new();
                if (current != null && !string.IsNullOrEmpty(state.Round) && current.StartedRound == state.Round)
                { p.MetricsSequence = current.MetricsSequence; p.StartedRound = current.StartedRound; }
                players[id] = p; KeepResult(p);
            }
            var removed = players.Keys.Where(id => !ids.Contains(id)).ToArray(); foreach (var id in removed) players.Remove(id);
            if (!ids.Contains(LocalId)) { var automatic = IsAutomatic; if (MatchActive) ReturnToLobby(); LeaveLobby(); if (automatic) SetStatus(MultiplayerText.Get("자동 방 다운로드 제한 시간 초과 · 다시 참가하세요")); return; }
            if (!IsAutomatic && removed.Length > 0 && IsHost && (state.Phase == "loading" || state.Phase == "waiting" || state.Phase == "countdown")) CancelMatch(MultiplayerText.Get("플레이어가 나가서 시작을 취소했습니다"));
            if (IsAutomatic && (state.Phase == "preparing" || state.Phase == "lobby" && state.Map != null))
                RefreshAutomaticDownload();
            else if (!IsQueuedForNextRound && state.Map != null && verifiedRevision != state.Revision)
            {
                mapDownload?.Cancel(); downloadingRevision = "";
                verifiedRevision = state.Revision; var found = MultiplayerMap.TryResolve(state.Map, out localPath);
                var p = LocalPlayer(); p.Ready = false; p.Revision = state.Revision; p.Hash = found ? state.Map.Hash : "";
                p.MapStatus = found ? "AVAILABLE" : "DOWNLOADING"; p.DownloadProgress = found ? 100 : 0; PublishPlayer();
                if (!found && state.Phase == "lobby") DownloadSelectedMap();
            }
            if (IsQueuedForNextRound) { LocalPlayer().Result = "NEXT ROUND"; }
            if (state.Phase == "loading" && !sceneArmed && !IsQueuedForNextRound) LaunchRound();
            if (IsHost && (state.Phase == "countdown" || state.Phase == "playing" || IsAutomatic && state.Phase == "loading") && (IsAutomatic || RoundPlayerCount > 0) && RoundPlayers.All(p => p.FinishedRound == state.Round))
            {
                ResetSkipVote();
                state.Phase = "results"; state.ResultsAt = NetworkNow + 3000;
                if (IsAutomatic) state.AutoNextAt = state.ResultsAt + 12000;
                PublishState(); Send(new LobbyMessage { Type = "results_begin", Round = state.Round, StartAt = state.ResultsAt });
            }
            Changed?.Invoke();
        }
        private MultiplayerPlayer LocalPlayer()
        {
            if (!players.TryGetValue(LocalId, out var player)) players[LocalId] = player = new MultiplayerPlayer { SteamId = LocalId, Name = MultiplayerMap.Limit(LocalName, 48) }; return player;
        }
        private async void DownloadSelectedMap()
        {
            var selected = state.Map; var revision = state.Revision; var lobby = lobbyId;
            if (selected == null || downloadingRevision == revision) return;
            mapDownload?.Cancel(); mapDownload = new CancellationTokenSource(); var token = mapDownload.Token;
            downloadingRevision = revision; var progress = 0;
            try
            {
                SetStatus(MultiplayerText.Get("선택된 맵 자동 다운로드 중…"));
                // Progress callbacks run on network threads. Only this integer
                // crosses threads; Unity UI and Steam updates stay in Update.
                var download = MultiplayerMapDownload.Download(selected.Id, selected.Hash, n => Interlocked.Exchange(ref progress, n), token);
                while (!download.IsCompleted)
                {
                    await System.Threading.Tasks.Task.Delay(250);
                    if (InLobby && lobbyId == lobby && state.Revision == revision)
                    { LocalPlayer().DownloadProgress = Volatile.Read(ref progress); PublishPlayer(); Changed?.Invoke(); }
                }
                await download; token.ThrowIfCancellationRequested();
                if (!InLobby || lobbyId != lobby || state.Revision != revision) return;
                if (!MultiplayerMap.TryResolve(selected, out localPath)) throw new InvalidOperationException(MultiplayerText.Get("맵 파일 확인에 실패했습니다"));
                var p = LocalPlayer(); p.Ready = false; p.Hash = selected.Hash; p.MapStatus = "AVAILABLE"; p.DownloadProgress = 100;
                PublishPlayer(); SetStatus(MultiplayerText.Get("맵 다운로드와 파일 확인 완료 · 모든 참가자 확인 후 준비할 수 있습니다"));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (InLobby && lobbyId == lobby && state.Revision == revision)
                { LocalPlayer().MapStatus = "ERROR"; LocalPlayer().Hash = ""; LocalPlayer().Ready = false; PublishPlayer(); SetStatus(MultiplayerText.Get("맵 다운로드 실패: ") + ex.GetBaseException().Message + MultiplayerText.Get(" · 맵 확인을 눌러 재시도")); }
            }
            finally { if (downloadingRevision == revision) downloadingRevision = ""; }
        }
        private void PublishPlayer()
        {
            var p = LocalPlayer(); p.Name = MultiplayerMap.Limit(LocalName, 48);
            p.TufId = Authenticated ? MultiplayerMap.Limit(TufOAuthService.Profile.UserId, 96) : "";
            p.AvatarUrl = Authenticated ? MultiplayerMap.Limit(TufOAuthService.Profile.AvatarUrl, 512) : "";
            steam.SetMemberData(lobbyId, PlayerKey, JsonConvert.SerializeObject(p));
        }
        private void PublishState()
        {
            if (!steam.SetData(lobbyId, "tufhelper_skip_voters_v9", JsonConvert.SerializeObject(state.SkipVoters))) throw new InvalidOperationException(MultiplayerText.Get("로비 상태 저장 실패"));
            if (IsAutomatic && !steam.SetData(lobbyId, "tufhelper_excluded_v9", JsonConvert.SerializeObject(state.AutoExcluded))) throw new InvalidOperationException(MultiplayerText.Get("로비 상태 저장 실패"));
            if (IsAutomatic && !steam.SetData(lobbyId, "tufhelper_participants_v9", JsonConvert.SerializeObject(state.AutoParticipants))) throw new InvalidOperationException(MultiplayerText.Get("로비 상태 저장 실패"));
            var json = JsonConvert.SerializeObject(state);
            while (System.Text.Encoding.UTF8.GetByteCount(json) > 3500 && state.PreviewTracks.Count > 1)
            {
                var focus = state.PreviewTracks.FindIndex(t => t.Id == state.Preview?.Id && t.File == state.Preview?.File);
                state.PreviewTracks.RemoveAt(focus > state.PreviewTracks.Count / 2 ? 0 : state.PreviewTracks.Count - 1);
                json = JsonConvert.SerializeObject(state);
            }
            steam.SetData(lobbyId, "tufhelper_mod", "TUFHelper");
            steam.SetData(lobbyId, "tufhelper_protocol", "9");
            steam.SetData(lobbyId, "tufhelper_visibility", state.Public ? "public" : "unlisted");
            steam.SetData(lobbyId, "tufhelper_phase", state.Phase);
            steam.SetData(lobbyId, "tufhelper_name", state.Name);
            steam.SetData(lobbyId, "tufhelper_host", IsAutomatic ? "AUTO" : MultiplayerMap.Limit(LocalName, 48));
            steam.SetData(lobbyId, "tufhelper_auto", state.AutoKind);
            steam.SetData(lobbyId, "tufhelper_track", MultiplayerMap.Limit(state.Map?.Song ?? MultiplayerText.Get("레벨 선택 중"), 80));
            if (!steam.SetData(lobbyId, StateKey, json)) throw new InvalidOperationException(MultiplayerText.Get("로비 상태 저장 실패"));
        }
        private LobbyState ReadLobbyState(ulong id)
        {
            var result = JsonConvert.DeserializeObject<LobbyState>(steam.GetData(id, StateKey));
            if (result != null)
            {
                var voters = steam.GetData(id, "tufhelper_skip_voters_v9");
                if (!string.IsNullOrEmpty(voters) && voters.Length <= 6500) result.SkipVoters = JsonConvert.DeserializeObject<List<ulong>>(voters)?.Where(v => v != 0).Distinct().Take(250).ToList() ?? new();
            }
            if (result != null && MultiplayerAutoRoom.Find(result.AutoKind) != null)
            {
                var excluded = steam.GetData(id, "tufhelper_excluded_v9");
                if (excluded.Length <= 6500 && !string.IsNullOrEmpty(excluded)) result.AutoExcluded = JsonConvert.DeserializeObject<List<ulong>>(excluded)?.Take(250).ToList() ?? new();
                var roster = steam.GetData(id, "tufhelper_participants_v9");
                if (roster.Length <= 6500 && !string.IsNullOrEmpty(roster)) result.AutoParticipants = JsonConvert.DeserializeObject<List<ulong>>(roster)?.Distinct().Take(250).ToList() ?? new();
            }
            return result;
        }

        private void LaunchRound()
        {
            if (sceneArmed || rejectedRound == state.Round || IsQueuedForNextRound) return;
            if (!MultiplayerMap.TryResolve(state.Map, out localPath))
            {
                rejectedRound = state.Round; SetStatus(MultiplayerText.Get("맵 확인 실패 · 시작할 수 없습니다")); LocalPlayer().Ready = false; PublishPlayer();
                Send(new LobbyMessage { Type = "load_failed", Round = state.Round });
                if (IsHost) CancelMatch(MultiplayerText.Get("방장의 맵 확인에 실패했습니다")); return;
            }
            ResetLiveMetrics();
            var p = LocalPlayer(); p.Ready = false; p.LoadedRound = p.FinishedRound = p.InputReadyRound = p.StartedRound = ""; p.Accuracy = 0; p.Misses = 0; p.MetricsSequence = 0; p.Judgements = new(); p.Result = "LOADING"; PublishPlayer();
            savedNoFail = GCS.useNoFail; GCS.useNoFail = true; sceneArmed = true; beginConsumed = loadedSent = localFinished = returning = false;
            GCS.customLevelPaths = new[] { localPath }; GCS.customLevelIndex = 0; GCS.internalLevelName = null; GCS.loadCustomFromBundle = false;
            GCS.checkpointNum = 0; GCS.speedTrialMode = false; GCS.practiceMode = false; GCS.currentSpeedTrial = GCS.nextSpeedRun = 1f;
            GCS.worldEntrance = null; GCS.sceneToLoad = "scnGame";
            ADOFAIGameplayHandler.LastOpenedTUFLevel = localPath; ADOFAIGameplayHandler.IsFromTUFHelper = true;
            ADOFAIGameplayHandler.EditorPlayPatch.CurrentLevelInfo = MultiplayerMap.FindInfo(state.Map.Id);
            ADOFAIGameplayHandler.EditorPlayPatch.RatingMode = false;
            MultiplayerLobbyView.Hide(); SetStatus(MultiplayerText.Get("모든 플레이어의 맵 로딩을 기다리는 중…"));
            UIScript.SwipeToBlack(() => SceneManager.LoadScene("scnGame"));
        }
        public void MarkGameReady()
        {
            if (!Authenticated || !MatchActive || !ADOBase.isScnGame || !loadedSent || scrController.instance?.isCutscene == true || beginConsumed || localFinished || (state.Phase != "loading" && state.Phase != "waiting")) return;
            var p = LocalPlayer(); if (p.InputReadyRound == state.Round) return;
            p.InputReadyRound = state.Round; p.Result = "READY"; PublishPlayer(); SetStatus(MultiplayerText.Get("준비 완료 · 다른 플레이어를 기다리는 중…"));
        }
        public bool TryGateStart(out bool allow) => TryGateStart(false, out allow);
        public bool TryGateStart(bool gameplayInput, out bool allow)
        {
            allow = false; if (!MatchActive || beginConsumed || !ADOBase.isScnGame) return false;
            if (gameplayInput) MarkGameReady();
            allow = Authenticated && LocalGameReady && loadedSent && (state.Phase == "countdown" || state.Phase == "playing") && state.StartAt > 0 && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (IsHost ? 0 : clockOffset) >= state.StartAt;
            if (allow)
            {
                beginConsumed = true; LocalPlayer().Result = "PLAYING"; LocalPlayer().StartedRound = state.Round; PublishPlayer(); scrController.instance.noFail = true; scrController.instance.freeroamInvulnerability = true;
                if (IsHost) { state.Phase = "playing"; PublishState(); }
            }
            return true;
        }
        public void Finish(string result)
        {
            if (!MatchActive || localFinished) return;
            var accuracy = LocalPlayer().Accuracy; var misses = LocalPlayer().Misses;
            if (ADOBase.isScnGame && scrController.instance != null) ReadMetrics(out accuracy, out misses);
            localFinished = true;
            var p = LocalPlayer(); p.Accuracy = accuracy; p.Misses = misses; p.Result = result; p.FinishedRound = state.Round;
            var tracker = ADOBase.isScnGame ? scrController.instance?.playerOne?.marginTracker : null;
            p.Judgements = tracker == null ? new() : MultiplayerJudgements.Capture(hit => tracker.GetHits(hit)); KeepResult(p);
            PublishPlayer(); Send(new LobbyMessage { Type = "result", Round = state.Round, Accuracy = accuracy, Misses = misses, Text = result, Judgements = p.Judgements.Copy() }); Changed?.Invoke();
        }
        internal static void ReadMetrics(out float accuracy, out int misses)
        {
            var tracker = scrController.instance?.playerOne?.marginTracker; var value = tracker?.percentXAcc ?? 0;
            accuracy = float.IsNaN(value) || float.IsInfinity(value) ? 0 : Mathf.Clamp(value * 100, 0, 100); misses = tracker?.GetDeaths() ?? 0;
        }
        public void ReturnToLobby()
        {
            if (returning) return; returning = true; if (MatchActive && !localFinished) Finish("DNF");
            if (InLobby && (state.Phase == "loading" || state.Phase == "waiting" || state.Phase == "countdown"))
            {
                if (IsHost) CancelMatch(MultiplayerText.Get("플레이어가 준비를 취소했습니다"));
                else Send(new LobbyMessage { Type = "return_lobby", Round = state.Round });
            }
            RestoreGameSettings(); Time.timeScale = 1; GCS.customLevelPaths = null; GCS.internalLevelName = null;
            ADOFAIGameplayHandler.IsFromTUFHelper = false;
            if (ADOBase.isScnGame) { MultiplayerLobbyView.Hide(); MoveToLobbyPatch.MoveToTUFMenu(); }
            else MultiplayerLobbyView.Open();
        }
        public void NewRound()
        { if (!IsAutomatic) NewRoundCore(); }
        private void NewRoundCore()
        {
            if (!IsHost || !ResultsReady) return;
            finalResults.Clear(); state.Phase = "lobby"; state.Revision = Guid.NewGuid().ToString("N"); state.Round = ""; state.StartAt = state.ResultsAt = 0;
            state.AutoParticipants.Clear();
            steam.SetJoinable(lobbyId, true); PublishState(); verifiedRevision = ""; RefreshLobby();
        }
        private void CancelMatch(string reason)
        {
            finalResults.Clear(); state.Phase = "lobby"; state.Round = ""; state.StartAt = state.ResultsAt = 0; state.Revision = Guid.NewGuid().ToString("N");
            steam.SetJoinable(lobbyId, true); PublishState(); SetStatus(reason); if (sceneArmed) ReturnToLobby();
        }
        private void RestoreGameSettings() { if (sceneArmed) GCS.useNoFail = savedNoFail; sceneArmed = false; }
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "scnGame") return;
            if (sceneArmed) { Finish("DNF"); RestoreGameSettings(); }
            if (InLobby && scene.name == "TUFLevelSelect") MultiplayerLobbyView.Open();
        }
    }
}
