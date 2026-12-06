using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
namespace UnityEngine
{
    public class MonoBehaviour { public object gameObject=>this; protected static void Destroy(object o) {} protected static void DontDestroyOnLoad(object o) {} }
    public class GameObject { public GameObject(string s){} public T AddComponent<T>() where T:new()=>new T(); }
    public static class Time { public static float unscaledTime; public static float timeScale; }
    public static class Mathf { public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c); }
    public class AudioSource { public float pitch=1f; }
}
namespace HarmonyLib { [AttributeUsage(AttributeTargets.Class)] public class HarmonyPatch : Attribute { public HarmonyPatch(Type type,string method){} } }
namespace ADOFAI { public class LevelData { public Dictionary<string,object> songSettings=new(); public int pitch=>(int)songSettings["pitch"]; } }
public class scrConductor { public UnityEngine.AudioSource song=new(); public void SetupConductorWithLevelData(ADOFAI.LevelData data){} }
namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name; }
    public enum LoadSceneMode { Single }
    public static class SceneManager
    {
        static List<(ulong Id,Action<Scene,LoadSceneMode> Callback)> handlers=new();
        static Dictionary<ulong,Scene> scenes=new();
        public static Scene GetActiveScene()=>scenes.GetValueOrDefault(Steamworks.SteamClient.Account);
        public static event Action<Scene,LoadSceneMode> sceneLoaded { add=>handlers.Add((Steamworks.SteamClient.Account,value)); remove=>handlers.RemoveAll(h=>h.Callback==value); }
        public static void LoadScene(string n) { scenes[Steamworks.SteamClient.Account]=new Scene{name=n}; ADOBase.isScnGame=n=="scnGame"; foreach(var h in handlers.ToArray())if(h.Id==Steamworks.SteamClient.Account)h.Callback(new Scene{name=n},LoadSceneMode.Single); }
    }
}
public static class ADOBase { static Dictionary<ulong,bool> scenes=new(); public static bool isScnGame { get=>scenes.GetValueOrDefault(Steamworks.SteamClient.Account);set=>scenes[Steamworks.SteamClient.Account]=value; } }
public static class GCS { static Dictionary<ulong,bool> noFail=new(); public static bool useNoFail { get=>noFail.GetValueOrDefault(Steamworks.SteamClient.Account);set=>noFail[Steamworks.SteamClient.Account]=value; } public static bool loadCustomFromBundle,speedTrialMode,practiceMode; public static string[] customLevelPaths; public static int customLevelIndex,checkpointNum; public static string internalLevelName,sceneToLoad; public static object worldEntrance; public static float currentSpeedTrial,nextSpeedRun; }
public enum HitMargin { TooEarly, VeryEarly, EarlyPerfect, PerfectMinus, XPerfect, PerfectPlus, LatePerfect, VeryLate, TooLate, Multipress, FailMiss, FailOverload, Auto, OverPress, Midspin, FailedFloor }
public class Tracker { public float percentXAcc; public int Misses; public Dictionary<HitMargin,int> Hits=new(); public int GetDeaths()=>Misses; public int GetHits(HitMargin margin)=>Hits.GetValueOrDefault(margin); }
public class Player { public Tracker marginTracker=new(); }
public class scrController { public static scrController instance=new(); public Player playerOne=new(); public bool noFail,freeroamInvulnerability,isCutscene; }
public class scnGame { public static scnGame instance=new(); public bool isLoading; }
public static class UIScript { public static void SwipeToBlack(Action a)=>a(); }
// JSON models are compiled from the latest application source.
namespace TUFHelper.Utils { public static class ADOFAIGameplayHandler { public static string LastOpenedTUFLevel; public static bool IsFromTUFHelper; public static class EditorPlayPatch { public static TUFHelper.ModScripts.Json.LevelListInfoElementJson CurrentLevelInfo; public static bool RatingMode; } } }
namespace TUFHelper
{
    public enum TUFHelperLanguage { English, Korean, Chinese }
    public static class LanguageManager { public static TUFHelperLanguage CurrentLanguage = TUFHelperLanguage.Korean; }
    public static class Main { public static System.Net.Http.HttpClient Client;
        public static Log Logger=new(); public static Settings Setting=new(); public static Downloads DownloadedLevels=new(); }
    public class Log { public void Error(string s)=>Console.WriteLine("LOG: "+s); }
    public class Settings { public string LevelSaveFolder; }
    public class Downloads { public List<ModScripts.Json.LevelListInfoElementJson> Levels=new(); public void SaveLevel(ModScripts.Json.LevelListInfoElementJson info) { Levels.RemoveAll(i=>i.ID==info.ID); Levels.Add(info); } }
    public static class MoveToLobbyPatch
    {
        public static Dictionary<ulong,int> Transitions=new();
        public static bool DeferTransition;
        public static void MoveToTUFMenu()
        {
            var id=Steamworks.SteamClient.Account; Transitions[id]=Transitions.GetValueOrDefault(id)+1;
            if (!DeferTransition) CompleteTransition();
        }
        public static void CompleteTransition()=>UnityEngine.SceneManagement.SceneManager.LoadScene("TUFLevelSelect");
    }
}
namespace DirectLevel { public static class LevelDownloader { public static string GetPathToLevelFolder(string root,string song,string artist,int id)=>System.IO.Path.Combine(root,id.ToString()); } }
namespace TUFHelper.Multiplayer
{
    internal static class MultiplayerLobbyView
    {
        public static Dictionary<ulong,int> Opens=new();
        public static void Close(){} public static void Hide(){}
        public static void Open(){var id=Steamworks.SteamClient.Account;Opens[id]=Opens.GetValueOrDefault(id)+1;}
    }
    internal static class TufOAuthService { public static bool IsSignedIn=true; public static Profile Profile=new(); public static void Initialize(){} }
    internal class Profile { public string DisplayName="TUF Name"; public string UserId => "tuf-"+Steamworks.SteamClient.Account; public string AvatarUrl="https://tuforums.com/avatar.png"; }
}
namespace Steamworks
{
    public struct SteamId { public ulong Value; public static implicit operator SteamId(ulong v)=>new SteamId{Value=v}; }
    public struct Friend { public SteamId Id; public string Name=>"Player "+Id.Value; }
    public static class SteamClient { public static bool IsValid=>true; public static ulong Account=1; public static SteamId SteamId=>(SteamId)Account; public static string Name=>"Player "+Account; }
    public enum P2PSend { Unreliable,UnreliableNoDelay,Reliable,ReliableWithBuffering }
    public static class SteamNetworking
    {
        public static Action<SteamId> OnP2PSessionRequest;
        private static readonly Dictionary<ulong,Queue<(Data.P2Packet Packet,int Channel)>> queues=new();
        public static List<(ulong Sender,ulong Target,int Bytes,P2PSend Mode)> Sent=new();
        public static bool AcceptP2PSessionWithUser(SteamId id)=>true;
        public static bool SendP2PPacket(SteamId target,byte[] bytes,int length=-1,int nChannel=0,P2PSend sendType=P2PSend.Reliable)
        {
            Sent.Add((SteamClient.Account,target.Value,bytes.Length,sendType));
            Inject(SteamClient.Account,target.Value,bytes,nChannel); return true;
        }
        public static void Inject(ulong sender,ulong target,byte[] bytes,int channel=27031)
        { if(!queues.TryGetValue(target,out var queue))queues[target]=queue=new();queue.Enqueue((new Data.P2Packet{SteamId=sender,Data=bytes.ToArray()},channel)); }
        public static Data.P2Packet? ReadP2PPacket(int channel=0)
        { if(!queues.TryGetValue(SteamClient.Account,out var queue)||queue.Count==0)return null;var p=queue.Dequeue();return p.Channel==channel?p.Packet:null; }
    }
    public static class SteamFriends { public static event Action<Data.Lobby,SteamId> OnGameLobbyJoinRequested; public static void OpenGameInviteOverlay(SteamId id){} }
    public class Room { public ulong Owner; public bool Joinable=true; public string Visibility="invisible"; public int Capacity=8; public List<ulong> Members=new(); public Dictionary<string,string> Data=new(); public Dictionary<ulong,Dictionary<string,string>> MemberData=new(); }
    public static class SteamMatchmaking
    {
        public static Dictionary<ulong,Room> Rooms=new();
        public static Data.LobbyQuery LobbyList => new();
        public static event Action<Data.Lobby,Friend,string> OnChatMessage;
        public static Task<Data.Lobby?> CreateLobbyAsync(int n) { var id=(ulong)Rooms.Count+100; Rooms[id]=new Room{Owner=SteamClient.Account,Capacity=n,Members=new(){SteamClient.Account}}; return Task.FromResult<Data.Lobby?>(new Data.Lobby(id)); }
        public static void Emit(ulong id,ulong sender,string json)=>OnChatMessage?.Invoke(new Data.Lobby(id),new Friend{Id=sender},json);
    }
}
namespace Steamworks.Data
{
    public struct P2Packet { public Steamworks.SteamId SteamId; public byte[] Data; }
    public struct LobbyQuery
    {
        Dictionary<string,string> filters;
        int slots, max;
        public LobbyQuery FilterDistanceWorldwide()=>this;
        public LobbyQuery WithKeyValue(string key,string value){filters ??=new();filters.Add(key,value);return this;}
        public LobbyQuery WithSlotsAvailable(int value){slots=value;return this;}
        public LobbyQuery WithMaxResults(int value){max=value;return this;}
        public Task<Lobby[]> RequestAsync()
        {
            var copy=filters; var min=slots;
            return Task.FromResult(Steamworks.SteamMatchmaking.Rooms.Where(p=>p.Value.Joinable && p.Value.Members.Count>0 && p.Value.Capacity-p.Value.Members.Count>=min && (copy==null || copy.All(f=>p.Value.Data.GetValueOrDefault(f.Key)==f.Value))).Take(max).Select(p=>new Lobby(p.Key)).ToArray());
        }
    }
    public enum RoomEnter { Success,Error }
    public struct Lobby
    {
        public Steamworks.SteamId Id { get; }
        public Lobby(Steamworks.SteamId id) { Id=id; }
        private Steamworks.Room Room=>Steamworks.SteamMatchmaking.Rooms[Id.Value];
        public Steamworks.Friend Owner=>new Steamworks.Friend{Id=Room.Owner};
        public IEnumerable<Steamworks.Friend> Members=>Room.Members.Select(id=>new Steamworks.Friend{Id=id});
        public Task<RoomEnter> Join() { if(!Room.Joinable||Room.Members.Count>=Room.Capacity)return Task.FromResult(RoomEnter.Error);if(!Room.Members.Contains(Steamworks.SteamClient.Account))Room.Members.Add(Steamworks.SteamClient.Account); return Task.FromResult(RoomEnter.Success); }
        public void Leave() { Room.Members.Remove(Steamworks.SteamClient.Account); if(Room.Members.Count>0&&Room.Owner==Steamworks.SteamClient.Account)Room.Owner=Room.Members[0]; }
        public int MemberCount => Room.Members.Count;
        public int MaxMembers => Room.Capacity;
        public bool SetFriendsOnly()=>true;
        public bool SetPublic(){Room.Visibility="public";return true;}
        public bool SetInvisible(){Room.Visibility="invisible";return true;}
        public bool SetJoinable(bool b){Room.Joinable=b;return true;}
        public string GetData(string key)=>Room.Data.GetValueOrDefault(key,"");
        public bool SetData(string key,string value){Room.Data[key]=value;return true;}
        public string GetMemberData(Steamworks.Friend f,string key)=>Room.MemberData.TryGetValue(f.Id.Value,out var d)?d.GetValueOrDefault(key,""):"";
        public void SetMemberData(string key,string value){var id=Steamworks.SteamClient.Account;if(!Room.MemberData.ContainsKey(id))Room.MemberData[id]=new();Room.MemberData[id][key]=value;}
        public bool SendChatString(string s){Steamworks.SteamMatchmaking.Emit(Id.Value,Steamworks.SteamClient.Account,s);return true;}
    }
}
