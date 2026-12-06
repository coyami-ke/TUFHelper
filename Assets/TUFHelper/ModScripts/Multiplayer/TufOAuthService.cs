using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace TUFHelper.Multiplayer
{
    internal static class TufOAuthService
    {
        public static TufAuthResult Profile { get; private set; } = new();
        public static bool IsSignedIn { get; private set; }
        private static bool initialized, busy;
        public static bool IsBusy => busy;
        private static string cachePath;
        public static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            cachePath = Path.Combine(Application.persistentDataPath, "TUFHelper", "oauth-session.bin");
            _ = RestoreAsync();
        }
        private static async Task RestoreAsync()
        {
            if (busy || !File.Exists(cachePath)) return;
            busy = true;
            try
            {
                var json = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(cachePath), Encoding.UTF8.GetBytes("TUFHelper-OAuth-v1"), DataProtectionScope.CurrentUser));
                var saved = JsonConvert.DeserializeObject<TufAuthResult>(json);
                Profile = TufAuthClient.IsExpired(saved.ExpiresAtUnix) ? await TufAuthClient.RefreshAsync(saved.RefreshToken) : await TufAuthClient.ValidateAccessTokenAsync(saved.AccessToken);
                if (Profile.ExpiresAtUnix == 0) Profile.ExpiresAtUnix = saved.ExpiresAtUnix;
                if (string.IsNullOrEmpty(Profile.RefreshToken)) Profile.RefreshToken = saved.RefreshToken;
                IsSignedIn = true; Save();
            }
            catch { Profile = new(); IsSignedIn = false; }
            finally { busy = false; RefreshVisuals(); }
        }
        public static async Task<bool> LoginAsync(Action<string> status)
        {
            Initialize(); if (busy) { status?.Invoke(MultiplayerText.Get("진행 중인 TUF 로그인을 기다리세요")); return false; }
            busy = true;
            try
            {
                status?.Invoke(MultiplayerText.Get("브라우저에서 TUF 로그인을 완료하세요 (3분 이내)"));
                // Browser invocation stays on Unity's main thread.
                var result = await TufAuthClient.LoginWithBrowserAsync(Application.OpenURL);
                Profile = result; IsSignedIn = true; Save();
                status?.Invoke(MultiplayerText.Get("TUF 로그인 완료: ") + Profile.DisplayName); return true;
            }
            catch (Exception ex) { status?.Invoke(MultiplayerText.Get("TUF 로그인 실패: ") + ex.GetBaseException().Message); return false; }
            finally { busy = false; RefreshVisuals(); }
        }
        public static async void Logout()
        {
            if (busy) return;
            var previous = Profile; Profile = new(); IsSignedIn = false;
            try { if (!string.IsNullOrEmpty(cachePath) && File.Exists(cachePath)) File.Delete(cachePath); } catch (Exception ex) { Main.Logger?.Warning("OAuth cache removal: " + ex.Message); }
            RefreshVisuals();
            try { await TufAuthClient.RevokeAsync(previous.AccessToken, previous.RefreshToken); } catch { }
        }
        private static void Save()
        {
            try
            {
                var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Profile)), Encoding.UTF8.GetBytes("TUFHelper-OAuth-v1"), DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath)); File.WriteAllBytes(cachePath, data);
            }
            catch { Main.Logger?.Warning("TUF OAuth session could not be saved; login remains available for this game session."); }
        }
        private static void RefreshVisuals()
        {
            if (AccountScript.instance != null) AccountScript.instance.UpdateAccountVisuals();
            SteamMultiplayerSession.Instance?.RefreshIdentity();
        }
    }
}
