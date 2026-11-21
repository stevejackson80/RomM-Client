using System.Text;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

public sealed class CpcCartridgeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cpc-" + Guid.NewGuid().ToString("N"));

    public CpcCartridgeTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Write(string name, byte[] data) { var p = Path.Combine(_root, name); File.WriteAllBytes(p, data); return p; }

    [Fact]
    public void A_raw_cartridge_dump_is_wrapped_as_a_cpr_of_numbered_banks()
    {
        var data = new byte[3 * 16384];
        for (var i = 0; i < data.Length; i++) data[i] = (byte)(i / 16384 + 1);
        var cpr = CpcCartridge.Launchable(Write("game.bin", data));

        Assert.EndsWith("game.cpr", cpr);
        var bytes = File.ReadAllBytes(cpr);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(bytes.Length - 8, BitConverter.ToInt32(bytes, 4));
        Assert.Equal("AMS!", Encoding.ASCII.GetString(bytes, 8, 4));
        for (var bank = 0; bank < 3; bank++)
        {
            var at = 12 + bank * (8 + 16384);
            Assert.Equal($"cb{bank:00}", Encoding.ASCII.GetString(bytes, at, 4));
            Assert.Equal(16384, BitConverter.ToInt32(bytes, at + 4));
            Assert.Equal((byte)(bank + 1), bytes[at + 8]);
            Assert.Equal((byte)(bank + 1), bytes[at + 8 + 16383]);
        }
    }

    [Fact]
    public void Other_files_are_started_as_they_are()
    {
        var disk = Write("game.dsk", new byte[16384]);
        Assert.Equal(disk, CpcCartridge.Launchable(disk));
        var odd = Write("odd.bin", new byte[1000]);                  // not whole banks
        Assert.Equal(odd, CpcCartridge.Launchable(odd));
        var riff = new byte[16384]; "RIFF"u8.CopyTo(riff);
        var already = Write("already.bin", riff);                    // already a RIFF file
        Assert.Equal(already, CpcCartridge.Launchable(already));
    }
}
