using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Newtonsoft.Json;
using TUFHelper;
using TUFHelper.Multiplayer;
using TUFHelper.ModScripts.Json;

static class Program
{
    static int checks;
    static readonly string TestRoot=Path.Combine(Path.GetTempPath(),"TUFHelper-Multiplayer-Tests-"+Guid.NewGuid().ToString("N"));
    static void Check(bool v,string name){if(!v)throw new Exception("FAIL: "+name);checks++;Console.WriteLine("PASS: "+name);}
    static void Call(object o,string method)=>o.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,null);
    static void Select(ulong id){Steamworks.SteamClient.Account=id;TUFHelper.Main.Setting.LevelSaveFolder=Path.Combine(TestRoot,id.ToString());}
    static void Tick(SteamMultiplayerSession s,ulong id){Select(id);UnityEngine.Time.unscaledTime+=.6f;Call(s,"Update");}
    static void Main(string[] args)
    {
        if (args.Length==1&&args[0]=="--skip-votes") { SkipVoteChecks.Run(Check); Console.WriteLine(checks+" skip vote checks passed."); return; }
        if (args.Length == 1 && args[0] == "--live-catalog")
        {
            TUFHelper.Main.Client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            foreach (var room in MultiplayerAutoRoom.All)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var pool = room.Load(CancellationToken.None).GetAwaiter().GetResult();
                Check(pool.Count > 0 && pool.All(room.Accepts), "LIVE " + room.Kind + ": " + pool.Count + " eligible charts / " + timer.ElapsedMilliseconds + "ms");
            }
            return;
        }
        ValidateGameApi();
        ValidateMultiplayerPitch();
        TUFHelper.LanguageManager.CurrentLanguage=TUFHelperLanguage.English;Check(MultiplayerText.Get("로그아웃")=="Log out" && MultiplayerText.Get("TUF 로그인이 필요합니다")=="TUF login is required" && MultiplayerText.Get("플레이 완료 · 다른 플레이어를 기다리는 중…")=="Finished · waiting for other players…","English localization follows the TUFHelper language setting, including finish waiting");
        Check(MultiplayerText.Get("게임 진행중..")=="Game in progress.."&&MultiplayerText.Get("다음 판 참가 예약 완료")=="Reserved for the next round","game-in-progress and next-round reservation labels have English translations");
        TUFHelper.LanguageManager.CurrentLanguage=TUFHelperLanguage.Korean;Check(MultiplayerText.Get("로그아웃")=="로그아웃","Korean localization is preserved");
        DownloadChecks.Run(Check, TestRoot).GetAwaiter().GetResult();
        var info=new LevelListInfoElementJson{ID=42,Song="Test",Artist="Artist",Creator="Creator"};TUFHelper.Main.DownloadedLevels.Levels.Add(info);
        foreach(var id in new[]{1UL,2UL}){Select(id);Directory.CreateDirectory(Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42"));File.WriteAllText(Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42/map.adofai"),"{\"angleData\":[0,90,180]}");}
        Select(2);Directory.Delete(Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42"),true);DownloadChecks.ConfigureSessionDownload();
        Select(1);var host=new SteamMultiplayerSession();Call(host,"Awake");TufOAuthService.IsSignedIn=false;host.CreateLobby();host.JoinLobby("123");Check(!host.InLobby && !host.CanReady && !host.CanStart,"Steam alone cannot create, join, ready or start without TUF login");TufOAuthService.IsSignedIn=true;
        host.CreateLobby("공개 테스트 방", true);var code=host.LobbyCode;
        host.RefreshPublicRooms();
        Check(host.PublicRooms.Count==1 && host.PublicRooms[0].Name=="공개 테스트 방", "public room is discoverable with room name and capacity");
        var publicRoom=Steamworks.SteamMatchmaking.Rooms[ulong.Parse(code)];
        publicRoom.Members.AddRange(new ulong[]{21,22,23,24,25,26,27});host.RefreshPublicRooms();
        Check(host.PublicRooms.Count==0,"full rooms are excluded from discovery");publicRoom.Members.RemoveAll(id=>id>=21);
        publicRoom.Data["tufhelper_protocol"]="2";host.RefreshPublicRooms();Check(host.PublicRooms.Count==0,"incompatible protocol rooms are excluded from discovery");publicRoom.Data["tufhelper_protocol"]="9";
        Select(3);var hidden=new SteamMultiplayerSession();Call(hidden,"Awake");hidden.CreateLobby("초대 전용",false);
        var hiddenCode=hidden.LobbyCode;
        Select(1);host.RefreshPublicRooms();Check(host.PublicRooms.Count==1 && host.PublicRooms[0].Id==ulong.Parse(code),"unlisted room is excluded from public browser");
        Select(4);var invited=new SteamMultiplayerSession();Call(invited,"Awake");invited.JoinLobby(hiddenCode);
        Check(invited.InLobby && invited.RoomName=="초대 전용" && !invited.PublicRoom,"unlisted room can be joined by invitation ID");invited.LeaveLobby();Select(3);hidden.LeaveLobby();
        Select(2);var guest=new SteamMultiplayerSession();Call(guest,"Awake");guest.JoinLobby(code);Tick(host,1);Tick(guest,2);
        Check(host.IsHost==false,"host identity follows active Steam account");Select(1);Check(host.IsHost&&host.Players.Count==2,"create/join membership");
        Check(host.Players[1].TufId=="tuf-1" && host.Players[2].TufId=="tuf-2" && host.Players[2].AvatarUrl=="https://tuforums.com/avatar.png","TUF public identity and profile picture URL synchronize without OAuth tokens");
        host.SetSelectedLevel(info,Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42/map.adofai"));
        var context=new PumpContext();var previousContext=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(context);
        Tick(guest,2);var deadline=DateTime.UtcNow.AddSeconds(10);
        while(!guest.IsMapAvailable && DateTime.UtcNow<deadline){context.Pump();Thread.Sleep(10);}
        context.Pump();SynchronizationContext.SetSynchronizationContext(previousContext);
        Check(guest.IsMapAvailable && guest.Players[2].MapStatus=="AVAILABLE" && !guest.LocalReady,"confirmed map auto downloads and verifies a missing guest map without auto ready");
        Tick(host,1);Tick(guest,2);Tick(host,1);Tick(guest,2);
        Select(1);host.ToggleReady();Select(2);guest.ToggleReady();Tick(host,1);Check(host.CanStart,"all ready and verified hashes permit start");
        Select(2);File.WriteAllText(Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42/map.adofai"),"changed");guest.ToggleReady();Check(!guest.LocalReady,"changed map blocks readiness");
        File.WriteAllText(Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42/map.adofai"),"{\"angleData\":[0,90,180]}");guest.RecheckMap();guest.ToggleReady();Tick(host,1);
        host.SetBrowseOptions("Test", 2, 1, true, 21, 48, true, 3, 7);
        host.PreviewLevel(new LevelListInfoElementJson { ID=43, Song="Preview", Artist="Artist", Creator="Creator" });
        UnityEngine.Time.unscaledTime+=.2f; Tick(host,1);Tick(guest,2);
        Check(guest.BrowseOptions.Query=="Test" && guest.BrowseOptions.SortBy==2 && guest.BrowseOptions.SortOrder==1 && guest.BrowseOptions.Downloaded, "host Play search, sort and downloaded filter synchronize to guests");
        Check(guest.BrowseOptions.MinDiff==21&&guest.BrowseOptions.MaxDiff==48&&guest.BrowseOptions.EnableQ&&guest.BrowseOptions.MinQ==3&&guest.BrowseOptions.MaxQ==7,"host difficulty and Q ranges synchronize with the visible Play list");
        Select(2);guest.SetBrowseOptions("unauthorized",0,0,false);Check(guest.BrowseOptions.Query=="Test","guest cannot change room browsing options");
        Check(guest.BrowseOptions.MinDiff==21&&guest.BrowseOptions.EnableQ&&guest.BrowseOptions.MaxQ==7,"guest edits cannot overwrite the host's difficulty and Q filters");
        Select(1);host.SetTrackWindow(new[]{MultiplayerMap.Preview(info)});Tick(host,1);Tick(guest,2);
        Check(guest.PreviewTracks.Count==1 && guest.PreviewTracks[0].Id==42 && guest.BrowsingMap.Id==43,"host list scrolling synchronizes the visible window without changing map focus");
        Check(guest.BrowsingMap.Id==43 && guest.SelectedMap.Id==42 && guest.LocalReady,"host browsing sync does not confirm or reset readiness");
        Select(1);Check(!host.CanStart,"unconfirmed browsing blocks starting a different selected map");
        Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),2,JsonConvert.SerializeObject(new LobbyMessage{Type="preview",Nonce=Guid.NewGuid().ToString("N")}));Tick(host,1);
        Select(1);Check(host.SelectedMap.Id==42,"guest cannot confirm a map");
        host.SetSelectedLevel(info,Path.Combine(TUFHelper.Main.Setting.LevelSaveFolder,"42/map.adofai"));Tick(guest,2);Tick(host,1);Check(!host.LocalReady&& !host.Players[2].Ready,"map revision resets everyone ready");
        var remotePlayer=host.Players[2];var savedHash=remotePlayer.Hash;remotePlayer.Hash="";remotePlayer.MapStatus="DOWNLOADING";
        Check(!host.CanReady&&!host.CanStart,"one unfinished download blocks everyone readiness and start");remotePlayer.Hash=savedHash;remotePlayer.MapStatus="AVAILABLE";
        Check(!MultiplayerMap.IsSafeRelative("../secret.adofai")&&!MultiplayerMap.IsSafeRelative("C:/maps/map.adofai"),"reject remote traversal and absolute paths");
        Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),9,JsonConvert.SerializeObject(new LobbyMessage{Type="chat",Text="intruder",Nonce=Guid.NewGuid().ToString("N")}));Tick(host,1);Check(host.Chat.Count==0,"nonmember messages rejected");
        Select(1);host.ToggleReady();Select(2);guest.ToggleReady();Tick(host,1);scnGame.instance.isLoading=true;host.StartMatch();
        host.RefreshPublicRooms();Check(host.PublicRooms.Count==0,"playing and empty rooms are excluded from public discovery");Tick(guest,2);
        Check(host.MatchActive&&guest.MatchActive&&GCS.sceneToLoad=="scnGame"&&GCS.useNoFail,"direct scnGame launch with no fail");
        var loading=(LobbyState)typeof(SteamMultiplayerSession).GetField("state",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(host);
        Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),2,JsonConvert.SerializeObject(new LobbyMessage{Type="begin",Round=loading.Round,StartAt=1,Nonce=Guid.NewGuid().ToString("N")}));Tick(host,1);
        Check(host.Phase=="loading","nonhost cannot issue the start command");
        scnGame.instance.isLoading=false;
        Select(1);Check(host.TryGateStart(out var early)&&!early,"press-to-start blocked until all loaded");
        Tick(host,1);Tick(guest,2);Tick(host,1);Tick(guest,2);
        Select(1);Check(host.Phase=="countdown" && host.TryGateStart(out var waitingStart) && !waitingStart && host.LocalGameReady,"loading completion automatically readies the host but cannot skip the countdown");
        Check(host.TryGateStart(true,out var hostEarly) && !hostEarly && host.LocalGameReady,"early key presses cannot skip the shared countdown");
        Tick(guest,2);Tick(host,1);Check(host.Phase=="countdown" && !host.AllGameStarted,"both clients remain gated until the shared countdown expires");
        Check(host.ScoreText(host.Players[1])=="READY" && !host.ScoreText(host.Players[2]).Contains("MISS"),"waiting and ready rows hide MISS before every player starts");
        Select(2);Check(guest.TryGateStart(out var guestEarly) && !guestEarly && guest.LocalGameReady,"guest loading completion automatically readies without requiring a key");
        Check(guest.SecondsUntilStart<=3&&guest.SecondsUntilStart>2.7f,"the shared countdown is three seconds rather than three and a half");
        Tick(host,1);Tick(guest,2);Check(guest.Phase=="countdown" && host.Phase=="countdown","all in-game readiness schedules the shared countdown");Thread.Sleep(3700);
        Select(1);Check(host.TryGateStart(out var start)&&start,"host releases synchronized start");Tick(guest,2);Check(guest.TryGateStart(out start)&&start,"guest releases synchronized start");Tick(host,1);Tick(guest,2);Select(1);Check(host.AllGameStarted && host.ScoreText(host.Players[1]).Contains("MISS") && !host.ScoreText(host.Players[1]).Contains("PLAYING"),"all playing rows switch to misses and accuracy without PLAYING status");
        Select(1);scrController.instance.playerOne.marginTracker.percentXAcc=.9825f;scrController.instance.playerOne.marginTracker.Misses=3;Tick(host,1);Tick(guest,2);
        Check(Math.Abs(guest.Players[1].Accuracy-98.25f)<.001&&guest.Players[1].Misses==3,"live X-accuracy and misses transmitted");
        Select(1);scrController.instance.playerOne.marginTracker.percentXAcc=.9875f;Tick(host,1);Tick(guest,2);
        Check(Math.Abs(guest.Players[1].Accuracy-98.75f)<.001 && guest.Players[1].Misses==3,"accuracy keeps updating after misses");
        Select(1);var judgementTracker=scrController.instance.playerOne.marginTracker;
        judgementTracker.Hits=new(){[HitMargin.FailOverload]=2,[HitMargin.TooEarly]=8,[HitMargin.VeryEarly]=13,[HitMargin.EarlyPerfect]=42,[HitMargin.XPerfect]=4100,[HitMargin.PerfectMinus]=40,[HitMargin.PerfectPlus]=27,[HitMargin.LatePerfect]=20,[HitMargin.VeryLate]=3,[HitMargin.TooLate]=0,[HitMargin.FailMiss]=8,[HitMargin.Auto]=999,[HitMargin.Midspin]=888};
        var captured=MultiplayerJudgements.Capture(judgementTracker.GetHits);
        Check(captured.Counts.SequenceEqual(new[]{2,8,13,42,4167,20,3,0,8}) && captured.Total==4263,"nine judgement categories preserve the requested order and merge signed perfects without auto tiles");
        Check(!new MultiplayerJudgements{Miss=-1}.IsValid && !new MultiplayerJudgements{Perfect=1000001}.IsValid,"negative and oversized judgement counts are rejected");
        host.Finish("CLEAR");Tick(guest,2);
        Select(1);Check(host.HasLocalResult && host.BlockGameInput && !host.ResultsReady && host.MatchActive && ADOBase.isScnGame && host.FinishedPlayerCount==1 && !MoveToLobbyPatch.Transitions.ContainsKey(1) && !MultiplayerLobbyView.Opens.ContainsKey(1),"first finisher stays in game, blocks continue input and does not open results or transition");
        Select(2);Check(!guest.HasLocalResult && !guest.BlockGameInput && !guest.ResultsReady && guest.MatchActive && ADOBase.isScnGame,"unfinished peer keeps playing after another player finishes");
        Check(guest.ResultPlayers.Single(p=>p.SteamId==1).Judgements.Counts.SequenceEqual(captured.Counts),"the selected peer's final judgement breakdown survives Steam result serialization");
        Select(1);host.Players[1].Judgements.Perfect=0;Check(host.ResultPlayers.Single(p=>p.SteamId==1).Judgements.Perfect==4167,"final result selection uses an immutable copy of the player's counters");host.Players[1].Judgements.Perfect=4167;
        var round=host.Players[1].FinishedRound;
        Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),1,JsonConvert.SerializeObject(new LobbyMessage{Type="metrics",Round=round,Accuracy=0,Misses=999,Nonce=Guid.NewGuid().ToString("N")}));Tick(guest,2);
        Check(guest.Players[1].Result=="CLEAR"&&guest.Players[1].Accuracy>98,"late metrics cannot overwrite final result");
        Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),2,JsonConvert.SerializeObject(new LobbyMessage{Type="result",Round=round,Accuracy=100,Misses=0,Text="CLEAR",Judgements=new(){Miss=-1},Nonce=Guid.NewGuid().ToString("N")}));Tick(host,1);
        Check(host.Players[2].FinishedRound!=round,"malformed peer judgements cannot finalize a result");
        Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),2,JsonConvert.SerializeObject(new LobbyMessage{Type="results_begin",Round=round,StartAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-1,Nonce=Guid.NewGuid().ToString("N")}));
        Tick(host,1);Tick(guest,2);Check(host.Phase=="playing"&&guest.Phase=="playing"&&host.ResultsTransitionAt==0&&guest.ResultsTransitionAt==0,"a non-coordinator cannot forge a result deadline or force everyone out of the game");
        Select(2);guest.Finish("CLEAR");Check(!guest.ResultsReady && !MultiplayerLobbyView.Opens.ContainsKey(2),"last local finish still waits for authoritative room completion");
        MoveToLobbyPatch.DeferTransition=true;
        Tick(host,1);Check(host.Phase=="results","all results advance room to results");
        Check(host.ResultsTransitionAt>=host.NetworkNow+2900&&host.MatchActive&&!MoveToLobbyPatch.Transitions.ContainsKey(1),"all finishers keep the native detailed result for a shared three-second interval");
        Tick(guest,2);Check(guest.ResultsTransitionAt==host.ResultsTransitionAt&&guest.MatchActive&&!MoveToLobbyPatch.Transitions.ContainsKey(2),"both clients receive the same result transition deadline before leaving scnGame");
        Select(1);host.NewRound();Check(host.Phase=="results"&&host.MatchActive,"a new round cannot skip the in-game detailed result interval");
        var hold=(LobbyState)typeof(SteamMultiplayerSession).GetField("state",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(host);
        hold.ResultsAt=host.NetworkNow-1;Call(host,"PublishState");Tick(host,1);
        Check(ADOBase.isScnGame && host.BlockGameInput && !host.ResultsReady && MoveToLobbyPatch.Transitions[1]==1 && !MultiplayerLobbyView.Opens.ContainsKey(1),"all finished starts one native transition while results remain hidden during the wipe");
        Tick(host,1);Check(MoveToLobbyPatch.Transitions[1]==1,"subsequent updates cannot start a duplicate result transition");
        MoveToLobbyPatch.CompleteTransition();Check(host.ResultsReady && !host.MatchActive && !GCS.useNoFail && !host.BlockGameInput && MultiplayerLobbyView.Opens[1]==1,"host opens results only after reaching TUFHelper and restoring game settings");
        Tick(guest,2);Check(guest.BlockGameInput && !guest.ResultsReady && MoveToLobbyPatch.Transitions[2]==1 && !MultiplayerLobbyView.Opens.ContainsKey(2),"guest follows the host completion state through its own transition");
        MoveToLobbyPatch.CompleteTransition();Check(guest.ResultsReady && !guest.MatchActive && MultiplayerLobbyView.Opens[2]==1 && guest.ResultPlayers.All(guest.HasResult),"guest opens completed player results after the TUFHelper scene arrives");
        MoveToLobbyPatch.DeferTransition=false;
        var resultRoom=Steamworks.SteamMatchmaking.Rooms[ulong.Parse(code)];resultRoom.Members.Remove(2);Tick(host,1);
        Check(host.Players.Count==1 && host.ResultPlayers.Count==2 && host.ResultPlayers.Any(p=>p.SteamId==2),"completed results remain selectable after a player disconnects");resultRoom.Members.Add(2);Tick(host,1);Tick(guest,2);
        resultRoom.Owner=2;Tick(guest,2);Check(guest.IsHost && guest.Phase=="results" && guest.ResultPlayers.Count==2,"host transfer after a finished round preserves selectable results");
        resultRoom.Owner=1;Tick(host,1);Tick(guest,2);Select(1);
        host.ReturnToLobby();Check(!host.MatchActive&&!GCS.useNoFail,"return restores previous no fail setting");host.NewRound();Tick(guest,2);Check(host.Phase=="lobby"&&!host.LocalReady,"next round resets readiness");
        Check(!host.HasLocalResult && host.ResultPlayers.All(p=>!host.HasResult(p)),"a new round clears completed-result visibility");
        Select(2);TufOAuthService.IsSignedIn=false;guest.RefreshIdentity();Check(!guest.InLobby,"TUF logout immediately leaves the room");TufOAuthService.IsSignedIn=true;Tick(host,1);Check(host.Players.Count==1,"disconnect removes room member");
        host.ToggleReady();host.StartMatch();Tick(host,1);Tick(host,1);
        Check(host.Phase=="countdown" && host.MatchActive,"next round automatically readies and enters the shared countdown");
        host.ReturnToLobby();Check(host.Phase=="lobby" && !host.MatchActive,"returning before all keys are ready cancels the round cleanly");
        host.LeaveLobby();AutoRoomChecks.Run(Check,TestRoot);SkipVoteChecks.Run(Check);
        Console.WriteLine(checks+" integration checks passed.");
    }
    sealed class PumpContext : SynchronizationContext
    {
        readonly System.Collections.Concurrent.ConcurrentQueue<Action> jobs=new();
        public override void Post(SendOrPostCallback callback,object state)=>jobs.Enqueue(()=>callback(state));
        public void Pump(){while(jobs.TryDequeue(out var job))job();}
    }
    static void ValidateGameApi()
    {
        var managed=Environment.GetEnvironmentVariable("ADOFAI_MANAGED") ?? "D:/SteamLibrary/steamapps/common/A Dance of Fire and Ice/A Dance of Fire and Ice_Data/Managed";
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>{var p=Path.Combine(managed,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};
        var steam=Assembly.LoadFrom(Path.Combine(managed,"Facepunch.Steamworks.Win64.dll"));
        var liveApi=steam.GetType("Steamworks.SteamNetworking");
        Check(liveApi.GetMethods().Any(m=>m.Name=="SendP2PPacket"&&m.GetParameters().Length==5&&m.GetParameters()[1].ParameterType==typeof(byte[])),"game Steam API exposes the byte-array P2P send overload");
        Check(liveApi.GetMethods().Any(m=>m.Name=="ReadP2PPacket"&&m.GetParameters().Length==1)&&liveApi.GetField("OnP2PSessionRequest")!=null,"game Steam API exposes packet reads and the peer-session request delegate");
        foreach(var (type,method) in new[]{("Steamworks.Data.Lobby","SetPublic"),("Steamworks.Data.Lobby","SetInvisible"),("Steamworks.Data.LobbyQuery","RequestAsync"),("Steamworks.Data.LobbyQuery","WithKeyValue"),("Steamworks.Data.LobbyQuery","WithSlotsAvailable"),("Steamworks.Data.Lobby","Join"),("Steamworks.Data.Lobby","SendChatString"),("Steamworks.Data.Lobby","GetMemberData"),("Steamworks.SteamFriends","OpenGameInviteOverlay"),("Steamworks.SteamMatchmaking","CreateLobbyAsync")})
            Check(steam.GetType(type).GetMethod(method)!=null,"game Steam API "+method);
        var adapter=new SteamReflection();
        var subscribe=typeof(SteamReflection).GetMethod("Subscribe",BindingFlags.Instance|BindingFlags.NonPublic);
        subscribe.Invoke(adapter,new object[]{steam.GetType("Steamworks.SteamMatchmaking"),"OnChatMessage",new Action<object[]>(_=>{})});
        subscribe.Invoke(adapter,new object[]{steam.GetType("Steamworks.SteamFriends"),"OnGameLobbyJoinRequested",new Action<object[]>(_=>{})});
        adapter.Dispose();Check(true,"bind/unbind real Facepunch event delegates");
        var game=Assembly.LoadFrom(Path.Combine(managed,"Assembly-CSharp.dll"));
        var setup=game.GetType("scrConductor").GetMethod("SetupConductorWithLevelData");
        Check(setup?.GetParameters().Single().ParameterType==game.GetType("ADOFAI.LevelData"),"native conductor setup exposes the loaded LevelData before timing calculations");
        var settingsType=game.GetType("ADOFAI.LevelData").GetField("songSettings").FieldType;
        Check(settingsType.GetProperty("Item",new[]{typeof(string)})?.CanWrite==true,"native song settings allow a runtime pitch override");
        var actualMargins=Enum.GetNames(game.GetType("HitMargin"));Check(new[]{"FailOverload","TooEarly","VeryEarly","EarlyPerfect","XPerfect","PerfectMinus","PerfectPlus","LatePerfect","VeryLate","TooLate","FailMiss"}.All(actualMargins.Contains),"game exposes the real judgement counters used by result breakdowns");
        Check(game.GetType("scrController").GetField("showDetailedResults",BindingFlags.Public|BindingFlags.Static)?.FieldType==typeof(bool),"native personal result preference remains available without changing the saved option");
        Check(game.GetType("scrController").GetField("detailedResults")?.FieldType==game.GetType("DetailedResults")&&game.GetType("DetailedResults").GetMethod("Show")!=null,"game exposes its native detailed result panel for the end-of-round hold");
        foreach(var (type,method) in new[]{("scrUIController","DifficultyArrowPressed"),("scrUIController","ShowDifficultyContainer"),("EditorDifficultySelector","ToggleDifficulty"),("EditorDifficultySelector","SetChangeable")})
            Check(game.GetType(type).GetMethod(method,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)!=null,"game judgement selector lock target "+type+"."+method);
        foreach(var (type,method) in new[]{("scnGame","Play"),("scrController","OnLandOnPortal"),("scrController","PortalTravelAction"),("scrController","QuitToMainMenu"),("scrController","Restart"),("scrController","TogglePauseGame"),("scrPlayerManager","AnyValidInputWasTriggered")})
            Check(game.GetType(type).GetMethod(method,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)!=null,"game Harmony target "+method);
    }
    static void ValidateMultiplayerPitch()
    {
        ADOBase.isScnGame=true;
        var conductor=new scrConductor();
        foreach(var original in new[]{30,50,100})
        {
            var data=new ADOFAI.LevelData();data.songSettings["pitch"]=original;data.songSettings["bpm"]=180f;data.songSettings["volume"]=75;
            conductor.song.pitch=original/100f;GCS.currentSpeedTrial=.5f;GCS.nextSpeedRun=.3f;
            MultiplayerPitch.Apply(data,conductor,true);
            Check(data.pitch==100&&conductor.song.pitch==1f&&GCS.currentSpeedTrial==1f&&GCS.nextSpeedRun==1f&&Equals(data.songSettings["bpm"],180f)&&Equals(data.songSettings["volume"],75),"multiplayer normalizes "+original+"% pitch before timing without altering BPM or volume");
        }
        var reloaded=new ADOFAI.LevelData();reloaded.songSettings["pitch"]=30;conductor.song.pitch=.3f;
        MultiplayerPitch.Apply(reloaded,conductor,true);Check(reloaded.pitch==100&&conductor.song.pitch==1f,"reloaded multiplayer song settings also use 100% pitch");
        reloaded.songSettings["pitch"]=50;conductor.song.pitch=.5f;GCS.currentSpeedTrial=.8f;
        MultiplayerPitch.Apply(reloaded,conductor,false);Check(reloaded.pitch==50&&conductor.song.pitch==.5f&&GCS.currentSpeedTrial==.8f,"solo gameplay retains its map pitch and speed");
        ADOBase.isScnGame=false;MultiplayerPitch.Apply(reloaded,conductor,true);Check(reloaded.pitch==50&&conductor.song.pitch==.5f,"editor and menu contexts do not receive multiplayer pitch overrides");
        GCS.currentSpeedTrial=GCS.nextSpeedRun=1f;
    }
}
