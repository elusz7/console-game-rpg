
using System.Diagnostics;
using ConsoleGame.Diagnostics.Profiling;

namespace ConsoleGame.Diagnostics.Reporting;

public sealed class DiagnosticProgressReporter
{
    private readonly string _diagnosticName;
    private readonly int _total;
    private readonly int _reportInterval;
    private readonly Action<string>? _progress;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    private int _completed;

    public DiagnosticProgressReporter(string diagnosticName, int total, Action<string>? progress = null, int reportInterval = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(diagnosticName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(total);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(reportInterval);

        _diagnosticName = diagnosticName;
        _total = total;
        _progress = progress;
        _reportInterval = reportInterval;
    }

    public int Completed => _completed;
    public int Total => _total;

    public void Advance(string? detail = null)
    {
        if (_completed >= _total)
            throw new InvalidOperationException("Diagnostic progress exceeds the expected total.");

        _completed++;

        if (_progress == null) return;

        if (_completed != 1 && _completed != _total && _completed % _reportInterval != 0)
            return;

        using var timing = DiagnosticProfiler.Measure(ProfileArea.DiagnosticProgressReporting);

        var percentage = 100M * _completed / _total;
        var elapsed = _stopwatch.Elapsed;
        var averageSeconds = elapsed.TotalSeconds / _completed;
        var remaining = TimeSpan.FromSeconds(averageSeconds * (_total - _completed));

        var message = $"[{_diagnosticName}] {_completed:N0}/{_total:N0} ({percentage:F1}%)";

        if (!string.IsNullOrWhiteSpace(detail))
            message += $" | {detail}";

        message += $" | Elapsed: {elapsed:hh\\:mm\\:ss} | ETA: {remaining:hh\\:mm\\:ss}";

        _progress(message);
    }

    public void Report(string message)
    {
        if (_progress == null) return;

        using var timing = DiagnosticProfiler.Measure(ProfileArea.DiagnosticProgressReporting);

        _progress($"[{_diagnosticName}] {message}");
    }
}
