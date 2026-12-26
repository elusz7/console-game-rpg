using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat;

public record DoTEffectResult(
    decimal InitialDamage,
    int FinalDamage,
    ElementType Element,
    bool TargetDied)
{
    public decimal MitigatedDamage { get; init; } = FinalDamage;

    public long? EffectId { get; init; }

    public ITargetable? SourceCaster { get; init; }
    public ISkill? SourceSkill { get; init; }
    public IRune? SourceRune { get; init; }

    public int? RemainingDurationBefore { get; init; }
    public int? RemainingDurationAfter { get; init; }

    public int? TargetHealthBefore { get; init; }
    public int? TargetHealthAfter { get; init; }
    
    public int? BossPhaseBefore { get; init; }

    public int? BossPhaseAfter { get; init; }

    public bool BossPhaseTransitioned =>
        BossPhaseBefore.HasValue &&
        BossPhaseAfter.HasValue &&
        BossPhaseAfter.Value > BossPhaseBefore.Value;

    public decimal DamagePrevented => Math.Max(0M, InitialDamage - MitigatedDamage);

    public decimal DamageAmplified => Math.Max(0M, MitigatedDamage - InitialDamage);

    public decimal RoundingAdjustment => FinalDamage - MitigatedDamage;

    public int ActualHealthRemoved => TargetHealthBefore.HasValue
        ? Math.Min(Math.Max(0, TargetHealthBefore.Value), FinalDamage)
        : 0;

    public int Overkill => TargetHealthBefore.HasValue
        ? Math.Max(0, FinalDamage - ActualHealthRemoved)
        : 0;

    public bool HasHealthAccounting => TargetHealthBefore.HasValue && TargetHealthAfter.HasValue;
}