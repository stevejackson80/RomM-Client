namespace RommFrontend.Core.Api;

/// <summary>Downloads one response to a file with progress, through a ".part" file that is only renamed when the download is whole.</summary>
public static class HttpDownload
{
    /// <summary>Writes to destination + ".part" then atomically renames, so partial files are never mistaken for cache hits.</summary>
    public static async Task CopyToFileAsync(HttpResponseMessage resp, string destination,
        IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string part = destination + ".part";
        long? total = resp.Content.Headers.ContentLength;
        try
        {
            await using (Stream src = await resp.Content.ReadAsStreamAsync(ct))
            {
                await using (FileStream dst = new(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buf = new byte[81920];
                    long done = 0; int n; long last = Environment.TickCount64;
                    while ((n = await src.ReadAsync(buf, ct)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n), ct);
                        done += n;
                        if (Environment.TickCount64 - last > 100) { progress?.Report((done, total)); last = Environment.TickCount64; }
                    }
                    progress?.Report((done, total));
                }
            }
            File.Move(part, destination, overwrite: true);
        }
        catch { try { File.Delete(part); } catch { } throw; }
    }
}
