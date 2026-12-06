using System;
using System.Linq;
using Newtonsoft.Json;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerJudgements
    {
        public int Overload, TooEarly, VeryEarly, Early, Perfect, Late, VeryLate, TooLate, Miss;
        [JsonIgnore] public int[] Counts => new[] { Overload, TooEarly, VeryEarly, Early, Perfect, Late, VeryLate, TooLate, Miss };
        [JsonIgnore] public bool IsValid => Counts.All(n => n >= 0 && n <= 1000000);
        [JsonIgnore] public int Total => Counts.Sum();
        public MultiplayerJudgements Copy() => (MultiplayerJudgements)MemberwiseClone();
        public static MultiplayerJudgements Capture(Func<HitMargin, int> hits) => new()
        {
            Overload = hits(HitMargin.FailOverload), TooEarly = hits(HitMargin.TooEarly), VeryEarly = hits(HitMargin.VeryEarly),
            Early = hits(HitMargin.EarlyPerfect), Perfect = hits(HitMargin.XPerfect) + hits(HitMargin.PerfectMinus) + hits(HitMargin.PerfectPlus),
            Late = hits(HitMargin.LatePerfect), VeryLate = hits(HitMargin.VeryLate), TooLate = hits(HitMargin.TooLate), Miss = hits(HitMargin.FailMiss)
        };
    }
}
