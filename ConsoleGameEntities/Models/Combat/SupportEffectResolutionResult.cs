using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat;

public sealed record SupportEffectResolutionResult(
    ITargetable Target,
    StatType StatAffected,
    SupportEffectType SupportEffect,
    decimal RequestedPower,
    decimal ApplicablePower,
    decimal StatBefore,
    decimal StatAfter,
    int Duration)
{
    public HealingCalculator.HealingResult? Healing { get; init; }

    public bool IsHealing => StatAffected == StatType.Health;

    public decimal EffectiveChange => SupportEffect == SupportEffectType.Boost
        ? StatAfter - StatBefore
        : StatBefore - StatAfter;

    public decimal AppliedPower => Math.Max(0M, EffectiveChange);
}