using System.Runtime.CompilerServices;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// Keeps the tests off the real internet. A window that checks for updates would ask the real releases list, and whenever a release newer
/// than the test build was out it covered the screen with its question, so tests failed at random after each release (twice so far).
/// </summary>
internal static class NoRealNetwork
{
    [ModuleInitializer]
    internal static void Init() => UpdateFlow.DefaultCheck = _ => Task.FromResult<UpdateInfo?>(null);
}
