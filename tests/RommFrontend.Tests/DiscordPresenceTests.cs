using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using RommFrontend.Core.Discord;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for Discord presence.</summary>
public sealed class DiscordPresenceTests
{
    /// <summary>Plays the part of the Discord app: answers the handshake with READY and every status with an acknowledgement.</summary>
    private sealed class FakeDiscord : IDiscordConnection
    {
        public readonly List<(int Opcode, string Json)> Written = new();
        private readonly Channel<(int, string)> _replies = Channel.CreateUnbounded<(int, string)>();
        public bool Broken;
        public bool Disposed;

        public Task WriteAsync(int opcode, string json, CancellationToken ct)
        {
            if (Broken) throw new IOException("The pipe is broken.");
            Written.Add((opcode, json));
            _replies.Writer.TryWrite(opcode == DiscordFrames.Handshake ? (1, "{\"cmd\":\"DISPATCH\",\"evt\":\"READY\"}") : (1, "{\"cmd\":\"SET_ACTIVITY\"}"));
            return Task.CompletedTask;
        }

        public async Task<(int Opcode, string Json)> ReadAsync(CancellationToken ct) => await _replies.Reader.ReadAsync(ct);

        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private static readonly PresenceInfo Playing = new("Battle Squadron", "Sega Mega Drive/Genesis", "RetroArch · Genesis Plus GX", new DateTimeOffset(2026, 11, 13, 17, 0, 0, TimeSpan.Zero));

    private static AppSettings On() => new() { DiscordPresence = true, DiscordApplicationId = "123456789012345678" };

    private static JsonElement Activity(string json) => JsonDocument.Parse(json).RootElement.GetProperty("args").GetProperty("activity");

    [Fact]
    public async Task Nothing_is_sent_unless_the_player_turned_it_on()
    {
        int calls = 0;
        AppSettings settings = new() { DiscordApplicationId = "123" };   // off by default
        using (DiscordPresence presence = new(() => settings, _ => { calls++; return Task.FromResult<IDiscordConnection?>(new FakeDiscord()); }))
        {

            presence.Playing(Playing);
            await presence.Pending;

            Assert.False(new AppSettings().DiscordPresence);
            Assert.Equal(0, calls);
        }
    }

    [Fact]
    public async Task Nothing_is_sent_without_a_discord_application_id()
    {
        int calls = 0;
        AppSettings settings = new() { DiscordPresence = true };
        using (DiscordPresence presence = new(() => settings, _ => { calls++; return Task.FromResult<IDiscordConnection?>(new FakeDiscord()); }, defaultApplicationId: ""))
        {

            presence.Playing(Playing);
            await presence.Pending;

            Assert.False(presence.IsAvailable);
            Assert.Equal(0, calls);
        }
    }

    [Fact]
    public async Task A_game_is_shown_with_its_platform_emulator_and_start_time()
    {
        FakeDiscord discord = new();
        using (DiscordPresence presence = new(On, _ => Task.FromResult<IDiscordConnection?>(discord)))
        {

            presence.Playing(Playing);
            await presence.Pending;

            Assert.Equal(2, discord.Written.Count);
            Assert.Equal(DiscordFrames.Handshake, discord.Written[0].Opcode);
            Assert.Equal("123456789012345678", JsonDocument.Parse(discord.Written[0].Json).RootElement.GetProperty("client_id").GetString());

            Assert.Equal(DiscordFrames.Frame, discord.Written[1].Opcode);
            JsonElement activity = Activity(discord.Written[1].Json);
            Assert.Equal("Battle Squadron", activity.GetProperty("details").GetString());
            Assert.Equal("Sega Mega Drive/Genesis on RetroArch · Genesis Plus GX", activity.GetProperty("state").GetString());
            Assert.Equal(Playing.StartedAt.ToUnixTimeSeconds(), activity.GetProperty("timestamps").GetProperty("start").GetInt64());
            Assert.Equal("SET_ACTIVITY", JsonDocument.Parse(discord.Written[1].Json).RootElement.GetProperty("cmd").GetString());
        }
    }

    [Fact]
    public async Task The_status_is_removed_when_the_game_closes()
    {
        FakeDiscord discord = new();
        using (DiscordPresence presence = new(On, _ => Task.FromResult<IDiscordConnection?>(discord)))
        {
            presence.Playing(Playing);
            await presence.Pending;

            presence.Clear();
            await presence.Pending;

            Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(discord.Written[^1].Json).RootElement.GetProperty("args").GetProperty("activity").ValueKind);
            Assert.True(discord.Disposed);   // and the connection is let go until the next game
        }
    }

