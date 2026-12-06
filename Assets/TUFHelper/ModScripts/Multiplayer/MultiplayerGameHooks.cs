using HarmonyLib;
using TUFHelper.Utils;

namespace TUFHelper.Multiplayer
{
    [HarmonyPatch(typeof(scrMarginTracker), nameof(scrMarginTracker.AddHit))]
    internal static class MultiplayerMetricHitPatch
    {
        private static void Postfix(scrMarginTracker __instance)
        { if (__instance == scrController.instance?.playerOne?.marginTracker) SteamMultiplayerSession.Instance?.CaptureLiveMetrics(); }
    }
    [HarmonyPatch(typeof(scrMarginTracker), nameof(scrMarginTracker.MarkDeath))]
    internal static class MultiplayerMetricDeathPatch
    {
        private static void Postfix(scrMarginTracker __instance)
        { if (__instance == scrController.instance?.playerOne?.marginTracker) SteamMultiplayerSession.Instance?.CaptureLiveMetrics(); }
    }
    [HarmonyPatch(typeof(scnGame), nameof(scnGame.Play))]
    internal static class MultiplayerScnGamePlayPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix()
        {
            if (SteamMultiplayerSession.Instance?.MatchActive != true) return;
            // The latest solo validator remembers the last editor-opened file.
            // Direct multiplayer launches must validate their own verified chart.
            AccessTools.Field(typeof(ADOFAIGameplayHandler.OpenLevelPatch), "_targetLevelPath")
                ?.SetValue(null, ADOFAIGameplayHandler.LastOpenedTUFLevel);
        }
        private static void Postfix()
        {
            if (SteamMultiplayerSession.Instance?.MatchActive != true) return;
            MultiplayerReadyOverlay.Ensure();
            MultiplayerSkipVoteOverlay.Ensure();
            MultiplayerDifficultyGuard.Ensure();
            scrController.instance.noFail = true;
            scrController.instance.freeroamInvulnerability = true;
        }
    }
    [HarmonyPatch(typeof(scrPlayerManager), nameof(scrPlayerManager.AnyValidInputWasTriggered))]
    internal static class MultiplayerStartInputPatch
    {
        private static void Postfix(ref bool __result)
        {
            var session = SteamMultiplayerSession.Instance;
            if (session?.BlockGameInput == true) { __result = false; return; }
            if (session == null || !session.TryGateStart(__result && MultiplayerLobbyView.CanCaptureReadyInput && !UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.Escape) && !UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F8), out var allow)) return;
            __result = allow;
        }
    }
    [HarmonyPatch(typeof(scrController), nameof(scrController.TogglePauseGame))]
    internal static class MultiplayerPausePatch
    {
        private static bool Prefix(ref bool __result)
        { var session = SteamMultiplayerSession.Instance; if (!ADOBase.isScnGame || (session?.MatchActive != true && session?.BlockGameInput != true)) return true; __result = false; return false; }
    }
    [HarmonyPatch(typeof(scrController), nameof(scrController.OnLandOnPortal))]
    internal static class MultiplayerResultPatch
    {
        private static void Postfix(scrController __instance, Portal portalDestination)
        {
            if (portalDestination != Portal.EndOfLevel || SteamMultiplayerSession.Instance?.MatchActive != true || SteamMultiplayerSession.Instance.HasLocalResult) return;
            // Reuse the native panel without changing the player's saved option.
            __instance.detailedResults?.Show();
            SteamMultiplayerSession.Instance.Finish("CLEAR");
        }
    }
    [HarmonyPatch(typeof(scrController), nameof(scrController.PortalTravelAction))]
    internal static class MultiplayerPortalTravelPatch
    {
        private static bool Prefix()
        {
            var session = SteamMultiplayerSession.Instance;
            return !ADOBase.isScnGame || (session?.MatchActive != true && session?.BlockGameInput != true);
        }
    }
    [HarmonyPatch(typeof(scrController), nameof(scrController.QuitToMainMenu))]
    internal static class MultiplayerQuitPatch
    {
        private static bool Prefix()
        {
            var session = SteamMultiplayerSession.Instance;
            if (session?.BlockGameInput == true) return false;
            if (session?.MatchActive != true) return true;
            session.ReturnToLobby(); return false;
        }
    }
    [HarmonyPatch(typeof(scrController), "Restart")]
    internal static class MultiplayerRestartPatch
    {
        private static bool Prepare() => AccessTools.Method(typeof(scrController), "Restart") != null;
        private static bool Prefix()
        {
            var session = SteamMultiplayerSession.Instance;
            if (session?.MatchActive != true) return true;
            session.SetStatus(MultiplayerText.Get("멀티플레이 중 재시작하려면 로비로 돌아가세요")); return false;
        }
    }
}
