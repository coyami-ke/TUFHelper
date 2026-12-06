using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace TUFHelper.Multiplayer
{
    internal sealed partial class SteamReflection
    {
        private const int LiveChannel = 27031;
        private MethodInfo liveSend, liveRead, liveAccept;
        private FieldInfo liveRequestField;
        private Delegate liveRequestHandler;
        private object liveReliable, liveUnreliable;
        private readonly HashSet<ulong> livePeers = new();
        public bool HasLiveNetworking => liveSend != null && liveRead != null && liveAccept != null;
        public event Action<ulong> LivePeerRequested;
        public event Action<ulong, byte[]> LivePacket;
        private void BindLiveNetworking()
        {
            try
            {
                var api = FindType("Steamworks.SteamNetworking"); var mode = FindType("Steamworks.P2PSend");
                if (api == null || mode == null) return;
                liveSend = api.GetMethods().FirstOrDefault(m => m.Name == "SendP2PPacket" && m.GetParameters().Length == 5 && m.GetParameters()[1].ParameterType == typeof(byte[]));
                liveRead = api.GetMethods().FirstOrDefault(m => m.Name == "ReadP2PPacket" && m.GetParameters().Length == 1);
                liveAccept = api.GetMethod("AcceptP2PSessionWithUser");
                liveReliable = Enum.Parse(mode, "Reliable"); liveUnreliable = Enum.Parse(mode, "UnreliableNoDelay");
                liveRequestField = api.GetField("OnP2PSessionRequest");
                if (liveRequestField == null || !HasLiveNetworking) { DisposeLiveNetworking(); return; }
                var arg = Expression.Parameter(idType);
                Action<object> receive = id => { var peer = Id(id); if (callbacks.Count < 256) callbacks.Enqueue(() => LivePeerRequested?.Invoke(peer)); };
                liveRequestHandler = Expression.Lambda(liveRequestField.FieldType, Expression.Invoke(Expression.Constant(receive), Expression.Convert(arg, typeof(object))), arg).Compile();
                liveRequestField.SetValue(null, Delegate.Combine((Delegate)liveRequestField.GetValue(null), liveRequestHandler));
            }
            catch { DisposeLiveNetworking(); }
        }
        public void AcceptLivePeer(ulong id)
        { if (HasLiveNetworking) liveAccept.Invoke(null, new[] { SteamId(id) }); }
        public bool SendLivePacket(ulong id, byte[] bytes, bool urgent = false)
        {
            if (!HasLiveNetworking) return false;
            try
            {
                var ok = (bool)liveSend.Invoke(null, new[] { SteamId(id), bytes, (object)bytes.Length, LiveChannel, urgent || !livePeers.Contains(id) ? liveReliable : liveUnreliable });
                if (ok) livePeers.Add(id); return ok;
            }
            catch { return false; }
        }
        private void DispatchLiveNetworking()
        {
            if (!HasLiveNetworking) return;
            for (var i = 0; i < 128; i++)
            {
                object packet;
                try { packet = liveRead.Invoke(null, new object[] { LiveChannel }); }
                catch { return; }
                if (packet == null) return;
                var bytes = Member(packet, "Data") as byte[];
                if (bytes != null && bytes.Length <= 1200) LivePacket?.Invoke(Id(Member(packet, "SteamId")), bytes);
            }
        }
        public void ResetLivePeers() => livePeers.Clear();
        private void DisposeLiveNetworking()
        {
            if (liveRequestField != null && liveRequestHandler != null)
                liveRequestField.SetValue(null, Delegate.Remove((Delegate)liveRequestField.GetValue(null), liveRequestHandler));
            liveRequestField = null; liveRequestHandler = null; liveSend = liveRead = liveAccept = null; livePeers.Clear();
        }
    }
}
