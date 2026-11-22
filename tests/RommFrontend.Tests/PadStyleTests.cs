using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for pad style.</summary>
public sealed class PadStyleTests
{
    private static InputSource Style(int vendor, int product, string name) => PadStyles.Default.Find(vendor, product, name) ?? InputSource.Xbox;

    [Theory]
    [InlineData(0x054C, 0x09CC, "PS4 Controller", InputSource.PlayStation)]
    [InlineData(0x054C, 0x0000, "Something Unlisted", InputSource.PlayStation)]            // Sony's own vendor
    [InlineData(0x057E, 0x2009, "Pro Controller", InputSource.Nintendo)]
    [InlineData(0x045E, 0x02FF, "Xbox One Controller", InputSource.Xbox)]
    [InlineData(0x2DC8, 0x3106, "8BitDo Ultimate", InputSource.Nintendo)]
    [InlineData(0x2DC8, 0x2002, "8BitDo Ultimate Wired Controller for Xbox", InputSource.Xbox)]   // the name beats the vendor
    [InlineData(0x2DC8, 0x310B, "8BitDo Ultimate 2", InputSource.Xbox)]                      // Ultimate 2 Wireless, XInput mode
    [InlineData(0x2DC8, 0x6012, "8BitDo Ultimate 2", InputSource.Xbox)]                      // its DInput mode
    [InlineData(0x2DC8, 0x6013, "Controller", InputSource.Xbox)]                             // the dongle on its own
    [InlineData(0x1235, 0xAB21, "8BitDo SNES30", InputSource.Nintendo)]
    [InlineData(0x0F0D, 0x0087, "Hori Fighting Commander 4 PS3", InputSource.PlayStation)]
    [InlineData(0x0F0D, 0x0092, "Hori Pad 3 Turbo", InputSource.PlayStation)]
    [InlineData(0x0F0D, 0x0092, "Hori Real Arcade Pro 4", InputSource.PlayStation)]
    [InlineData(0x0F0D, 0x00AA, "Hori Real Arcade Pro N4", InputSource.Nintendo)]
    [InlineData(0x0F0D, 0x0063, "Horipad One", InputSource.Xbox)]
    [InlineData(0x1532, 0x1000, "Razer Raiju Mobile", InputSource.PlayStation)]
    [InlineData(0x1532, 0x0900, "Razer Serval", InputSource.Xbox)]
    [InlineData(0x3285, 0x0001, "Nacon Revolution 5 Pro", InputSource.PlayStation)]
    [InlineData(0x3285, 0x0002, "Nacon Revolution X Unlimited", InputSource.Xbox)]
    [InlineData(0x20D6, 0xA711, "Mayflash Magic NS", InputSource.Nintendo)]
    [InlineData(0x0079, 0x1844, "Mayflash Wii U Pro Adapter", InputSource.Nintendo)]
    [InlineData(0x0E6F, 0x0128, "Afterglow PS3 Controller", InputSource.PlayStation)]
    [InlineData(0x28DE, 0x11FF, "Valve Steam Deck", InputSource.Xbox)]
    [InlineData(0x0583, 0xA000, "Genesis Pad", InputSource.Xbox)]                          // "nes" inside a word is not a Nintendo pad
    [InlineData(0x1234, 0x5678, "Some Gamepad", InputSource.Xbox)]
    public void Pads_get_the_style_their_vendor_and_name_say(int vendor, int product, string name, InputSource expected) =>
        Assert.Equal(expected, Style(vendor, product, name));

    [Fact]
    public void An_exact_product_beats_the_name_and_the_vendor_and_rules_are_read_in_order()
    {
        PadStyles styles = PadStyles.Parse("""
            # a comment
            product playstation 2dc8:3106
            name xbox * xbox*
            name nintendo * switch
            vendor nintendo 2dc8
            """);
        Assert.Equal(InputSource.PlayStation, styles.Find(0x2DC8, 0x3106, "8BitDo Switch"));
        Assert.Equal(InputSource.Xbox, styles.Find(0x2DC8, 0x0001, "Xbox Switch Thing"));   // the earlier line wins
        Assert.Equal(InputSource.Nintendo, styles.Find(0x2DC8, 0x0001, "Plain"));
        Assert.Null(styles.Find(0x1111, 0x0001, "Plain"));
    }

