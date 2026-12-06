using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TUFHelper.ModScripts.Json;

namespace TUFHelper.Multiplayer
{
    // Only TUF's public metadata supplies download URLs; lobby peers supply IDs.
    internal static class MultiplayerMapDownload
    {
        private const long MaxBytes = 2L * 1024 * 1024 * 1024;
        public static async Task<LevelListInfoElementJson> Metadata(int id, CancellationToken token)
        {
            if (id <= 0) throw new InvalidOperationException(MultiplayerText.Get("잘못된 TUF 레벨 ID입니다"));
            using var response = await Main.Client.GetAsync("https://api.tuforums.com/v2/database/levels/" + id, token);
            response.EnsureSuccessStatusCode();
            var info = JsonConvert.DeserializeObject<LevelListElementId>(await response.Content.ReadAsStringAsync())?.Level;
            token.ThrowIfCancellationRequested();
            if (info == null || info.ID != id) throw new InvalidOperationException(MultiplayerText.Get("TUF 레벨 정보를 찾을 수 없습니다"));
            return info;
        }
        public static async Task<LevelListInfoElementJson> Download(int id, string expectedHash, Action<int> progress, CancellationToken token)
        {
            var info = await Metadata(id, token);
            if (!Uri.TryCreate(info.DlLink, UriKind.Absolute, out var url) || url.Scheme != "https")
                throw new InvalidOperationException(MultiplayerText.Get("TUF에 유효한 다운로드 링크가 없습니다"));
            var destination = DirectLevel.LevelDownloader.GetPathToLevelFolder(Main.Setting.LevelSaveFolder, info.Song, info.Artist, info.ID);
            var root = Path.Combine(Path.GetDirectoryName(destination), ".tuf-mp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var zip = Path.Combine(root, "level.zip"); var unpack = Path.Combine(root, "files");
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.UserAgent.ParseAdd("TUFHelper/3.1");
                    using var response = await Main.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
                    response.EnsureSuccessStatusCode();
                    var length = response.Content.Headers.ContentLength;
                    if (length > MaxBytes) throw new IOException(MultiplayerText.Get("다운로드 크기가 2 GB를 초과합니다"));
                    using var input = await response.Content.ReadAsStreamAsync();
                    using var output = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                    var buffer = new byte[81920]; long received = 0; int count;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                    {
                        received += count; if (received > MaxBytes) throw new IOException(MultiplayerText.Get("다운로드 크기가 2 GB를 초과합니다"));
                        await output.WriteAsync(buffer, 0, count, token);
                        progress(length > 0 ? (int)Math.Min(99, received * 100 / length.Value) : -1);
                    }
                }
                await Task.Run(() => Extract(zip, unpack, token), token);
                var files = Directory.GetFiles(unpack, "*.adofai", SearchOption.AllDirectories);
                if (files.Length == 0 || (!string.IsNullOrEmpty(expectedHash) && !files.Any(f => MultiplayerMap.ComputeHash(f) == expectedHash)))
                    throw new IOException(MultiplayerText.Get("다운로드한 맵이 방장 파일과 다릅니다 · TUF의 최신 맵을 선택하세요"));
                token.ThrowIfCancellationRequested();
                // Preserve existing maps; an incomplete or older folder gets a
                // recoverable backup only after the new archive has been verified.
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                string backup = null;
                if (Directory.Exists(destination)) { backup = destination + ".mp-backup-" + Guid.NewGuid().ToString("N"); Directory.Move(destination, backup); }
                try { Directory.Move(unpack, destination); }
                catch { if (backup != null && !Directory.Exists(destination)) Directory.Move(backup, destination); throw; }
                Main.DownloadedLevels.SaveLevel(info); progress(100); return info;
            }
            finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        internal static void Extract(string zip, string directory, CancellationToken token)
        {
            var prefix = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(directory); long expanded = 0;
            using var archive = ZipFile.OpenRead(zip);
            if (archive.Entries.Count > 10000) throw new IOException(MultiplayerText.Get("맵 압축 파일에 항목이 너무 많습니다"));
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                var target = Path.GetFullPath(Path.Combine(directory, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || entry.FullName.Contains(':')) throw new IOException(MultiplayerText.Get("안전하지 않은 압축 경로입니다"));
                expanded += entry.Length; if (expanded > MaxBytes) throw new IOException(MultiplayerText.Get("압축 해제 크기가 2 GB를 초과합니다"));
                if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using var source = entry.Open(); using var output = new FileStream(target, FileMode.CreateNew);
                var buffer = new byte[81920]; int count;
                while ((count = source.Read(buffer, 0, buffer.Length)) > 0) { token.ThrowIfCancellationRequested(); output.Write(buffer, 0, count); }
            }
        }
    }
}
