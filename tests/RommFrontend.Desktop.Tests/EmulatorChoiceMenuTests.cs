using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for emulator choice menu.</summary>
public sealed class EmulatorChoiceMenuTests
{
    private static MainWindow Open()
    {
        MainWindow window = new(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static Core.Storage.AppSettings Settings => Fixture.Services.Settings;

    private static RommRom Altered => Fixture.Services.Library.Current!.Roms.Single(r => r.Id == 101);

    private static void Clean()
    {
        Settings.EmulatorOverrides.Clear();
        Settings.EmulatorByGame.Clear();
    }

    private static EmulatorChoiceMenu Menu(MainWindow w, bool progress) => new(Fixture.Services, w, _ => Task.FromResult(progress));

    private static IReadOnlyList<EmulatorChoiceInfo> Genesis => EmulatorCatalog.ChoicesFor("genesis", EmulatorHost.Windows);

    // ------------------------------------------------------------------ the wording

    [Fact]
    public void The_rows_say_where_the_emulator_came_from_and_the_list_ticks_what_is_chosen()
    {
        EmulatorChoiceInfo plus = Genesis[0];
        EmulatorChoiceInfo pico = Genesis[1];
        Assert.Equal("RetroArch · Genesis Plus GX", EmulatorChoiceMenu.Value(plus, false, false, forGame: true));
        Assert.Equal("RetroArch · PicoDrive · this game", EmulatorChoiceMenu.Value(pico, true, true, forGame: true));
        Assert.Equal("RetroArch · PicoDrive · from the platform", EmulatorChoiceMenu.Value(pico, false, true, forGame: true));
        Assert.Equal("RetroArch · PicoDrive", EmulatorChoiceMenu.Value(pico, false, true, forGame: false));

        IReadOnlyList<MenuEntry> forGame = EmulatorChoiceMenu.Entries(Genesis, pico, null, forGame: true);
        Assert.Equal("Same as the platform (RetroArch · PicoDrive)", forGame[0].Label);
        Assert.Equal("check", forGame[0].Icon);                                        // not chosen for the game: it follows
        Assert.Equal(1 + Genesis.Count, forGame.Count);

        IReadOnlyList<MenuEntry> own = EmulatorChoiceMenu.Entries(Genesis, plus, pico.Choice, forGame: true);
        Assert.Equal("play", own[0].Icon);
        Assert.Equal("check", own[2].Icon);                                            // PicoDrive is ticked

        IReadOnlyList<MenuEntry> platform = EmulatorChoiceMenu.Entries(Genesis, plus, null, forGame: false);
        Assert.Equal("Default (RetroArch · Genesis Plus GX)", platform[0].Label);
        Assert.Equal("RetroArch · Genesis Plus GX · default", platform[1].Label);
    }

    [Fact]
    public void The_warnings_say_what_will_be_lost_and_that_nothing_is_deleted()
    {
        string game = EmulatorChoiceMenu.GameWarning("Sonic 2", "RetroArch · Genesis Plus GX", "RetroArch · PicoDrive");
        Assert.Contains("Sonic 2 has saved progress with RetroArch · Genesis Plus GX", game);
        Assert.Contains("RetroArch · PicoDrive will start without them", game);
        Assert.Contains("Nothing is deleted", game);

        Assert.Contains("1 game here has been played with", EmulatorChoiceMenu.PlatformWarning(1, "A", "B"));
        Assert.Contains("3 games here have been played with", EmulatorChoiceMenu.PlatformWarning(3, "A", "B"));
        Assert.Contains("Games with an emulator of their own are not affected", EmulatorChoiceMenu.PlatformWarning(3, "A", "B"));
    }

    // ------------------------------------------------------------------ a game

    [Fact]
    public void A_game_can_choose_a_core_that_can_play_its_system_and_the_list_offers_only_those() => Headless.Run(() =>
    {
        try
        {
            Clean();
            MainWindow w = Open();
            Press(w, InputAction.Right, InputAction.Right);                                     // Sega Genesis: the page behind says RetroArch, not Dolphin
            Task<bool> task = Menu(w, progress: false).ChooseForGameAsync(Altered);
            Settle();
            List<string> list = Texts(w);
            Assert.Contains("Emulator", list);
            Assert.Contains("Same as the platform (RetroArch · Genesis Plus GX)", list);
            Assert.Contains("RetroArch · PicoDrive", list);
            Assert.Contains("RetroArch · BlastEm", list);
            Assert.DoesNotContain(list, t => t.Contains("Dolphin") || t.Contains("Mesen"));     // not valid for the Mega Drive

            Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);                    // PicoDrive
            Assert.True(task.IsCompleted);
            Assert.True(task.Result);
            Assert.Equal("retroarch/picodrive_libretro", Settings.EmulatorForGame(101));
            Assert.Null(Settings.EmulatorForPlatform("genesis"));                                // the platform is untouched
            Assert.Equal("picodrive_libretro", Fixture.Services.Emulators.GetRequirement("genesis", 101)!.Core);
            Assert.Equal("genesis_plus_gx_libretro", Fixture.Services.Emulators.GetRequirement("genesis", 102)!.Core);
        }
        finally { Clean(); }
    });

    [Fact]
    public void Changing_a_game_that_has_progress_asks_first_and_cancel_changes_nothing() => Headless.Run(() =>
    {
        try
        {
            Clean();
            MainWindow w = Open();
            Task<bool> task = Menu(w, progress: true).ChooseForGameAsync(Altered);
            Settle();
            Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);                    // PicoDrive

            List<string> warning = Texts(w);
            Assert.Contains("Change emulator?", warning);
            Assert.Contains(warning, t => t.Contains("Altered Beast has saved progress with RetroArch · Genesis Plus GX"));
            Assert.Contains(warning, t => t.Contains("Nothing is deleted"));
            Assert.Contains("Switch", warning);
            Assert.Contains("Cancel", warning);
            Assert.False(task.IsCompleted);

            Press(w, InputAction.Accept);                                                         // the dialog starts on Cancel
            Assert.True(task.IsCompleted);
            Assert.False(task.Result);
            Assert.Null(Settings.EmulatorForGame(101));
        }
        finally { Clean(); }
    });

