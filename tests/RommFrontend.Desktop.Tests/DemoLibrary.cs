using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Json;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;
using SkiaSharp;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// A pretend library for the website's screenshots: made-up games with their own descriptions and cover art drawn in code, so the
/// real app can be shown without any real game titles, box art or personal data. Used only by <see cref="WebsiteScreenshots"/>.
/// </summary>
internal static class DemoLibrary
{
    /// <summary>A made-up platform for the demo library.</summary>
    private sealed record Platform(int Id, string Slug, string Name, string Family, int Generation, string Tag);

    /// <summary>A made-up game for the demo library.</summary>
    private sealed record Game(int Id, string Platform, string Title, string Blurb, string? Status = null, int Completion = 0, int Rating = 0,
        int Minutes = 0, int AddedDaysAgo = 40, bool Downloaded = false, bool Soundtrack = false, int GigaBytesX10 = 5);

    private static readonly Platform[] Platforms =
    [
        new(1, "xbox360", "Xbox 360", "Microsoft", 7, "360"),
        new(2, "nes", "Nintendo Entertainment System", "Nintendo", 3, "NES"),
        new(3, "snes", "Super Nintendo", "Nintendo", 4, "SNES"),
        new(4, "n64", "Nintendo 64", "Nintendo", 5, "N64"),
        new(5, "gba", "Game Boy Advance", "Nintendo", 6, "GBA"),
        new(6, "ngc", "GameCube", "Nintendo", 6, "GC"),
        new(7, "wii", "Wii", "Nintendo", 7, "WII"),
        new(8, "genesis-slash-megadrive", "Sega Genesis", "Sega", 4, "MD"),
        new(9, "dc", "Dreamcast", "Sega", 6, "DC"),
        new(10, "psx", "PlayStation", "Sony", 5, "PS1"),
        new(11, "ps2", "PlayStation 2", "Sony", 6, "PS2"),
        new(12, "psp", "PlayStation Portable", "Sony", 7, "PSP"),
        new(13, "ps3", "PlayStation 3", "Sony", 7, "PS3"),
    ];

