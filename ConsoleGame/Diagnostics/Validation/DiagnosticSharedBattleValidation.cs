using ConsoleGame.Diagnostics.Random;

namespace ConsoleGame.Diagnostics.Validation;

// Shared event seeds must match across archetypes and scaling configurations.
// Shared content must match within the applicable scaling contract.
// Archetype-specific content and sample coverage must match within equivalent
// archetype and scaling configurations. Combat outcomes are not compared.
public sealed class DiagnosticSharedBattleValidation
{
    private readonly Dictionary<(DiagnosticScenarioKey Scenario, string Event), EventSeedObservation> _eventSeeds = new();

    private readonly Dictionary<(DiagnosticScenarioKey Scenario, string Event, bool Normalized), SharedObservation> _shared = new();

    private readonly Dictionary<(DiagnosticScenarioKey Scenario, string Event, int Archetype, decimal ScalingWeight),
        DiagnosticWorldFingerprintResult> _archetypeSpecific = new();

    private readonly Dictionary<(DiagnosticScenarioKey Scenario, decimal ScalingWeight),
        HashSet<(string Event, DiagnosticWorldFingerprintScope Scope)>> _fixedCoverage = new();

    private readonly Dictionary<(DiagnosticScenarioKey Scenario, int Archetype, decimal ScalingWeight),
        HashSet<(string Event, DiagnosticWorldFingerprintScope Scope)>> _archetypeCoverage = new();

    private long _samples;
    private long _sharedMatches;
    private long _archetypeSpecificMatches;
    private long _eventSeedMatches;
    private long _crossArchetypeEventSeedMatches;
    private long _crossArchetypeSharedMatches;
    private long _crossArchetypeOpponents;
    private long _fixedCoverageMatches;
    private long _archetypeCoverageMatches;
    private long _variablePopulationSamples;

    private sealed class EventSeedObservation(DiagnosticWorldFingerprintResult result, int archetypeId)
    {
        internal int EventSeed { get; } = result.EventSeed;
        internal DiagnosticRandomDomain Domain { get; } = result.Domain;
        internal HashSet<int> Archetypes { get; } = [archetypeId];
    }

    private sealed class SharedObservation(DiagnosticWorldFingerprintResult result, int archetypeId)
    {
        internal DiagnosticWorldFingerprintResult Result { get; } = result;
        internal HashSet<int> Archetypes { get; } = [archetypeId];
    }

    public void Observe(DiagnosticWorldFingerprintResult result, int archetypeId, string configuration, decimal scalingWeight = 0M)
    {
        ArgumentNullException.ThrowIfNull(result);

        ValidateContext(archetypeId, configuration, scalingWeight);
        ValidateFingerprintMetadata(result, archetypeId, scalingWeight);
        ValidateEventSeed(result, archetypeId, configuration);

        switch (result.Scope)
        {
            case DiagnosticWorldFingerprintScope.SharedWorld:
                ObserveShared(result, archetypeId, configuration, scalingWeight);
                break;

            case DiagnosticWorldFingerprintScope.ArchetypeSpecific:
                ObserveArchetypeSpecific(result, archetypeId, configuration, scalingWeight);
                break;

            default:
                throw new InvalidOperationException($"Unsupported fingerprint scope: {result.Scope}.");
        }
    }

    private static void ValidateContext(int archetypeId, string configuration, decimal scalingWeight)
    {
        if (archetypeId <= 0)
            throw new ArgumentOutOfRangeException(nameof(archetypeId));

        ArgumentException.ThrowIfNullOrWhiteSpace(configuration);

        if (scalingWeight < 0M || scalingWeight > 1M)
            throw new ArgumentOutOfRangeException(nameof(scalingWeight));
    }

