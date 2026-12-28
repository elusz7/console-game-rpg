using ConsoleGameEntities.Interfaces;

namespace ConsoleGameEntities.Models.Combat;

public record SkillResolutionResult(
    ISkill Skill,
    IReadOnlyList<AttackResolutionResult> AttackResults)
{
    public IReadOnlyList<SupportEffectResolutionResult> SupportResults { get; init; } = [];

    public bool HasAttackResults => AttackResults.Count > 0;

    public bool HasSupportResults => SupportResults.Count > 0;

    public int AppliedSupportTargets => SupportResults.Count;

    public int HealingTargets => SupportResults.Count(result => result.IsHealing);

    public int ModifierTargets => SupportResults.Count(result => !result.IsHealing);

    public decimal TotalRequestedHealing => SupportResults
        .Where(result => result.Healing.HasValue)
        .Sum(result => result.Healing!.Value.Requested);

    public long TotalHealingRestored => SupportResults
        .Where(result => result.IsHealing)
        .Sum(result => checked((long)result.AppliedPower));

    public decimal TotalHealingPrevented => SupportResults
        .Where(result => result.Healing.HasValue)
        .Sum(result => result.Healing!.Value.PreventedByEffects);

    public decimal TotalOverhealing => SupportResults
        .Where(result => result.Healing.HasValue)
        .Sum(result => result.Healing!.Value.Overhealing);

    public decimal TotalHealingRoundingAdjustment => SupportResults
        .Where(result => result.Healing.HasValue)
        .Sum(result => result.Healing!.Value.RoundingAdjustment);

    public decimal TotalRequestedModifier => SupportResults
        .Where(result => !result.IsHealing)
        .Sum(result => result.RequestedPower);

    public decimal TotalApplicableModifier => SupportResults
        .Where(result => !result.IsHealing)
        .Sum(result => result.ApplicablePower);

    public decimal TotalAppliedModifier => SupportResults
        .Where(result => !result.IsHealing)
        .Sum(result => result.AppliedPower);
}