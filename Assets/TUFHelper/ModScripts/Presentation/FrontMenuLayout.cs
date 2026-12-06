namespace TUFHelper.Presentation
{
    // Coordinates are in the scene's original 1920 x 1080 reference space.
    internal static class FrontMenuLayout
    {
        internal static readonly float[] Y = { 184, 92, 0, -92, -184 };
        internal const float Width = 740;
        internal const float Slant = .32f;
        internal const float EntryStagger = .055f;
        internal const float SweepPeriod = 2;
        internal static float X(int index) => Y[index] * Slant;
        internal static float EdgeX(int index, float localY) => X(index) + localY * Slant;
        // The hit area stays still while the child artwork grows on hover.
        internal static bool Contains(int index, float x, float y) =>
            System.Math.Abs(y) <= Height(index) * .5f && System.Math.Abs(x - y * Slant) <= Width * .5f;
        internal static float FontSize(int index) => 44;
        internal static float IconSize(int index) => 48;
        internal static float Height(int index) => 92;
        internal static int Wrap(int index) => (index % Y.Length + Y.Length) % Y.Length;
    }
}