    [Fact]
    public void Switching_after_the_warning_changes_the_emulator() => Headless.Run(() =>
    {
        try
        {
            Clean();
            MainWindow w = Open();
            Task<bool> task = Menu(w, progress: true).ChooseForGameAsync(Altered);
            Settle();
            Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);
            Press(w, InputAction.Left, InputAction.Accept);                                       // Switch
            Assert.True(task.Result);
            Assert.Equal("retroarch/picodrive_libretro", Settings.EmulatorForGame(101));
        }
        finally { Clean(); }
    });

    [Fact]
    public void No_warning_when_the_emulator_would_not_actually_change_or_when_there_is_no_progress() => Headless.Run(() =>
    {
        try
        {
            Clean();
            MainWindow w = Open();
            // choosing the core the game already uses (explicitly) changes nothing, so there is nothing to lose
            Task<bool> same = Menu(w, progress: true).ChooseForGameAsync(Altered);
            Settle();
            Press(w, InputAction.Down, InputAction.Accept);                                       // Genesis Plus GX, which it follows anyway
            Assert.True(same.IsCompleted);
            Assert.DoesNotContain("Change emulator?", Texts(w));
            Assert.Equal("retroarch/genesis_plus_gx_libretro", Settings.EmulatorForGame(101));

            // and going back to "same as the platform" never warns either
            Task<bool> back = Menu(w, progress: true).ChooseForGameAsync(Altered);
            Settle();
            Press(w, InputAction.Accept);                                                          // Same as the platform (first row)
            Assert.True(back.IsCompleted);
            Assert.Null(Settings.EmulatorForGame(101));
        }
        finally { Clean(); }
    });

    [Fact]
    public void A_game_that_follows_its_platform_changes_with_it_and_one_with_its_own_choice_does_not() => Headless.Run(() =>
    {
        try
        {
            Clean();
            Settings.SetEmulatorForPlatform("genesis", "retroarch/picodrive_libretro");
            Settings.SetEmulatorForGame(102, "retroarch/blastem_libretro");
            Assert.Equal("picodrive_libretro", Fixture.Services.Emulators.GetRequirement("genesis", 101)!.Core);
            Assert.Equal("blastem_libretro", Fixture.Services.Emulators.GetRequirement("genesis", 102)!.Core);

            Settings.SetEmulatorForPlatform("genesis", "retroarch/blastem_libretro");
            Assert.Equal("blastem_libretro", Fixture.Services.Emulators.GetRequirement("genesis", 101)!.Core);
        }
        finally { Clean(); }
    });

    // ------------------------------------------------------------------ a platform

    [Fact]
    public void A_platform_warns_when_games_on_it_have_been_played_and_leaves_games_with_their_own_choice_alone() => Headless.Run(() =>
    {
        try
        {
            Clean();
            MainWindow w = Open();
            EmulatorChoiceMenu menu = new(Fixture.Services, w);
            Assert.Equal(1, menu.PlayedGamesFollowing("genesis"));                                 // Desert Strike has been played
            Settings.SetEmulatorForGame(102, "retroarch/blastem_libretro");
            Assert.Equal(0, menu.PlayedGamesFollowing("genesis"));                                 // now it has an emulator of its own
            Settings.SetEmulatorForGame(102, null);

            Task<bool> task = menu.ChooseForPlatformAsync("genesis", "Sega Genesis");
            Settle();
            Assert.Contains("Default (RetroArch · Genesis Plus GX)", Texts(w));
            Press(w, InputAction.Down, InputAction.Down, InputAction.Down, InputAction.Accept);   // Default, Genesis Plus GX, PicoDrive, then BlastEm

            List<string> warning = Texts(w);
            Assert.Contains("Change emulator?", warning);
            Assert.Contains(warning, t => t.Contains("1 game here has been played with RetroArch · Genesis Plus GX"));
            Press(w, InputAction.Accept);                                                          // Cancel
            Assert.False(task.Result);
            Assert.Null(Settings.EmulatorForPlatform("genesis"));

            Task<bool> again = menu.ChooseForPlatformAsync("genesis", "Sega Genesis");
            Settle();
            Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);                      // PicoDrive
            Press(w, InputAction.Left, InputAction.Accept);                                        // Switch
            Assert.True(again.Result);
            Assert.Equal("retroarch/picodrive_libretro", Settings.EmulatorForPlatform("genesis"));
        }
        finally { Clean(); }
    });

    [Fact]
    public void A_platform_with_only_one_possible_emulator_offers_just_that_one() => Headless.Run(() =>
    {
        try
        {
            Clean();
            MainWindow w = Open();
            Task<bool> task = new EmulatorChoiceMenu(Fixture.Services, w).ChooseForPlatformAsync("wii", "Nintendo Wii");
            Settle();
            List<string> list = Texts(w);
            Assert.Contains("Default (Dolphin)", list);
            Assert.Contains("Dolphin · default", list);
            Assert.DoesNotContain(list, t => t.StartsWith("RetroArch"));
            Press(w, InputAction.Back);
            Assert.False(task.Result);
        }
        finally { Clean(); }
    });

    // ------------------------------------------------------------------ the rows in the options menus

    [Fact]
    public void The_platform_and_game_options_show_an_emulator_row_with_where_it_came_from() => Headless.Run(() =>
    {
        try
        {
            Clean();
            Settings.SetEmulatorForPlatform("genesis", "retroarch/picodrive_libretro");
            MainWindow w = Open();
            Press(w, InputAction.Right, InputAction.Right);                                        // Sega Genesis (after Nintendo's two)
            Press(w, InputAction.Options);
            List<string> platform = Texts(w);
            Assert.Contains("RetroArch · PicoDrive", platform);
            Assert.Contains(platform, t => t.StartsWith("In use · ", StringComparison.Ordinal));   // the one in use is marked
            Press(w, InputAction.Back);

            Press(w, InputAction.Accept);                                                          // its games: Altered Beast
            Press(w, InputAction.Options);
            Assert.Contains("RetroArch · PicoDrive · from the platform", Texts(w));
            Press(w, InputAction.Back);

            Settings.SetEmulatorForGame(101, "retroarch/blastem_libretro");
            Press(w, InputAction.Options);
            Assert.Contains("RetroArch · BlastEm · this game", Texts(w));
        }
        finally { Clean(); }
    });
}