    private static readonly Game[] Games =
    [
        // Nintendo
        new(101, "nes", "Mossy Hollow", "A tiny knight explores a mossy cave system, trading lanterns for secrets and jumping between glowing mushrooms.", Minutes: 130, AddedDaysAgo: 200),
        new(102, "nes", "Pocket Rally", "Four-lap sprints through muddy fields, with a garage full of upgrades to spend your winnings on.", Minutes: 45, AddedDaysAgo: 200),
        new(103, "snes", "Starlight Harbor", "A seaside town, a lighthouse that never stays lit, and a crew of misfits who need to find out why.", RomStatus.Finished, 100, 9, 1190, AddedDaysAgo: 150, Soundtrack: true),
        new(104, "snes", "Crimson Tides", "Turn-based naval tactics with weather you can use against your enemies. Every battle is a puzzle.", RomStatus.Incomplete, 35, 8, 420, AddedDaysAgo: 150),
        new(105, "snes", "Moonlit Racers", "Night racing across a dozen tracks lit only by lanterns. Split-screen for two players.", Minutes: 75, AddedDaysAgo: 150),
        new(106, "n64", "Cloud Sprinters", "A free-running adventure across rooftops in the sky, with ghosts to befriend and a very polite thunderstorm.", RomStatus.Incomplete, 60, 9, 640, AddedDaysAgo: 120),
        new(107, "n64", "Turbo Tundra", "Snowmobile racing with shortcuts, avalanches and a surprisingly deep trick system.", Minutes: 90, AddedDaysAgo: 120),
        new(108, "gba", "Pocket Kingdoms", "Raise a small kingdom, one cosy village at a time. Quick sessions, long-term plans.", RomStatus.Incomplete, 45, 8, 780, AddedDaysAgo: 100),
        new(109, "gba", "Bubble Brigade", "A puzzle game about firefighters who fight fires with soap. It makes more sense when you play it.", Minutes: 55, AddedDaysAgo: 100),
        new(110, "ngc", "Garden Guardians", "Defend a sprawling garden against a very organised army of snails, with a toolbox of unlikely gadgets.", RomStatus.Finished, 100, 8, 900, AddedDaysAgo: 90),
        new(111, "ngc", "Lumina Legends", "A lantern-lit role-playing adventure with a party of five and a world that remembers what you did.", RomStatus.Incomplete, 25, 9, 360, AddedDaysAgo: 90, GigaBytesX10: 14),
        new(112, "wii", "Harvest Valley", "A farming life with festivals, fishing, and neighbours with strong opinions about turnips.", RomStatus.Incomplete, 50, 8, 1500, AddedDaysAgo: 60),
        new(113, "wii", "Sword & Sail", "Wave your controller to fence, steer and haul ropes on a pirate adventure for the whole family.", Minutes: 20, AddedDaysAgo: 60),
        // Sega
        new(120, "genesis-slash-megadrive", "Chrome Raiders", "A run-and-gun through a robot junkyard. Four stages, eight bosses, and a rock soundtrack that deserves a bigger speaker.", RomStatus.Finished, 100, 9, 310, AddedDaysAgo: 220, Soundtrack: true),
        new(121, "genesis-slash-megadrive", "Speed Sparrow", "A bird who runs faster than sound, through loops and ramps that reward remembering the level.", Minutes: 240, AddedDaysAgo: 220),
        new(122, "genesis-slash-megadrive", "Cavern Crew", "Cooperative cave exploring for up to two players, with ropes, lanterns and a lot of shouting.", Minutes: 35, AddedDaysAgo: 220),
        new(123, "dc", "Orbit Odyssey", "A space-trading epic where every planet has a market, a mystery and a mechanic with an opinion.", RomStatus.Incomplete, 20, 8, 280, AddedDaysAgo: 80),
        new(124, "dc", "Skyline Surfers", "Surf the rooftops of a city that never sleeps, with a soundtrack of neon and bass.", Minutes: 70, AddedDaysAgo: 80),
        // Sony
        new(130, "psx", "Turbo Tides", "A hovercraft racer with branching tracks and rivals who hold grudges.", RomStatus.Finished, 100, 8, 520, AddedDaysAgo: 170),
        new(131, "psx", "Haunted Harbour", "A spooky survival adventure around a fishing town that is hiding more than it should.", RomStatus.Incomplete, 40, 9, 330, AddedDaysAgo: 170),
        new(132, "ps2", "Midnight Circuit", "Street racing after dark, with a garage you build one part at a time and a city that reacts to you.", RomStatus.Finished, 100, 9, 1260, AddedDaysAgo: 140, Downloaded: true, GigaBytesX10: 40),
        new(133, "ps2", "Garden Kingdoms", "A kingdom-building role-playing game where your choices change the seasons.", RomStatus.Incomplete, 30, 8, 410, AddedDaysAgo: 140, GigaBytesX10: 38),
        new(134, "ps2", "Titan Tactics", "Turn-based battles between towering mechs, on maps that change as you fight.", Minutes: 150, AddedDaysAgo: 140, GigaBytesX10: 33),
        new(135, "psp", "Neon Pulse Racers", "Anti-gravity racing built for short bursts on the go, with a soundtrack you can't stop humming.", RomStatus.Finished, 100, 9, 800, AddedDaysAgo: 110, Downloaded: true, GigaBytesX10: 9, Soundtrack: true),
        new(136, "psp", "Pocket Tactics", "Squad tactics you can play in a lunch break, with a campaign for each week of the year.", Minutes: 100, AddedDaysAgo: 110, GigaBytesX10: 7),
        new(137, "psp", "Dream Drifters", "Slide through surreal landscapes in a car that is also, occasionally, a boat.", Minutes: 60, AddedDaysAgo: 110, GigaBytesX10: 8),
        new(140, "ps3", "Neon Drift Fury", "Racing at impossible speeds on anti-gravity tracks, with a thumping electronic soundtrack. Updates and extra tracks are available.", RomStatus.Incomplete, 70, 9, 1550, AddedDaysAgo: 30, Downloaded: true, Soundtrack: true, GigaBytesX10: 22),
        new(141, "ps3", "Summit Riders", "Mountain biking down snowy peaks, with careers, rivals and a very forgiving photo mode.", RomStatus.Incomplete, 40, 8, 640, AddedDaysAgo: 28, Downloaded: true, GigaBytesX10: 70),
        new(142, "ps3", "Iron Frontier", "A western with robots: bounty hunting, train heists and a sheriff who has seen too much.", RomStatus.Incomplete, 15, 7, 210, AddedDaysAgo: 25, GigaBytesX10: 130),
        new(143, "ps3", "Echoes of Aether", "A role-playing adventure through floating islands. A big world, a bigger story.", Minutes: 90, AddedDaysAgo: 22, GigaBytesX10: 160),
        new(144, "ps3", "Grand Circuit 3", "The third season of the racing series, with 500 cars and a livery editor that could take all weekend.", RomStatus.Finished, 100, 9, 2100, AddedDaysAgo: 20, GigaBytesX10: 90),
        new(145, "ps3", "Lost Lighthouse", "A short, atmospheric mystery about a keeper, a storm and a lamp that has been lit by someone else.", RomStatus.Finished, 100, 8, 380, AddedDaysAgo: 18, GigaBytesX10: 30),
        new(146, "ps3", "Vanguard Squad", "Four-player cooperative shooting through ruined cities, with classes that need each other.", Minutes: 25, AddedDaysAgo: 15, GigaBytesX10: 110),
        // Microsoft
        new(150, "xbox360", "Gridline Racing 3", "Circuit racing with a career spanning decades, and a replay system you will lose an evening in.", RomStatus.Finished, 100, 8, 970, AddedDaysAgo: 75, GigaBytesX10: 70),
        new(151, "xbox360", "Rift Raiders", "Plunder alien ruins with friends in this four-player adventure about stealing very large artefacts.", Minutes: 140, AddedDaysAgo: 75, GigaBytesX10: 60),
        new(152, "xbox360", "Kingdom Siege", "A castle-defence game with the right amount of chaos.", Minutes: 55, AddedDaysAgo: 75, GigaBytesX10: 40),
    ];

