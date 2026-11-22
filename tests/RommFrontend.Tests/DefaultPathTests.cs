namespace RommFrontend.Tests;

/// <summary>Tests for default path.</summary>
public sealed class DefaultPathTests
{
    [Fact]
    public void Default_root_is_data_folder_next_to_the_executable() =>
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "data"), new RommFrontend.Core.Storage.AppPaths().Root);
}