    private static void ValidateFingerprintMetadata(DiagnosticWorldFingerprintResult result, int archetypeId, decimal scalingWeight)
    {
        if (result.FingerprintVersion != DiagnosticWorldFingerprintHelper.Version ||
            result.SeedVersion != DiagnosticSeedGenerator.SharedVersion)
            throw new InvalidOperationException("Unexpected world fingerprint or seed version.");

        if (string.IsNullOrWhiteSpace(result.EventIdentity) || string.IsNullOrWhiteSpace(result.Fingerprint))
            throw new InvalidOperationException("Missing world fingerprint identity or digest.");

        switch (result.Scope)
        {
            case DiagnosticWorldFingerprintScope.SharedWorld:
                if (result.ArchetypeId.HasValue || result.ScalingWeight.HasValue)
                    throw new InvalidOperationException("Shared-world fingerprints cannot contain archetype-specific metadata.");
                break;

            case DiagnosticWorldFingerprintScope.ArchetypeSpecific:
                if (result.ArchetypeId != archetypeId ||
                    !result.ScalingWeight.HasValue ||
                    result.ScalingWeight.Value != scalingWeight)
                    throw new InvalidOperationException($"Invalid archetype-specific fingerprint metadata: expected archetype={archetypeId}, scaling={scalingWeight}; actual archetype={result.ArchetypeId}, scaling={result.ScalingWeight}.");
                break;

            default:
                throw new InvalidOperationException($"Unsupported fingerprint scope: {result.Scope}.");
        }
    }

    private void ValidateEventSeed(DiagnosticWorldFingerprintResult result, int archetypeId, string configuration)
    {
        var key = (result.Scenario, result.EventIdentity);

        if (!_eventSeeds.TryGetValue(key, out var expected))
        {
            _eventSeeds.Add(key, new EventSeedObservation(result, archetypeId));
            return;
        }

        if (expected.EventSeed != result.EventSeed || expected.Domain != result.Domain)
            throw new InvalidOperationException($"Shared battle event seed mismatch: {result.Scenario}, event={result.EventIdentity}, {configuration}, expected={expected.EventSeed}, actual={result.EventSeed}.");

        _eventSeedMatches++;

        // Count each additional archetype only once per event, regardless of
        // fingerprint scope or repeated preparation and battle observations.
        if (expected.Archetypes.Add(archetypeId))
            _crossArchetypeEventSeedMatches++;
    }

    private void ObserveShared(DiagnosticWorldFingerprintResult result, int archetypeId, string configuration, decimal scalingWeight)
    {
        // Normalized generation records complete state, whereas scaled
        // generation may record only the shared portion of that state.
        var key = (result.Scenario, result.EventIdentity, scalingWeight == 0M);

        if (!_shared.TryGetValue(key, out var expected))
        {
            _shared.Add(key, new SharedObservation(result, archetypeId));
            return;
        }

        if (expected.Result.Fingerprint != result.Fingerprint)
            throw new InvalidOperationException($"Shared battle mismatch: {result.Scenario}, event={result.EventIdentity}, archetype={archetypeId}, scaling={scalingWeight}, {configuration}, expected={expected.Result.Fingerprint}, actual={result.Fingerprint}.");

        _sharedMatches++;

        if (!expected.Archetypes.Add(archetypeId))
            return;

        _crossArchetypeSharedMatches++;

        if (result.Domain == DiagnosticRandomDomain.OpponentGeneration)
            _crossArchetypeOpponents++;
    }

    private void ObserveArchetypeSpecific(DiagnosticWorldFingerprintResult result, int archetypeId, string configuration, decimal scalingWeight)
    {
        var key = (result.Scenario, result.EventIdentity, archetypeId, scalingWeight);

        if (!_archetypeSpecific.TryGetValue(key, out var expected))
        {
            _archetypeSpecific.Add(key, result);
            return;
        }

        if (expected.Fingerprint != result.Fingerprint)
            throw new InvalidOperationException($"Archetype-specific battle mismatch: {result.Scenario}, event={result.EventIdentity}, archetype={archetypeId}, scaling={scalingWeight}, {configuration}, expected={expected.Fingerprint}, actual={result.Fingerprint}.");

        _archetypeSpecificMatches++;
    }

    public void CompleteSample(DiagnosticScenarioKey scenario, IReadOnlyList<DiagnosticWorldFingerprintResult> observations,
        int archetypeId, string configuration, decimal scalingWeight = 0M, bool allowPopulationVariation = false)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(observations);