    private static readonly string[] Collections = ["Weekend co-op", "Racing", "Cosy games", "Soundtracks worth hearing"];

    /// <summary>
    /// Makes a data folder for "Alex" (with two more people on the same computer), and opens the app's services on it. With
    /// <paramref name="realDataDir"/> (the data folder of a real install) the library is a copy of that install's, with the real
    /// platforms, games, descriptions and covers; the people, the server address and the settings are still the invented ones.
    /// </summary>
    public static AppServices Build(string root, string? realDataDir = null)
    {
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "settings.json");
        AppSettings settings = new()
        {
            ServerUrl = "https://romm.example.org", Username = "alex", ServerUser = "alex",
            AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false,
        };
        settings.SetSecret("demo-password");
        new SettingsStore(file).Save(settings);

        AppServices svc = AppServices.CreateAt(root, file, null);
        AccountEntry original = svc.Accounts.Original!;
        original.DisplayName = "Alex";
        List<(AccountEntry Handle, string Name, float Hue)> people = new() { new(original, "Alex", 210) };
        foreach ((string? name, float hue) in new[] { ("Sam", 20f), ("Jordan", 140f) })
            people.Add((svc.AddAccount("https://romm.example.org", name.ToLowerInvariant(), "pw", isToken: false), name, hue));
        foreach ((AccountEntry? entry, string? name, float hue) in people)
        {
            entry.DisplayName = name;
            if (realDataDir is not null) continue;   // with a real library the people have no picture at all: the app shows its own initial-letter circle
            string file2 = svc.Accounts.PathsFor(entry).AvatarFile;
            Directory.CreateDirectory(Path.GetDirectoryName(file2)!);
            File.WriteAllBytes(file2, Avatar(hue));
            entry.HasAvatar = true;
        }
        svc.Accounts.Save();
        svc = AppServices.CreateAt(root, file, original.Id);   // Alex again (adding people made someone else the active one)
        // Adding people wrote the shared settings with their defaults, which turn the update check back on: a newer release than the
        // version the tests report would then cover a picture with its question (as happened with 1.0.1-rc.4).
        svc.Settings.CheckForUpdates = false;
        svc.Settings.AutoSyncOnStart = false;