    [Fact]
    public void Joy_Con_is_one_word_and_a_scoped_rule_only_applies_to_its_vendor()
    {
        PadStyles styles = PadStyles.Parse("name nintendo * joycon\nname playstation 0f0d 4");
        Assert.Equal(InputSource.Nintendo, styles.Find(1, 1, "Nintendo Switch Joy-Con (L)"));
        Assert.Equal(InputSource.PlayStation, styles.Find(0x0F0D, 1, "Hori Pad 4"));
        Assert.Null(styles.Find(0x1234, 1, "Some Pad 4"));
    }

    [Fact]
    public void Every_database_name_that_says_which_console_it_is_for_gets_that_console_style()
    {
        string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RommFrontend.Core", "Controllers", "Data", "gamecontrollerdb.txt"));
        List<string> wrong = new();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line.IndexOf(',') != 32) continue;
            string guid = line[..32].ToLowerInvariant();
            string name = line.Split(',')[1];
            int vendor = Convert.ToInt32(guid[10..12] + guid[8..10], 16);
            int product = Convert.ToInt32(guid[18..20] + guid[16..18], 16);
            HashSet<string> words = PadStyles.Words(name).ToHashSet();
            bool ps = words.Overlaps(["ps3", "ps4", "ps5", "playstation", "dualshock", "dualsense"]);
            bool nin = words.Overlaps(["switch", "joycon", "nintendo", "gamecube"]);
            bool xbox = words.Any(w => w.StartsWith("xbox")) || words.Contains("360");
            if ((ps ? 1 : 0) + (nin ? 1 : 0) + (xbox ? 1 : 0) != 1) continue;   // names that name two consoles prove nothing
            InputSource expected = ps ? InputSource.PlayStation : nin ? InputSource.Nintendo : InputSource.Xbox;
            if (Style(vendor, product, name) != expected) wrong.Add($"{name} ({vendor:x4}:{product:x4}) is {Style(vendor, product, name)}, not {expected}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
    }

    [Fact]
    public void A_pad_info_uses_the_table_unless_SDL_already_knows_its_type()
    {
        Assert.Equal(InputSource.PlayStation, new GamepadInfo("Pad", GamepadFamily.PlayStation).Glyphs);
        Assert.Equal(InputSource.Nintendo, new GamepadInfo("Pad", GamepadFamily.Other, NintendoType: true).Glyphs);
        Assert.Equal(InputSource.Nintendo, new GamepadInfo("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106).Glyphs);
        Assert.Equal(InputSource.PlayStation, new GamepadInfo("Controller (PS3)", GamepadFamily.Other, 0x0F0D, 0x0001).Glyphs);
        Assert.Equal(InputSource.Xbox, new GamepadInfo("Generic", GamepadFamily.Other).Glyphs);
    }

    [Fact]
    public void The_accounts_button_style_is_one_of_three_or_Automatic()
    {
        AppSettings settings = new();
        Assert.Null(settings.ButtonStyleChoice);                                   // Automatic until chosen
        foreach (InputSource style in new[] { InputSource.Xbox, InputSource.PlayStation, InputSource.Nintendo })
        {
            settings.ButtonStyle = style.ToString();
            Assert.Equal(style, settings.ButtonStyleChoice);
        }
        settings.ButtonStyle = "KeyboardMouse";
        Assert.Null(settings.ButtonStyleChoice);                                   // the keyboard is not a button style
        settings.ButtonStyle = "nonsense";
        Assert.Null(settings.ButtonStyleChoice);
    }

    [Fact]
    public void The_button_style_is_kept_with_the_account_across_a_restart()
    {
        string dir = Path.Combine(Path.GetTempPath(), "romm-style-" + Guid.NewGuid().ToString("N"));
        try
        {
            SettingsStore store = new(Path.Combine(dir, "settings.json"), Path.Combine(dir, "global.json"));
            AppSettings settings = store.Load();
            settings.ButtonStyle = "Nintendo";
            store.Save(settings);

            AppSettings again = new RommFrontend.Core.Storage.SettingsStore(Path.Combine(dir, "settings.json"), Path.Combine(dir, "global.json")).Load();
            Assert.Equal(InputSource.Nintendo, again.ButtonStyleChoice);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
