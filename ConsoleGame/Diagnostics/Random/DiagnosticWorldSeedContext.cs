using ConsoleGame.Diagnostics.Models;

namespace ConsoleGame.Diagnostics.Random;

// One coordinator per evaluated simulation. It owns a root stream for private
// simulation randomness and creates replayable, independent event streams.
// Callers must supply stable event identities from generated content, not from
// combat traversal order or mutable entity IDs. Reusing a key restarts its stream.
public sealed class DiagnosticWorldSeedContext : IDisposable
{
    private readonly DiagnosticRandomContext _context;
    private readonly DiagnosticRandomContext.SimulationScope _root;
    private bool _disposed;

    public DiagnosticWorldSeedContext(DiagnosticRandomContext context, DiagnosticScenarioKey scenario, int archetypeId, CombatPolicy combatPolicy)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
        SimulationSeed = DiagnosticSeedGenerator.GenerateSharedSimulation(scenario, archetypeId, combatPolicy);
        _root = _context.BeginSimulation(SimulationSeed);
    }

    public DiagnosticScenarioKey Scenario { get; }
    public int ScenarioSeed => Scenario.ScenarioSeed;
    public int SimulationSeed { get; }
    public long DrawCount => _root.DrawCount;

    public DiagnosticScenarioKey CreateRelatedScenario(int level, string variant)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentException.ThrowIfNullOrWhiteSpace(variant);

        return new DiagnosticScenarioKey(
            Scenario.BaseSeed,
            Scenario.DiagnosticFamily,
            Scenario.AdventureMode,
            Scenario.IterationIndex,
            level,
            variant);
    }

    public DiagnosticRandomContext.SimulationScope BeginEvent(DiagnosticRandomDomain domain, params int[] eventKey)
        => BeginEvent(Scenario, domain, eventKey);

    public DiagnosticRandomContext.SimulationScope BeginEvent(DiagnosticScenarioKey scenario, DiagnosticRandomDomain domain, params int[] eventKey)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(scenario);

        if (scenario.BaseSeed != Scenario.BaseSeed ||
            scenario.DiagnosticFamily != Scenario.DiagnosticFamily ||
            scenario.AdventureMode != Scenario.AdventureMode ||
            scenario.IterationIndex != Scenario.IterationIndex)
        {
            throw new ArgumentException("Event scenario does not belong to the active shared-world simulation.", nameof(scenario));
        }

        var active = _context.Current;

        if (active == null || !ReferenceEquals(active.SimulationRoot, _root))
            throw new InvalidOperationException("The shared-world simulation is not active.");

        active.EnsureActive();

        return _context.BeginEvent(DiagnosticSeedGenerator.GenerateEvent(scenario, domain, eventKey));
    }

    public DiagnosticRandomContext.SimulationScope BeginFloorGeneration(int floorLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(floorLevel);
        return BeginEvent(DiagnosticRandomDomain.FloorGeneration, floorLevel);
    }

    public void Dispose()
    {
        if (_disposed) return;

        _root.Dispose();
        _disposed = true;
    }
}