    [Fact]
    public async Task The_status_can_be_removed_after_a_short_wait_so_discords_own_detection_can_catch_up()
    {
        FakeDiscord discord = new();
        using (DiscordPresence presence = new(On, _ => Task.FromResult<IDiscordConnection?>(discord)))
        {
            presence.Playing(Playing);
            await presence.Pending;
            int shown = discord.Written.Count;

            presence.ClearAfter(TimeSpan.FromMilliseconds(300));
            await Task.Delay(100);
            Assert.Equal(shown, discord.Written.Count);   // still showing the game
            Assert.Equal("Battle Squadron", Activity(discord.Written[^1].Json).GetProperty("details").GetString());

            await presence.Pending;                       // after the wait
            Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(discord.Written[^1].Json).RootElement.GetProperty("args").GetProperty("activity").ValueKind);
        }
    }

    [Fact]
    public async Task A_new_game_cancels_the_pending_removal_of_the_last_one()
    {
        FakeDiscord discord = new();
        using (DiscordPresence presence = new(On, _ => Task.FromResult<IDiscordConnection?>(discord)))
        {
            presence.Playing(Playing);
            await presence.Pending;
            presence.ClearAfter(TimeSpan.FromMilliseconds(300));
            Task removal = presence.Pending;

            presence.Playing(Playing with { Game = "Second Game" });   // started before the wait is over
            await presence.Pending;
            await removal;
            await Task.Delay(100);

            Assert.Equal("Second Game", Activity(discord.Written[^1].Json).GetProperty("details").GetString());
        }
    }

    [Fact]
    public async Task Turning_it_off_while_playing_removes_the_status()
    {
        FakeDiscord discord = new();
        AppSettings settings = On();
        using (DiscordPresence presence = new(() => settings, _ => Task.FromResult<IDiscordConnection?>(discord)))
        {
            presence.Playing(Playing);
            await presence.Pending;

            settings.DiscordPresence = false;
            presence.SettingChanged();
            await presence.Pending;

            Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(discord.Written[^1].Json).RootElement.GetProperty("args").GetProperty("activity").ValueKind);
        }
    }

    [Fact]
    public async Task Turning_it_on_while_playing_shows_the_game_already_running()
    {
        FakeDiscord discord = new();
        AppSettings settings = On();
        settings.DiscordPresence = false;
        using (DiscordPresence presence = new(() => settings, _ => Task.FromResult<IDiscordConnection?>(discord)))
        {
            presence.Playing(Playing);
            await presence.Pending;
            Assert.Empty(discord.Written);

            settings.DiscordPresence = true;
            presence.SettingChanged();
            await presence.Pending;

            Assert.Equal("Battle Squadron", Activity(discord.Written[^1].Json).GetProperty("details").GetString());
        }
    }

    [Fact]
    public async Task Discord_not_running_is_not_an_error()
    {
        using (DiscordPresence presence = new(On, _ => Task.FromResult<IDiscordConnection?>(null)))
        {

            presence.Playing(Playing);
            await presence.Pending;
            presence.Clear();
            await presence.Pending;   // nothing thrown
        }
    }

    [Fact]
    public async Task A_connection_that_went_away_is_opened_again()
    {
        FakeDiscord first = new();
        FakeDiscord second = new();
        Queue<FakeDiscord> connections = new([first, second]);
        using (DiscordPresence presence = new(On, _ => Task.FromResult<IDiscordConnection?>(connections.Dequeue())))
        {
            presence.Playing(Playing);
            await presence.Pending;

            first.Broken = true;   // Discord was restarted
            presence.Playing(Playing with { Game = "Another Game" });
            await presence.Pending;

            Assert.Equal("Another Game", Activity(second.Written[^1].Json).GetProperty("details").GetString());
        }
    }

    [Fact]
    public async Task A_wrong_application_id_is_refused_quietly()
    {
        int calls = 0;
        RefusingDiscord refusing = new();
        using (DiscordPresence presence = new(On, _ => { calls++; return Task.FromResult<IDiscordConnection?>(refusing); }))
        {

            presence.Playing(Playing);
            await presence.Pending;

            Assert.True(refusing.Disposed);
            Assert.Empty(refusing.Activities);
        }
    }

    /// <summary>A Discord connection that refuses to connect, keeping what it was asked to show.</summary>
    private sealed class RefusingDiscord : IDiscordConnection
    {
        public readonly List<string> Activities = new();
        public bool Disposed;
        public Task WriteAsync(int opcode, string json, CancellationToken ct) { if (opcode == DiscordFrames.Frame) Activities.Add(json); return Task.CompletedTask; }
        public Task<(int Opcode, string Json)> ReadAsync(CancellationToken ct) => Task.FromResult((DiscordFrames.Close, "{\"code\":4000,\"message\":\"Invalid Client ID\"}"));
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    [Fact]
    public async Task Frames_have_the_length_prefix_discord_expects()
    {
        byte[] bytes = DiscordFrames.Encode(DiscordFrames.Frame, "{\"a\":1}");
        Assert.Equal(1, BitConverter.ToInt32(bytes, 0));
        Assert.Equal(7, BitConverter.ToInt32(bytes, 4));
        Assert.Equal("{\"a\":1}", Encoding.UTF8.GetString(bytes, 8, 7));

        (int opcode, string? json) = await DiscordFrames.ReadAsync(new MemoryStream(bytes), default);
        Assert.Equal(DiscordFrames.Frame, opcode);
        Assert.Equal("{\"a\":1}", json);
    }

    [Fact]
    public void Long_or_tiny_lines_are_made_acceptable_to_discord()
    {
        Assert.Equal(128, DiscordFrames.Clip(new string('x', 300)).Length);
        Assert.Equal("A.", DiscordFrames.Clip("A"));
    }

    [Fact]
    public void This_app_has_its_own_discord_application_built_in()
    {
        Assert.Equal("1570871176295878787", DiscordPresence.DefaultApplicationId);
        Assert.True(new DiscordPresence(() => new AppSettings()).IsAvailable);
        Assert.Equal("42", new DiscordPresence(() => new AppSettings { DiscordApplicationId = " 42 " }).ApplicationId);   // the settings can override it
    }

    [Fact]
    public void The_setting_is_per_account_and_off_by_default()
    {
        Assert.False(new AppSettings().DiscordPresence);
        Assert.Equal("", new AppSettings().DiscordApplicationId);
    }
}
