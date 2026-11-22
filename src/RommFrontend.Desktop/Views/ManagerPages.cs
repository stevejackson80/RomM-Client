using RommFrontend.Desktop.Services;
using RommFrontend.Core;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// The pages that manage emulators: one per platform (opened by Options on a platform), listing every emulator that can play it
/// to install, update, remove or choose, with that platform's settings above; and one per emulator (from the Emulators page),
/// which for RetroArch lists its cores.
/// </summary>
internal static class ManagerPages
{
    // ------------------------------------------------------------------ wording (pure, tested)

    /// <summary>What a row of the list says about an emulator or core: whether it is used for the platform, and whether it is installed.</summary>
    public static string Status(bool inUse, bool installed, DateTimeOffset? since, string size, string? version = null) =>
        (inUse ? "In use · " : "") + (installed
            ? "Installed" + (string.IsNullOrEmpty(version) ? "" : " · " + version) + (since is { } d ? $" · {d.LocalDateTime:d MMM yyyy}" : "")
            : "Not installed · " + size);

    public static string RemoveText(string name, bool isCore) => isCore
        ? $"{name} will be taken off this computer. Your saves are kept, and it is downloaded again the next time a game needs it."
        : $"{name} will be taken off this computer, with the settings the app wrote for it. Your saves and resume points are kept, and it is downloaded again the next time a game needs it.";

    // ------------------------------------------------------------------ a platform

    public static ActionsPage ForPlatform(AppServices svc, MainWindow host, string slug, string title, Action? changed = null) =>
        new($"{title} · emulators", "These apply to every game here unless a game has its own choice.", () => PlatformSections(svc, host, slug, title, changed), back: host.GoBack);

    private static IReadOnlyList<PageSection> PlatformSections(AppServices svc, MainWindow host, string slug, string title, Action? changed)
    {
        IReadOnlyList<EmulatorChoiceInfo> valid = EmulatorCatalog.ChoicesFor(slug, svc.Emulators.Host);
        EmulatorChoiceInfo? inUse = EmulatorCatalog.Resolve(slug, null, svc.Settings.EmulatorForPlatform(slug), svc.Emulators.Host);
        EmulatorDefinition? emulator = inUse?.Emulator;

        List<PageRow> settings = new();
        EmulatorDefinition? resumeEmulator = ResumeMenu.EmulatorFor(svc, slug);
        ResumeChoice choice = svc.Settings.ResumeForPlatform(slug);
        ResumeStatus resume = ResumePolicy.Resolve(svc.Settings, resumeEmulator, svc.Emulators.Host, slug, -1);
        settings.Add(new("play", "Resume points", () => ResumeMenu.PlatformValue(resume, choice), async () =>
        {
            if (!resume.Available)
            {
                await host.ChoiceAsync("Resume points aren't available", ResumeMenu.WhyNot(resume), "OK");
                return;
            }
            int chosen = await host.ShowMenuAsync("Resume points", ResumeMenu.PlatformChoices(choice), ResumeMenu.Explain(resume));
            if (chosen < 0) return;
            svc.Settings.SetResumeForPlatform(slug, ResumeMenu.Choices[chosen]);
            svc.SaveSettings();
        }));
        settings.Add(new("menu", "Controls", () => ControlsValue(svc, host, slug), () => ControlsAsync(svc, host, slug, title, emulator)));
        if (emulator is not null)
        {
            EmulatorSettingsMenu menus = new(svc, host);
            if (menus.OptionsRowValue(emulator, slug, 0) is not null)
                settings.Add(new("menu", "Emulator options", () => menus.OptionsRowValue(emulator, slug, 0), () => menus.ShowOptionsAsync(emulator, slug, 0, title)));
            settings.Add(new("menu", "Extra arguments", () => menus.TextRowValue(emulator, slug, 0), () => menus.EditTextAsync(emulator, slug, 0, null, title)));
        }

        List<PageRow> emulators = new();
        foreach (EmulatorChoiceInfo c in valid)
        {
            EmulatorChoiceInfo info = c;
            bool current = inUse is not null && inUse.Choice == info.Choice;
            emulators.Add(new(current ? "check" : "play", info.IsDefault ? info.Label + " · default" : info.Label,
                () => Status(current, svc.Emulators.IsInstalled(info.Emulator, info.Choice.Core), svc.Emulators.InstalledSince(info.Emulator, info.Choice.Core),
                    svc.Emulators.DownloadSize(new EmulatorRequirement(info.Emulator, slug, info.Choice.Core, false)), svc.Emulators.InstalledVersion(info.Emulator, info.Choice.Core)),
                () => EmulatorActionsAsync(svc, host, info, slug, title, current, changed)));
        }
        if (valid.Count == 0) emulators.Add(new("play", "No emulator for this system on this computer", null, () => Task.CompletedTask));

        return [new("Platform settings", settings), new("Emulators that can play it", emulators)];
    }

