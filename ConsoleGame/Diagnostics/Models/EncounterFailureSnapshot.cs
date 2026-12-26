using ConsoleGame.Diagnostics.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

// Capture at encounter entry and again before cleanup. Use encounter-local counter deltas.
// Collection arguments must contain detached snapshots, not live game entities.
public sealed record EncounterFailureSnapshot(
    int Iteration,
    int Floor,
    CombatPolicy CombatPolicy,
    CombatDecisionPolicy DecisionPolicy,
    ThreatLevel EncounterThreat,
    EncounterOutcome Outcome,
    int Rounds,
    EncounterFailureStateSnapshot Entry,
    EncounterFailureStateSnapshot Exit,
    EncounterFailureActivitySnapshot Activity,
    IReadOnlyList<EncounterActionSnapshot> RecentActions)
{
    public PlayerDeathAttribution? DeathAttribution { get; init; }
    public EncounterFailureDiagnostics? DiagnosticDetails { get; init; }
    public IReadOnlyList<EquipmentInvestmentDecisionSnapshot> RecentEquipmentInvestments { get; init; } = Array.Empty<EquipmentInvestmentDecisionSnapshot>();
    public string? InvestmentPlanningSource { get; init; }
    public bool IsFailure => Outcome.IsFailure();
}

public sealed record EncounterFailureStateSnapshot(
    PlayerPreparationSnapshot Player,
    WeaponPreparationSnapshot? Weapon,
    IReadOnlyList<ArmorPreparationSnapshot> Armor,
    IReadOnlyList<WeaponPreparationSnapshot> BackupWeapons,
    HealthSupplySnapshot HealthSupplies,
    RepairSupplySnapshot RepairSupplies,
    SkillReadinessSnapshot Skills,
    IReadOnlyList<EncounterSkillSnapshot> PlayerSkills,
    IReadOnlyList<EncounterEffectSnapshot> PlayerEffects,
    IReadOnlyList<EncounterMonsterSnapshot> Monsters);

public sealed record EncounterMonsterSnapshot(
    string Name,
    int Level,
    ThreatLevel Threat,
    int CurrentHealth,
    int MaxHealth,
    decimal AttackPower,
    decimal Defense,
    decimal Resistance,
    decimal Speed,
    DamageType DamageType,
    ElementType? AttackElement,
    int ElementalPower,
    ElementType? Vulnerability,
    ElementType? Resilience,
    IReadOnlyList<EncounterSkillSnapshot> Skills,
    IReadOnlyList<EncounterEffectSnapshot> Effects)
{
    public MonsterBehaviorType? BehaviorType { get; init; }

    public int? BossPhase { get; init; }
    public bool IsAlive => CurrentHealth > 0;
}

public sealed record EncounterSkillSnapshot(
    string Name,
    int RequiredLevel,
    int Cost,
    int Cooldown,
    bool IsReady,
    bool IsAffordable);

public sealed record EncounterEffectSnapshot(string Name, int RemainingDuration);

public sealed record EncounterFailureActivitySnapshot(
    long DirectDamage,
    long DamageOverTime,
    long HealthLost,
    long HealthRestoredByConsumables,
    long HealthRestoredBySkills,
    long DurabilityRestored,
    int HealthChargesUsed,
    int RepairChargesUsed,
    int ResourceChargesUsed,
    int WeaponBreakages,
    int ArmorBreakages,
    int WeaponlessActions,
    int MonstersDefeated);

// One entry per action; retain a bounded history in the simulator, not in the model.
public sealed record EncounterActionSnapshot(
    int Round,
    string Actor,
    string Action,
    string? Target,
    int PlayerHealth,
    int PlayerResource,
    int? WeaponDurability,
    string? Detail);

// Committed investment or rejected transaction; values are detached at the merchant.
public sealed record EquipmentInvestmentDecisionSnapshot(int Floor, string ItemName, string InvestmentType,
    bool Executed, decimal QuotedCost, decimal ProjectedSaleRevenue, decimal ActualSpend, decimal ActualSaleRevenue,
    decimal ExpectedAttackGain, decimal ExpectedDefenseGain, decimal ExpectedResistanceGain,
    int ActualAttackGain, int ActualDefenseGain, int ActualResistanceGain,
    decimal ExpectedUtility, decimal AdjustedUtility, string Reason);
