using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TUFHelper.ModScripts.Json;
using UnityEngine;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerTrackPreview : MonoBehaviour
    {
        private CancellationTokenSource request;
        private CustomMusicPlayer player;
        private Transform previousParent;
        private Vector3 previousPosition, previousScale;
        private bool borrowedPlayer;
        private bool previousLoop;
        private int selectedId = -1;
        public void Select(LevelListInfoElementJson info)
        {
            if (info == null || info.ID == selectedId) return;
            Stop(); selectedId = info.ID;
            player = CustomMusicPlayer.instance;
            if (player == null) { selectedId = -1; return; }
            player.StopPlay();
            previousLoop = player.audioSource != null && player.audioSource.loop;
            if (!player.gameObject.activeInHierarchy && player.gameObject.activeSelf)
            {
                previousParent = player.transform.parent; previousPosition = player.transform.localPosition; previousScale = player.transform.localScale;
                player.transform.SetParent(transform, false); borrowedPlayer = true;
            }
            request = new CancellationTokenSource(); _ = Load(info, request.Token);
        }
        private async Task Load(LevelListInfoElementJson info, CancellationToken token)
        {
            try
            {
                await Task.Delay(200, token);
                var folder = DirectLevel.LevelDownloader.GetPathToLevelFolder(Main.Setting.LevelSaveFolder, info.Song, info.Artist, info.ID);
                var local = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).FirstOrDefault(f => f.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)) : null;
                if (local != null) { StartCoroutine(PlayLoop(player.LoadAndPlayAudio(local), token)); return; }
                using var response = await Main.Client.GetAsync("https://api.tuforums.com/v2/database/levels/" + info.ID + "/cdnData", token);
                response.EnsureSuccessStatusCode();
                var data = JsonConvert.DeserializeObject<CDNLevelJson>(await response.Content.ReadAsStringAsync());
                token.ThrowIfCancellationRequested();
                var song = data?.Metadata?.SongFiles?.Values.FirstOrDefault();
                if (song == null || player == null || !isActiveAndEnabled) return;
                var type = song.Type?.ToLowerInvariant() switch { "ogg" => AudioType.OGGVORBIS, "mp3" => AudioType.MPEG, "wav" => AudioType.WAV, _ => AudioType.UNKNOWN };
                if (type != AudioType.UNKNOWN) StartCoroutine(PlayLoop(player.PlayAudioStream(song.Url, type, 15), token));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Main.Logger?.Warning("Multiplayer preview: " + ex.GetBaseException().Message); }
        }
        private IEnumerator PlayLoop(IEnumerator loading, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested && loading.MoveNext()) yield return loading.Current;
                if (!token.IsCancellationRequested && player != null && player.audioSource != null) player.audioSource.loop = true;
            }
            finally { (loading as IDisposable)?.Dispose(); }
        }
        public void Stop()
        {
            request?.Cancel(); request?.Dispose(); request = null; StopAllCoroutines(); selectedId = -1;
            if (player != null) { player.StopPlay(); if (player.audioSource != null) player.audioSource.loop = previousLoop; }
            if (borrowedPlayer && player != null && previousParent != null)
            { player.transform.SetParent(previousParent, false); player.transform.localPosition = previousPosition; player.transform.localScale = previousScale; }
            borrowedPlayer = false; player = null;
        }
        private void OnDisable() => Stop();
        private void OnDestroy() => Stop();
    }
}