        ValidateContext(archetypeId, configuration, scalingWeight);

        if (allowPopulationVariation && scalingWeight == 0M)
            throw new InvalidOperationException("Normalized shared battle samples cannot allow scaling-dependent population variation.");

        var keys = new HashSet<(string Event, DiagnosticWorldFingerprintScope Scope)>();

        foreach (var observation in observations)
        {
            if (observation.Scenario != scenario ||
                !keys.Add((observation.EventIdentity, observation.Scope)))
                throw new InvalidOperationException("Invalid shared battle sample coverage.");

            ValidateFingerprintMetadata(observation, archetypeId, scalingWeight);
        }

        if (keys.Count == 0)
            throw new InvalidOperationException("Invalid shared battle sample coverage.");

        ValidateArchetypeCoverage(scenario, keys, archetypeId, configuration, scalingWeight);

        if (allowPopulationVariation)
            _variablePopulationSamples++;
        else
            ValidateFixedCoverage(scenario, keys, configuration, scalingWeight);

        foreach (var observation in observations)
            Observe(observation, archetypeId, configuration, scalingWeight);

        _samples++;
    }

    private void ValidateFixedCoverage(DiagnosticScenarioKey scenario,
        HashSet<(string Event, DiagnosticWorldFingerprintScope Scope)> keys, string configuration, decimal scalingWeight)
    {
        var key = (scenario, scalingWeight);

        if (!_fixedCoverage.TryGetValue(key, out var expected))
        {
            _fixedCoverage.Add(key, keys);
            return;
        }

        if (!expected.SetEquals(keys))
            throw new InvalidOperationException($"Shared battle fixed-population coverage mismatch: {scenario}, scaling={scalingWeight}, {configuration}, expected={expected.Count}, actual={keys.Count}.");

        _fixedCoverageMatches++;
    }

    private void ValidateArchetypeCoverage(DiagnosticScenarioKey scenario,
        HashSet<(string Event, DiagnosticWorldFingerprintScope Scope)> keys, int archetypeId, string configuration, decimal scalingWeight)
    {
        var key = (scenario, archetypeId, scalingWeight);

        if (!_archetypeCoverage.TryGetValue(key, out var expected))
        {
            _archetypeCoverage.Add(key, keys);
            return;
        }

        if (!expected.SetEquals(keys))
            throw new InvalidOperationException($"Shared battle archetype coverage mismatch: {scenario}, archetype={archetypeId}, scaling={scalingWeight}, {configuration}, expected={expected.Count}, actual={keys.Count}.");

        _archetypeCoverageMatches++;
    }

    public void WriteSummary(string family, int level)
    {
        var status = _crossArchetypeSharedMatches > 0
            ? "PASSED"
            : _crossArchetypeEventSeedMatches > 0
                ? "SEED MATCHES ONLY"
                : "NO PAIRED EVENTS";

        Console.WriteLine(
            $"SHARED {family} VALIDATION | Level={level} | Samples={_samples} | " +
            $"UniqueEvents={_eventSeeds.Count} | " +
            $"UniqueSharedObservations={_shared.Count} | " +
            $"UniqueArchetypeSpecificObservations={_archetypeSpecific.Count} | " +
            $"MatchedRepeatObservations={_sharedMatches + _archetypeSpecificMatches} | " +
            $"SharedMatches={_sharedMatches} | " +
            $"ArchetypeSpecificMatches={_archetypeSpecificMatches} | " +
            $"EventSeedMatches={_eventSeedMatches} | " +
            $"CrossArchetypeEventSeedMatches={_crossArchetypeEventSeedMatches} | " +
            $"CrossArchetypeSharedMatches={_crossArchetypeSharedMatches} | " +
            $"CrossArchetypeOpponentMatches={_crossArchetypeOpponents} | " +
            $"FixedCoverageMatches={_fixedCoverageMatches} | " +
            $"ArchetypeCoverageMatches={_archetypeCoverageMatches} | " +
            $"VariablePopulationSamples={_variablePopulationSamples} | " +
            $"Status={status}");
    }
}
