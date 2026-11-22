using RommFrontend.Core.Api;
using RommFrontend.Core.Json;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for cross platform.</summary>
public sealed class CrossPlatformTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-xp-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void A_key_file_secret_round_trips_and_is_not_stored_as_plain_text()
    {
        string keyFile = Path.Combine(_dir, "config", "secret.key");
        string stored = SecretProtector.EncryptWithKeyFile("hunter2", keyFile);

        Assert.StartsWith("k1:", stored);
        Assert.DoesNotContain("hunter2", stored);
        Assert.Equal("hunter2", SecretProtector.DecryptWithKeyFile(stored, keyFile));
        Assert.Equal(32, new FileInfo(keyFile).Length);
    }

    [Fact]
    public void The_same_secret_encrypts_differently_each_time_but_uses_one_key()
    {
        string keyFile = Path.Combine(_dir, "secret.key");
        string a = SecretProtector.EncryptWithKeyFile("token", keyFile);
        string b = SecretProtector.EncryptWithKeyFile("token", keyFile);

        Assert.NotEqual(a, b);
        Assert.Equal("token", SecretProtector.DecryptWithKeyFile(b, keyFile));
    }

    [Fact]
    public void A_secret_cannot_be_read_with_a_different_key()
    {
        string stored = SecretProtector.EncryptWithKeyFile("hunter2", Path.Combine(_dir, "one.key"));
        string other = Path.Combine(_dir, "two.key");
        SecretProtector.EncryptWithKeyFile("x", other);   // creates a different key

        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => SecretProtector.DecryptWithKeyFile(stored, other));
    }

    [Fact]
    public void A_lost_key_file_means_the_secret_reads_as_missing_rather_than_crashing()
    {
        string stored = SecretProtector.EncryptWithKeyFile("hunter2", Path.Combine(_dir, "gone.key"));
        File.Delete(Path.Combine(_dir, "gone.key"));

        Assert.Null(SecretProtector.DecryptWithKeyFile(stored, Path.Combine(_dir, "gone.key")));
    }

    [Fact]
    public void Json_is_read_and_written_through_generated_metadata_for_the_server_and_the_files_kept_on_disk()
    {
        AppSettings settings = new() { ServerUrl = "http://x", Username = "u", ExtraArgs = { ["retroarch"] = "--verbose" } };
        string json = CoreJson.SerializeIndented(settings);
        Assert.Contains("\n", json);   // the settings file stays readable
        Assert.Equal("--verbose", CoreJson.DeserializeIndented<AppSettings>(json)!.ExtraArgs["retroarch"]);

        RommRomUser? user = CoreJson.Deserialize<RommRomUser>("""{"id":3,"rating":7,"status":"finished"}""");
        Assert.Equal(7, user!.Rating);
        Assert.Contains("\"rating\"", CoreJson.Serialize(new RomUserWrite { Rating = 7 }));
    }

    [Fact]
    public void A_type_that_was_never_registered_fails_loudly_instead_of_silently_using_reflection()
    {
        Assert.Throws<InvalidOperationException>(() => CoreJson.Serialize(new Version(1, 2)));
    }
}
