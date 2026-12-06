using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerRoomSummary
    {
        public ulong Id;
        public string Name, Host, Track, Phase;
        public int Members, Capacity;
    }
    // The game owns Steam initialization, callback pumping and shutdown.
    internal sealed partial class SteamReflection : IDisposable
    {
        private Type client, matchmaking, friends, lobbyType, idType;
        private readonly List<(EventInfo Event, Delegate Handler)> subscriptions = new();
        private readonly ConcurrentQueue<Action> callbacks = new();
        private bool bound;
        public bool IsAvailable => bound && (bool)(client.GetProperty("IsValid")?.GetValue(null) ?? false);
        public ulong LocalSteamId => IsAvailable ? Id(client.GetProperty("SteamId").GetValue(null)) : 0;
        public string PersonaName => IsAvailable ? client.GetProperty("Name").GetValue(null)?.ToString() ?? "Steam Player" : "Steam Player";
        public event Action<ulong, ulong, string> Message;
        public event Action<ulong> JoinRequested;
        public bool Initialize()
        {
            if (bound) return IsAvailable;
            client = FindType("Steamworks.SteamClient"); matchmaking = FindType("Steamworks.SteamMatchmaking");
            friends = FindType("Steamworks.SteamFriends"); lobbyType = FindType("Steamworks.Data.Lobby"); idType = FindType("Steamworks.SteamId");
            if (client == null || matchmaking == null || friends == null || lobbyType == null || idType == null) return false;
            if (!(bool)(client.GetProperty("IsValid")?.GetValue(null) ?? false)) return false;
            Subscribe(matchmaking, "OnChatMessage", args =>
            {
                var lobby = Id(Member(args[0], "Id")); var sender = Id(Member(args[1], "Id")); var text = args[2] as string;
                if (text != null && text.Length <= 4096 && callbacks.Count < 256) callbacks.Enqueue(() => Message?.Invoke(lobby, sender, text));
            });
            Subscribe(friends, "OnGameLobbyJoinRequested", args =>
            {
                var lobby = Id(Member(args[0], "Id"));
                if (callbacks.Count < 256) callbacks.Enqueue(() => JoinRequested?.Invoke(lobby));
            });
            bound = true; BindLiveNetworking(); return true;
        }
        public void Dispatch() { for (var i = 0; i < 64 && callbacks.TryDequeue(out var action); i++) action(); DispatchLiveNetworking(); }
        public async Task<ulong> CreateLobbyAsync(int members)
        {
            var task = (Task)matchmaking.GetMethod("CreateLobbyAsync").Invoke(null, new object[] { members });
            await task;
            var lobby = task.GetType().GetProperty("Result").GetValue(task);
            return lobby == null ? 0 : Id(Member(lobby, "Id"));
        }
        public async Task<bool> JoinLobbyAsync(ulong id)
        {
            // Lobby.Join preserves the RoomEnter failure code in the game's library.
            var task = (Task)lobbyType.GetMethod("Join").Invoke(Lobby(id), null);
            await task;
            return task.GetType().GetProperty("Result").GetValue(task)?.ToString() == "Success";
        }
        public void Leave(ulong id) => Call(id, "Leave");
        public void SetFriendsOnly(ulong id) => Call(id, "SetFriendsOnly");
        public void SetVisibility(ulong id, bool publiclyListed) => Call(id, publiclyListed ? "SetPublic" : "SetInvisible");
        public async Task<List<MultiplayerRoomSummary>> FindPublicRooms()
            => await FindRooms("");
        public async Task<List<MultiplayerRoomSummary>> FindAutomaticRooms(string kind, bool includeFull = false)
            => await FindRooms(kind, includeFull);
        private async Task<List<MultiplayerRoomSummary>> FindRooms(string kind, bool includeFull = false)
        {
            object query = matchmaking.GetProperty("LobbyList").GetValue(null);
            object Filter(string method, params object[] args) => query.GetType().GetMethod(method).Invoke(query, args);
            query = Filter("FilterDistanceWorldwide");
            query = Filter("WithKeyValue", "tufhelper_mod", "TUFHelper");
            query = Filter("WithKeyValue", "tufhelper_protocol", "9");
            query = Filter("WithKeyValue", "tufhelper_visibility", "public");
            if (string.IsNullOrEmpty(kind)) query = Filter("WithKeyValue", "tufhelper_phase", "lobby");
            else query = Filter("WithKeyValue", "tufhelper_auto", kind);
            if (!includeFull) query = Filter("WithSlotsAvailable", 1);
            query = Filter("WithMaxResults", 50);
            var task = (Task)query.GetType().GetMethod("RequestAsync").Invoke(query, null);
            await task;
            var result = task.GetType().GetProperty("Result").GetValue(task) as IEnumerable;
            var rooms = new List<MultiplayerRoomSummary>();
            if (result == null) return rooms;
            foreach (var lobby in result)
            {
                var id = Id(Member(lobby, "Id"));
                var phase = GetData(id, "tufhelper_phase");
                if (GetData(id, "tufhelper_protocol") != "9" || GetData(id, "tufhelper_visibility") != "public" || (string.IsNullOrEmpty(kind) ? phase != "lobby" : !MultiplayerAutoRoom.CanEnter(phase))) continue;
                var mode = GetData(id, "tufhelper_auto");
                if (string.IsNullOrEmpty(kind) ? !string.IsNullOrEmpty(mode) : mode != kind) continue;
                var count = Convert.ToInt32(Member(lobby, "MemberCount")); var capacity = Convert.ToInt32(Member(lobby, "MaxMembers"));
                if (count <= 0 || (!includeFull && count >= capacity)) continue;
                rooms.Add(new MultiplayerRoomSummary { Id = id, Name = MultiplayerMap.Limit(GetData(id, "tufhelper_name"), 48), Host = MultiplayerMap.Limit(GetData(id, "tufhelper_host"), 48), Track = MultiplayerMap.Limit(GetData(id, "tufhelper_track"), 80), Phase = phase, Members = count, Capacity = capacity });
            }
            return rooms;
        }
        public void SetJoinable(ulong id, bool value) => Call(id, "SetJoinable", value);
        public void Invite(ulong id) => friends.GetMethod("OpenGameInviteOverlay").Invoke(null, new[] { SteamId(id) });
        public ulong Owner(ulong id) => Id(Member(Member(Lobby(id), "Owner"), "Id"));
        public bool Send(ulong id, string text) => System.Text.Encoding.UTF8.GetByteCount(text) < 4096 && (bool)Call(id, "SendChatString", text);
        public string GetData(ulong id, string key) => (string)Call(id, "GetData", key) ?? "";
        public bool SetData(ulong id, string key, string value) => (bool)Call(id, "SetData", key, value);
        public void SetMemberData(ulong id, string key, string value) => Call(id, "SetMemberData", key, value);
        public string GetMemberData(ulong id, object friend, string key) => (string)Call(id, "GetMemberData", friend, key) ?? "";
        public IEnumerable<object> Members(ulong id) => ((IEnumerable)Member(Lobby(id), "Members")).Cast<object>();
        public static ulong FriendId(object friend) => Id(Member(friend, "Id"));
        public static string FriendName(object friend) => Member(friend, "Name")?.ToString() ?? "Steam Player";
        private object Call(ulong id, string method, params object[] args) => lobbyType.GetMethod(method).Invoke(Lobby(id), args);
        private object Lobby(ulong id) => Activator.CreateInstance(lobbyType, SteamId(id));
        private object SteamId(ulong id) { var result = Activator.CreateInstance(idType); idType.GetField("Value").SetValue(result, id); return result; }
        private static object Member(object value, string name) => value?.GetType().GetProperty(name)?.GetValue(value) ?? value?.GetType().GetField(name)?.GetValue(value);
        private static ulong Id(object value) => value is ulong u ? u : Convert.ToUInt64(Member(value, "Value") ?? 0UL);
        private static Type FindType(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null);
        private void Subscribe(Type type, string name, Action<object[]> handler)
        {
            var evt = type.GetEvent(name) ?? throw new MissingMemberException(type.FullName, name);
            var args = evt.EventHandlerType.GetMethod("Invoke").GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
            var array = Expression.NewArrayInit(typeof(object), args.Select(p => Expression.Convert(p, typeof(object))));
            var callback = Expression.Lambda(evt.EventHandlerType, Expression.Invoke(Expression.Constant(handler), array), args).Compile();
            evt.AddEventHandler(null, callback); subscriptions.Add((evt, callback));
        }
        public void Dispose()
        {
            DisposeLiveNetworking();
            foreach (var sub in subscriptions) sub.Event.RemoveEventHandler(null, sub.Handler);
            subscriptions.Clear(); while (callbacks.TryDequeue(out _)) { } bound = false;
        }
    }
}
