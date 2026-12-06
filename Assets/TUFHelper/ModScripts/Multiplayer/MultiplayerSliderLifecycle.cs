namespace TUFHelper.Multiplayer
{
    internal static class MultiplayerSliderLifecycle
    {
        internal static bool EnsureReady(DiffSlider slider)
        {
            if (slider == null || slider.minDiffImage == null || slider.maxDiffImage == null) return false;
            if (slider.CountDiffs() == 0)
            {
                if (slider is DiffSliderPGU pgu) pgu.Start();
                else if (slider is DiffSliderQuantum quantum) quantum.Start();
            }
            return slider.CountDiffs() > 0;
        }
        internal static bool RunNativeStart(DiffSlider slider, bool borrowed) => !borrowed || slider.CountDiffs() == 0;
    }
}
