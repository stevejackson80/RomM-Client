using RommFrontend.Core.Api;
using RommFrontend.Core.Library;

namespace RommFrontend.Tests;

/// <summary>Tests for game size.</summary>
public sealed class GameSizeTests
{
    private static RommRomFile F(int id, string name, string cat, long size) => new() { Id = id, FileName = name, Category = cat, FileSizeBytes = size };

    [Fact]
    public void Folder_game_reports_the_size_of_the_game_not_the_soundtrack_beside_it()
    {
        RommRom rom = new() { FsSizeBytes = 12_214_673, Files = [F(1, "Road Rash.SMD", "game", 524_288), F(2, "Road Rash.mp3", "soundtrack", 11_690_385)] };
        Assert.Equal(524_288, RomFiles.GameSizeBytes(rom));
    }

    [Fact]
    public void Plain_game_and_unknown_file_lists_use_the_server_size()
    {
        Assert.Equal(1000, RomFiles.GameSizeBytes(new RommRom { FsSizeBytes = 1000 }));
        Assert.Equal(2000, RomFiles.GameSizeBytes(new RommRom { FsSizeBytes = 2000, Files = [F(1, "a.sfc", "game", 2000)] }));
    }

    [Fact]
    public void Multi_file_game_sums_all_its_game_files()
    {
        RommRom rom = new() { FsSizeBytes = 99, Files = [F(1, "a.cue", "game", 1), F(2, "a.bin", "game", 700), F(3, "m.pdf", "manual", 50)] };
        Assert.Equal(701, RomFiles.GameSizeBytes(rom));
    }
}
