using RommFrontend.Core.Api;
using RommFrontend.Core.Audio;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

// The soundtrack card in the detail panel, and "the music follows the selected game".
/// <summary>The soundtrack part of the games list: the card in the detail panel, and music that follows the selected game.</summary>
public sealed partial class GamesView
{
    private CancellationTokenSource? _autoplayCts;
    private int _autoplayStoppedFor = -1;   // a game whose music the player stopped on purpose: don't restart it

    private void OnSoundtrackChanged() => UpdateSoundCard();

    /// <summary>
    /// Call whenever the selection changes (or a dialog closes). Moving to another game stops the old game's music
    /// at once; a game with a soundtrack starts playing once it has stayed selected for a moment.
    /// </summary>
    private void ApplyAutoplay()
    {
        _autoplayCts?.Cancel();
        SoundtrackPlayer player = _host.Soundtrack;
        GameItem? g = Selected;

        if (SoundtrackAutoplay.ShouldStop(player.IsActive, player.Rom?.Id, g?.Rom.Id)) player.Stop();
        if (g is null) return;
        if (_autoplayStoppedFor != -1 && _autoplayStoppedFor != g.Rom.Id) _autoplayStoppedFor = -1;   // moved on: forget it

        if (!SoundtrackAutoplay.ShouldStart(_svc.Settings.AutoplaySoundtrack, g.HasSoundtrack,
                stoppedByUser: _autoplayStoppedFor == g.Rom.Id, alreadyPlaying: player.IsFor(g.Rom))) return;

        CancellationTokenSource cts = _autoplayCts = new CancellationTokenSource();
        _ = StartAutoplayAfterSettlingAsync(g, cts.Token);
    }

    private async Task StartAutoplayAfterSettlingAsync(GameItem g, CancellationToken ct)
    {
        try { await Task.Delay(SoundtrackAutoplay.Settle, ct); }
        catch (OperationCanceledException) { return; }

        // Still the selected game, and nothing (menu, keyboard, message) is open on top of it?
        if (Selected != g || _host.HasDialogOpen || ct.IsCancellationRequested) return;
        if (!await EnsureFilesAsync(g.Rom, quiet: true) || Selected != g || ct.IsCancellationRequested) return;
        _host.Soundtrack.Play(g.Rom);
    }

    /// <summary>The card shows the soundtrack of the selected game and drives the app's player.</summary>
    private void UpdateSoundCard()
    {
        if (Selected is not { HasSoundtrack: true } g) { _soundCard.IsVisible = false; return; }

        RommRom rom = g.Rom;
        IReadOnlyList<RommRomFile> tracks = RomFiles.Soundtrack(rom);
        SoundtrackPlayer player = _host.Soundtrack;
        bool mine = player.IsFor(rom);
        _soundCard.IsVisible = true;
        _soundIcon.Content = Icons.Make(mine && player.State == SoundtrackState.Playing ? "volume" : "music", 26, Palette.Brush(_accent), 1.8);

        _soundTitle.Text = tracks.Count switch
        {
            0 => "Soundtrack",
            1 => Path.GetFileNameWithoutExtension(tracks[0].FileName),
            _ => $"Soundtrack · {tracks.Count} tracks",
        };

        long size = tracks.Sum(t => t.FileSizeBytes);
        bool saved = tracks.Count > 0 && tracks.All(t => _svc.Cache.IsAudioCached(rom, t));
        string baseInfo = string.Join("  ·  ", new[] { Format.Bytes(size), saved ? "Saved for offline" : "Streams from your server" }.Where(s => s.Length > 0));

        if (mine && player.State != SoundtrackState.Stopped)
        {
            _soundInfo.Text = player.Duration > TimeSpan.Zero
                ? $"{Clock(player.Position)} / {Clock(player.Duration)}  ·  {player.Source}"
                : $"{player.Source}…";
            _soundProgress.IsVisible = player.Duration > TimeSpan.Zero;
            _soundProgress.Value = player.Duration > TimeSpan.Zero ? Math.Clamp(player.Position.TotalSeconds / player.Duration.TotalSeconds, 0, 1) : 0;
            _soundProgress.Foreground = Palette.Brush(_accent);
        }
        else
        {
            _soundInfo.Text = mine && player.Error is { } err ? err : baseInfo;
            _soundProgress.IsVisible = false;
        }

        (string? label, string? icon) = !mine || player.State == SoundtrackState.Stopped ? ("Play", "▶")
            : player.State == SoundtrackState.Playing ? ("Pause", null)
            : player.State == SoundtrackState.Paused ? ("Resume", "▶")
            : ("Loading…", "♪");
        // The pause sign isn't in every system's fonts (it showed as an empty box on Linux), so it is drawn.
        _soundButton.Content = HintBar.Caption(label, Glyph.Soundtrack, _host.ActiveDevice, icon: icon, fontSize: 17,
            iconControl: icon is null ? Icons.Make("pause", 16, Palette.Fg, 2.6) : null);

        static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

    /// <summary>Start this game's soundtrack, or pause/resume it if it is already the one playing.</summary>
    private async Task ToggleSoundtrackAsync(GameItem g)
    {
        SoundtrackPlayer player = _host.Soundtrack;
        if (player.IsFor(g.Rom)) { player.TogglePause(); return; }
        if (!await EnsureFilesAsync(g.Rom)) return;
        player.Play(g.Rom);
    }

    /// <summary>Old snapshots may know a game has a soundtrack without listing the files; ask the server once.</summary>
    /// <param name="quiet">Autoplay must never pop up a message; a manual request explains what went wrong.</param>
    private async Task<bool> EnsureFilesAsync(RommRom rom, bool quiet = false)
    {
        if (RomFiles.Soundtrack(rom).Count > 0) return true;
        if (_svc.Client is null)
        {
            if (!quiet) await _host.ChoiceAsync("Soundtrack unavailable", "Connect to your server to play this soundtrack.", "OK");
            return false;
        }
        try { rom.Files = (await _svc.Client.GetRomAsync(rom.Id)).Files; }
        catch (RommApiException ex)
        {
            if (!quiet) await _host.ChoiceAsync("Soundtrack unavailable", ex.Message, "OK");
            return false;
        }
        return RomFiles.Soundtrack(rom).Count > 0;
    }
}
