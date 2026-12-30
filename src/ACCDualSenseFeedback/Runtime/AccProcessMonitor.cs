using System.ComponentModel;
using System.Diagnostics;
using ACCDualSenseFeedback.Telemetry;

namespace ACCDualSenseFeedback.Runtime;

// ACC and EVO both keep a named mapping alive after the game exits. A retained
// mapping is not evidence that either game is running, so feedback still needs
// a live process plus fresh physics packets. EVO is preferred when both run.
internal sealed class AccProcessMonitor : IDisposable
{
    private static readonly (string ProcessName, GameKind Game)[] Candidates =
    [
        ("AssettoCorsaEVO", GameKind.Evo),
        ("AC2-Win64-Shipping", GameKind.Acc)
    ];

    private Process? _process;
    private long _nextProbe;

    public GameKind DetectedGame { get; private set; }

    public int GetProcessId(long now)
    {
        if (now < _nextProbe)
            return _process?.Id ?? 0;

        _nextProbe = now + Stopwatch.Frequency / 4;
        if (_process is not null)
        {
            try
            {
                if (!_process.HasExited)
                    return _process.Id;
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
            {
            }
            _process.Dispose();
            _process = null;
            DetectedGame = GameKind.None;
        }

        foreach ((string processName, GameKind game) in Candidates)
        {
            foreach (Process candidate in Process.GetProcessesByName(processName))
            {
                if (_process is null)
                {
                    try
                    {
                        if (!candidate.HasExited)
                        {
                            _process = candidate;
                            DetectedGame = game;
                            continue;
                        }
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
                    {
                    }
                }
                candidate.Dispose();
            }
            if (_process is not null)
                break;
        }
        return _process?.Id ?? 0;
    }

    public void Dispose() => _process?.Dispose();
}
