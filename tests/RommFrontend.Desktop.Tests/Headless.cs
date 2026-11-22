using Avalonia.Headless;


namespace RommFrontend.Desktop.Tests;

/// <summary>Runs test bodies on Avalonia's UI thread with a headless (but really rendering) platform.</summary>
internal static class Headless
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    public static void Run(Action body) =>
        Session.Dispatch(() => { body(); return 0; }, CancellationToken.None).GetAwaiter().GetResult();
}
