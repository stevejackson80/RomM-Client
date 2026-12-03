using System.Buffers.Binary;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests that an installed pack's header carries the pack's licence, without which a game treats it as not owned.</summary>
public sealed class XeniaDlcLicenceTests : IDisposable
{
    private const uint Game = 0x4D5307D1;
    private const string Package = "ABCDEF0123456789";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-licence-" + Guid.NewGuid().ToString("N"));
    private string Dlc => Path.Combine(_root, "dlc");
    private string Content => Path.Combine(_root, "content");
    private string Header => XeniaDlc.Target(Content, Game, Package).Header;

    public XeniaDlcLicenceTests() => Directory.CreateDirectory(Dlc);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private void AddPack(params uint[] licences) => File.WriteAllBytes(Path.Combine(Dlc, Package),
        StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], licences: licences));

    private DlcInstallResult Install() => XeniaDlc.Install(Content, Dlc, () => Game);

    // Xenia reads these four bytes as the computer stores numbers (little-endian), unlike the rest of the header.
    private uint Licence() => BinaryPrimitives.ReadUInt32LittleEndian(File.ReadAllBytes(Header).AsSpan(0x148));

    private void SetLicence(uint value)
    {
        byte[] header = File.ReadAllBytes(Header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x148), value);
        File.WriteAllBytes(Header, header);
    }

    [Theory]
    [InlineData(new uint[] { 1 }, 1u)]
    [InlineData(new uint[] { 1, 0xF }, 0xFu)]                    // every licence in the package counts
    [InlineData(new uint[] { 0xFFFFFFFF, 1 }, 0xFFFFFFFFu)]
    [InlineData(new uint[] { 0x100, 1 }, 0x101u)]
    [InlineData(new uint[0], 0u)]
    [InlineData(new uint[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x20 }, 0x20u)]   // the last of the 16 places
    public void An_installed_packs_header_carries_the_licences_of_its_package(uint[] licences, uint expected)
    {
        AddPack(licences);

        Assert.Equal(1, Install().Installed);

        Assert.Equal(expected, Licence());
    }

    [Fact]
    public void A_pack_installed_without_its_licence_gets_it_at_the_next_start()
    {
        AddPack(0xF);
        Install();
        SetLicence(0);   // as earlier versions of the app wrote it

        DlcInstallResult again = Install();

        Assert.Equal((0, 1), (again.Installed, again.AlreadyThere));
        Assert.Equal(0xFu, Licence());
    }

    [Fact]
    public void A_licence_that_cannot_be_written_is_said_every_time()
    {
        AddPack(0xF);
        Install();
        SetLicence(0);
        File.SetAttributes(Header, FileAttributes.ReadOnly);
        try
        {
            for (int start = 0; start < 2; start++)
            {
                DlcProblem problem = Assert.Single(Install().Problems);
                Assert.True(problem.Local);
                Assert.Contains(Path.GetFileName(Header), problem.Reason);
            }
        }
        finally { File.SetAttributes(Header, FileAttributes.Normal); }
    }

    [Fact]
    public void A_pack_kept_twice_is_complained_about_once_and_nothing_is_left_beside_the_header()
    {
        AddPack(0xF);
        Install();
        SetLicence(0);
        Directory.CreateDirectory(Path.Combine(Dlc, "copy"));
        File.Copy(Path.Combine(Dlc, Package), Path.Combine(Dlc, "copy", Package));
        File.SetAttributes(Header, FileAttributes.ReadOnly);
        try
        {
            Assert.Single(Install().Problems);
            Assert.Equal(Header, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(Header)!)));
        }
        finally { File.SetAttributes(Header, FileAttributes.Normal); }
    }

    [Fact]
    public void A_read_only_header_that_needs_nothing_is_not_complained_about()
    {
        AddPack(0xF);
        Install();
        File.SetAttributes(Header, FileAttributes.ReadOnly);
        try { Assert.Empty(Install().Problems); }
        finally { File.SetAttributes(Header, FileAttributes.Normal); }
    }

    [Fact]
    public void An_unlicensed_header_that_differs_from_what_the_app_wrote_is_left_alone()
    {
        AddPack(0xF);
        Install();
        SetLicence(0);
        byte[] edited = File.ReadAllBytes(Header);
        edited[0x130] = 0x7F;   // something the app never writes there
        File.WriteAllBytes(Header, edited);

        Install();

        Assert.Equal(edited, File.ReadAllBytes(Header));
    }

    [Fact]
    public void A_header_that_already_has_a_licence_or_is_another_size_is_left_alone()
    {
        AddPack(0xF);
        Install();
        SetLicence(1);
        Install();
        Assert.Equal(1u, Licence());

        byte[] xenias = File.ReadAllBytes(Header)[..0x148];   // a header Xenia writes when a game creates content has no licence
        File.WriteAllBytes(Header, xenias);
        Install();
        Assert.Equal(xenias, File.ReadAllBytes(Header));
    }
}
