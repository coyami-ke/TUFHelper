using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using TUFHelper;
using TUFHelper.Multiplayer;
using UnityEngine.SceneManagement;

static class SkipVoteChecks
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Select(ulong id) => Steamworks.SteamClient.Account = id;
    static void Call(object owner, string method) => owner.GetType().GetMethod(method, Private).Invoke(owner, null);
    static LobbyState State(SteamMultiplayerSession s) => (LobbyState)typeof(SteamMultiplayerSession).GetField("state", Private).GetValue(s);
    static void Set(SteamMultiplayerSession s, string name, object value) => typeof(SteamMultiplayerSession).GetField(name, Private).SetValue(s, value);
    static void Tick(SteamMultiplayerSession s, ulong id) { Select(id); UnityEngine.Time.unscaledTime += .6f; Call(s,"Update"); }
    public static void Run(Action<bool,string> check)
    {
        var sessions = new SteamMultiplayerSession[3];
        for(var i=0;i<3;i++) { Select((ulong)(70+i)); sessions[i]=new(); Call(sessions[i],"Awake"); if(i==0)sessions[i].CreateLobby("Skip tests",true);else sessions[i].JoinLobby(sessions[0].LobbyCode); }
        var host=sessions[0]; var peer=sessions[1]; var third=sessions[2]; var roomId=ulong.Parse(host.LobbyCode);
        foreach(var i in Enumerable.Range(0,3)) Tick(sessions[i],(ulong)(70+i));
        Select(70); var state=State(host); state.Round=Guid.NewGuid().ToString("N"); state.Phase="playing"; Call(host,"PublishState");
        for(var i=0;i<3;i++)
        {
            Select((ulong)(70+i)); Call(sessions[i],"RefreshLobby"); SceneManager.LoadScene("scnGame");
            foreach(var field in new[]{"sceneArmed","loadedSent","beginConsumed"})Set(sessions[i],field,true);
            var p=sessions[i].Players[(ulong)(70+i)]; p.StartedRound=p.LoadedRound=p.InputReadyRound=state.Round; p.Result="PLAYING"; Call(sessions[i],"PublishPlayer");
        }
        foreach(var i in Enumerable.Range(0,3)) Tick(sessions[i],(ulong)(70+i));
        Select(70); check(host.SkipVoteRequired==2&&host.CanVoteToSkip,"three participants require two skip votes");
        state.AutoKind="universal";state.AutoParticipants.AddRange(new ulong[]{70,71});Call(host,"PublishState");Tick(third,72);
        check(third.IsQueuedForNextRound&&!third.CanVoteToSkip&&third.SkipVoteRequired==1,"next-round reservation cannot vote or inflate the active round's half threshold");
        Select(70);state.AutoKind="";state.AutoParticipants.Clear();Call(host,"PublishState");Tick(peer,71);Tick(third,72);
        void Inject(ulong sender,string type,string round,string vote="",long at=0)=>Steamworks.SteamMatchmaking.Emit(roomId,sender,JsonConvert.SerializeObject(new LobbyMessage{Type=type,Round=round,Text=vote,StartAt=at,Nonce=Guid.NewGuid().ToString("N")}));
        Inject(71,"skip_passed",state.Round,Guid.NewGuid().ToString("N"),host.NetworkNow+100);Tick(host,70);Tick(third,72);
        check(host.Phase=="playing"&&third.Phase=="playing","a non-host cannot forge a passed vote or force a return");
        Select(70);host.VoteToSkip();var first=host.SkipVoteId;
        check(host.SkipVoteOutcome=="active"&&host.SkipVoteCount==1&&host.SkipVoteSecondsLeft>9.7f,"first vote opens a shared ten-second voting window without pausing play");
        Inject(70,"skip_vote",state.Round,first);Inject(99,"skip_vote",state.Round,first);Inject(71,"skip_vote","old-round",first);Tick(host,70);
        check(host.SkipVoteCount==1&&host.Phase=="playing","duplicate, nonmember and stale-round ballots are ignored");
        Tick(peer,71);check(peer.SkipVoteId==first&&peer.SkipVoteCount==1&&peer.SkipVoteRequired==2,"vote identity, deadline and voter count synchronize through lobby state");
        Select(70);state.SkipVoteUntil=host.NetworkNow-1;Call(host,"TickSkipVote");Tick(peer,71);
        check(host.SkipVoteOutcome=="failed"&&peer.SkipVoteOutcome=="failed"&&host.Phase=="playing"&&peer.MatchActive&&ADOBase.isScnGame,"fewer than half at ten seconds ends the vote and everyone continues the chart");
        Select(70);check(!host.CanVoteToSkip,"failed voting has a short cooldown instead of notification spam");state.SkipRetryAt=0;
        Inject(71,"skip_vote",state.Round,first);Tick(host,70);check(host.SkipVoteOutcome=="failed","an expired vote ID cannot open a new ballot");
        Select(70);host.VoteToSkip();check(host.SkipVoteId!=first&&host.SkipVoteCount==1&&host.SkipVoteOutcome=="active","a new vote after cooldown has its own ID and fresh vote count");
        state.AutoKind="universal";state.AutoParticipants.AddRange(new ulong[]{70,71,72});Call(host,"PublishState");Tick(peer,71);
        Steamworks.SteamMatchmaking.Rooms[roomId].Owner=71;Tick(peer,71);
        check(peer.IsHost&&peer.SkipVoteCount==1&&peer.SkipVoteOutcome=="active","automatic room host migration preserves the ongoing vote and its members");
        peer.VoteToSkip();Tick(host,70);Tick(third,72);
        check(peer.Phase=="skipping"&&host.Phase=="skipping"&&peer.SkipVoteCount==2&&State(host).SkipReturnAt==State(peer).SkipReturnAt,"half approval schedules the same return deadline for all clients");
        check(peer.MatchActive&&host.MatchActive&&!peer.ResultsReady&&!host.ResultsReady,"skip passage briefly shows the notification without opening completed results");
        Select(71);State(peer).SkipReturnAt=peer.NetworkNow-1;Call(peer,"PublishState");Call(peer,"TickSkipVote");
        foreach(var i in new[]{0,2}) { Select((ulong)(70+i));Call(sessions[i],"RefreshLobby");Call(sessions[i],"TickSkipVote"); }
        check(sessions.All(s=>!s.MatchActive)&&sessions.All(s=>!s.ResultsReady),"all active clients return to the lobby after a passed vote without showing round results");
        Select(71);check(peer.Phase=="lobby"&&State(peer).Map==null&&peer.ResultPlayers.All(p=>!peer.HasResult(p)),"automatic room clears the skipped chart and waits to queue the next map");
        check(Enumerable.Range(0,3).All(i=>MoveToLobbyPatch.Transitions.GetValueOrDefault((ulong)(70+i))==1),"a passed vote starts exactly one scene transition per player");
        for(var i=0;i<3;i++){Select((ulong)(70+i));sessions[i].LeaveLobby();Call(sessions[i],"OnDestroy");}
    }
}
