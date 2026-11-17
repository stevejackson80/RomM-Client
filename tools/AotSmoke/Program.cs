using System.Net;
using System.Text;
using RommFrontend.Core.Api;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Storage;

// Exercises the parts of the core library that ahead-of-time compilation can break. Exit code 0 = all good.
var failures = new List<string>();
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}"); if (!ok) failures.Add(name); }

var dir = Path.Combine(Path.GetTempPath(), "romm-aot-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
try
{
    // Settings file (indented JSON) and the protected secret.
    var store = new SettingsStore(Path.Combine(dir, "settings.json"));
    var settings = new AppSettings { ServerUrl = "http://example", Username = "me" };
    settings.ExtraArgs["retroarch"] = "--verbose";
    settings.SetSecret("hunter2");
    store.Save(settings);
    var back = store.Load();
    Check("settings round trip", back.ServerUrl == "http://example" && back.ExtraArgs["retroarch"] == "--verbose");
    Check("secret round trip", back.GetSecret() == "hunter2");

    // Play history (compact JSON).
    var historyFile = Path.Combine(dir, "history.json");
    new PlayHistory(historyFile).Record(42);
    Check("history round trip", new PlayHistory(historyFile).Recent(5).Any(e => e.RomId == 42));

    // Audio decoding (managed MP3, OGG and WAV decoders).
    foreach (var (file, rate, channels) in new[] { ("tone.mp3", 44100, 2), ("tone.ogg", 44100, 2), ("tone.wav", 22050, 1) })
    {
        try
        {
            using var source = RommFrontend.Core.Audio.PcmSources.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", file));
            var buffer = new float[4096];
            var total = 0; var peak = 0f; int n;
            while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += n;
                for (var i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(buffer[i]));
            }
            var seconds = (double)total / channels / rate;
            Check($"decodes {file}", source.SampleRate == rate && source.Channels == channels && seconds is > 0.9 and < 1.2 && peak > 0.05f);
        }
        catch (Exception ex) { Console.WriteLine(ex); Check($"decodes {file}", false); }
    }

    // Playing an MP3 while it is still being downloaded: a progressive download, its length from the header, and the stream decoder.
    try
    {
        var mp3 = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.mp3"));
        using var download = RommFrontend.Core.Audio.ProgressiveDownload.Start(
            _ => Task.FromResult<(Stream, long?)>((new MemoryStream(mp3), mp3.Length)), Path.Combine(dir, "streamed.mp3"), default);
        download.WaitForBytes(mp3.Length, TimeSpan.FromSeconds(5));
        var length = RommFrontend.Core.Audio.Mp3Info.EstimateDuration(download.PeekHead(8192), download.Total);
        using var source = RommFrontend.Core.Audio.PcmSources.OpenMp3Stream(download.OpenReader(), length);
        var buffer = new float[4096];
        var total = 0; int n;
        while ((n = source.Read(buffer, 0, buffer.Length)) > 0) total += n;
        Check("streams and decodes an mp3 while downloading", length is { TotalSeconds: > 0.9 and < 1.1 } && total > 80000);
    }
    catch (Exception ex) { Console.WriteLine(ex); Check("streams and decodes an mp3 while downloading", false); }

    // The API client against a tiny local server: HTTP plus reading the server's JSON.
    string? lastReport = null;
    using var listener = new HttpListener();
    var url = "http://127.0.0.1:" + Random.Shared.Next(20000, 40000) + "/";
    listener.Prefixes.Add(url);
    listener.Start();
    _ = Task.Run(async () =>
    {
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch { return; }
            string text;
            if (ctx.Request.Url!.AbsolutePath == "/api/reports/feedback")
            {
                lastReport = await new StreamReader(ctx.Request.InputStream).ReadToEndAsync();
                ctx.Response.StatusCode = 201;
                text = """{"id":"12345678-1234-1234-1234-123456789abc"}""";
            }
            else text = ctx.Request.Url.AbsolutePath == "/api/platforms"
                ? """[{"id":1,"slug":"nes","name":"Nintendo Entertainment System","rom_count":2}]"""
                : "[]";
            var body = Encoding.UTF8.GetBytes(text);
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(body);
            ctx.Response.Close();
        }
    });
    using var client = new RommApiClient(url.TrimEnd('/'), "me", "token", true);
    var platforms = await client.GetPlatformsAsync();
    Check("api client reads platforms", platforms.Count == 1 && platforms[0].Slug == "nes");

    // A report: built (with the player's details taken out), written as source-generated JSON, sent, and the reference read back.
    var reports = new ReportService(new AppSettings { ServerUrl = "http://example", Username = "me", ReportsUrl = url.TrimEnd('/') }, new ActivityLog());
    var sent = await reports.SendAsync(reports.NewFeedback(5, "hello from http://example", null));
    Check("a report is sent and its reference read back", sent.Ok && sent.Reference == RommClient.Contracts.ReportReference.FromId(Guid.Parse("12345678-1234-1234-1234-123456789abc")));
    Check("a report has the personal details taken out", lastReport is not null && lastReport.Contains("[server]") && !lastReport.Contains("http://example"));
    listener.Stop();
}
finally { try { Directory.Delete(dir, true); } catch { } }

Console.WriteLine(failures.Count == 0 ? "AOT smoke test passed" : $"{failures.Count} check(s) failed");
return failures.Count == 0 ? 0 : 1;
