using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TUFHelper.Multiplayer
{
    // Share downloaded pictures between the lobby and the in-game board.
    internal sealed class MultiplayerAvatar : MonoBehaviour
    {
        private static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly Dictionary<string, Task<Sprite>> cache = new();
        private static readonly Dictionary<string, int> references = new();
        private Image picture;
        private TMP_Text fallback;
        private string key = "";
        private int generation;
        private Sprite currentSprite;
        public static MultiplayerAvatar Attach(Image target, TMP_Text placeholder = null)
        {
            var view = target.GetComponent<MultiplayerAvatar>() ?? target.gameObject.AddComponent<MultiplayerAvatar>();
            view.picture = target; view.fallback = placeholder; target.raycastTarget = false; target.preserveAspect = true;
            return view;
        }
        public async void SetProfile(string userId, string url)
        {
            var next = (userId ?? "") + "|" + (url ?? "");
            if (next == key) { picture.sprite = currentSprite; picture.enabled = currentSprite != null; return; }
            Release(); key = next; currentSprite = null; var request = ++generation;
            picture.enabled = false; if (fallback != null) fallback.gameObject.SetActive(true);
            if (string.IsNullOrWhiteSpace(userId) || !IsPublicImageUrl(url)) return;
            references[next] = references.TryGetValue(next, out var count) ? count + 1 : 1;
            if (!cache.TryGetValue(next, out var task))
            {
                // A room has at most eight users. Bound retained assets across room changes.
                if (cache.Count >= 64)
                {
                    var expired = new List<string>();
                    foreach (var entry in cache) if ((!references.TryGetValue(entry.Key, out var used) || used == 0) && entry.Value.Status == TaskStatus.RanToCompletion)
                    { if (entry.Value.Result != null) { Destroy(entry.Value.Result.texture); Destroy(entry.Value.Result); } expired.Add(entry.Key); }
                    foreach (var name in expired) { cache.Remove(name); references.Remove(name); }
                }
                cache[next] = task = Download(url);
            }
            var sprite = await task;
            if (this == null || picture == null || request != generation) return;
            currentSprite = sprite; picture.sprite = sprite; picture.color = Color.white; picture.enabled = sprite != null;
            if (fallback != null) fallback.gameObject.SetActive(sprite == null);
        }
        private static bool IsPublicImageUrl(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && !uri.IsLoopback && uri.HostNameType == UriHostNameType.Dns;
        }
        private static async Task<Sprite> Download(string url)
        {
            Texture2D texture = null;
            try
            {
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > 2 * 1024 * 1024) return null;
                using var input = await response.Content.ReadAsStreamAsync(); using var output = new MemoryStream();
                var buffer = new byte[16384]; int count;
                while ((count = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                { if (output.Length + count > 2 * 1024 * 1024) return null; output.Write(buffer, 0, count); }
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(texture, output.ToArray(), true) || texture.width > 2048 || texture.height > 2048) { Destroy(texture); return null; }
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
            }
            catch { if (texture != null) Destroy(texture); return null; }
        }
        private void Release() { if (references.TryGetValue(key, out var count)) references[key] = Math.Max(0, count - 1); }
        private void OnDestroy() { generation++; Release(); }
    }
}