    /// <summary>The value beside "Controls": who sets the controller up, and for Custom how much was changed.</summary>
    internal static string ControlsValue(AppServices svc, MainWindow host, string slug) =>
        svc.Settings.ControllerModeFor(slug) == ControllerMode.Custom
            ? "Custom \u00b7 " + ControllerConfigDialog.Summary(ControllerMap.Changed(svc.Settings, host.ActivePad, slug), host.ActivePad is not null)
            : ControllerModes.Label(ControllerMode.EmulatorOwn);

    /// <summary>
    /// Choose who sets the controller up for this platform: the emulator itself (the default), or the app (Custom, where each control can be
    /// remapped). Choosing Custom goes straight to the controller screen.
    /// </summary>
    private static async Task ControlsAsync(AppServices svc, MainWindow host, string slug, string title, EmulatorDefinition? emulator)
    {
        ControllerMode mode = svc.Settings.ControllerModeFor(slug);
        List<MenuEntry> entries = new()
        {
            new(mode == ControllerMode.EmulatorOwn ? "check" : "play", "Emulator's own (default)", "It reads the controller itself"),
            new(mode == ControllerMode.Custom ? "check" : "play", "Custom", "RomM Client maps it; remap as you like"),
        };
        if (mode == ControllerMode.Custom) entries.Add(new("menu", "Change the controls"));
        int pick = await host.ShowMenuAsync("Controls", entries,
            $"{title} \u00b7 {ControllerModes.Explain(ControllerMode.EmulatorOwn)}\n{ControllerModes.Explain(ControllerMode.Custom)}");
        if (pick < 0) return;
        if (pick == 0)
        {
            svc.Settings.SetControllerMode(slug, ControllerMode.EmulatorOwn);
            svc.SaveSettings();
            return;
        }
        if (pick == 1 && mode != ControllerMode.Custom)
        {
            svc.Settings.SetControllerMode(slug, ControllerMode.Custom);
            svc.SaveSettings();
        }
        await host.ShowControllerConfigAsync(slug, title, emulator?.ShortName, emulator is null || ControllerSupport.Uses(emulator.Id));
    }

    /// <summary>The value beside the RetroArch-wide Controls row: one mode when every platform has it, otherwise how many are Custom.</summary>
    internal static string AllControlsValue(AppServices svc)
    {
        (int custom, int total) = svc.Emulators.RetroArchControlsCount();
        return custom == 0 ? ControllerModes.Label(ControllerMode.EmulatorOwn)
            : custom == total ? ControllerModes.Label(ControllerMode.Custom)
            : $"Mixed \u00b7 {custom} of {total} platforms Custom";
    }

    /// <summary>Flips every platform RetroArch plays between the emulator's own controls and Custom; it does not touch how any control is mapped.</summary>
    private static async Task AllControlsAsync(AppServices svc, MainWindow host)
    {
        (int custom, int total) = svc.Emulators.RetroArchControlsCount();
        List<MenuEntry> entries = new()
        {
            new(custom == 0 ? "check" : "play", "Emulator's own (default)", "RetroArch finds the controller itself"),
            new(custom == total ? "check" : "play", "Custom", "RomM Client maps it"),
        };
        int pick = await host.ShowMenuAsync("Controls for every RetroArch platform", entries,
            $"Applies to the {total} platforms RetroArch plays (one played by another emulator is not changed). " +
            "It only switches each between the two: what you have remapped for a platform is kept, and each platform's manager page can still be set on its own.");
        if (pick < 0) return;
        svc.Emulators.SetRetroArchControls(pick == 0 ? ControllerMode.EmulatorOwn : ControllerMode.Custom);
    }

    /// <summary>What can be done with one emulator (or core) for a platform: use it, install it, update it, take it off.</summary>
    private static async Task EmulatorActionsAsync(AppServices svc, MainWindow host, EmulatorChoiceInfo info, string slug, string title, bool inUse, Action? changed)
    {
        EmulatorRequirement req = new(info.Emulator, slug, info.Choice.Core, false);
        bool installed = svc.Emulators.IsInstalled(info.Emulator, info.Choice.Core);
        List<(string Key, MenuEntry Entry)> entries = new();
        if (!inUse) entries.Add(("use", new("check", "Use for " + title)));
        if (!installed) entries.Add(("install", new("download", "Install", svc.Emulators.DownloadSize(req))));
        else
        {
            entries.Add(("update", new("download", "Check for an update")));
            entries.Add(("remove", new("power", "Remove", null, Danger: true)));
        }
        if (entries.Count == 0) return;
        int pick = await host.ShowMenuAsync(info.Label, entries.Select(e => e.Entry).ToList(), title);
        if (pick < 0) return;
        switch (entries[pick].Key)
        {
            case "use": await new EmulatorChoiceMenu(svc, host).SetForPlatformAsync(slug, info.Choice.Key); break;
            case "install": await InstallAsync(svc, host, req, info.Label, title); break;
            case "update": await host.EmulatorUpdates.CheckPlatformAsync(slug, title, req with { Installed = true }, onlyThis: true); break;
            case "remove": await RemoveAsync(svc, host, info.Emulator, info.Choice.Core, info.Label); break;
        }
        changed?.Invoke();
    }

