using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;

namespace ConsoleGame.Diagnostics.Random;

public sealed class DiagnosticRandomProvider(DiagnosticRandomContext context, bool allowUnscopedFallback = false) : IRandomProvider
{
    private readonly DiagnosticRandomContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public int Next()
    {
        var scope = GetScope();
        var result = (scope?.Generator ?? System.Random.Shared).Next();
        scope?.RecordDraw();
        return result;
    }

    public int Next(int maxValue)
    {
        var scope = GetScope();
        var result = (scope?.Generator ?? System.Random.Shared).Next(maxValue);
        scope?.RecordDraw();
        return result;
    }

    public int Next(int minValue, int maxValue)
    {
        var scope = GetScope();
        var result = (scope?.Generator ?? System.Random.Shared).Next(minValue, maxValue);
        scope?.RecordDraw();
        return result;
    }

    public double NextDouble()
    {
        var scope = GetScope();
        var result = (scope?.Generator ?? System.Random.Shared).NextDouble();
        scope?.RecordDraw();
        return result;
    }

    private DiagnosticRandomContext.SimulationScope? GetScope()
    {
        var scope = _context.Current;
        if (scope != null)
        {
            scope.EnsureActive();
            return scope;
        }

        if (!allowUnscopedFallback)
            throw new InvalidOperationException("No active diagnostic random scope. Call BeginSimulation before consuming random values.");

        return null;
    }
}
