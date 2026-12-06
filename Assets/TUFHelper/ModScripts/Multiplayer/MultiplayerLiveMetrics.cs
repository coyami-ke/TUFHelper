using System;
using System.Collections.Generic;
using System.IO;

namespace TUFHelper.Multiplayer
{
    internal struct MultiplayerLiveMetric
    {
        public ulong Player;
        public long Sequence;
        public float Accuracy;
        public int Misses;
    }
    internal static class MultiplayerLiveMetrics
    {
        private const uint Magic = 0x38465554; // TUF8, on a channel dedicated to this mod.
        public const int MaxBatch = 40;
        public static byte[] Encode(string round, IReadOnlyList<MultiplayerLiveMetric> items)
        {
            using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
            writer.Write(Magic); writer.Write(Guid.ParseExact(round, "N").ToByteArray()); writer.Write(items.Count);
            foreach (var item in items) { writer.Write(item.Player); writer.Write(item.Sequence); writer.Write(item.Accuracy); writer.Write(item.Misses); }
            return stream.ToArray();
        }
        public static bool Decode(byte[] bytes, out string round, out List<MultiplayerLiveMetric> items)
        {
            round = ""; items = null;
            if (bytes == null || bytes.Length < 24 || bytes.Length > 1200) return false;
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (reader.ReadUInt32() != Magic) return false;
            round = new Guid(reader.ReadBytes(16)).ToString("N"); var count = reader.ReadInt32();
            if (count < 1 || count > MaxBatch || bytes.Length != 24 + count * 24) return false;
            var parsed = new List<MultiplayerLiveMetric>(count);
            for (var i = 0; i < count; i++)
            {
                var item = new MultiplayerLiveMetric { Player = reader.ReadUInt64(), Sequence = reader.ReadInt64(), Accuracy = reader.ReadSingle(), Misses = reader.ReadInt32() };
                if (item.Player == 0 || item.Sequence <= 0 || float.IsNaN(item.Accuracy) || float.IsInfinity(item.Accuracy) || item.Accuracy < 0 || item.Accuracy > 100 || item.Misses < 0 || item.Misses > 1000000) return false;
                parsed.Add(item);
            }
            items = parsed; return true;
        }
    }
}