    // ------------------------------------------------------------------ one emulator

    public static ActionsPage ForEmulator(AppServices svc, MainWindow host, EmulatorDefinition e) =>
        new(e.Name, e.IsRetroArch ? "The frontend and the cores it plays systems with." : "Install, update or remove it.", () => EmulatorSections(svc, host, e), back: host.GoBack);

    private static IReadOnlyList<PageSection> EmulatorSections(AppServices svc, MainWindow host, EmulatorDefinition e)
    {
        PageRow RowFor(string label, string? core)
        {
            EmulatorRequirement req = new(e, "", core, false);
            return new(core is null ? "play" : "menu", label,
                () => Status(false, svc.Emulators.IsInstalled(e, core), svc.Emulators.InstalledSince(e, core), core is null ? e.ApproxSizeFor(svc.Emulators.Host) : svc.Emulators.DownloadSize(req), svc.Emulators.InstalledVersion(e, core)),
                () => EmulatorOnlyActionsAsync(svc, host, e, core, label));
        }
        List<PageSection> sections = new();
        if (e.IsRetroArch)
        {
            // One switch for every platform RetroArch plays: the emulator's own controls (RetroArch finds the pad itself) or Custom (this app maps it).
            sections.Add(new(null, [new PageRow("menu", "Controls for every RetroArch platform", () => AllControlsValue(svc), () => AllControlsAsync(svc, host))]));
        }
        sections.Add(new(null, [RowFor(e.Name, null)]));
        if (e.IsRetroArch)
        {
            List<string> cores = PlatformCatalog.RetroArchCoreOptions.Values.SelectMany(c => c).Distinct()
                .OrderBy(c => PlatformCatalog.CoreLabel(c), StringComparer.OrdinalIgnoreCase).ToList();
            sections.Add(new("Cores", cores.Select(c => RowFor(PlatformCatalog.CoreLabel(c), c)).ToList()));
        }
        return sections;
    }

    private static async Task EmulatorOnlyActionsAsync(AppServices svc, MainWindow host, EmulatorDefinition e, string? core, string label)
    {
        bool installed = svc.Emulators.IsInstalled(e, core);
        List<(string, MenuEntry)> entries = installed
            ? new List<(string, MenuEntry)> { ("update", new("download", "Check for an update")), ("remove", new("power", "Remove", null, Danger: true)) }
            : [("install", new("download", "Install", svc.Emulators.DownloadSize(new EmulatorRequirement(e, "", core, false))))];
        int pick = await host.ShowMenuAsync(label, entries.Select(x => x.Item2).ToList(), null);
        if (pick < 0) return;
        switch (entries[pick].Item1)
        {
            case "install": await InstallAsync(svc, host, new EmulatorRequirement(e, "", core, false), label, label); break;
            case "update": await host.EmulatorUpdates.CheckPlatformAsync("", label, new EmulatorRequirement(e, "", core, true), onlyThis: true); break;
            case "remove": await RemoveAsync(svc, host, e, core, label); break;
        }
    }

    // ------------------------------------------------------------------ install and remove

    private static async Task InstallAsync(AppServices svc, MainWindow host, EmulatorRequirement req, string label, string forWhat)
    {
        int go = await host.ChoiceAsync("Install " + label + "?",
            $"{label} ({svc.Emulators.DownloadSize(req)}) will be downloaded from its official source and set up.", 0, ["Install", "Cancel"]);
        if (go != 0) return;
        using (ProgressDialog install = host.BeginProgress($"Installing {req.Emulator.Name}"))
        {
            try { await svc.Emulators.InstallAsync(req, install, install.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                install.Dispose();
                await host.ShowProblemAsync("Couldn't install the emulator", ex.Message, new ProblemInfo(forWhat, label));
                return;
            }
            install.Dispose();
            await host.ChoiceAsync("Installed", $"{label} is ready.", "OK");
        }
    }

    private static async Task RemoveAsync(AppServices svc, MainWindow host, EmulatorDefinition e, string? core, string label)
    {
        if (host.GameRunning)
        {
            await host.ChoiceAsync("A game is running", "Close it before taking an emulator off this computer.", "OK");
            return;
        }
        int go = await host.ChoiceAsync("Remove " + label + "?", RemoveText(label, core is not null), 1, ["Remove", "Cancel"]);
        if (go != 0) return;
        try { svc.Emulators.Uninstall(e, core); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await host.ShowProblemAsync("Couldn't remove it", ex.Message, new ProblemInfo(label, label));
        }
    }
}
