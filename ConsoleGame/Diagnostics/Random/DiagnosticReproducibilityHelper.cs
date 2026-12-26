using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;

namespace ConsoleGame.Diagnostics.Random;

// One instance per simulation. Record observations in execution order, not report order.
public sealed class DiagnosticReproducibilityHelper : IDisposable
{
    public const int Version = 3;
    public const int SharedVersion = 3;
    private readonly IncrementalHash _hash;
    private readonly DiagnosticCanonicalJsonWriter _canonicalWriter;
    private bool _finished;
    private bool _disposed;
    private long _observationCount;

    public DiagnosticReproducibilityHelper(int baseSeed, AdventureMode adventureMode, int archetypeId, CombatPolicy combatPolicy, int iterationIndex, int simulationSeed)
    : this(baseSeed, adventureMode, archetypeId, combatPolicy, iterationIndex, simulationSeed, null) { }

public DiagnosticReproducibilityHelper(int baseSeed, AdventureMode adventureMode, int archetypeId, CombatPolicy combatPolicy, int iterationIndex, int simulationSeed, DiagnosticScenarioKey? scenario, decimal? scalingWeight = null, string? simulationConfiguration = null)
{
    if (scenario != null && (scenario.BaseSeed != baseSeed || scenario.AdventureMode != adventureMode || scenario.IterationIndex != iterationIndex))
        throw new ArgumentException("Scenario identity does not match the simulation metadata.", nameof(scenario));

    if (scalingWeight is < 0M or > 1M)
        throw new ArgumentOutOfRangeException(nameof(scalingWeight));

    if (simulationConfiguration != null)
        ArgumentException.ThrowIfNullOrWhiteSpace(simulationConfiguration);

    var expectedSeed = scenario == null
        ? DiagnosticSeedGenerator.Generate(baseSeed, adventureMode, archetypeId, combatPolicy, iterationIndex)
        : DiagnosticSeedGenerator.GenerateSharedSimulation(scenario, archetypeId, combatPolicy);

    if (simulationSeed != expectedSeed)
        throw new ArgumentException("Simulation seed does not match its stable identifiers.", nameof(simulationSeed));

    _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    _canonicalWriter = new DiagnosticCanonicalJsonWriter();

    Scenario = scenario;
    BaseSeed = baseSeed;
    AdventureMode = adventureMode;
    ArchetypeId = archetypeId;
    CombatPolicy = combatPolicy;
    IterationIndex = iterationIndex;
    SimulationSeed = simulationSeed;
    ScalingWeight = scalingWeight;
    SimulationConfiguration = simulationConfiguration;

    AppendText("CombatEnduranceFingerprint");
    AppendText(FingerprintVersion.ToString(CultureInfo.InvariantCulture));
    AppendText(SeedVersion.ToString(CultureInfo.InvariantCulture));
    AppendText(simulationSeed.ToString(CultureInfo.InvariantCulture));
    AppendText(baseSeed.ToString(CultureInfo.InvariantCulture));
    AppendText(adventureMode.ToString());
    AppendText(archetypeId.ToString(CultureInfo.InvariantCulture));
    AppendText(combatPolicy.ToString());
    AppendText(iterationIndex.ToString(CultureInfo.InvariantCulture));

    AppendText("scaling-weight");
    AppendText(scalingWeight.HasValue
        ? scalingWeight.Value.ToString("G29", CultureInfo.InvariantCulture)
        : "unspecified");

    AppendText("simulation-configuration");
    AppendText(simulationConfiguration ?? "unspecified");

    if (scenario != null)
        DiagnosticSeedGenerator.AppendIdentity(_hash, scenario, DiagnosticRandomDomain.Simulation, [], "ConsoleGame.SharedSimulationFingerprint");
}

    public DiagnosticScenarioKey? Scenario { get; }
    public int FingerprintVersion => Scenario == null ? Version : SharedVersion;
    public int SeedVersion => Scenario == null ? DiagnosticSeedGenerator.Version : DiagnosticSeedGenerator.SharedVersion;
    public int BaseSeed { get; }
    public AdventureMode AdventureMode { get; }
    public int ArchetypeId { get; }
    public CombatPolicy CombatPolicy { get; }
    public int IterationIndex { get; }
    public int SimulationSeed { get; }
    public decimal? ScalingWeight { get; }
    public string? SimulationConfiguration { get; }
    public long ObservationCount => _observationCount;

