namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for collections problem text.</summary>
public sealed class CollectionsProblemTextTests
{
    [Fact]
    public void An_empty_Collections_page_says_why_when_the_server_refused_instead_of_asking_for_a_sync()
    {
        string text = RommFrontend.Desktop.Ui.EmptyLibraryText.Collections(RommFrontend.Core.Input.InputSource.Xbox, syncing: false, problem: "RomM refused (403).");
        Assert.Contains("could not be loaded", text);
        Assert.Contains("RomM refused (403).", text);
        Assert.DoesNotContain("No collections yet", text);
        Assert.StartsWith("No collections yet", RommFrontend.Desktop.Ui.EmptyLibraryText.Collections(RommFrontend.Core.Input.InputSource.Xbox, syncing: false));
        Assert.StartsWith("Syncing", RommFrontend.Desktop.Ui.EmptyLibraryText.Collections(RommFrontend.Core.Input.InputSource.Xbox, syncing: true, problem: "x"));
    }
}
