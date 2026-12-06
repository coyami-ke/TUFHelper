using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TUFHelper.Multiplayer
{
    [HarmonyPatch(typeof(Main), "OnToggle")]
    internal static class MultiplayerModDisablePatch
    {
        private static void Prefix(bool value)
        {
            if (value) return;
            TUFHelper.Presentation.FrontMenuPresentation.RemoveAll();
            SteamMultiplayerSession.Shutdown(); MultiplayerFrontMenuEntry.Remove(); TufFontTheme.Shutdown();
        }
    }
    [HarmonyPatch(typeof(FrontPageScript), "Awake")]
    internal static class FrontPageMultiplayerPatch
    {
        private static void Postfix(FrontPageScript __instance)
        {
            SteamMultiplayerSession.Initialize();
            TufFontTheme.Initialize(); TufFontTheme.ApplyTo(__instance.frontPageObject);
            TUFHelper.Presentation.FrontMenuPresentation.Install(__instance);
            if (__instance.frontPageObject == null || __instance.frontPageObject.transform.Find("TUFHelperMultiplayerButton") != null) return;
            var buttons = __instance.frontPageObject.GetComponentsInChildren<FrontPageButton>(true);
            var play = buttons.FirstOrDefault(b => b.showableCanvas == __instance.playCanvasObject);
            if (play == null) return;
            // Clone the real front-menu prefab: its slanted sprite, Chiron font,
            // underline, icon placement and original hover animation all survive.
            var go = Object.Instantiate(play.gameObject, play.transform.parent, false); go.name = "TUFHelperMultiplayerButton";
            var native = go.GetComponent<FrontPageButton>(); native.showableCanvas = null;
            native.text.text = "Multiplayer"; native.text.richText = false;
            native.text.rectTransform.sizeDelta = new Vector2(420, 70);
            native.text.rectTransform.anchoredPosition = new Vector2(18.626f, 0);
            native.icon.sprite = MultiplayerUI.Sprite("network.png");
            native.icon.rectTransform.sizeDelta = new Vector2(60, 60);
            native.icon.rectTransform.anchoredPosition = new Vector2(-154, 0);
            go.AddComponent<MultiplayerFrontMenuEntry>().Arrange(buttons, play);
            if (SteamMultiplayerSession.Instance.InLobby) MultiplayerLobbyView.Open();
        }
    }
    [HarmonyPatch(typeof(FrontPageButton), nameof(FrontPageButton.OnPointerClick))]
    internal static class MultiplayerFrontMenuClickPatch
    {
        private static bool Prefix(FrontPageButton __instance)
        {
            var item = __instance.GetComponent<TUFHelper.Presentation.FrontMenuItem>();
            if (item != null) { item.Activate(); return false; }
            if (__instance.GetComponent<MultiplayerFrontMenuEntry>() == null) return true;
            MultiplayerLobbyView.Open(); return false;
        }
    }
    internal sealed class MultiplayerFrontMenuEntry : MonoBehaviour
    {
        private readonly List<(RectTransform rect, Vector2 position, Vector2 size)> originals = new();
        public void Arrange(FrontPageButton[] buttons, FrontPageButton play)
        {
            // Geometry is owned by the centered native menu presentation.
        }
        private void OnDestroy()
        {
            foreach (var original in originals)
            {
                if (original.rect == null) continue;
                original.rect.anchoredPosition = original.position; original.rect.sizeDelta = original.size;
            }
        }
        public static void Remove()
        { foreach (var entry in Object.FindObjectsOfType<MultiplayerFrontMenuEntry>(true)) Object.Destroy(entry.gameObject); }
    }
    [HarmonyPatch(typeof(AccountScript), "Start")]
    internal static class OAuthAccountStartPatch
    {
        private static bool Prefix(AccountScript __instance) { TufOAuthService.Initialize(); __instance.UpdateAccountVisuals(); return false; }
    }
    [HarmonyPatch(typeof(AccountScript), nameof(AccountScript.SignInButtonClick))]
    internal static class OAuthSignInPatch
    {
        private static bool Prefix(AccountScript __instance)
        {
            _ = TufOAuthService.LoginAsync(message =>
            {
                SteamMultiplayerSession.Instance?.SetStatus(message);
                if (__instance != null && __instance.nicknameText != null) __instance.nicknameText.text = message;
            }); return false;
        }
    }
    [HarmonyPatch(typeof(AccountScript), nameof(AccountScript.LogOut))]
    internal static class OAuthLogoutPatch
    {
        private static bool Prefix() { TufOAuthService.Logout(); return false; }
    }
    [HarmonyPatch(typeof(AccountScript), nameof(AccountScript.UpdateAccountVisuals))]
    internal static class OAuthAccountVisualsPatch
    {
        private static bool Prefix(AccountScript __instance)
        {
            var signedIn = TufOAuthService.IsSignedIn;
            if (__instance.nicknameText != null) { __instance.nicknameText.richText = false; __instance.nicknameText.text = signedIn ? TufOAuthService.Profile.DisplayName : ""; }
            if (__instance.tagText != null) { __instance.tagText.richText = false; __instance.tagText.text = signedIn ? "@" + TufOAuthService.Profile.Handle : ""; }
            if (__instance.signInButton != null) __instance.signInButton.SetActive(!signedIn);
            if (__instance.logOutButton != null) __instance.logOutButton.SetActive(signedIn);
            if (__instance.pfpImage != null) { __instance.pfpImage.gameObject.SetActive(signedIn); if (signedIn) MultiplayerAvatar.Attach(__instance.pfpImage).SetProfile(TufOAuthService.Profile.UserId, TufOAuthService.Profile.AvatarUrl); }
            // User.Read.Public supplies a lobby profile, not the old rating API token.
            if (__instance.frontPage_RatingButton != null) __instance.frontPage_RatingButton.SetActive(false);
            return false;
        }
    }
}
