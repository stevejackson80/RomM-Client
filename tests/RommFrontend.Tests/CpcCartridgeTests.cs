using System.Text;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for CPC cartridge.</summary>
public sealed class CpcCartridgeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cpc-" + Guid.NewGuid().ToString("N"));

    public CpcCartridgeTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Write(string name, byte[] data) { string p = Path.Combine(_root, name); File.WriteAllBytes(p, data); return p; }

    [Fact]
    public void A_raw_cartridge_dump_is_wrapped_as_a_cpr_of_numbered_banks()
    {
        byte[] data = new byte[3 * 16384];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)(i / 16384 + 1);
        string cpr = CpcCartridge.Launchable(Write("game.bin", data));

        Assert.EndsWith("game.cpr", cpr);
        byte[] bytes = File.ReadAllBytes(cpr);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(bytes.Length - 8, BitConverter.ToInt32(bytes, 4));
        Assert.Equal("AMS!", Encoding.ASCII.GetString(bytes, 8, 4));
        for (int bank = 0; bank < 3; bank++)
        {
            int at = 12 + bank * (8 + 16384);
            Assert.Equal($"cb{bank:00}", Encoding.ASCII.GetString(bytes, at, 4));
            Assert.Equal(16384, BitConverter.ToInt32(bytes, at + 4));
            Assert.Equal((byte)(bank + 1), bytes[at + 8]);
            Assert.Equal((byte)(bank + 1), bytes[at + 8 + 16383]);
        }
    }

    [Fact]
    public void Other_files_are_started_as_they_are()
    {
        string disk = Write("game.dsk", new byte[16384]);
        Assert.Equal(disk, CpcCartridge.Launchable(disk));
        string odd = Write("odd.bin", new byte[1000]);                  // not whole banks
        Assert.Equal(odd, CpcCartridge.Launchable(odd));
        byte[] riff = new byte[16384]; "RIFF"u8.CopyTo(riff);
        string already = Write("already.bin", riff);                    // already a RIFF file
        Assert.Equal(already, CpcCartridge.Launchable(already));
    }

    [Fact]
    public void A_file_name_with_an_apostrophe_is_started_from_a_copy_without_it()
    {
        string cart = Write("Burnin' Rubber.bin", new byte[2 * 16384]);
        string launch = CpcCartridge.Launchable(cart);
        Assert.Equal("Burnin Rubber.cpr", Path.GetFileName(launch));
        Assert.True(File.Exists(launch));

        string disk = Write("Rick's Game.dsk", new byte[] { 1, 2, 3 });
        string copy = CpcCartridge.Launchable(disk);
        Assert.Equal("Ricks Game.dsk", Path.GetFileName(copy));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(copy));
        Assert.True(File.Exists(disk));   // the original stays
    }

    [Fact]
    public void A_cartridge_gets_the_plus_model_in_24_bit_colour_and_a_disk_puts_the_default_back()
    {
        string install = Path.Combine(_root, "ra");
        string opt = Path.Combine(install, "config", "cap32", "cap32.opt");

        CpcCartridge.ApplyCoreOptions(install, cartridge: true);
        string text = File.ReadAllText(opt);
        Assert.Contains("cap32_model = \"6128+ (experimental)\"", text);
        Assert.Contains("cap32_gfx_colors = \"24bit\"", text);

        CpcCartridge.ApplyCoreOptions(install, cartridge: false);
        text = File.ReadAllText(opt);
        Assert.Contains("cap32_model = \"6128\"", text);
        Assert.Contains("cap32_gfx_colors = \"16bit\"", text);
    }

    [Fact]
    public void A_disk_leaves_a_model_the_player_chose_alone()
    {
        string install = Path.Combine(_root, "ra");
        string opt = Path.Combine(install, "config", "cap32", "cap32.opt");
        Directory.CreateDirectory(Path.GetDirectoryName(opt)!);
        File.WriteAllText(opt, "cap32_model = \"464\"\ncap32_gfx_colors = \"24bit\"\n");
        CpcCartridge.ApplyCoreOptions(install, cartridge: false);
        Assert.Equal("cap32_model = \"464\"\ncap32_gfx_colors = \"24bit\"\n".Replace("\n", Environment.NewLine), File.ReadAllText(opt).Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
    }}
