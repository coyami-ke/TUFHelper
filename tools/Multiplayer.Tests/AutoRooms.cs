using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TUFHelper;
using TUFHelper.Multiplayer;
using TUFHelper.ModScripts.Json;

internal static class AutoRoomChecks
{
    const string Chart="{\"angleData\":[0,90,180]}";
    static Pump pump;
    static string root;
    static void Select(ulong id) { Steamworks.SteamClient.Account=id;Main.Setting.LevelSaveFolder=Path.Combine(root,id.ToString());if(pump!=null)SynchronizationContext.SetSynchronizationContext(pump.For(id)); }
    static void Call(object o,string method)=>o.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,null);
    static LobbyState State(SteamMultiplayerSession s)=>(LobbyState)s.GetType().GetField("state",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(s);
    static SteamMultiplayerSession New(ulong id) { Select(id);var s=new SteamMultiplayerSession();Call(s,"Awake");return s; }
    static void Tick(SteamMultiplayerSession s,ulong id) { Select(id);pump.Drain();UnityEngine.Time.unscaledTime+=.6f;Call(s,"Update"); }
    static void Until(Func<bool> condition,ulong id) { var end=DateTime.UtcNow.AddSeconds(10);while(!condition() && DateTime.UtcNow<end){Select(id);pump.Drain();Thread.Sleep(5);}Select(id);pump.Drain();if(!condition())throw new Exception("Automatic test operation timed out"); }
    static void Join(SteamMultiplayerSession s,ulong id,string kind) { Select(id);var job=s.JoinAutomaticRoom(kind);Until(()=>job.IsCompleted,id);job.GetAwaiter().GetResult(); }
    static LevelListInfoElementJson Level(int id,int diff,bool cleared=false)=>new(){ID=id,DiffId=diff,Song="Auto "+id,Artist="Artist",Creator="Creator",IsCleared=cleared,DlLink="https://cdn.example.test/"+id+".zip",Difficulty=new(){Name=diff<=20?"P"+diff:diff<=40?"G"+(diff-20):"U"+(diff-40)}};
    public static void Run(Action<bool,string> check,string testRoot)
    {
        root=Path.Combine(testRoot,"auto");pump=new Pump();var previous=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(pump);
        try
        {
            var p=MultiplayerAutoRoom.Find("planetary");var g=MultiplayerAutoRoom.Find("galactic");var u=MultiplayerAutoRoom.Find("universal");
            check(p.Accepts(Level(1,1))&&p.Accepts(Level(2,20))&&!p.Accepts(Level(3,0))&&!p.Accepts(Level(4,21)),"Planetary includes uncleared P1-P20 and rejects out-of-range charts");
            check(g.Accepts(Level(1,21))&&g.Accepts(Level(2,40))&&!g.Accepts(Level(3,20))&&!g.Accepts(Level(4,41)),"Galactic includes uncleared G1-G20 and rejects out-of-range charts");
            check(u.Accepts(Level(1,41,true))&&u.Accepts(Level(2,55,true))&&!u.Accepts(Level(3,56,true))&&!u.Accepts(Level(4,41,false)),"Universal accepts only globally cleared U1-U15, excluding U16 and uncleared charts");
            var currentApi=JsonConvert.DeserializeObject<LevelListInfoElementJson>("{\"id\":17158,\"diffId\":48,\"clears\":1,\"dlLink\":\"https://api.tuforums.com/cdn/chart\",\"difficulty\":{\"name\":\"U8\"}}");
            check(!currentApi.IsCleared && u.Accepts(currentApi),"current TUF response without isCleared still includes a Universal chart with recorded clears");
            currentApi.Clears=0;check(!u.Accepts(currentApi),"Universal still rejects zero-clear charts when the legacy flag is absent");
            check(MultiplayerMap.Preview(new(){ID=1,DiffId=1,Difficulty=new(){Name=null}}).DifficultyIconPath=="DiffIcons/P1.png" && MultiplayerMap.Preview(new(){ID=2,DiffId=40}).DifficultyIconPath=="DiffIcons/G20.png" && MultiplayerMap.Preview(new(){ID=3,DiffId=55}).DifficultyIconPath=="DiffIcons/U15.png","remote chart previews resolve the existing P, G and U difficulty icon paths without a local download");
            check(MultiplayerMap.Preview(new(){ID=1,DiffId=48,Difficulty=new(){Name="48"}}).Difficulty=="U8" && MultiplayerMap.Preview(new(){ID=2,DiffId=21,Difficulty=new(){Name=null}}).Difficulty=="G1","missing and numeric difficulty labels recover their actual PGU names");
            var invalid=Level(1,1);invalid.IsHidden=true;var deleted=Level(2,1);deleted.IsDeleted=true;var badLink=Level(3,1);badLink.DlLink="file:///private";
            check(!p.Accepts(invalid)&&!p.Accepts(deleted)&&!p.Accepts(badLink),"automatic catalogue excludes hidden, deleted and non-downloadable charts");
            check(p.LineColor=="#0091ef"&&g.LineColor=="#ff5e60"&&u.LineColor=="#311f47","three room lines preserve the requested exact colors");
            var queue=MultiplayerAutoRoom.Queue(new[]{Level(1,1),Level(2,2),Level(3,3),Level(3,3)},new[]{1},new Random(1));
            check(queue.Count==2&&queue.Distinct().Count()==2&&!queue.Contains(1),"generated queue avoids duplicates and recently played maps when alternatives exist");
            check(MultiplayerAutoRoom.Queue(new[]{Level(1,1)},new[]{1},new Random(1)).SequenceEqual(new[]{1}),"single-chart rooms refill their queue instead of stopping");
            check(MultiplayerAutoRoom.SpinPosition(0,100,3900,7)==0&&MultiplayerAutoRoom.SpinPosition(3900,100,3900,7)==35&&MultiplayerAutoRoom.SpinPosition(9000,100,3900,7)==35,"shared 3.8-second roulette clamps to the exact centre winner");
            var server=new Server();Main.Client=new HttpClient(server);
            var catalog=u.Load(CancellationToken.None);Until(()=>catalog.IsCompleted,101);
            check(catalog.Result.Count==2&&catalog.Result.All(u.Accepts)&&server.Offsets.Contains(100),"automatic catalogue pages the public API and locally rechecks Universal clearance and range");
            var large=new LargeCatalogue();Main.Client=new HttpClient(large);var sampled=p.Load(CancellationToken.None);Until(()=>sampled.IsCompleted,101);
            check(sampled.Result.Count>0&&sampled.Result.All(p.Accepts)&&large.Requests==2&&large.Offsets.Distinct().Count()==2,"5292-chart Planetary catalogue starts from two distinct sampled pages instead of waiting for all 53 pages");
            large=new LargeCatalogue{FailSecond=true};Main.Client=new HttpClient(large);sampled=p.Load(CancellationToken.None);Until(()=>sampled.IsCompleted,101);
            check(sampled.Result.Count>0&&large.Requests==2,"later catalogue request failure preserves the already usable pool");
            Main.Client=new HttpClient(server);
            using(var canceled=new CancellationTokenSource()){canceled.Cancel();var job=p.Load(canceled.Token);check(job.IsCanceled,"canceled auto catalogue stops without building a queue");}
            var host=New(101);TufOAuthService.IsSignedIn=false;Join(host,101,"planetary");check(!host.InLobby,"automatic rooms also require TUF login");TufOAuthService.IsSignedIn=true;
            Join(host,101,"planetary");check(host.IsAutomatic&&host.PlayerLimit==250&&host.RoomName=="Planetary Room"&&Steamworks.SteamMatchmaking.Rooms[ulong.Parse(host.LobbyCode)].Capacity==250,"first automatic entry creates a public Steam lobby at its 250-member limit");
            var code=host.LobbyCode;Tick(host,101);check(host.Phase=="roulette"&&State(host).AutoSpinUntil-State(host).AutoSpinAt==3800,"automatic room starts a 3.8-second shared roulette without a host button");
            State(host).AutoExcluded=Enumerable.Range(0,250).Select(i=>ulong.MaxValue-(ulong)i).ToList();Call(host,"PublishState");
            var metadata=Steamworks.SteamMatchmaking.Rooms[ulong.Parse(code)].Data;
            check(metadata.All(pair=>System.Text.Encoding.UTF8.GetByteCount(pair.Value)<8192),"maximum automatic exclusion list is split from state and stays within Steam metadata value limits");State(host).AutoExcluded.Clear();Call(host,"PublishState");
            host.RefreshPublicRooms();check(host.PublicRooms.All(r=>r.Id!=ulong.Parse(code)),"automatic rooms are separated from ordinary public rooms");
            var guest=New(102);Join(guest,102,"planetary");check(guest.LobbyCode==code&&guest.IsAutomatic&&guest.Phase=="roulette","next player joins the same worldwide automatic room during roulette");
            var stalled=New(103);stalled.JoinLobby(code);if(!stalled.IsAutomatic)throw new Exception("Automatic invitation ID did not join the roulette");
            Select(101);var original=host.BrowsingMap.Id;host.PreviewLevel(Level(999,1));host.SetBrowseOptions("manual",0,0,false);host.ConfirmLevel(Level(999,1));host.StartMatch();host.ToggleReady();
            check(host.BrowsingMap.Id==original&&host.BrowseOptions.Query==""&&host.Phase=="roulette"&&!host.CanReady&&!host.CanStart,"automatic coordinator has no manual map, filter, ready or start controls");
            server.HoldDownloads=true;
            State(host).AutoSpinAt=host.NetworkNow-5000;State(host).AutoSpinUntil=host.NetworkNow-100;Call(host,"PublishState");Tick(host,101);Tick(guest,102);Tick(stalled,103);Tick(host,101);
            check(host.Phase=="preparing"&&State(host).Map==null&&State(host).AutoDownloadAt>host.NetworkNow&&server.Downloads.Count==0,"roulette publishes the confirmed map ID and common future start before anyone downloads");
            State(host).AutoDownloadAt=host.NetworkNow-1;State(host).AutoDeadline=State(host).AutoDownloadAt+60000;Call(host,"PublishState");Tick(host,101);Tick(guest,102);Tick(stalled,103);
            check(server.Downloads.OrderBy(id=>id).SequenceEqual(new[]{101UL,102UL,103UL})&&State(host).Map==null&&host.Players[101].MapStatus=="DOWNLOADING","all three clients start archive requests while the coordinator is still downloading");
            server.Release(102);Until(()=>guest.Players[102].MapStatus=="DOWNLOADED",102);
            check(guest.Players[102].DownloadProgress==100&&!guest.LocalReady&&host.Players[101].MapStatus=="DOWNLOADING"&&State(host).Map==null,"a guest finishes independently before the coordinator and waits only for hash verification");
            server.Release(101);Until(()=>host.Players[101].MapStatus=="DOWNLOADED",101);Tick(host,101);
            check(host.Phase=="lobby"&&host.SelectedMap.Id==original&&host.IsMapAvailable,"coordinator hash is published after downloads have already started everywhere");
            Tick(host,101);Tick(guest,102);Tick(host,101);Tick(guest,102);Tick(host,101);Tick(guest,102);Tick(host,101);
            Select(101);check(host.Phase=="lobby"&&host.LocalReady&&host.Players[102].Ready&&!host.Players[103].Ready,"verified players ready automatically after clock sync while unfinished download keeps the room waiting");
            check(server.Downloads.Count==3&&State(guest).AutoDeadline==State(host).AutoDeadline,"publishing the canonical hash neither restarts peer downloads nor resets their shared deadline");
            Select(103);stalled.Players[103].DownloadUntil=stalled.NetworkNow-1;Call(stalled,"PublishPlayer");Select(101);State(host).AutoDeadline=host.NetworkNow-1;Call(host,"PublishState");Tick(host,101);
            check(State(host).AutoExcluded.Contains(103)&&!host.Players.ContainsKey(103)&&host.MatchActive,"60-second download expiry excludes the stalled player and lets remaining ready players launch");
            Tick(stalled,103);check(!stalled.InLobby&&stalled.Status.Contains("제한 시간"),"timed-out client automatically leaves with a localized explanation");
            Tick(guest,102);Tick(host,101);Tick(guest,102);Tick(host,101);Select(101);
            check(host.LocalGameReady&&State(host).Phase=="countdown"&&host.InGameReadyCount==2,"automatic room also readies every loaded player in scnGame without a key or manual host start");
            State(host).StartAt=host.NetworkNow-1;Call(host,"PublishState");host.TryGateStart(out var hs);Tick(guest,102);guest.TryGateStart(out var gs);check(hs&&gs,"automatic participants release the same timestamp gate");
            Select(101);host.Finish("CLEAR");Tick(guest,102);Select(101);check(!host.ResultsReady&&host.MatchActive,"automatic first finisher still waits for everyone before results");
            Select(102);guest.Finish("CLEAR");Tick(host,101);Tick(guest,102);Select(101);
            check(host.MatchActive&&guest.MatchActive&&!host.ResultsReady&&State(host).ResultsAt==State(guest).ResultsAt,"automatic participants also wait together on the native detailed result deadline");
            State(host).ResultsAt=host.NetworkNow-1;Call(host,"PublishState");Tick(host,101);Tick(guest,102);Select(101);
            check(host.ResultsReady&&State(host).AutoNextAt>host.NetworkNow,"automatic completed round returns to TUFHelper and schedules a result viewing interval");
            State(host).AutoNextAt=host.NetworkNow-1;Call(host,"PublishState");Tick(host,101);check(host.Phase=="roulette"&&State(host).Preview.Id!=original&&!host.HasLocalResult,"result interval automatically advances to a different queued map and a fresh roulette");
            var savedQueue=State(host).AutoQueue.ToArray();var nextId=State(host).Preview.Id;host.LeaveLobby();Tick(guest,102);Select(102);
            check(guest.IsHost&&guest.IsAutomatic&&guest.Phase=="roulette"&&State(guest).Preview.Id==nextId&&State(guest).AutoQueue.SequenceEqual(savedQueue),"automatic coordinator departure preserves the selected map, queue and roulette instead of canceling");
            var room=Steamworks.SteamMatchmaking.Rooms[ulong.Parse(code)];for(ulong i=5000;room.Members.Count<250;i++)room.Members.Add(i);
            guest.RefreshPublicRooms();check(guest.AutomaticRooms["planetary"].Members==250&&guest.AutomaticRooms["planetary"].Capacity==250,"a full automatic room remains visible as 250/250 in the directory");
            var overflow=New(104);Join(overflow,104,"planetary");check(overflow.IsAutomatic&&overflow.LobbyCode!=code&&overflow.PlayerLimit==250,"full automatic room creates another physical lobby under the same logical entry");
            Select(104);overflow.LeaveLobby();room.Members.RemoveAll(id=>id>=5000);Select(102);guest.LeaveLobby();
            var replacement=New(105);Join(replacement,105,"planetary");check(replacement.IsAutomatic&&replacement.LobbyCode!=code,"empty rooms are recreated on demand rather than falsely treated as persistent Steam servers");
            State(replacement).Phase="preparing";State(replacement).AutoDeadline=replacement.NetworkNow-1;Tick(replacement,105);
            check(!replacement.InLobby&&replacement.Status.Contains("제한 시간"),"automatic coordinator also exits if its own canonical download exceeds the deadline");
            var transferHost=New(106);Join(transferHost,106,"planetary");Tick(transferHost,106);
            var transferGuest=New(107);Join(transferGuest,107,"planetary");var other=New(108);Join(other,108,"planetary");
            Select(106);State(transferHost).AutoSpinAt=transferHost.NetworkNow-5000;State(transferHost).AutoSpinUntil=transferHost.NetworkNow-1;Call(transferHost,"PublishState");Tick(transferHost,106);
            State(transferHost).AutoDownloadAt=transferHost.NetworkNow-1;var deadline=State(transferHost).AutoDeadline=transferHost.NetworkNow+60000;Call(transferHost,"PublishState");
            Tick(transferHost,106);Tick(transferGuest,107);Tick(other,108);Select(106);transferHost.LeaveLobby();Tick(transferGuest,107);
            check(transferGuest.IsHost&&State(transferGuest).AutoDeadline==deadline&&server.Downloads.Count(id=>id==107)==1&&server.Downloads.Count(id=>id==108)==1,"coordinator transfer during download preserves in-flight requests and the original common deadline");
            server.Release(107);Until(()=>transferGuest.Players[107].MapStatus=="DOWNLOADED",107);Tick(transferGuest,107);Tick(other,108);server.Release(108);
            Until(()=>other.Players[108].MapStatus=="AVAILABLE",108);Select(107);
            check(transferGuest.IsMapAvailable&&other.IsMapAvailable&&server.Downloads.Count(id=>id==108)==1,"remaining players finish and verify after coordinator departure without downloading again");
            transferGuest.LeaveLobby();Select(108);other.LeaveLobby();
            NextRoundAndLive(check);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
    static void NextRoundAndLive(Action<bool,string> check)
    {
        var server=new Server{HoldDownloads=true};Main.Client=new HttpClient(server);
        var host=New(201);Join(host,201,"planetary");Tick(host,201);
        host.RefreshPublicRooms();
        check(host.AutomaticRooms["planetary"].Members==1&&host.AutomaticRooms["planetary"].Capacity==250&&host.AutomaticRooms["planetary"].Phase=="roulette","automatic room directory exposes actual 1/250 count and roulette phase");
        var code=host.LobbyCode;var chart=host.BrowsingMap.Id;
        State(host).AutoSpinAt=host.NetworkNow-5000;State(host).AutoSpinUntil=host.NetworkNow-1;Call(host,"PublishState");Tick(host,201);
        State(host).AutoDownloadAt=host.NetworkNow-10000;State(host).AutoDeadline=host.NetworkNow+50000;Call(host,"PublishState");
        var late=New(202);Join(late,202,"planetary");Tick(host,201);Tick(late,202);
        check(late.LobbyCode==code&&late.Phase=="preparing"&&late.BrowsingMap.Id==chart&&!late.IsQueuedForNextRound&&server.Downloads.Contains(202),"entry after roulette keeps the exact winner and starts that round's download immediately");
        check(late.Players[202].DownloadUntil>=late.NetworkNow+59000,"late download entrant receives a full one-minute window");
        server.Release(201);server.Release(202);Until(()=>host.Players[201].MapStatus=="DOWNLOADED",201);Tick(host,201);
        Tick(late,202);Until(()=>late.Players[202].MapStatus=="AVAILABLE",202);
        for(var i=0;i<4;i++){Tick(host,201);Tick(late,202);}
        check(host.MatchActive&&late.MatchActive&&State(host).AutoParticipants.OrderBy(x=>x).SequenceEqual(new[]{201UL,202UL}),"launch freezes the round roster while keeping the automatic room joinable");
        var queue=New(203);UnityEngine.SceneManagement.SceneManager.LoadScene("TUFLevelSelect");Join(queue,203,"planetary");Tick(host,201);Select(203);
        check(queue.LobbyCode==code&&queue.IsQueuedForNextRound&&!queue.MatchActive&&!ADOBase.isScnGame&&host.RoundPlayerCount==2&&host.Players.Count==3,"gameplay entry reserves the next round without launching or blocking the current pair");
        host.RefreshPublicRooms();check(host.AutomaticRooms["planetary"].Members==3&&MultiplayerAutoRoom.InGame(host.AutomaticRooms["planetary"].Phase),"directory shows all three members and game-in-progress while the reserve waits");
        Select(201);State(host).StartAt=host.NetworkNow-1;Call(host,"PublishState");host.TryGateStart(out var hs);Tick(late,202);late.TryGateStart(out var gs);
        scrController.instance.playerOne.marginTracker.percentXAcc=1;scrController.instance.playerOne.marginTracker.Misses=0;
        Tick(host,201);Tick(late,202);check(hs&&gs&&host.AllGameStarted&&late.AllGameStarted,"the reserve is excluded from the in-game ready and playing gates");
        Select(201);scrController.instance.playerOne.marginTracker.percentXAcc=.9825f;scrController.instance.playerOne.marginTracker.Misses=1;
        host.CaptureLiveMetrics();
        check(Math.Abs(host.Players[201].Accuracy-98.25f)<.001&&host.Players[201].Misses==1,"local accuracy and death update synchronously at capture without a timer");
        Select(202);Call(late,"Update");
        check(Math.Abs(late.Players[201].Accuracy-98.25f)<.001&&late.Players[201].Misses==1,"a Steam P2P death snapshot arrives without waiting for the 0.5-second metadata poll");
        var sequence=late.Players[201].MetricsSequence;
        var stale=MultiplayerLiveMetrics.Encode(State(host).Round,new[]{new MultiplayerLiveMetric{Player=201,Sequence=sequence,Accuracy=1,Misses=99}});
        Steamworks.SteamNetworking.Inject(201,202,stale);Call(late,"Update");
        check(late.Players[201].Misses==1&&late.Players[201].Accuracy>98,"out-of-order and duplicate live snapshots cannot move the board backwards");
        var forged=MultiplayerLiveMetrics.Encode(State(host).Round,new[]{new MultiplayerLiveMetric{Player=201,Sequence=sequence+100,Accuracy=1,Misses=99}});
        Steamworks.SteamNetworking.Inject(203,202,forged);Call(late,"Update");Select(201);Steamworks.SteamNetworking.Inject(202,201,forged);Call(host,"Update");
        check(host.Players[201].Misses==1&&late.Players[201].Misses==1,"reserved members and forged peer identities cannot alter another player's live score");
        var wrong=MultiplayerLiveMetrics.Encode(Guid.NewGuid().ToString("N"),new[]{new MultiplayerLiveMetric{Player=201,Sequence=sequence+100,Accuracy=1,Misses=99}});
        Select(202);Steamworks.SteamNetworking.Inject(201,202,wrong);Call(late,"Update");
        check(late.Players[201].Misses==1,"live packets from another round are discarded");
        Select(201);UnityEngine.Time.unscaledTime+=.06f;scrController.instance.playerOne.marginTracker.percentXAcc=.9875f;host.CaptureLiveMetrics();Call(host,"LateUpdate");Select(202);Call(late,"Update");
        check(Math.Abs(late.Players[201].Accuracy-98.75f)<.001,"changed accuracy reaches a peer in the next 50ms live send slot");
        Select(201);host.Finish("CLEAR");
        Select(202);scrController.instance.playerOne.marginTracker.Misses=2;late.CaptureLiveMetrics();Select(201);Call(host,"Update");
        check(host.Players[202].Misses==2,"a finished coordinator keeps receiving live deaths while another player plays");
        Select(203);Steamworks.SteamMatchmaking.Emit(ulong.Parse(code),203,JsonConvert.SerializeObject(new LobbyMessage{Type="result",Round=State(host).Round,Text="CLEAR",Judgements=new(),Nonce=Guid.NewGuid().ToString("N")}));Tick(host,201);
        check(host.ResultPlayers.Count==2&&host.ResultPlayers.All(x=>x.SteamId!=203),"reserved members cannot inject a result into the active round");
        Select(202);late.Finish("CLEAR");Tick(host,201);Tick(late,202);Tick(queue,203);Select(201);
        check(host.MatchActive&&late.MatchActive&&!queue.ResultsReady&&State(host).ResultsAt==State(late).ResultsAt,"reserved members do not bypass or see results before the active participants' shared delay");
        State(host).ResultsAt=host.NetworkNow-1;Call(host,"PublishState");Tick(host,201);Tick(late,202);Tick(queue,203);Select(201);
        check(host.ResultsReady&&host.ResultPlayers.Count==2&&queue.IsQueued(203),"current participants finish normally and open results while the reservation remains");
        State(host).AutoNextAt=host.NetworkNow-1;Call(host,"PublishState");Tick(host,201);Tick(queue,203);Select(201);
        check(host.Phase=="roulette"&&queue.Phase=="roulette"&&!queue.IsQueued(203)&&queue.LobbyCode==code,"reserved member automatically joins the next shared roulette in the same room");
        State(host).AutoSpinUntil=host.NetworkNow-1;Call(host,"PublishState");Tick(host,201);State(host).AutoDownloadAt=host.NetworkNow-1;Call(host,"PublishState");Tick(queue,203);
        check(server.Downloads.Contains(203),"reserved member automatically starts downloading the next selected chart");
        Select(201);host.LeaveLobby();Select(202);late.LeaveLobby();Select(203);queue.LeaveLobby();
    }
    sealed class Pump : SynchronizationContext
    {
        readonly System.Collections.Concurrent.ConcurrentQueue<(ulong Id,Action Job)> work=new();
        public SynchronizationContext For(ulong id)=>new AccountContext(this,id);
        public override void Post(SendOrPostCallback cb,object state)=>work.Enqueue((Steamworks.SteamClient.Account,()=>cb(state)));
        public void Drain(){var previous=Steamworks.SteamClient.Account;try{while(work.TryDequeue(out var job)){Select(job.Id);job.Job();}}finally{Select(previous);}}
        sealed class AccountContext : SynchronizationContext
        {
            readonly Pump owner;readonly ulong id;
            public AccountContext(Pump owner,ulong id){this.owner=owner;this.id=id;}
            public override void Post(SendOrPostCallback cb,object state)=>owner.work.Enqueue((id,()=>cb(state)));
        }
    }
    sealed class Server : HttpMessageHandler
    {
        public HashSet<int> Offsets=new();
        public bool HoldDownloads;
        public List<ulong> Downloads=new();
        readonly Dictionary<ulong,TaskCompletionSource<HttpResponseMessage>> pending=new();
        public void Release(ulong id){pending[id].SetResult(Archive());}
        static HttpResponseMessage Archive()
        {
            using var buffer=new MemoryStream();using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true)){var entry=zip.CreateEntry("map.adofai");using var writer=new StreamWriter(entry.Open());writer.Write(Chart);}
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(buffer.ToArray())};
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();object payload;
            if(request.RequestUri.AbsolutePath.EndsWith("/levels"))
            {
                var second=request.RequestUri.Query.Contains("offset=100");Offsets.Add(second?100:0);
                var universal=request.RequestUri.Query.Contains("U1,U15");
                payload=new LevelListInfoJson{HasMore=!second,Results=universal ? second?new(){Level(403,55,true),Level(404,56,true)}:new(){Level(401,41,true),Level(402,41,false)} : new(){Level(301,1),Level(302,20)}};
            }
            else if(request.RequestUri.Host=="api.tuforums.com")
            {
                var id=int.Parse(request.RequestUri.Segments.Last());payload=new LevelListElementId{Level=Level(id,id==301?1:20)};
            }
            else
            {
                var id=Steamworks.SteamClient.Account;Downloads.Add(id);
                if(!HoldDownloads)return Task.FromResult(Archive());
                var job=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);pending[id]=job;
                token.Register(()=>job.TrySetCanceled(token));return job.Task;
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonConvert.SerializeObject(payload))});
        }
    }
    sealed class LargeCatalogue : HttpMessageHandler
    {
        public int Requests;
        public bool FailSecond;
        public List<int> Offsets=new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();Requests++;
            var offset=int.Parse(request.RequestUri.Query.Split('&').Single(p=>p.StartsWith("offset=")).Substring(7));Offsets.Add(offset);
            if(FailSecond&&Requests==2)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonConvert.SerializeObject(new{total=5292,hasMore=true,results=Enumerable.Range(1,100).Select(i=>Level(offset+i,i%20+1)).ToArray()}))});
        }
    }
}
