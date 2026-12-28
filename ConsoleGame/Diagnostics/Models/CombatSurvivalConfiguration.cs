using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public sealed class CombatSurvivalConfiguration
{
    public SurvivalDiagnosticMode Mode { get; init; } = SurvivalDiagnosticMode.Primary;
    public int[] Levels { get; init; } = [];
    public GearProfile[] GearProfiles { get; init; } = [GearProfile.Scheduled, GearProfile.FullProgression];
    public CombatPolicy[] CombatPolicies { get; init; } = [CombatPolicy.Skills];
    public SurvivalRecoveryPolicy[] RecoveryPolicies { get; init; } = [SurvivalRecoveryPolicy.LimitedSupplies];
    public ThreatLevel[] ThreatLevels { get; init; } = Enum.GetValues<ThreatLevel>();
    public int[]? BossLevels { get; init; } = [10, 15, 20]; // null = every eligible level
    public IReadOnlyDictionary<ThreatLevel, int> KillLimits { get; init; } = new Dictionary<ThreatLevel, int>
    {
        [ThreatLevel.Low] = 50, [ThreatLevel.Medium] = 50, [ThreatLevel.High] = 25, [ThreatLevel.Elite] = 15, [ThreatLevel.Boss] = 1
    };

    public static CombatSurvivalConfiguration Create(SurvivalDiagnosticMode mode = SurvivalDiagnosticMode.Primary, int maximumLevel = 20, bool smoke = false, bool allGearProfiles = false)
    {
        if (maximumLevel is < 1 or > 30) throw new ArgumentOutOfRangeException(nameof(maximumLevel));
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var levels = smoke ? new[] { 1, 5, 10, 15, 20, maximumLevel }.Where(l => l <= maximumLevel).Distinct().Order().ToArray() : Enumerable.Range(1, maximumLevel).ToArray();
        var gear = mode switch
        {
            SurvivalDiagnosticMode.Baseline or SurvivalDiagnosticMode.Controls => new[] { GearProfile.Scheduled },
            SurvivalDiagnosticMode.Comprehensive => allGearProfiles ? Enum.GetValues<GearProfile>() : new[] { GearProfile.Lagged, GearProfile.Scheduled, GearProfile.FullProgression },
            _ => new[] { GearProfile.Scheduled, GearProfile.FullProgression }
        };
        var recovery = mode switch
        {
            SurvivalDiagnosticMode.Baseline or SurvivalDiagnosticMode.Primary => new[] { SurvivalRecoveryPolicy.LimitedSupplies },
            SurvivalDiagnosticMode.Preparation => new[] { SurvivalRecoveryPolicy.LimitedSupplies, SurvivalRecoveryPolicy.StockedSupplies },
            SurvivalDiagnosticMode.Attrition => new[] { SurvivalRecoveryPolicy.WearAndTear, SurvivalRecoveryPolicy.LimitedSupplies },
            SurvivalDiagnosticMode.Controls => new[] { SurvivalRecoveryPolicy.PureCombat, SurvivalRecoveryPolicy.WearAndTear, SurvivalRecoveryPolicy.FullRecovery },
            SurvivalDiagnosticMode.Comprehensive => Enum.GetValues<SurvivalRecoveryPolicy>(),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        var caps = Enum.GetValues<ThreatLevel>().ToDictionary(t => t, t => mode == SurvivalDiagnosticMode.Comprehensive && !smoke ? 100 : t switch
        {
            ThreatLevel.Low or ThreatLevel.Medium => smoke ? 10 : 50,
            ThreatLevel.High => smoke ? 10 : 25,
            ThreatLevel.Elite => smoke ? 5 : 15,
            ThreatLevel.Boss => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(t))
        });
        return new CombatSurvivalConfiguration
        {
            Mode = mode, Levels = levels, GearProfiles = gear, RecoveryPolicies = recovery,
            CombatPolicies = mode is SurvivalDiagnosticMode.Controls or SurvivalDiagnosticMode.Comprehensive
                ? [CombatPolicy.Basic, CombatPolicy.Skills]
                : [CombatPolicy.Skills],
            BossLevels = mode == SurvivalDiagnosticMode.Comprehensive ? null : [10, 15, 20], KillLimits = caps
        };
    }

    public void Validate(int maximumLevel)
    {
        if (!Enum.IsDefined(Mode)) throw new ArgumentOutOfRangeException(nameof(Mode));
        if (Levels.Length == 0 || Levels.Any(l => l < 1 || l > maximumLevel) || Levels.Distinct().Count() != Levels.Length) throw new ArgumentException("Invalid survival levels.");
        ValidateEnumSet(GearProfiles); ValidateEnumSet(CombatPolicies); ValidateEnumSet(RecoveryPolicies); ValidateEnumSet(ThreatLevels);
        if (BossLevels != null && (BossLevels.Any(l => l is < 1 or > 30) || BossLevels.Distinct().Count() != BossLevels.Length)) throw new ArgumentException("Invalid boss levels.");
        if (ThreatLevels.Any(t => !KillLimits.TryGetValue(t, out var cap) || cap <= 0)) throw new ArgumentException("Missing or invalid threat kill limit.");
    }

    public bool IncludesThreat(int level, ThreatLevel threat) => threat != ThreatLevel.Boss || BossLevels == null || BossLevels.Contains(level);

    private static void ValidateEnumSet<T>(T[] values) where T : struct, Enum
    {
        if (values.Length == 0 || values.Any(v => !Enum.IsDefined(v)) || values.Distinct().Count() != values.Length) throw new ArgumentException($"Invalid {typeof(T).Name} selection.");
    }
}