    // Use detached, explicitly selected gameplay values. Do not pass live entities,
    // timestamps, runtime IDs, unordered sets, or profiling/reporting metadata.
    public void Record<T>(string category, T observation)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.FingerprintRecord, allocations: true);
        EnsureWritable();
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        JsonDocument serialized;
        using (DiagnosticProfiler.Measure(ProfileArea.FingerprintSerialize, allocations: true))
            serialized = JsonSerializer.SerializeToDocument(observation);
        using var document = serialized;
        ReadOnlySpan<byte> canonical;
        using (DiagnosticProfiler.Measure(ProfileArea.FingerprintCanonicalize, allocations: true))
            canonical = _canonicalWriter.Write(document.RootElement);

        using (DiagnosticProfiler.Measure(ProfileArea.FingerprintHash, allocations: true))
        {
            AppendText("observation");
            AppendText(category);
            AppendBytes(canonical);
        }
        _observationCount = checked(_observationCount + 1);
        DiagnosticProfiler.Add(ProfileCount.FingerprintObservations);
        DiagnosticProfiler.Add(ProfileCount.FingerprintCanonicalBytes, canonical.Length);
    }

    public void RecordFailure(EncounterFailureSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        // The failure model contains detached observations. Callers must ensure
        // nested identifiers and collection order are stable across executions.
        Record("encounter-failure", snapshot);
    }

    public DiagnosticReproducibilityResult Complete(int floorsCleared, string outcome, long randomDrawCount)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.FingerprintFinalize, allocations: true);
        EnsureWritable();
        ArgumentOutOfRangeException.ThrowIfNegative(floorsCleared);
        ArgumentOutOfRangeException.ThrowIfNegative(randomDrawCount);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);

        AppendText("final");
        AppendText(floorsCleared.ToString(CultureInfo.InvariantCulture));
        AppendText(outcome);
        AppendText(randomDrawCount.ToString(CultureInfo.InvariantCulture));
        AppendText(_observationCount.ToString(CultureInfo.InvariantCulture));

        var fingerprint = Convert.ToHexString(_hash.GetHashAndReset());
        _finished = true;

        return new DiagnosticReproducibilityResult(FingerprintVersion, SeedVersion, BaseSeed, AdventureMode, ArchetypeId, CombatPolicy, IterationIndex, SimulationSeed, randomDrawCount, floorsCleared, outcome, _observationCount, fingerprint)
        {
            Scenario = Scenario,
            ScalingWeight = ScalingWeight,
            SimulationConfiguration = SimulationConfiguration
        };
    }
    
    public static void WriteResult(TextWriter writer, DiagnosticReproducibilityResult result)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Scenario != null)
            writer.WriteLine("SHARED SCENARIO | " + JsonSerializer.Serialize(result.Scenario));

        writer.WriteLine(FormattableString.Invariant($"SIMULATION CONFIGURATION | ScalingWeight={result.ScalingWeight?.ToString("G29", CultureInfo.InvariantCulture) ?? "Unspecified"} | Configuration={result.SimulationConfiguration ?? "Unspecified"}"));

        writer.WriteLine(FormattableString.Invariant($"REPRODUCIBILITY | FingerprintVersion={result.FingerprintVersion} | SeedVersion={result.SeedVersion} | BaseSeed={result.BaseSeed} | Mode={result.AdventureMode} | ArchetypeId={result.ArchetypeId} | Policy={result.CombatPolicy} | IterationIndex={result.IterationIndex} | Seed={result.SimulationSeed} | Draws={result.RandomDrawCount} | FloorsCleared={result.FloorsCleared} | Outcome={result.Outcome} | Observations={result.ObservationCount} | SHA256={result.Fingerprint}"));
    }
    
    private void AppendText(string value) => AppendBytes(Encoding.UTF8.GetBytes(value));

    private void AppendBytes(ReadOnlySpan<byte> value)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, value.Length);
        _hash.AppendData(length);
        _hash.AppendData(value);
    }

    private void EnsureWritable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_finished) throw new InvalidOperationException("The reproducibility fingerprint has already been completed.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _canonicalWriter.Dispose();
        _hash.Dispose();
        _disposed = true;
    }
}

public sealed record DiagnosticReproducibilityResult(int FingerprintVersion, int SeedVersion, int BaseSeed, AdventureMode AdventureMode, int ArchetypeId, CombatPolicy CombatPolicy, int IterationIndex, int SimulationSeed, long RandomDrawCount, int FloorsCleared, string Outcome, long ObservationCount, string Fingerprint)
{
    public DiagnosticScenarioKey? Scenario { get; init; }
    public decimal? ScalingWeight { get; init; }
    public string? SimulationConfiguration { get; init; }
}
