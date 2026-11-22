using RommFrontend.Core.Api;

namespace RommFrontend.Tests;

/// <summary>
/// RomM's access token runs out after a while, and the app stays open for hours: a request that gets 401 after a password sign-in signs in
/// again and is sent once more, rather than failing a download ("401 Unauthorized") in the middle of a session.
/// </summary>
public sealed class ExpiredSignInTests : IDisposable
{
    private readonly FakeRommServer _server = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-401-" + Guid.NewGuid().ToString("N"));

    public ExpiredSignInTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _server.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public async Task A_request_after_the_token_ran_out_signs_in_again_and_succeeds()
    {
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            await client.GetPlatformsAsync();
            int signIns = _server.TokenRequests;

            _server.ExpireTokens();
            List<RommPlatform> platforms = await client.GetPlatformsAsync();                      // the 401 is answered by a new token, not shown

            Assert.NotNull(platforms);
            Assert.Equal(signIns + 1, _server.TokenRequests);
        }
    }

    [Fact]
    public async Task A_download_after_the_token_ran_out_signs_in_again_and_gets_the_file()
    {
        _server.States.Add(new FakeRommServer.StoredAsset { Id = 1, RomId = 5, FileName = "a.state", Emulator = "x", Bytes = [1, 2, 3], Updated = DateTime.UtcNow });
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            await client.GetPlatformsAsync();

            _server.ExpireTokens();
            string target = Path.Combine(_dir, "got.state");
            await client.DownloadStateAsync(1, target);

            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(target));
        }
    }

    [Fact]
    public async Task Several_requests_failing_together_renew_the_sign_in_once()
    {
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            await client.GetPlatformsAsync();
            int signIns = _server.TokenRequests;

            _server.ExpireTokens();
            await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => client.GetPlatformsAsync()));

            Assert.Equal(signIns + 1, _server.TokenRequests);
        }
    }

    [Fact]
    public async Task An_API_token_is_not_renewed_it_has_no_password_to_sign_in_with()
    {
        using (RommApiClient client = new(_server.Url, null, FakeRommServer.Token, true))
        {
            await client.GetPlatformsAsync();
            _server.ExpireTokens();

            RommApiException ex = await Assert.ThrowsAsync<RommApiException>(() => client.GetPlatformsAsync());

            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, ex.StatusCode);
            Assert.Equal(0, _server.TokenRequests);
        }
    }

    [Fact]
    public async Task A_wrong_password_still_says_so_and_does_not_loop()
    {
        using (RommApiClient client = new(_server.Url, "u", "wrong", false))
        {

            RommApiException ex = await Assert.ThrowsAnyAsync<RommApiException>(() => client.GetPlatformsAsync());

            Assert.NotNull(ex);
            Assert.True(_server.TokenRequests <= 4);   // the sign-in and the fallbacks, not a retry loop
        }
    }
}
