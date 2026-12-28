using ConsoleGame.Diagnostics.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public sealed record BossPreparationSnapshot(
    PlayerPreparationSnapshot Player,
    WeaponPreparationSnapshot? Weapon,
    IReadOnlyList<ArmorPreparationSnapshot> Armor,
    HealthSupplySnapshot HealthSupplies,
    SkillReadinessSnapshot Skills,
    BossCombatSnapshot Boss,
    ThreatPreparationSnapshot Threat)
{
    public BossReadinessObservation? ContextualReadiness { get; init; }
}

public sealed record PlayerPreparationSnapshot(
    string Archetype,
    int Level,
    int CurrentHealth,
    int MaxHealth,
    int CurrentResource,
    int MaxResource,
    decimal Gold,
    decimal Attack,
    decimal Magic,
    decimal Defense,
    decimal Resistance,
    decimal Speed,
    decimal DodgeChance,
    int ActiveEffectCount)
{
    public decimal HealthPercentage => MaxHealth > 0 ? 100.0M * CurrentHealth / MaxHealth : 0;
    public decimal ResourcePercentage => MaxResource > 0 ? 100.0M * CurrentResource / MaxResource : 0;
}

public sealed record WeaponPreparationSnapshot(
    string Name,
    int RequiredLevel,
    int AttackPower,
    DamageType DamageType,
    int Durability,
    decimal EquipmentScore,
    RunePreparationSnapshot? Rune);

public sealed record ArmorPreparationSnapshot(
    string Name,
    ArmorType ArmorType,
    int RequiredLevel,
    int Defense,
    int Resistance,
    int Durability,
    decimal EquipmentScore,
    RunePreparationSnapshot? Rune);

public sealed record RunePreparationSnapshot(
    string Name,
    ElementType Element,
    int Tier,
    int EffectivePower);

public sealed record SkillReadinessSnapshot(
    int EligibleSkills,
    int ReadySkills,
    int SkillsOnCooldown,
    int UnaffordableSkills,
    int EligibleUltimates,
    int ReadyUltimates);

public sealed record BossCombatSnapshot(
    string Name,
    int Level,
    int CurrentPhase,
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
    ElementType? Resilience);

public sealed record ThreatPreparationSnapshot(
    decimal EstimatedIncomingDamage,
    decimal DesiredHealth,
    bool IsDangerous);