using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for 3DS prepare.</summary>
public sealed class N3dsPrepareTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-3dsprep-" + Guid.NewGuid().ToString("N"));

    public N3dsPrepareTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    // Layout of the synthetic game: NCSD header, one NCCH partition at 0x4000.
    private const int Start = 0x4000;
    private const int ExHeaderAt = 0x200, ExFsAt = 0xA00, ExFsSize = 0x1000, RomFsAt = 0x1A00, RomFsSize = 0x1000;

    private string KeysFile(string name = "aes_keys.txt")
    {
        // Older layout: section headings, "generator", and a Dev section whose values must be ignored.
        static string H(int seed) => Convert.ToHexString(new Random(seed).GetItems(Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), 16));
        string text = $"Retail 3DS\ngenerator={H(1)}\nslot0x2CKeyX={H(2)}\nslot0x25KeyX={H(3)}\nDev 3DS\nslot0x2CKeyX={H(99)}\nslot0x25KeyX={H(98)}\n";
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, text);
        return path;
    }

    private byte[] _plainExHeader = [], _plainCode = [], _plainIcon = [], _plainRomFs = [];

    /// <summary>Builds a small but structurally real game file. When <paramref name="encrypt"/> is set its contents are encrypted with <paramref name="keys"/>.</summary>
    private string BuildGame(string name, bool encrypt, N3dsKeys? keys, bool flagDecrypted = false)
    {
        Random rnd = new(7);
        byte[] Rand(int n) { byte[] b = new byte[n]; rnd.NextBytes(b); return b; }

        byte[] file = new byte[Start + RomFsAt + RomFsSize];
        "NCSD"u8.CopyTo(file.AsSpan(0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x120), Start / 0x200);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x124), (RomFsAt + RomFsSize) / 0x200);

        byte[] h = new byte[0x200];
        Rand(0x100).CopyTo(h, 0);                                  // "signature": its first 16 bytes are the key's Y half
        "NCCH"u8.CopyTo(h.AsSpan(0x100));
        byte[] partitionId = Rand(8);
        partitionId.CopyTo(h, 0x108);
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(0x112), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x180), 0x400);
        h[0x188 + 3] = 1;                                          // crypto method 1: the secondary key comes from slot 0x25
        h[0x188 + 7] = flagDecrypted ? (byte)0x04 : (byte)0x00;
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x1A0), ExFsAt / 0x200);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x1A4), ExFsSize / 0x200);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x1B0), RomFsAt / 0x200);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x1B4), RomFsSize / 0x200);

        _plainExHeader = Rand(0x800);
        SHA256.HashData(_plainExHeader.AsSpan(0, 0x400)).CopyTo(h, 0x160);
        _plainCode = Rand(0x400);
        _plainIcon = Rand(0x200);
        _plainRomFs = Rand(RomFsSize);

        byte[] exeFs = new byte[ExFsSize];
        Encoding.ASCII.GetBytes(".code").CopyTo(exeFs, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(exeFs.AsSpan(8), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(exeFs.AsSpan(12), 0x400);
        Encoding.ASCII.GetBytes("icon").CopyTo(exeFs, 16);
        BinaryPrimitives.WriteUInt32LittleEndian(exeFs.AsSpan(24), 0x400);
        BinaryPrimitives.WriteUInt32LittleEndian(exeFs.AsSpan(28), 0x200);
        byte[] exeHeader = exeFs[..0x200];
        byte[] code = _plainCode;
        byte[] icon = _plainIcon;

        byte[] exHeader = _plainExHeader;
        byte[] romFs = _plainRomFs;
        if (encrypt)
        {
            UInt128 y = BinaryPrimitives.ReadUInt128BigEndian(h.AsSpan(0, 16));
            byte[] primary = keys!.NormalKey(0x2C, y);
            byte[] secondary = keys.NormalKey(0x25, y);
            byte[] Ctr(byte type) { byte[] c = new byte[16]; byte[] id = (byte[])partitionId.Clone(); Array.Reverse(id); id.CopyTo(c, 0); c[8] = type; return c; }
            exHeader = N3dsDecryptor.EncryptForTest(exHeader, primary, Ctr(1), 0);
            exeHeader = N3dsDecryptor.EncryptForTest(exeHeader, primary, Ctr(2), 0);
            code = N3dsDecryptor.EncryptForTest(code, secondary, Ctr(2), 0x200);          // file data starts after the 0x200 header
            icon = N3dsDecryptor.EncryptForTest(icon, primary, Ctr(2), 0x600);            // icon and banner keep the original key
            romFs = N3dsDecryptor.EncryptForTest(romFs, secondary, Ctr(3), 0);
        }

        h.CopyTo(file, Start);
        exHeader.CopyTo(file, Start + ExHeaderAt);
        exeHeader.CopyTo(file, Start + ExFsAt);
        code.CopyTo(file, Start + ExFsAt + 0x200);
        icon.CopyTo(file, Start + ExFsAt + 0x600);
        romFs.CopyTo(file, Start + RomFsAt);

        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, file);
        return path;
    }

    private static byte[] Slice(string path, int at, int len)
    {
        using (FileStream f = File.OpenRead(path))
        {
            f.Position = at;
            byte[] b = new byte[len];
            f.ReadExactly(b);
            return b;
        }
    }

    // ---------------- already decrypted, flag never set ----------------

    [Fact]
    public void A_decrypted_dump_with_the_flag_unset_just_has_the_flag_fixed_and_needs_no_keys()
    {
        string path = BuildGame("plain.3ds", encrypt: false, keys: null);
        Assert.True(N3dsRom.IsEncrypted(path));              // what Azahar sees: it would refuse this file
        byte[] before = File.ReadAllBytes(path);

        bool keysAsked = false;
        N3dsDecryptor.Outcome outcome = N3dsDecryptor.Prepare(path, () => { keysAsked = true; throw new InvalidOperationException(); });

        Assert.Equal(N3dsDecryptor.Outcome.FlagFixed, outcome);
        Assert.False(keysAsked);
        Assert.False(N3dsRom.IsEncrypted(path));
        byte[] after = File.ReadAllBytes(path);
        Assert.Equal(before.Length, after.Length);
        // Only the flag bytes in the header changed; every other byte is identical.
        List<int> differing = Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]).ToList();
        Assert.All(differing, i => Assert.InRange(i, Start + 0x188, Start + 0x18F));
    }

    [Fact]
    public void A_game_already_marked_decrypted_is_left_alone()
    {
        string path = BuildGame("done.3ds", encrypt: false, keys: null, flagDecrypted: true);
        byte[] before = File.ReadAllBytes(path);
        Assert.Equal(N3dsDecryptor.Outcome.AlreadyReady, N3dsDecryptor.Prepare(path, () => throw new InvalidOperationException()));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    // ---------------- really encrypted ----------------

    [Fact]
    public void An_encrypted_game_is_decrypted_with_the_players_keys_including_the_secondary_key_files()
    {
        N3dsKeys keys = N3dsKeys.Load(KeysFile());
        string path = BuildGame("enc.3ds", encrypt: true, keys);
        Assert.NotEqual(_plainRomFs, Slice(path, Start + RomFsAt, RomFsSize));          // it really is scrambled

        N3dsDecryptor.Outcome outcome = N3dsDecryptor.Prepare(path, () => keys);

        Assert.Equal(N3dsDecryptor.Outcome.Decrypted, outcome);
        Assert.False(N3dsRom.IsEncrypted(path));
        Assert.Equal(_plainExHeader, Slice(path, Start + ExHeaderAt, 0x800));
        Assert.Equal(_plainCode, Slice(path, Start + ExFsAt + 0x200, 0x400));
        Assert.Equal(_plainIcon, Slice(path, Start + ExFsAt + 0x600, 0x200));
        Assert.Equal(_plainRomFs, Slice(path, Start + RomFsAt, RomFsSize));
        Assert.False(File.Exists(path + ".decrypting"));                                // no temp file left behind
    }

    [Fact]
    public void Wrong_keys_are_caught_by_the_headers_own_hash_and_the_file_is_untouched()
    {
        N3dsKeys right = N3dsKeys.Load(KeysFile());
        string path = BuildGame("enc.3ds", encrypt: true, right);
        byte[] before = File.ReadAllBytes(path);

        N3dsKeys wrong = N3dsKeys.Load(KeysFile("other.txt").Replace("other.txt", "other.txt"));
        File.WriteAllText(Path.Combine(_root, "wrong.txt"), File.ReadAllText(Path.Combine(_root, "other.txt")).Replace("generator=", "generator=00"));
        // a different generator constant gives different keys
        N3dsKeys badKeys = N3dsKeys.Load(Path.Combine(_root, "wrong.txt"));

        Assert.Throws<InvalidDataException>(() => N3dsDecryptor.Prepare(path, () => badKeys));

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.True(N3dsRom.IsEncrypted(path));
        Assert.False(File.Exists(path + ".decrypting"));
        _ = wrong;
    }

    [Fact]
    public async Task An_encrypted_game_without_keys_says_what_to_add_and_changes_nothing()
    {
        N3dsKeys keys = N3dsKeys.Load(KeysFile());
        string path = BuildGame("enc.3ds", encrypt: true, keys);
        byte[] before = File.ReadAllBytes(path);
        EmulatorDefinition azahar = EmulatorCatalog.ById("azahar")!;
        string install = Path.Combine(_root, "azahar");
        Directory.CreateDirectory(install);
        LaunchContext ctx = new()
        {
            RomPath = path, InstallDir = install, ExePath = Path.Combine(install, "azahar.exe"), PlatformSlug = "3ds",
            BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")),
        };

        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => azahar.PrepareRom!(ctx, null, default));

        Assert.Contains("aes_keys.txt", ex.Message);
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Azahars_prepare_step_handles_the_decrypted_but_unflagged_game_without_any_firmware()
    {
        string path = BuildGame("plain.3ds", encrypt: false, keys: null);
        string install = Path.Combine(_root, "azahar");
        Directory.CreateDirectory(install);
        LaunchContext ctx = new()
        {
            RomPath = path, InstallDir = install, ExePath = Path.Combine(install, "azahar.exe"), PlatformSlug = "3ds",
            BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")),
        };

        await EmulatorCatalog.ById("azahar")!.PrepareRom!(ctx, null, default);

        Assert.False(N3dsRom.IsEncrypted(path));
    }

    [Fact]
    public async Task Only_Odyssey_games_have_a_RetroArch_prepare_step_and_DuckStation_has_none()
    {
        Assert.Null(EmulatorCatalog.ById("duckstation")!.PrepareRom);
        // RetroArch's prepares only Magnavox Odyssey games (see OdysseyGameTests): for anything else it does nothing.
        string path = Path.Combine(_root, "game.sfc");
        File.WriteAllText(path, "rom");
        LaunchContext ctx = new()
        {
            RomPath = path, InstallDir = Path.Combine(_root, "retroarch"), ExePath = Path.Combine(_root, "retroarch", "retroarch.exe"), PlatformSlug = "snes",
            CorePath = Path.Combine(_root, "retroarch", "cores", "snes9x_libretro.dll"), BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")),
        };
        await EmulatorCatalog.RetroArch.PrepareRom!(ctx, null, default);
        Assert.Equal([path], Directory.EnumerateFileSystemEntries(_root).Where(p => !p.EndsWith("data")).ToArray());
    }

    // ---------------- reading the keys file ----------------

    [Fact]
    public void Keys_are_read_from_the_older_layout_ignoring_the_developer_section()
    {
        N3dsKeys keys = N3dsKeys.Load(KeysFile());
        Assert.Contains(0x2C, keys.KeyX.Keys);
        Assert.Contains(0x25, keys.KeyX.Keys);
        Assert.NotEqual(keys.KeyX[0x2C], keys.KeyX[0x25]);
        // The dev section's values (seeds 99/98) are not the ones used.
        UInt128 dev = BinaryPrimitives.ReadUInt128BigEndian(new Random(99).GetItems(Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), 16));
        Assert.NotEqual(dev, keys.KeyX[0x2C]);
    }

    [Fact]
    public void Keys_are_also_read_from_azahars_own_layout()
    {
        string path = Path.Combine(_root, "azahar_keys.txt");
        File.WriteAllText(path, ":AES\ngeneratorConstant=1FF9E9AAC5FE0408024591DC5D52768A\nslot0x2CKeyX=B98E95CECA3E4D171F76A94DE934C053\n");
        N3dsKeys keys = N3dsKeys.Load(path);
        Assert.Single(keys.KeyX);
        Assert.Equal(BinaryPrimitives.ReadUInt128BigEndian(Convert.FromHexString("B98E95CECA3E4D171F76A94DE934C053")), keys.KeyX[0x2C]);
    }

    [Fact]
    public void A_keys_file_without_a_generator_is_rejected_with_a_clear_message()
    {
        string path = Path.Combine(_root, "broken.txt");
        File.WriteAllText(path, "slot0x2CKeyX=B98E95CECA3E4D171F76A94DE934C053\n");
        Assert.Throws<InvalidDataException>(() => N3dsKeys.Load(path));
    }

    [Fact]
    public void Missing_slots_are_reported_by_name()
    {
        string path = Path.Combine(_root, "partial.txt");
        File.WriteAllText(path, "generator=1FF9E9AAC5FE0408024591DC5D52768A\n");
        InvalidDataException ex = Assert.Throws<InvalidDataException>(() => N3dsKeys.Load(path).NormalKey(0x2C, 1));
        Assert.Contains("0x2C", ex.Message);
    }

    [Fact]
    public void Seeds_are_read_from_seeddb()
    {
        byte[] db = new byte[16 + 32];
        BinaryPrimitives.WriteUInt32LittleEndian(db, 1);
        BinaryPrimitives.WriteUInt64LittleEndian(db.AsSpan(16), 0x000400000007AF00UL);
        for (int i = 0; i < 16; i++) db[24 + i] = (byte)(i + 1);
        string seedFile = Path.Combine(_root, "seeddb.bin");
        File.WriteAllBytes(seedFile, db);

        N3dsKeys keys = N3dsKeys.Load(KeysFile(), seedFile);

        Assert.Equal(Enumerable.Range(1, 16).Select(i => (byte)i), keys.Seeds[0x000400000007AF00UL]);
    }
}
