using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace ConsoleGame.Diagnostics.Random;

// One independent digest per generated event and comparison scope.
// Different evaluation orders and early termination do not affect common-event
// digests. Use detached scalar observations and ordered collections;
// never serialize live EF entity graphs.
public sealed class DiagnosticWorldFingerprintHelper : IDisposable
{
    public const int Version = 3;

    private readonly DiagnosticCanonicalJsonWriter _canonicalWriter = new();

    private readonly Dictionary<(string EventIdentity, DiagnosticWorldFingerprintScope Scope, int? ArchetypeId, decimal? ScalingWeight),
        DiagnosticWorldFingerprintResult> _results = new();

    private bool _disposed;

    public DiagnosticWorldFingerprintHelper(DiagnosticScenarioKey scenario)
        => Scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));

    public DiagnosticScenarioKey Scenario { get; }
    public int Count => _results.Count;

    public DiagnosticWorldFingerprintResult Record<T>(DiagnosticRandomDomain domain, T observation, params int[] eventKey)
        => RecordCore(domain, observation, DiagnosticWorldFingerprintScope.SharedWorld, null, null, eventKey);

    public DiagnosticWorldFingerprintResult RecordArchetypeSpecific<T>(DiagnosticRandomDomain domain, T observation, int archetypeId, decimal scalingWeight, params int[] eventKey)
    {
        if (archetypeId <= 0)
            throw new ArgumentOutOfRangeException(nameof(archetypeId));

        if (scalingWeight < 0M || scalingWeight > 1M)
            throw new ArgumentOutOfRangeException(nameof(scalingWeight));

        return RecordCore(domain, observation, DiagnosticWorldFingerprintScope.ArchetypeSpecific, archetypeId, scalingWeight, eventKey);
    }

    private DiagnosticWorldFingerprintResult RecordCore<T>(DiagnosticRandomDomain domain, T observation, DiagnosticWorldFingerprintScope scope,
        int? archetypeId, decimal? scalingWeight, int[] eventKey)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        DiagnosticSeedGenerator.ValidateEvent(domain, eventKey);

        var identity = GetEventIdentity(domain, eventKey);
        var key = (identity, scope, archetypeId, scalingWeight);

        if (_results.ContainsKey(key))
            throw new InvalidOperationException($"World event '{identity}' was already recorded for scope {scope}, archetype {archetypeId}, scaling weight {scalingWeight}. Use a distinct stable event key.");

        using var document = JsonSerializer.SerializeToDocument(observation);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        DiagnosticSeedGenerator.AppendIdentity(hash, Scenario, domain, eventKey, "ConsoleGame.WorldFingerprint");
        DiagnosticSeedGenerator.AppendInt(hash, Version);
        DiagnosticSeedGenerator.AppendInt(hash, (int)scope);

        if (scope == DiagnosticWorldFingerprintScope.ArchetypeSpecific)
        {
            DiagnosticSeedGenerator.AppendInt(hash, archetypeId!.Value);

            var normalizedWeight = scalingWeight!.Value == 0M
                ? "0"
                : scalingWeight.Value.ToString("G29", CultureInfo.InvariantCulture);

            DiagnosticSeedGenerator.AppendBytes(hash, System.Text.Encoding.UTF8.GetBytes(normalizedWeight));
        }

        DiagnosticSeedGenerator.AppendBytes(hash, _canonicalWriter.Write(document.RootElement));

        var result = new DiagnosticWorldFingerprintResult(
            Version,
            DiagnosticSeedGenerator.SharedVersion,
            Scenario,
            identity,
            domain,
            DiagnosticSeedGenerator.GenerateEvent(Scenario, domain, eventKey),
            Convert.ToHexString(hash.GetHashAndReset()),
            scope,
            archetypeId,
            scalingWeight);

        _results.Add(key, result);

        return result;
    }

    public IReadOnlyList<DiagnosticWorldFingerprintResult> GetResults()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _results.Values
            .OrderBy(result => result.EventIdentity, StringComparer.Ordinal)
            .ThenBy(result => result.Scope)
            .ThenBy(result => result.ArchetypeId)
            .ThenBy(result => result.ScalingWeight)
            .ToArray();
    }

    public static string GetEventIdentity(DiagnosticRandomDomain domain, params int[] eventKey)
    {
        DiagnosticSeedGenerator.ValidateEvent(domain, eventKey);

        return ((int)domain).ToString(CultureInfo.InvariantCulture) + ":" +
               string.Join("/", eventKey.Select(value => value.ToString(CultureInfo.InvariantCulture)));
    }

    public static void WriteResult(TextWriter writer, DiagnosticWorldFingerprintResult result)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(result);

        // JSON preserves arbitrary family/variant labels without delimiter ambiguity.
        writer.WriteLine("WORLD EVENT | " + JsonSerializer.Serialize(result));
    }

    public void Dispose()
    {
        if (_disposed) return;

        _canonicalWriter.Dispose();
        _results.Clear();
        _disposed = true;
    }
}

public sealed record DiagnosticWorldFingerprintResult(
    int FingerprintVersion,
    int SeedVersion,
    DiagnosticScenarioKey Scenario,
    string EventIdentity,
    DiagnosticRandomDomain Domain,
    int EventSeed,
    string Fingerprint,
    DiagnosticWorldFingerprintScope Scope = DiagnosticWorldFingerprintScope.SharedWorld,
    int? ArchetypeId = null,
    decimal? ScalingWeight = null);