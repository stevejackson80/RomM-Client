namespace RommFrontend.Desktop.Ui;

/// <summary>The angle of a turning sync icon. It follows the clock, not the number of timer ticks, so the turn stays even however unevenly the ticks arrive.</summary>
internal static class Spinner
{
    /// <summary>Degrees per second: a full turn in just under a second.</summary>
    private const double DegreesPerSecond = 375;

    public static double Angle(System.Diagnostics.Stopwatch clock) => clock.Elapsed.TotalSeconds * DegreesPerSecond % 360;
}
