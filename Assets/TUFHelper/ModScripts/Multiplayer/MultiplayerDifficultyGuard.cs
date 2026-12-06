using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerDifficultyGuard : MonoBehaviour
    {
        internal static bool Locked => ADOBase.isScnGame && (SteamMultiplayerSession.Instance?.MatchActive == true || SteamMultiplayerSession.Instance?.BlockGameInput == true);
        private readonly Dictionary<Button, bool> originals = new();
        internal static void Ensure()
        {
            if (!Locked) return;
            var ui = scrUIController.instance;
            if (ui != null) Apply(ui, ui.difficultyButtonLeft, ui.difficultyButtonRight);
            foreach (var selector in FindObjectsByType<EditorDifficultySelector>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Apply(selector, selector.buttonChangeDifficulty);
        }
        internal static void Apply(MonoBehaviour owner, params Button[] buttons)
        {
            var guard = owner.GetComponent<MultiplayerDifficultyGuard>();
            if (!Locked) { guard?.Restore(); return; }
            guard ??= owner.gameObject.AddComponent<MultiplayerDifficultyGuard>();
            foreach (var button in buttons) if (button != null)
            { if (!guard.originals.ContainsKey(button)) guard.originals.Add(button, button.interactable); button.interactable = false; }
        }
        private void LateUpdate()
        {
            if (!Locked) { Restore(); Destroy(this); return; }
            foreach (var button in originals.Keys) if (button != null) button.interactable = false;
        }
        private void Restore() { foreach (var item in originals) if (item.Key != null) item.Key.interactable = item.Value; originals.Clear(); }
        private void OnDestroy() => Restore();
    }
    [HarmonyPatch(typeof(scrUIController), nameof(scrUIController.DifficultyArrowPressed))]
    internal static class MultiplayerDifficultyArrowPatch
    { private static bool Prefix() => !MultiplayerDifficultyGuard.Locked; }
    [HarmonyPatch(typeof(EditorDifficultySelector), "ToggleDifficulty")]
    internal static class MultiplayerEditorDifficultyClickPatch
    { private static bool Prefix() => !MultiplayerDifficultyGuard.Locked; }
    [HarmonyPatch(typeof(scrUIController), nameof(scrUIController.ShowDifficultyContainer))]
    internal static class MultiplayerDifficultyDisplayPatch
    { private static void Postfix(scrUIController __instance) => MultiplayerDifficultyGuard.Apply(__instance, __instance.difficultyButtonLeft, __instance.difficultyButtonRight); }
    [HarmonyPatch(typeof(EditorDifficultySelector), nameof(EditorDifficultySelector.SetChangeable))]
    internal static class MultiplayerEditorDifficultyDisplayPatch
    { private static void Postfix(EditorDifficultySelector __instance) => MultiplayerDifficultyGuard.Apply(__instance, __instance.buttonChangeDifficulty); }
}
