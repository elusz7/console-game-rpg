using ConsoleGame.Diagnostics.Models;

namespace ConsoleGame.Diagnostics.Random;

// Scenario identity contains only shared experimental inputs, not the evaluated
// archetype, combat policy, purchasing strategy, or requested iteration count.
// DiagnosticFamily and Variant are stable, case-sensitive identifiers.
public sealed record DiagnosticScenarioKey
{
    public DiagnosticScenarioKey(int baseSeed, string diagnosticFamily, AdventureMode? adventureMode, int iterationIndex, int level = 0, string variant = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(diagnosticFamily);
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentOutOfRangeException.ThrowIfNegative(iterationIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        if (adventureMode.HasValue && !Enum.IsDefined(adventureMode.Value)) throw new ArgumentOutOfRangeException(nameof(adventureMode));

        BaseSeed = baseSeed;
        DiagnosticFamily = diagnosticFamily;
        AdventureMode = adventureMode;
        IterationIndex = iterationIndex;
        Level = level;
        Variant = variant;
    }

    public int BaseSeed { get; }
    public string DiagnosticFamily { get; }
    public AdventureMode? AdventureMode { get; }
    public int IterationIndex { get; }
    // Zero denotes a whole-world scenario. Positive values identify level-local trials.
    public int Level { get; }
    public string Variant { get; }

    public int ScenarioSeed => DiagnosticSeedGenerator.GenerateScenario(this);
}
