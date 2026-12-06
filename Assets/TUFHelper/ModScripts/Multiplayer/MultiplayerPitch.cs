using ADOFAI;
using HarmonyLib;

namespace TUFHelper.Multiplayer
{
    internal static class MultiplayerPitch
    {
        internal static void Apply(LevelData data, scrConductor conductor, bool multiplayer)
        {
            if (!multiplayer || !ADOBase.isScnGame || data?.songSettings == null) return;
            // The conductor reads this percentage before floor timing is built.
            // Change the loaded settings only; the downloaded chart/hash stays intact.
            data.songSettings["pitch"] = 100;
            GCS.currentSpeedTrial = GCS.nextSpeedRun = 1f;
            if (conductor?.song != null) conductor.song.pitch = 1f;
        }
    }

    [HarmonyPatch(typeof(scrConductor), nameof(scrConductor.SetupConductorWithLevelData))]
    internal static class MultiplayerConductorPitchPatch
    {
        private static void Prefix(LevelData levelData, scrConductor __instance)
            => MultiplayerPitch.Apply(levelData, __instance, SteamMultiplayerSession.Instance?.MatchActive == true);
        private static void Postfix(LevelData levelData, scrConductor __instance)
            => MultiplayerPitch.Apply(levelData, __instance, SteamMultiplayerSession.Instance?.MatchActive == true);
    }
}
