using System.Net;
using System.Text;
using RommFrontend.Core.Api;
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

    // The API client against a tiny local server: HTTP plus reading the server's JSON.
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
            var body = Encoding.UTF8.GetBytes(
                ctx.Request.Url!.AbsolutePath == "/api/platforms"
                    ? """[{"id":1,"slug":"nes","name":"Nintendo Entertainment System","rom_count":2}]"""
                    : "[]");
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(body);
            ctx.Response.Close();
        }
    });
    using var client = new RommApiClient(url.TrimEnd('/'), "me", "token", true);
    var platforms = await client.GetPlatformsAsync();
    Check("api client reads platforms", platforms.Count == 1 && platforms[0].Slug == "nes");
    listener.Stop();
}
finally { try { Directory.Delete(dir, true); } catch { } }

Console.WriteLine(failures.Count == 0 ? "AOT smoke test passed" : $"{failures.Count} check(s) failed");
return failures.Count == 0 ? 0 : 1;
