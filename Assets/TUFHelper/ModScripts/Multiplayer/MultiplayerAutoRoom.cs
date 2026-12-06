using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TUFHelper.ModScripts.Json;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerAutoRoom
    {
        public string Kind, Name, Range, LineColor;
        public int Min, Max;
        public static readonly MultiplayerAutoRoom[] All = {
            new() { Kind = "planetary", Name = "Planetary Room", Range = "P1 – P20", Min = 1, Max = 20, LineColor = "#0091ef" },
            new() { Kind = "galactic", Name = "Galactic Room", Range = "G1 – G20", Min = 21, Max = 40, LineColor = "#ff5e60" },
            new() { Kind = "universal", Name = "Universal Room", Range = "U1 – U15", Min = 41, Max = 55, LineColor = "#311f47" }
        };
        public static MultiplayerAutoRoom Find(string kind) => All.FirstOrDefault(r => r.Kind == kind);
        public static bool InGame(string phase) => phase == "loading" || phase == "waiting" || phase == "countdown" || phase == "playing";
        public static bool CanEnter(string phase) => InGame(phase) || phase == "lobby" || phase == "roulette" || phase == "preparing" || phase == "results";
        public static string StatusText(string phase) => InGame(phase) ? MultiplayerText.Get("게임 진행중..") : phase == "roulette" ? MultiplayerText.Get("룰렛 진행중..") : phase == "preparing" ? MultiplayerText.Get("룰렛 종료 · 다운로드 중") : phase == "results" ? MultiplayerText.Get("결과 확인 중") : MultiplayerText.Get("참가 가능");
        public bool Accepts(LevelListInfoElementJson level) => level != null && level.ID > 0 && !level.IsDeleted && !level.IsHidden &&
            level.DiffId >= Min && level.DiffId <= Max && (Kind != "universal" || level.IsCleared || level.Clears > 0) &&
            Uri.TryCreate(level.DlLink, UriKind.Absolute, out var uri) && uri.Scheme == "https";
        public string QueryRange => (Min == 1 ? "P1,P20" : Min == 21 ? "G1,G20" : "U1,U15");
        public async Task<List<LevelListInfoElementJson>> Load(CancellationToken token)
        {
            var levels = new Dictionary<int, LevelListInfoElementJson>();
            var visited = new HashSet<int>(); var random = new Random(Guid.NewGuid().GetHashCode()); var offset = 0;
            // Use a separate public API query; never mutate the user's Play filters.
            // Start with a small pool, sampling across the catalogue instead of
            // waiting for thousands of charts before the first roulette.
            for (var page = 0; page < 4; page++)
            {
                CataloguePage data;
                try
                {
                    using var response = await Main.Client.GetAsync("https://api.tuforums.com/v2/database/levels?limit=100&offset=" + offset + "&pguRange=" + QueryRange + "&sort=RECENT_DESC&deletedFilter=hide", token);
                    response.EnsureSuccessStatusCode();
                    data = JsonConvert.DeserializeObject<CataloguePage>(await response.Content.ReadAsStringAsync());
                }
                catch (HttpRequestException) when (levels.Count > 0 && !token.IsCancellationRequested) { return levels.Values.ToList(); }
                catch (OperationCanceledException) when (levels.Count > 0 && !token.IsCancellationRequested) { return levels.Values.ToList(); }
                token.ThrowIfCancellationRequested();
                if (data?.Results == null) throw new InvalidOperationException("Invalid automatic room catalogue");
                foreach (var info in data.Results.Where(Accepts)) levels[info.ID] = info;
                if (!data.HasMore || data.Results.Count == 0) return levels.Values.ToList();
                visited.Add(offset);
                if (data.Total > 0)
                {
                    if (levels.Count > 0 && visited.Count >= 2) return levels.Values.ToList();
                    var pageCount = (int)Math.Ceiling(data.Total / 100d);
                    var remaining = Enumerable.Range(0, Math.Min(pageCount, 10000)).Select(p => p * 100).Where(p => !visited.Contains(p)).ToArray();
                    if (remaining.Length == 0) return levels.Values.ToList();
                    offset = remaining[random.Next(remaining.Length)];
                }
                else offset += 100;
            }
            return levels.Values.ToList();
        }
        private sealed class CataloguePage : LevelListInfoJson
        { [JsonProperty("total")] public int Total { get; set; } }
        public static List<int> Queue(IEnumerable<LevelListInfoElementJson> levels, IEnumerable<int> recent, Random random)
        {
            var excluded = new HashSet<int>(recent); var all = levels.Select(l => l.ID).Distinct().ToList();
            var pool = all.Where(id => !excluded.Contains(id)).ToList();
            if (pool.Count == 0) pool = all;
            for (var i = pool.Count - 1; i > 0; i--) { var j = random.Next(i + 1); (pool[i], pool[j]) = (pool[j], pool[i]); }
            return pool.Take(32).ToList();
        }
        public static double SpinPosition(long now, long begin, long end, int count)
        {
            if (count <= 0) return 0;
            var t = Math.Max(0, Math.Min(1, (now - begin) / (double)Math.Max(1, end - begin)));
            return count * 5 * (1 - Math.Pow(1 - t, 3));
        }
    }
}
