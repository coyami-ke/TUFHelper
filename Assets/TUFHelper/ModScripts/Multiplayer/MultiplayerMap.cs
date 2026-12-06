using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using TUFHelper.ModScripts.Json;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerMap
    {
        public int Id;
        public int DiffId;
        public string File = "", Hash = "", Song = "", Artist = "", Creator = "", Difficulty = "";
        public static string DifficultyName(int id) => id >= 1 && id <= 20 ? "P" + id : id >= 21 && id <= 40 ? "G" + (id - 20) : id >= 41 && id <= 60 ? "U" + (id - 40) : "Unknown";
        public string DifficultyIconPath => "DiffIcons/" + DifficultyName(DiffId) + ".png";
        private static string DifficultyLabel(LevelListInfoElementJson info) => Limit(string.IsNullOrWhiteSpace(info.Difficulty?.Name) || int.TryParse(info.Difficulty.Name, out _) ? DifficultyName(info.DiffId) : info.Difficulty.Name, 32);
        public static MultiplayerMap Preview(LevelListInfoElementJson info, string file = "") => new MultiplayerMap
        { Id = info.ID, DiffId = info.DiffId, File = Limit(file, 240), Song = Limit(info.Song, 120), Artist = Limit(info.Artist, 80), Creator = Limit(info.Creator, 80), Difficulty = DifficultyLabel(info) };
        public LevelListInfoElementJson DisplayInfo() => new LevelListInfoElementJson { ID = Id, DiffId = DiffId, Song = Song, Artist = Artist, Creator = Creator };
        public static string RelativeFile(LevelListInfoElementJson info, string file) => string.IsNullOrEmpty(file) ? "" : Path.GetRelativePath(Folder(info), file).Replace('\\', '/');
        public static MultiplayerMap Create(LevelListInfoElementJson info, string path)
        {
            if (info == null || !System.IO.File.Exists(path)) throw new InvalidOperationException(MultiplayerText.Get("다운로드한 맵 파일을 선택하세요"));
            var folder = Folder(info);
            var relative = Path.GetRelativePath(folder, path).Replace('\\', '/');
            if (!IsSafeRelative(relative)) throw new InvalidOperationException(MultiplayerText.Get("다운로드 폴더 안의 맵을 선택하세요"));
            return new MultiplayerMap { Id = info.ID, DiffId = info.DiffId, File = relative, Hash = ComputeHash(path), Song = Limit(info.Song, 120), Artist = Limit(info.Artist, 80), Creator = Limit(info.Creator, 80), Difficulty = DifficultyLabel(info) };
        }
        public static bool TryResolve(MultiplayerMap map, out string path)
        {
            path = "";
            if (map == null || map.Hash == null || map.Hash.Length != 64 || !IsSafeRelative(map.File)) return false;
            try
            {
                var info = FindInfo(map.Id); if (info == null) return false;
                var folder = Path.GetFullPath(Folder(info));
                var candidate = Path.GetFullPath(Path.Combine(folder, map.File));
                if (!candidate.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
                if (System.IO.File.Exists(candidate) && ComputeHash(candidate) == map.Hash) { path = candidate; return true; }
                // Archives can have different wrapper-directory names. Match content,
                // never accept a sender's absolute filesystem path.
                foreach (var file in Files(info))
                    if (ComputeHash(file) == map.Hash) { path = file; return true; }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            return false;
        }
        internal static bool IsSafeRelative(string file)
        {
            return !string.IsNullOrWhiteSpace(file) && file.Length <= 240 && !Path.IsPathRooted(file) && !file.Contains(':') &&
                file.Split('/', '\\').All(p => p != ".." && p != "." && p.Length > 0) && file.EndsWith(".adofai", StringComparison.OrdinalIgnoreCase);
        }
        public static IEnumerable<string> Files(LevelListInfoElementJson info)
        {
            var folder = Folder(info);
            return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.adofai", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>();
        }
        private static string Folder(LevelListInfoElementJson info) => DirectLevel.LevelDownloader.GetPathToLevelFolder(Main.Setting.LevelSaveFolder, info.Song, info.Artist, info.ID);
        public static LevelListInfoElementJson FindInfo(int id) => Main.DownloadedLevels?.Levels?.FirstOrDefault(x => x.ID == id);
        public static string ComputeHash(string path)
        {
            using var sha = SHA256.Create(); using var stream = System.IO.File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        public static string Limit(string value, int length)
        {
            value = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\0', ' ');
            return value.Length > length ? value.Substring(0, length) : value;
        }
    }
}
