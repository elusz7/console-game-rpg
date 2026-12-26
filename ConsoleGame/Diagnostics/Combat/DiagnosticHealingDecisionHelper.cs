using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticHealingDecisionHelper
{
    public sealed record HealingOption(Consumable? Consumable, SupportSkill? Skill, HealingCalculator.HealingResult Healing)
    {
        public int ResourceCost => Skill?.Cost ?? 0;
    }

    // The same production preview is used by main decisions and fallback healing.
    public static HealingCalculator.HealingResult PreviewConsumable(Player player, Consumable item)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(item);

        if (item.ConsumableType != ConsumableType.Health || item.Durability <= 0 || item.Power <= 0)
            throw new ArgumentException("A usable health consumable is required.", nameof(item));

        return PreviewConsumable(player, item, player.ActiveEffectManager.GetHealingReduction());
    }

    private static HealingCalculator.HealingResult PreviewConsumable(Player player, Consumable item, decimal reduction)
    {
        return HealingCalculator.CalculateHealing(item.Power, reduction, player.CurrentHealth, player.MaxHealth);
    }

    public static IReadOnlyList<HealingOption> GetPreventiveConsumableOptions(Player player, IEnumerable<Consumable> supplies)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(supplies);

        if (player.CurrentHealth <= 0 || player.CurrentHealth >= player.MaxHealth)
            return [];

        var missing = player.MaxHealth - player.CurrentHealth;
        var reduction = player.ActiveEffectManager.GetHealingReduction();

        var options = new List<HealingOption>();

        foreach (var item in supplies)
        {
            if (item is not { ConsumableType: ConsumableType.Health, Durability: > 0, Power: > 0 })
                continue;

            if (missing < 2L * item.Power)
                continue;

            var heal = PreviewConsumable(player, item, reduction);

            if (heal.Restored > 0)
                options.Add(new HealingOption(item, null, heal));
        }

        if (options.Count <= 1)
            return options;

        return
        [
            .. options.OrderByDescending(o => o.Healing.Restored)
                .ThenBy(o => o.Healing.WastedPower)
                .ThenBy(o => o.Consumable!.Power)
                .ThenBy(o => o.Consumable!.Durability)
        ];
    }
    
    public static HealingOption? GetBestPreventiveConsumableOption(Player player, IEnumerable<Consumable> supplies)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatHealingCandidateEvaluation);
        
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(supplies);

        if (player.CurrentHealth <= 0 || player.CurrentHealth >= player.MaxHealth)
            return null;

        var missing = player.MaxHealth - player.CurrentHealth;
        var reduction = player.ActiveEffectManager.GetHealingReduction();

        Consumable? bestItem = null;
        HealingCalculator.HealingResult bestHealing = default!;

        foreach (var item in supplies)
        {
            if (item is not { ConsumableType: ConsumableType.Health, Durability: > 0, Power: > 0 })
                continue;

            if (missing < 2L * item.Power)
                continue;

            var heal = PreviewConsumable(player, item, reduction);

            if (heal.Restored <= 0)
                continue;

            if (bestItem != null && !IsBetterPreventiveOption(item, heal, bestItem, bestHealing))
                continue;

            bestItem = item;
            bestHealing = heal;
        }
        
        return bestItem == null ? null : new HealingOption(bestItem, null, bestHealing);
    }

    private static bool IsBetterPreventiveOption(Consumable candidate, HealingCalculator.HealingResult candidateHealing, Consumable current, HealingCalculator.HealingResult currentHealing)
    {
        if (candidateHealing.Restored != currentHealing.Restored)
            return candidateHealing.Restored > currentHealing.Restored;

        if (candidateHealing.WastedPower != currentHealing.WastedPower)
            return candidateHealing.WastedPower < currentHealing.WastedPower;

        if (candidate.Power != current.Power)
            return candidate.Power < current.Power;

        if (candidate.Durability != current.Durability)
            return candidate.Durability < current.Durability;

        return false;
    }

    public static IReadOnlyList<HealingOption> GetOptions(Player player, IEnumerable<Consumable> supplies, IEnumerable<Skill> available,
        DiagnosticThreatAssessmentHelper.ThreatAssessment threat)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatHealingCandidateEvaluation);
        var options = GetOptions(player, supplies, available, threat.DesiredHealth);
        if (!threat.IsDangerous(player)) return options;
        // A heal that survives the forecast outranks a smaller renewable heal. The safety target
        // remains desirable, but cannot make an otherwise survivable option look inadequate.
        return options.OrderByDescending(o => threat.CanSurviveWithRestoration(player, o.Healing.Restored))
            .ThenByDescending(o => player.CurrentHealth + (decimal)o.Healing.Restored >= threat.DesiredHealth)
            .ThenByDescending(o => threat.CanSurviveWithRestoration(player, o.Healing.Restored) ? 0 : o.Healing.Restored)
            .ThenBy(o => o.Skill != null && o.ResourceCost <= player.Archetype.RecoveryRate ? 0 : o.Consumable != null ? 1 : 2)
            .ThenByDescending(o => o.Healing.Restored).ThenBy(o => o.Healing.WastedPower)
            .ThenBy(o => o.ResourceCost).ToList();
    }

    public static IReadOnlyList<HealingOption> GetOptions(Player player, IEnumerable<Consumable> supplies, IEnumerable<Skill> available, decimal desiredHealth)
{
    ArgumentNullException.ThrowIfNull(player);
    ArgumentNullException.ThrowIfNull(supplies);
    ArgumentNullException.ThrowIfNull(available);
    ArgumentOutOfRangeException.ThrowIfNegative(desiredHealth);

    if (player.CurrentHealth <= 0 || player.CurrentHealth >= player.MaxHealth)
        return [];

    var reduction = player.ActiveEffectManager.GetHealingReduction();
    var missing = player.MaxHealth - player.CurrentHealth;

    var emergency = player.CurrentHealth < desiredHealth;
    var needed = Math.Max(0M, desiredHealth - player.CurrentHealth);

    var allowConsumableHealing = emergency || player.CurrentHealth <= player.MaxHealth * 0.50M;
    var allowSkillHealing = emergency || player.CurrentHealth <= player.MaxHealth * 0.75M;

    var options = new List<HealingOption>();

    decimal maximumRestoration = 0M;

    // Evaluate healing consumables.
    foreach (var item in supplies)
    {
        if (item is not { ConsumableType: ConsumableType.Health, Durability: > 0, Power: > 0 })
            continue;

        var heal = PreviewConsumable(player, item, reduction);

        if (heal.Restored <= 0)
            continue;

        if (!allowConsumableHealing && missing < heal.EffectivePower)
            continue;

        options.Add(new HealingOption(item, null, heal));

        maximumRestoration = Math.Max(maximumRestoration, heal.Restored);
    }

    // Evaluate available self-healing skills.
    foreach (var candidate in available)
    {
        if (candidate is not SupportSkill skill)
            continue;

        if (skill is not
            {
                StatAffected: StatType.Health,
                TargetType: TargetType.Self,
                SupportEffect: SupportEffectType.Boost,
                IsOnCooldown: false
            })
            continue;

        if (!DiagnosticSkillHelper.Eligible(player, skill) || !DiagnosticSkillHelper.IsAffordable(player, skill))
            continue;

        var requested = skill.CalculateSupportPower(player, player);
        var heal = HealingCalculator.CalculateHealing(requested, reduction, player.CurrentHealth, player.MaxHealth);

        if (heal.Restored <= 0 || !allowSkillHealing)
            continue;

        options.Add(new HealingOption(null, skill, heal));

        maximumRestoration = Math.Max(maximumRestoration, heal.Restored);
    }

    if (!emergency && options.Count > 0)
        needed = maximumRestoration;

    ArgumentOutOfRangeException.ThrowIfNegative(player.Archetype.RecoveryRate);

    return options.Count <= 1 ? options : Rank(options, needed, player.Archetype.RecoveryRate);
}
    
    public static IReadOnlyList<HealingOption> Rank(IEnumerable<HealingOption> options, decimal needed, int recoveryRate)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(needed);
        ArgumentOutOfRangeException.ThrowIfNegative(recoveryRate);

        // Adequate restoration first; if none is adequate, maximize healing.
        // Prefer renewable healing when sufficient and inexpensive; otherwise preserve resources.
        return options.Where(o => o.Healing.Restored > 0)
            .OrderByDescending(o => o.Healing.Restored >= needed)
            .ThenByDescending(o => o.Healing.Restored >= needed ? 0 : o.Healing.Restored)
            .ThenBy(o => o.Skill != null && o.ResourceCost <= recoveryRate ? 0 : o.Consumable != null ? 1 : 2)
            .ThenByDescending(o => o.Healing.Restored)
            .ThenBy(o => o.Healing.WastedPower)
            .ThenBy(o => o.ResourceCost)
            .ThenBy(o => o.Consumable?.Power ?? 0)
            .ToList();
    }
}
