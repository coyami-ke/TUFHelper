using System;

namespace TUFHelper.Multiplayer
{
    // Same timing/easing as tufplay-multiplayer/Overlay/LeaderboardRowView.cs ApplyDeathPulse.
    internal static class MultiplayerDeathPulse
    {
        public const float Duration = .2778f;
        public static float Scale(float elapsed)
        {
            var t = Math.Max(0, Math.Min(1, elapsed / Duration)); const float upPhase = .38f;
            if (t >= 1) return 1;
            if (t <= upPhase) { var grow = t / upPhase; return 1 + .11f * (float)Math.Sqrt(1 - (grow - 1) * (grow - 1)); }
            var settle = (t - upPhase) / (1 - upPhase); var eased = settle * settle * (3 - 2 * settle);
            return 1.11f - .11f * eased;
        }
        public static float Fade(float elapsed)
        { var t = Math.Max(0, Math.Min(1, elapsed / Duration)); return t * t * (3 - 2 * t); }
    }
}
