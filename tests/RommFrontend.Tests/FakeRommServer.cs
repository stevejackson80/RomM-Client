using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace RommFrontend.Tests;

/// <summary>Minimal in-process stand-in for a RomM server (token auth, platforms, paged roms, content, firmware).</summary>
public sealed class FakeRommServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    public string Url { get; }
    public int ContentRequests;
    public int FirmwareRequests;
    public int WholeFolderRequests;   // content requests that did not restrict file_ids for the folder game
    public int SoundtrackRangeRequests;
    public static readonly byte[] SoundtrackBytes = Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray();

    public const string Token = "tok123";

    public FakeRommServer()
    {
        var port = new Random().Next(20000, 40000);
        Url = $"http://localhost:{port}";
        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _ = Task.Run(Loop);
    }

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            _ = Task.Run(() => Handle(ctx));
        }
    }

    private static byte[] MultiFileZip(bool evil = false)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string n, string c) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(c); }
            Add("Game/game.bin", "BINDATA");
            Add("Game/game.cue", "FILE \"game.bin\" BINARY");
            if (evil) Add("../escape.txt", "x");
        }
        return ms.ToArray();
    }

    private void Handle(HttpListenerContext ctx)
    {
        var path = ctx.Request.Url!.AbsolutePath;
        var res = ctx.Response;
        void Json(object o) { var b = JsonSerializer.SerializeToUtf8Bytes(o); res.ContentType = "application/json"; res.OutputStream.Write(b); }
        try
        {
            if (path == "/api/token")
            {
                var body = new StreamReader(ctx.Request.InputStream).ReadToEnd();
                if (!body.Contains("username=u") || !body.Contains("password=p")) { res.StatusCode = 401; return; }
                Json(new { access_token = Token, token_type = "bearer" });
                return;
            }
            if (ctx.Request.Headers["Authorization"] != "Bearer " + Token) { res.StatusCode = 401; return; }

            if (path == "/api/platforms")
                Json(new object[]
                {
                    new { id = 1, slug = "psx", name = "PlayStation", display_name = "PlayStation", rom_count = 2,
                          firmware = new[] { new { id = 7, file_name = "scph5501.bin", file_size_bytes = 8L, platform_id = 1 } } },
                    new { id = 2, slug = "snes", name = "SNES", display_name = "Super Nintendo", rom_count = 1, firmware = Array.Empty<object>() },
                    new { id = 3, slug = "empty", name = "Empty", rom_count = 0, firmware = Array.Empty<object>() },
                });
            else if (path == "/api/roms")
            {
                var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url.Query);
                var offset = int.Parse(q["offset"] ?? "0"); var limit = int.Parse(q["limit"] ?? "50");
                var all = new object[]
                {
                    new { id = 10, platform_id = 1, platform_slug = "psx", name = "Multi Disc", fs_name = "Multi Disc", has_multiple_files = true,
                          files = new[] { new { id = 1, file_name = "game.bin" }, new { id = 2, file_name = "game.cue" } } },
                    new { id = 11, platform_id = 1, platform_slug = "psx", name = "Single", fs_name = "single.chd", has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 12, platform_id = 2, platform_slug = "snes", fs_name = "Zelda (U).sfc", has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 20, platform_id = 1, platform_slug = "psx", name = "Chakan", fs_name = "Chakan.SMD", fs_extension = "SMD", ss_id = 133, has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 21, platform_id = 1, platform_slug = "psx", name = "Chakan", fs_name = "Chakan.gs0", fs_extension = "gs0", ss_id = 133, has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 170, platform_id = 1, platform_slug = "psx", name = "Road Rash", fs_name = "Road Rash", has_multiple_files = false,
                          has_nested_single_file = true, has_soundtrack = true, files = Array.Empty<object>() },
                };
                Json(new { items = all.Skip(offset).Take(limit), total = all.Length, limit, offset });
            }
            else if (path == "/api/roms/170")
                Json(new { id = 170, platform_id = 1, platform_slug = "psx", name = "Road Rash", fs_name = "Road Rash", has_nested_single_file = true, has_soundtrack = true,
                           files = new object[]
                           {
                               new { id = 168, file_name = "Road Rash.SMD", file_size_bytes = 7, category = "game", is_top_level = true },
                               new { id = 221, file_name = "Road Rash.mp3", file_size_bytes = SoundtrackBytes.Length, category = "soundtrack", is_top_level = false },
                           } });
            else if (path.StartsWith("/api/roms/170/content/"))
                ServeFolderGame(ctx);
            else if (path.StartsWith("/api/roms/10/content/")) { Interlocked.Increment(ref ContentRequests); res.OutputStream.Write(MultiFileZip()); }
            else if (path.StartsWith("/api/roms/13/content/")) { Interlocked.Increment(ref ContentRequests); res.OutputStream.Write(MultiFileZip(evil: true)); }
            else if (path.StartsWith("/api/roms/11/content/")) { Interlocked.Increment(ref ContentRequests); res.OutputStream.Write(Encoding.ASCII.GetBytes("CHDDATA")); }
            else if (path.StartsWith("/api/firmware/7/content/")) { Interlocked.Increment(ref FirmwareRequests); res.OutputStream.Write(Encoding.ASCII.GetBytes("BIOSDATA")); }
            else res.StatusCode = 404;
        }
        finally { res.Close(); }
    }

    /// <summary>Folder game: file_ids=168 is the game, 221 is the soundtrack (range requests supported), none = whole-folder zip.</summary>
    private void ServeFolderGame(HttpListenerContext ctx)
    {
        var res = ctx.Response;
        var ids = ctx.Request.QueryString["file_ids"];
        if (ids == "168") { res.ContentType = "application/octet-stream"; res.OutputStream.Write(Encoding.ASCII.GetBytes("SMDDATA")); return; }
        if (ids == "221")
        {
            Interlocked.Increment(ref SoundtrackRangeRequests);
            var range = ctx.Request.Headers["Range"];
            int from = 0, to = SoundtrackBytes.Length - 1;
            if (range != null && range.StartsWith("bytes="))
            {
                var bits = range[6..].Split('-');
                from = int.Parse(bits[0]);
                if (bits.Length > 1 && bits[1].Length > 0) to = Math.Min(int.Parse(bits[1]), SoundtrackBytes.Length - 1);
                res.StatusCode = 206;
                res.AddHeader("Content-Range", $"bytes {from}-{to}/{SoundtrackBytes.Length}");
            }
            res.ContentType = "application/octet-stream";
            res.ContentLength64 = to - from + 1;
            if (ctx.Request.HttpMethod != "HEAD") res.OutputStream.Write(SoundtrackBytes, from, to - from + 1);
            return;
        }
        Interlocked.Increment(ref WholeFolderRequests);
        res.ContentType = "application/zip";
        res.OutputStream.Write(MultiFileZip());
    }

    public void Dispose() { _cts.Cancel(); _listener.Close(); }
}