        if (realDataDir is null) WriteLibrary(svc);
        else WriteRealLibrary(svc, realDataDir);
        return svc;
    }

    /// <summary>
    /// Copies a real install's cached library into the demo: its platforms, games (names, descriptions, progress), collections, the
    /// covers it has downloaded, which games are downloaded, and what was played lately. Nothing that names the server or the person
    /// comes with it: the server address is replaced, and the settings, accounts and pictures of people are the demo's own.
    /// </summary>
    private static void WriteRealLibrary(AppServices svc, string realDir)
    {
        LibrarySnapshot snapshot = CoreJson.Deserialize<LibrarySnapshot>(File.ReadAllText(Path.Combine(realDir, "library.json")))
            ?? throw new InvalidOperationException("The real library could not be read.");
        snapshot.ServerUrl = svc.Settings.ServerUrl;
        snapshot.SyncedAt = DateTimeOffset.UtcNow.AddMinutes(-12);
        // A game with no cover picture (a test file, something since removed from the server) would show as a grey letter tile on a picture
        // of the app, so only games with artwork are kept.
        string coverDir = Path.Combine(realDir, "covers");
        HashSet<int> withCover = Directory.Exists(coverDir)
            ? Directory.GetFiles(coverDir).Select(f => Path.GetFileNameWithoutExtension(f)).Where(n => int.TryParse(n, out _)).Select(int.Parse).ToHashSet()
            : [];
        snapshot.Roms.RemoveAll(r => !withCover.Contains(r.Id));
        Directory.CreateDirectory(Path.GetDirectoryName(svc.Paths.LibraryFile)!);
        File.WriteAllText(svc.Paths.LibraryFile, CoreJson.Serialize(snapshot));

        Directory.CreateDirectory(svc.Paths.Covers);
        string covers = Path.Combine(realDir, "covers");
        // Only cover pictures (<game id>.<ext> and platform-<slug>.<ext>) are taken: nothing else in a real install's folders, such as a
        // profile picture, is ever loaded; the demo people keep their own.
        if (Directory.Exists(covers))
            foreach (string? file in Directory.GetFiles(covers).Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^(\d+|platform-[a-z0-9\-]+)\.[A-Za-z0-9]+$")))
                File.Copy(file, Path.Combine(svc.Paths.Covers, Path.GetFileName(file)), overwrite: true);

        svc.Library.LoadCached();
        // Downloaded games show as downloaded (the files are not copied, only the marker that says they are there).
        foreach (RommRom rom in svc.Library.Current!.Roms)
        {
            string real = Path.Combine(realDir, "cache", "roms", Path.GetRelativePath(svc.Paths.Roms, svc.Cache.RomDirectory(rom)));
            if (!File.Exists(Path.Combine(real, ".complete"))) continue;
            string dir = svc.Cache.RomDirectory(rom);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, ".complete"), "demo");
            File.WriteAllText(Path.Combine(dir, ".launch"), rom.FsName);
        }

        string history = Path.Combine(realDir, "history.json");
        if (File.Exists(history)) File.Copy(history, svc.Paths.HistoryFile, overwrite: true);
    }

    private static void WriteLibrary(AppServices svc)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        LibrarySnapshot snapshot = new()
        {
            SyncedAt = now.AddMinutes(-12),
            ServerUrl = svc.Settings.ServerUrl,
            Platforms = Platforms.Select(p => new RommPlatform
            {
                Id = p.Id, Slug = p.Slug, FsSlug = p.Slug, Name = p.Name, DisplayName = p.Name, FamilyName = p.Family, Generation = p.Generation,
                RomCount = Games.Count(g => g.Platform == p.Slug),
            }).ToList(),
        };

        foreach (Game g in Games)
        {
            Platform platform = Platforms.Single(p => p.Slug == g.Platform);
            snapshot.Roms.Add(new RommRom
            {
                Id = g.Id, PlatformId = platform.Id, PlatformSlug = platform.Slug, Name = g.Title, FsName = g.Title + ".zip", FsNameNoExt = g.Title,
                FsSizeBytes = g.GigaBytesX10 * 107_374_182L, Summary = g.Blurb, PathCoverSmall = $"/assets/demo/{g.Id}.png", UrlCover = $"/assets/demo/{g.Id}.png",
                HasSimpleSingleFile = true, HasSoundtrack = g.Soundtrack, CreatedAt = now.AddDays(-g.AddedDaysAgo), Regions = ["World"],
                RomUser = g.Status is null && g.Minutes == 0 ? null : new RommRomUser
                {
                    Id = g.Id, Status = g.Status, Completion = g.Completion, Rating = g.Rating, LastPlayed = g.Minutes > 0 ? now.AddDays(-(g.Id % 9)) : null,
                },
            });
            if (g.Minutes > 0)
                snapshot.Playtime[g.Id] = new PlayTimeStat { TotalMs = g.Minutes * 60_000L, Sessions = 1 + g.Minutes / 60, LastEnd = now.UtcDateTime.AddDays(-(g.Id % 9)) };
        }

        snapshot.Stats = new RommStats { Platforms = Platforms.Length, Roms = Games.Length + 1180, Saves = 48, States = 21, TotalFilesizeBytes = 612_000_000_000 };
        snapshot.Collections =
        [
            Collection("Weekend co-op", 122, 113, 151, 146, 105),
            Collection("Racing", 105, 107, 130, 132, 135, 140, 144, 150),
            Collection("Cosy games", 112, 108, 110, 133, 145),
            Collection("Soundtracks worth hearing", 103, 120, 135, 140),
        ];
        snapshot.Recommendations = new[] { 142, 143, 146, 123, 111, 134 }.Select((id, i) => new RommRecommendation
        {
            Rom = new RommRecommendation.Ref { Id = id }, Score = 1 - i * 0.1, SeedRomName = i % 2 == 0 ? "Neon Drift Fury" : "Starlight Harbor",
        }).ToList();

        Directory.CreateDirectory(Path.GetDirectoryName(svc.Paths.LibraryFile)!);
        File.WriteAllText(svc.Paths.LibraryFile, CoreJson.Serialize(snapshot));

        Directory.CreateDirectory(svc.Paths.Covers);
        foreach (Game g in Games)
            File.WriteAllBytes(Path.Combine(svc.Paths.Covers, $"{g.Id}.png"), Cover(g.Title, Platforms.Single(p => p.Slug == g.Platform).Tag, g.Id));
        foreach (Platform p in Platforms)
            File.WriteAllBytes(Path.Combine(svc.Paths.Covers, $"platform-{p.Slug}.ico"), PlatformIcon(p));

        svc.Library.LoadCached();
        foreach (RommRom? rom in svc.Library.Current!.Roms.Where(r => Games.Single(g => g.Id == r.Id).Downloaded))
        {
            string dir = svc.Cache.RomDirectory(rom);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, ".complete"), "demo");
            File.WriteAllText(Path.Combine(dir, ".launch"), rom.FsName);
        }

        // "Continue playing": the most recent first.
        int[] recent = new[] { 140, 103, 132, 112, 120, 135, 106, 110 };
        for (int i = recent.Length - 1; i >= 0; i--) svc.History.Record(recent[i], now.AddHours(-(i * 7 + 2)));
    }

    private static int _collectionId;

    private static RommCollection Collection(string name, params int[] ids) => new()
    {
        RawId = System.Text.Json.JsonDocument.Parse((++_collectionId).ToString()).RootElement.Clone(),
        Name = name, RomIds = ids.ToList(), RomCount = ids.Length, Kind = CollectionKind.Mine,
        PathCoversSmall = ids.Take(4).Select(i => $"/assets/demo/{i}.png").ToList(),
    };

    // ---------------------------------------------------------------- pictures

    private static byte[] Encode(SKBitmap bitmap)
    {
        using (SKImage image = SKImage.FromBitmap(bitmap))
        {
            using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
            {
                return data.ToArray();
            }
        }
    }

    private static SKColor Hsv(float h, float s, float v) => SKColor.FromHsv(((h % 360) + 360) % 360, s, v);

    private static SKTypeface Face() => SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default;

    /// <summary>A poster for a made-up game: a gradient, a few shapes chosen by the game's number, and its name.</summary>
    private static byte[] Cover(string title, string tag, int seed)
    {
        const int W = 300, H = 420;
        using (SKBitmap bitmap = new(W, H))
        {
            using (SKCanvas canvas = new(bitmap))
            {
                int hue = (seed * 53) % 360;

                using (SKPaint paint = new()
                { IsAntialias = true })
                {
                    paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(W, H), [Hsv(hue, 72, 92), Hsv(hue + 45, 85, 42)], SKShaderTileMode.Clamp);
                    canvas.DrawRect(0, 0, W, H, paint);
                    paint.Shader = null;

                    switch (seed % 4)
                    {
                        case 0:   // a sun over waves
                            paint.Color = new SKColor(255, 255, 255, 70);
                            canvas.DrawCircle(W / 2f, 150, 80, paint);
                            paint.Color = new SKColor(0, 0, 0, 55);
                            for (int i = 0; i < 5; i++) canvas.DrawOval(W / 2f, 250 + i * 28, 190 - i * 14, 22, paint);
                            break;
                        case 1:   // diagonal stripes
                            paint.Color = new SKColor(255, 255, 255, 45);
                            for (int i = -2; i < 9; i++)
                            {
                                using (SKPath path = new())
                                {
                                    path.MoveTo(i * 60, 0); path.LineTo(i * 60 + 30, 0); path.LineTo(i * 60 + 30 + 260, 260); path.LineTo(i * 60 + 260, 260); path.Close();
                                    canvas.DrawPath(path, paint);
                                }
                            }
                            paint.Color = new SKColor(255, 255, 255, 90);
                            canvas.DrawCircle(210, 120, 38, paint);
                            break;
                        case 2:   // rings
                            for (int i = 0; i < 6; i++)
                            {
                                paint.Color = new SKColor(255, 255, 255, (byte)(28 + i * 8));
                                canvas.DrawCircle(80, 120, 140 - i * 22, paint);
                            }
                            break;
                        default:  // mountains
                            paint.Color = new SKColor(0, 0, 0, 60);
                            foreach ((float x, float s) in new[] { (60f, 150f), (160f, 200f), (250f, 130f) })
                            {
                                using (SKPath path = new())
                                {
                                    path.MoveTo(x - s, 330); path.LineTo(x, 330 - s); path.LineTo(x + s, 330); path.Close();
                                    canvas.DrawPath(path, paint);
                                }
                            }
                            paint.Color = new SKColor(255, 255, 255, 110);
                            canvas.DrawCircle(215, 90, 30, paint);
                            break;
                    }

                    // The name on a dark band, over one or two lines.
                    paint.Color = new SKColor(0, 0, 0, 150);
                    canvas.DrawRect(0, 300, W, 120, paint);
                    paint.Color = SKColors.White;
                    using (SKFont font = new(Face(), title.Length > 15 ? 30 : 36))
                    {
                        string[] words = title.Split(' ');
                        string[] lines = words.Length < 2 || title.Length <= 14 ? [title] : new[] { string.Join(' ', words.Take((words.Length + 1) / 2)), string.Join(' ', words.Skip((words.Length + 1) / 2)) };
                        float y = lines.Length == 1 ? 372f : 346f;
                        foreach (string? line in lines) { canvas.DrawText(line, W / 2f, y, SKTextAlign.Center, font, paint); y += 40; }

                        // The platform, top left.
                        paint.Color = new SKColor(0, 0, 0, 140);
                        canvas.DrawRoundRect(14, 14, 62, 28, 8, 8, paint);
                        paint.Color = SKColors.White;
                        using (SKFont small = new(Face(), 17))
                        {
                            canvas.DrawText(tag, 45, 34, SKTextAlign.Center, small, paint);
                        }
                    }
                }
                return Encode(bitmap);
            }
        }
    }

    private static byte[] PlatformIcon(Platform p)
    {
        using (SKBitmap bitmap = new(128, 128))
        {
            using (SKCanvas canvas = new(bitmap))
            {
                SKColor color = SKColor.Parse(PlatformStyle.AccentHex(p.Slug, p.Family));
                using (SKPaint paint = new() { IsAntialias = true })
                {
                    paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(128, 128), [color, color.WithAlpha(255).Darker()], SKShaderTileMode.Clamp);
                    canvas.DrawRoundRect(4, 4, 120, 120, 26, 26, paint);
                    paint.Shader = null;
                    paint.Color = SKColors.White;
                    using (SKFont font = new(Face(), p.Tag.Length > 3 ? 38 : 46))
                    {
                        canvas.DrawText(p.Tag, 64, 64 + font.Size * 0.35f, SKTextAlign.Center, font, paint);
                        return Encode(bitmap);
                    }
                }
            }
        }
    }

    /// <summary>An abstract profile picture: a coloured background with a head and shoulders.</summary>
    private static byte[] Avatar(float hue)
    {
        using (SKBitmap bitmap = new(256, 256))
        {
            using (SKCanvas canvas = new(bitmap))
            {
                using (SKPaint paint = new() { IsAntialias = true })
                {
                    paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(256, 256), [Hsv(hue, 60, 95), Hsv(hue + 30, 80, 55)], SKShaderTileMode.Clamp);
                    canvas.DrawRect(0, 0, 256, 256, paint);
                    paint.Shader = null;
                    paint.Color = new SKColor(255, 255, 255, 215);
                    canvas.DrawCircle(128, 100, 44, paint);
                    canvas.DrawOval(128, 250, 96, 72, paint);
                    return Encode(bitmap);
                }
            }
        }
    }

    private static SKColor Darker(this SKColor c) => new((byte)(c.Red * 0.6), (byte)(c.Green * 0.6), (byte)(c.Blue * 0.6), c.Alpha);
}
