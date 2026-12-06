using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TUFHelper;
using TUFHelper.Multiplayer;
using TUFHelper.ModScripts.Json;

internal static class DownloadChecks
{
    private sealed class Server : HttpMessageHandler
    {
        public byte[] Archive;
        public int Requests;
        public int Id=77;
        public string Song="Song",Artist="Artist";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Requests++;
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Content = request.RequestUri.Host == "api.tuforums.com"
                ? new StringContent(JsonConvert.SerializeObject(new LevelListElementId { Level = new() { ID = Id, Song = Song, Artist = Artist, DlLink = "https://cdn.example.test/map.zip" } }))
                : new ByteArrayContent(Archive);
            return Task.FromResult(response);
        }
    }
    public static void ConfigureSessionDownload() { Main.Client = new HttpClient(new Server { Id=42,Song="Test",Artist="Artist",Archive=Zip("wrapper/map.adofai", "{\"angleData\":[0,90,180]}") }); }
    private static byte[] Zip(string path, string content)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, true))
        { var entry = zip.CreateEntry(path); using var writer = new StreamWriter(entry.Open()); writer.Write(content); }
        return bytes.ToArray();
    }
    public static async Task Run(Action<bool,string> check, string root)
    {
        Main.Setting.LevelSaveFolder = Path.Combine(root, "downloads"); Directory.CreateDirectory(Main.Setting.LevelSaveFolder);
        var server = new Server { Archive = Zip("wrapper/map.adofai", "{\"angleData\":[0,90,180]}") };
        Main.Client = new HttpClient(server);
        var source = Path.Combine(root, "expected.adofai"); File.WriteAllText(source, "{\"angleData\":[0,90,180]}");
        var hash = MultiplayerMap.ComputeHash(source); var progress = 0;
        await MultiplayerMapDownload.Download(77, hash, n=>progress=n, CancellationToken.None);
        var map = new MultiplayerMap { Id=77, Hash=hash, File="map.adofai" };
        check(progress==100 && MultiplayerMap.TryResolve(map,out var path),"canonical API download extracts assets and verifies host hash across wrapper folders");
        server.Archive=Zip("map.adofai","wrong version"); bool rejected=false;
        try { await MultiplayerMapDownload.Download(77,hash,_=>{},CancellationToken.None); } catch(IOException){rejected=true;}
        check(rejected && MultiplayerMap.TryResolve(map,out path),"mismatched download preserves the installed verified map");
        server.Archive=Zip("../escape.adofai","malicious"); rejected=false;
        try { await MultiplayerMapDownload.Download(77,"",_=>{},CancellationToken.None); } catch(IOException){rejected=true;}
        check(rejected && !File.Exists(Path.Combine(Main.Setting.LevelSaveFolder,"escape.adofai")),"archive traversal rejected before installation");
        server.Archive=Zip("map.adofai","updated"); var updated = Path.Combine(root,"updated.adofai"); File.WriteAllText(updated,"updated");
        await MultiplayerMapDownload.Download(77,MultiplayerMap.ComputeHash(updated),_=>{},CancellationToken.None);
        check(Directory.GetDirectories(Main.Setting.LevelSaveFolder,"77.mp-backup-*").Length==1,"verified replacement keeps recoverable previous files");
        using var canceled=new CancellationTokenSource();canceled.Cancel();var requests=server.Requests; rejected=false;
        try{await MultiplayerMapDownload.Download(77,"",_=>{},canceled.Token);}catch(OperationCanceledException){rejected=true;}
        check(rejected && requests==server.Requests,"canceled map download performs no network or install operation");
        check(Directory.GetDirectories(Main.Setting.LevelSaveFolder,".tuf-mp-*").Length==0,"success and failures clean temporary archives");
    }
}

