using System.Text.Json;
using RommFrontend.Core;
using RommFrontend.Core.Storage;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// Puts a small library and settings where the app looks for them (the "data" folder next to the executable), the way a
/// previously synced install would be, so pages can be built without a server. Set ROMM_DATA_SOURCE to a real data folder
/// to render real covers instead.
/// </summary>
internal static class Fixture
{
    private static readonly object Gate = new();
    private static AppServices? _services;

    public static AppServices Services
    {
        get
        {
            lock (Gate) return _services ??= Build();
        }
    }

    private static AppServices Build()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "data");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        if (Environment.GetEnvironmentVariable("ROMM_DATA_SOURCE") is { Length: > 0 } source)
        {
            Copy(source, dir, "library.json", "history.json", "settings.json");
            CopyDir(Path.Combine(source, "covers"), Path.Combine(dir, "covers"));
            AppSettings s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(dir, "settings.json")))!;
            s.AutoSyncOnStart = false;
            s.CheckForUpdates = false;
            s.ReportsUrl = "off";
            s.Fullscreen = false;
            File.WriteAllText(Path.Combine(dir, "settings.json"), JsonSerializer.Serialize(s));
        }
        else
        {
            AppSettings settings = new() { ServerUrl = "http://127.0.0.1:9", Username = "me", AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false, SecretIsToken = true, ReportsUrl = "off" };
            settings.SetSecret("test-token");
            File.WriteAllText(Path.Combine(dir, "settings.json"), JsonSerializer.Serialize(settings));
            File.WriteAllText(Path.Combine(dir, "library.json"), LibraryJson);
            // The soundtrack of game 101 is already saved on this computer, so it plays without a server.
            string audio = Path.Combine(dir, "cache", "audio", "101");
            Directory.CreateDirectory(audio);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.wav"), Path.Combine(audio, "tone.wav"));
            File.WriteAllText(Path.Combine(dir, "history.json"),
                """[{"RomId":102,"LastPlayed":"2026-03-10T10:00:00Z","Count":2},{"RomId":203,"LastPlayed":"2026-03-09T10:00:00Z","Count":1}]""");
        }
        return AppServices.Create();
    }

    private static void Copy(string from, string to, params string[] files)
    {
        foreach (string f in files)
            if (File.Exists(Path.Combine(from, f))) File.Copy(Path.Combine(from, f), Path.Combine(to, f), true);
    }

    private static void CopyDir(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
    }

    private const string LibraryJson = """
    {
      "SyncedAt": "2026-03-10T12:00:00Z",
      "ServerUrl": "http://127.0.0.1:9",
      "Platforms": [
        {"id":1,"slug":"genesis","name":"Sega Genesis","display_name":"Sega Genesis","rom_count":5,"firmware":[]},
        {"id":2,"slug":"snes","name":"Super Nintendo","display_name":"Super Nintendo","rom_count":4,"firmware":[]},
        {"id":3,"slug":"wii","name":"Nintendo Wii","display_name":"Nintendo Wii","rom_count":1,"firmware":[]}
      ],
      "Roms": [
        {"id":101,"platform_id":1,"platform_slug":"genesis","name":"Altered Beast","fs_name":"Altered Beast.md","created_at":"2026-03-01T10:00:00Z",
         "files":[{"id":1,"file_name":"Altered Beast.md","file_size_bytes":524288,"category":"game"},{"id":2,"file_name":"tone.wav","file_size_bytes":44178,"category":"soundtrack"}]},
        {"id":102,"platform_id":1,"platform_slug":"genesis","name":"Desert Strike","fs_name":"Desert Strike.md","created_at":"2026-03-02T10:00:00Z"},
        {"id":103,"platform_id":1,"platform_slug":"genesis","name":"Sonic the Hedgehog 2","fs_name":"Sonic 2.md","created_at":"2026-03-03T10:00:00Z"},
        {"id":104,"platform_id":1,"platform_slug":"genesis","name":"Streets of Rage 2","fs_name":"SoR2.md","created_at":"2026-03-04T10:00:00Z"},
        {"id":105,"platform_id":1,"platform_slug":"genesis","name":"Road Rash","fs_name":"Road Rash.md","created_at":"2026-03-05T10:00:00Z","summary":"A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. A long description of the game. \n\nA second paragraph with more to read."},
        {"id":201,"platform_id":2,"platform_slug":"snes","name":"Super Mario World","fs_name":"SMW.sfc","created_at":"2026-03-06T10:00:00Z"},
        {"id":202,"platform_id":2,"platform_slug":"snes","name":"Donkey Kong Country","fs_name":"DKC.sfc","created_at":"2026-03-07T10:00:00Z"},
        {"id":203,"platform_id":2,"platform_slug":"snes","name":"Chrono Trigger","fs_name":"CT.sfc","created_at":"2026-03-08T10:00:00Z"},
        {"id":204,"platform_id":2,"platform_slug":"snes","name":"F-Zero","fs_name":"FZ.sfc","created_at":"2026-03-09T10:00:00Z"},
        {"id":301,"platform_id":3,"platform_slug":"wii","name":"Wii Sports","fs_name":"Wii Sports.wbfs","created_at":"2026-03-04T11:00:00Z"}
      ],
      "Stats": {"PLATFORMS":3,"ROMS":10,"SAVES":3,"STATES":2,"SCREENSHOTS":0,"TOTAL_FILESIZE_BYTES":987654321},
      "Recommendations": [
        {"rom":{"id":203},"score":0.9,"reasons":[{"facet":"genre","value":"RPG"}],"seed_rom_id":103,"seed_rom_name":"Sonic the Hedgehog 2"},
        {"rom":{"id":201},"score":0.8,"reasons":[{"facet":"franchise","value":"Mario"}]}
      ],
      "Collections": [
        {"id":1,"name":"Favourites","description":"The ones I keep going back to","rom_ids":[102,201,203],"rom_count":3,"Kind":"mine"},
        {"id":"abc","name":"Platform","rom_ids":[201,202,204,101],"rom_count":4,"Kind":"genre"},
        {"id":"abe","name":"Sonic","rom_ids":[103],"rom_count":1,"Kind":"franchise"}
      ]
    }
    """;
}

/// <summary>Stands in for the sound device: counts what is played and lets time drain the queue like a real speaker would.</summary>
internal sealed class FakeAudioOutput : RommFrontend.Desktop.Input.IAudioOutput
{
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private long _written;
    private int _rate = 1, _channels = 1;
    private bool _paused;
    private long _playedBeforePause;

    public bool Opened { get; private set; }
    public int Rate => _rate;
    public int Channels => _channels;
    public long Written => Interlocked.Read(ref _written);
    public float LastVolume { get; private set; }

    public bool Open(int sampleRate, int channels, out string? error)
    {
        _rate = sampleRate; _channels = channels; Opened = true; error = null;
        _clock.Start();
        return true;
    }

    private long Played => Math.Min(Written, _playedBeforePause + (_paused ? 0 : (long)(_clock.Elapsed.TotalSeconds * _rate * _channels)));

    public void Write(ReadOnlySpan<float> samples) => Interlocked.Add(ref _written, samples.Length);

    public int QueuedSamples => (int)Math.Max(0, Written - Played);

    public void Pause() { _playedBeforePause = Played; _paused = true; _clock.Restart(); }

    public void Resume() { _paused = false; _clock.Restart(); }

    public void Clear() { }

    public float Volume { set => LastVolume = value; }

    public void Dispose() { }
}
