using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;

namespace ConsoleGame.Diagnostics.Models;

public sealed class BossProgressionConfiguration
{
    public GearProfile[] GearProfiles { get; init; } = [GearProfile.Lagged, GearProfile.Scheduled, GearProfile.FullProgression];
    public CombatPolicy[] CombatPolicies { get; init; } = [CombatPolicy.Basic, CombatPolicy.Skills];
    public BossSupplyProfile[] SupplyProfiles { get; init; } = Enum.GetValues<BossSupplyProfile>();
    public BossStartingCondition[] StartingConditions { get; init; } = Enum.GetValues<BossStartingCondition>();

    public static BossProgressionConfiguration Baseline() => new()
    {
        GearProfiles = [GearProfile.Scheduled],
        CombatPolicies = [CombatPolicy.Skills],
        SupplyProfiles = [BossSupplyProfile.Limited],
        StartingConditions = [BossStartingCondition.Fresh]
    };

    public static BossProgressionConfiguration Comprehensive() => new()
    {
        GearProfiles = [GearProfile.Lagged, GearProfile.Scheduled, GearProfile.FullProgression]
    };

    public void Validate()
    {
        ValidateEnumSet(GearProfiles);
        ValidateEnumSet(CombatPolicies);
        ValidateEnumSet(SupplyProfiles);
        ValidateEnumSet(StartingConditions);

        if (CombatPolicies.Any(p => p is not (CombatPolicy.Basic or CombatPolicy.Skills)))
            throw new ArgumentException("Only Basic and Skills combat policies are supported.", nameof(CombatPolicies));
    }

    private static void ValidateEnumSet<T>(T[] values) where T : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length == 0 || values.Any(v => !Enum.IsDefined(v)) || values.Distinct().Count() != values.Length)
            throw new ArgumentException($"Invalid {typeof(T).Name} selection.");
    }
}
