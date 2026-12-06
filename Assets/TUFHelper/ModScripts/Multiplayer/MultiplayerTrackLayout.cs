using System;

namespace TUFHelper.Multiplayer
{
    internal static class MultiplayerTrackLayout
    {
        internal const float Step = 84, RowHeight = 76, ViewportHeight = 304;
        internal static float ContentHeight(int totalCount) => Math.Max(ViewportHeight, Math.Max(0, totalCount) * Step);
        internal static int FirstIndex(float scrollY) => Math.Max(0, (int)Math.Floor(scrollY / Step));
        internal static bool Visible(int index, float scrollY, float viewportHeight)
            => index * Step + RowHeight >= scrollY - Step && index * Step <= scrollY + viewportHeight + Step;
    }
}
