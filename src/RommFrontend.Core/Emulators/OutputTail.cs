using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace RommFrontend.Core.Emulators;

/// <summary>Keeps the last lines an emulator printed, so the player can be told why it stopped.</summary>
public sealed class OutputTail
{
    private readonly object _gate = new();
    private readonly Queue<string> _lines = new();
    private const int Keep = 12;

    private static readonly ConditionalWeakTable<Process, OutputTail> Tails = new();

    /// <summary>Starts reading the process's output and error streams (they must be redirected) into a small ring.</summary>
    public static void Attach(Process process)
    {
        OutputTail tail = new();
        Tails.Add(process, tail);
        process.OutputDataReceived += (_, e) => tail.Add(e.Data);
        process.ErrorDataReceived += (_, e) => tail.Add(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    public static string Of(Process process) => Tails.TryGetValue(process, out OutputTail? tail) ? tail.Text() : "";

    internal void Add(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_gate)
        {
            _lines.Enqueue(line.Trim());
            while (_lines.Count > Keep) _lines.Dequeue();
        }
    }

    internal string Text()
    {
        lock (_gate) return string.Join("\n", _lines);
    }
}
