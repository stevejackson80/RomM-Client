using System.Text;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Reports;

/// <summary>The details of the controller in use, for a problem report: enough to tell what it is and how the app sees it.</summary>
public static class ControllerSummary
{
    public static string Text(GamepadInfo? pad, AppSettings settings)
    {
        if (pad is null) return "No controller was connected.";
        StringBuilder text = new();
        text.AppendLine($"Name: {pad.Name}");
        KnownController? known = pad.Guid.Length > 0 ? ControllerDb.Default.Find(pad.Guid) : null;
        text.AppendLine(known is null
            ? "Controller database: not listed"
            : $"Controller database: {known.Name} ({(known.Exact ? "same GUID" : "same USB ids only, a guess")})");
        if (pad.Guid.Length > 0) text.AppendLine($"UID (SDL GUID): {pad.Guid}");
        if (pad.VendorId != 0 || pad.ProductId != 0) text.AppendLine($"USB vendor:product: {pad.VendorId:x4}:{pad.ProductId:x4}");
        text.AppendLine($"Kind: {pad.Family}; buttons drawn as: {pad.Glyphs}");
        if (pad.JoystickIndex >= 0) text.AppendLine($"Joystick number: {pad.JoystickIndex}");
        if (pad.Mapping.Length > 0) text.AppendLine($"SDL mapping: {pad.Mapping}");
        string prefix = pad.Key + "|";
        int choices = settings.ControllerChoices.Keys.Count(k => k.StartsWith(prefix, StringComparison.Ordinal));
        int platforms = settings.ControllerChoices.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Select(k => k.Split('|')[1]).Distinct().Count();
        text.Append(choices == 0 ? "Button choices changed from the defaults: none" : $"Button choices changed from the defaults: {choices} (on {platforms} platform(s))");
        return text.ToString();
    }
}
