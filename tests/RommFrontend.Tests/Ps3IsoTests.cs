using System.Text;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for PS3 ISO.</summary>
public sealed class Ps3IsoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-iso-" + Guid.NewGuid().ToString("N"));

    public Ps3IsoTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>A real PARAM.SFO holding one entry, TITLE_ID.</summary>
    private static byte[] Sfo(string titleId)
    {
        byte[] keys = Encoding.ASCII.GetBytes("TITLE_ID\0");
        byte[] value = Encoding.ASCII.GetBytes(titleId + "\0");
        byte[] data = new byte[36 + keys.Length + value.Length];
        Encoding.ASCII.GetBytes("\0PSF").CopyTo(data, 0);
        BitConverter.GetBytes(0x101).CopyTo(data, 4);
        BitConverter.GetBytes(36u).CopyTo(data, 8);                          // key table
        BitConverter.GetBytes((uint)(36 + keys.Length)).CopyTo(data, 12);    // data table
        BitConverter.GetBytes(1u).CopyTo(data, 16);
        BitConverter.GetBytes((ushort)0).CopyTo(data, 20);                   // key offset
        BitConverter.GetBytes((ushort)0x204).CopyTo(data, 22);               // utf-8 text
        BitConverter.GetBytes((uint)value.Length).CopyTo(data, 24);
        BitConverter.GetBytes((uint)value.Length).CopyTo(data, 28);
        BitConverter.GetBytes(0u).CopyTo(data, 32);
        keys.CopyTo(data, 36);
        value.CopyTo(data, 36 + keys.Length);
        return data;
    }

    private static byte[] Record(byte[] id, bool dir, uint lba, uint length)
    {
        int size = 33 + id.Length + (id.Length % 2 == 0 ? 1 : 0);
        byte[] r = new byte[size];
        r[0] = (byte)size;
        BitConverter.GetBytes(lba).CopyTo(r, 2);
        BitConverter.GetBytes(length).CopyTo(r, 10);
        r[25] = (byte)(dir ? 2 : 0);
        r[32] = (byte)id.Length;
        id.CopyTo(r, 33);
        return r;
    }

    private static byte[] Record(string name, bool dir, uint lba, uint length) => Record(Encoding.ASCII.GetBytes(name), dir, lba, length);

    /// <summary>A minimal ISO 9660 image: root (sector 20) -> PS3_GAME (21) -> PARAM.SFO;1 (22).</summary>
    private string MakeIso(string titleId, string name = "game.iso")
    {
        const int S = 2048;
        byte[] sfo = Sfo(titleId);
        byte[] image = new byte[23 * S];

        int pvd = 16 * S;
        image[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(image, pvd + 1);
        Record(new byte[] { 0 }, true, 20, S).CopyTo(image, pvd + 156);

        byte[] self = Record(new byte[] { 0 }, true, 20, S);
        self.CopyTo(image, 20 * S);                                           // "." then PS3_GAME
        Record("PS3_GAME", true, 21, S).CopyTo(image, 20 * S + self.Length);
        Record(new byte[] { 0 }, true, 21, S).CopyTo(image, 21 * S);
        Record("PARAM.SFO;1", false, 22, (uint)sfo.Length).CopyTo(image, 21 * S + self.Length);
        sfo.CopyTo(image, 22 * S);

        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, image);
        return path;
    }

    [Fact]
    public void The_title_id_is_read_from_inside_an_iso() =>
        Assert.Equal("BCES00664", Rpcs3Games.TitleId(MakeIso("BCES00664")));

    [Fact]
    public void A_file_that_is_not_an_iso_has_no_title_id()
    {
        string path = Path.Combine(_dir, "junk.iso");
        File.WriteAllBytes(path, new byte[40000]);
        Assert.Null(Rpcs3Games.TitleId(path));
    }

    [Fact]
    public void A_missing_file_inside_the_iso_is_null() =>
        Assert.Null(Iso9660.ReadFile(MakeIso("BLUS30443"), "PS3_GAME/NOPE.BIN"));

    [Fact]
    public void Paths_are_case_insensitive_and_accept_back_slashes() =>
        Assert.NotNull(Iso9660.ReadFile(MakeIso("BLUS30443"), @"ps3_game\param.sfo"));
}
