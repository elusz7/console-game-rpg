using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using ConsoleGame.Diagnostics.Models;

namespace ConsoleGame.Diagnostics.Random;

public static class DiagnosticSeedGenerator
{
    public const int Version = 3;
    public const int SharedVersion = 3;

    // Iteration index is zero-based. Explicit identifiers keep version 1 stable
    // even if the enum declarations are reordered later.
    public static int Generate(int baseSeed, AdventureMode adventureMode, int archetypeId, CombatPolicy combatPolicy, int iterationIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(archetypeId);
        ArgumentOutOfRangeException.ThrowIfNegative(iterationIndex);

        var modeId = adventureMode switch
        {
            AdventureMode.Campaign => 1,
            AdventureMode.Adventure => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(adventureMode))
        };

        var policyId = combatPolicy switch
        {
            CombatPolicy.BasicOnly => 1,
            CombatPolicy.Basic => 2,
            CombatPolicy.Skills => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(combatPolicy))
        };

        Span<byte> input = stackalloc byte[24];
        BinaryPrimitives.WriteInt32LittleEndian(input, Version);
        BinaryPrimitives.WriteInt32LittleEndian(input[4..], baseSeed);
        BinaryPrimitives.WriteInt32LittleEndian(input[8..], modeId);
        BinaryPrimitives.WriteInt32LittleEndian(input[12..], archetypeId);
        BinaryPrimitives.WriteInt32LittleEndian(input[16..], policyId);
        BinaryPrimitives.WriteInt32LittleEndian(input[20..], iterationIndex);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(input, hash);

        // System.Random(int) aliases positive and negative seeds. Restrict to
        // nonnegative seeds below int.MaxValue (which also aliases zero).
        return (int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % int.MaxValue);
    }
    // Version 2 encodes the complete scenario identity for every event, rather
    // than deriving from the truncated 31-bit display seed.
    public static int GenerateScenario(DiagnosticScenarioKey scenario) => GenerateShared(scenario, DiagnosticRandomDomain.Scenario, []);

    // This private simulation stream is intentionally archetype/policy-specific.
    // Shared world events must use GenerateEvent, never this stream.
    public static int GenerateSharedSimulation(DiagnosticScenarioKey scenario, int archetypeId, CombatPolicy combatPolicy)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(archetypeId);
        var policyId = combatPolicy switch
        {
            CombatPolicy.BasicOnly => 1,
            CombatPolicy.Basic => 2,
            CombatPolicy.Skills => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(combatPolicy))
        };
        return GenerateShared(scenario, DiagnosticRandomDomain.Simulation, [archetypeId, policyId]);
    }

    public static int GenerateEvent(DiagnosticScenarioKey scenario, DiagnosticRandomDomain domain, params int[] eventKey)
    {
        ValidateEvent(domain, eventKey);
        return GenerateShared(scenario, domain, eventKey);
    }

    internal static void ValidateEvent(DiagnosticRandomDomain domain, int[] eventKey)
    {
        if (!Enum.IsDefined(domain) || domain is DiagnosticRandomDomain.Scenario or DiagnosticRandomDomain.Simulation)
            throw new ArgumentOutOfRangeException(nameof(domain));
        ArgumentNullException.ThrowIfNull(eventKey);
        foreach (var part in eventKey) ArgumentOutOfRangeException.ThrowIfNegative(part, nameof(eventKey));
    }

    private static int GenerateShared(DiagnosticScenarioKey scenario, DiagnosticRandomDomain domain, int[] eventKey)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendIdentity(hash, scenario, domain, eventKey, "ConsoleGame.DiagnosticSeed");
        Span<byte> digest = stackalloc byte[32];
        hash.GetHashAndReset(digest);
        return (int)(BinaryPrimitives.ReadUInt32LittleEndian(digest) % int.MaxValue);
    }

    // Explicit little-endian integers and length-prefixed UTF-8 strings avoid
    // process-dependent hash codes and ambiguous concatenated identifiers.
    internal static void AppendIdentity(IncrementalHash hash, DiagnosticScenarioKey scenario, DiagnosticRandomDomain domain, int[] eventKey, string purpose)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        AppendText(hash, purpose);
        AppendInt(hash, SharedVersion);
        AppendInt(hash, scenario.BaseSeed);
        AppendText(hash, scenario.DiagnosticFamily);
        AppendInt(hash, scenario.AdventureMode switch
        {
            null => 0,
            AdventureMode.Campaign => 1,
            AdventureMode.Adventure => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        });
        AppendInt(hash, scenario.IterationIndex);
        AppendInt(hash, scenario.Level);
        AppendText(hash, scenario.Variant);
        AppendInt(hash, (int)domain);
        AppendInt(hash, eventKey.Length);
        foreach (var part in eventKey) AppendInt(hash, part);
    }

    internal static void AppendInt(IncrementalHash hash, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        hash.AppendData(bytes);
    }

    internal static void AppendText(IncrementalHash hash, string value) => AppendBytes(hash, Encoding.UTF8.GetBytes(value));

    internal static void AppendBytes(IncrementalHash hash, ReadOnlySpan<byte> value)
    {
        AppendInt(hash, value.Length);
        hash.AppendData(value);
    }
}
