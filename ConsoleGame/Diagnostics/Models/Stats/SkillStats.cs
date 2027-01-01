using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class SkillStats
{
    public readonly Metric Power = new(),
        Cost = new(),
        Pool = new(),
        Recovery = new(),
        CostPercent = new(),
        Refill = new(),
        Interval = new(),
        RawDamage = new(),
        Heal = new(),
        HealPercent = new(),
        Modifier = new();

    // Heal retains its historical meaning: rounded maximum effective restoration.
    public readonly Metric RequestedHeal = new(), HealingRoundingAdjustment = new(),
        HealingOverhealing = new(), HealingEfficiencyPct = new();

    public int Affordable;

    public int Samples => Power.Count;
    public int Unaffordable => Samples - Affordable;
    public decimal AffordabilityRate => SafeRatio(Affordable, Samples);
    public decimal AverageRequestedHealing => RequestedHeal.Mean;
    public decimal AverageEffectiveHealing => Heal.Mean;
    public decimal WeightedHealingEfficiency => SafeRatio(Heal.Sum, RequestedHeal.Sum);

    public void Add(Player p, Skill s)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(s);
        ArgumentOutOfRangeException.ThrowIfNegative(s.Power);
        ArgumentOutOfRangeException.ThrowIfNegative(s.Cost);
        ArgumentOutOfRangeException.ThrowIfNegative(s.Cooldown);

        var pool = p.Archetype.MaxResource;
        var recovery = p.Archetype.RecoveryRate;
        ArgumentOutOfRangeException.ThrowIfNegative(pool);
        ArgumentOutOfRangeException.ThrowIfNegative(recovery);

        var affordable = IsAffordable(p, s, maximumResource: true);
        Power.Add(s.Power);
        Cost.Add(s.Cost);
        Pool.Add(pool);
        Recovery.Add(recovery);
        if (affordable) Affordable = checked(Affordable + 1);
        if (pool > 0) CostPercent.Add(100M * s.Cost / pool);
        if (s.Cost == 0 || recovery > 0)
        {
            var refill = s.Cost == 0 ? 0M : Math.Ceiling((decimal)s.Cost / recovery);
            Refill.Add(refill);
            if (affordable) Interval.Add(Math.Max(1M, Math.Max(s.Cooldown, refill)));
        }

        if (s is DamageSkill damage)
            RawDamage.Add(Raw(damage.CreateAttackDamage(p)));
        else if (s is SupportSkill support)
        {
            if (SelfHeal(support))
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(p.MaxHealth);
                // Hypothetical maximum deficit without status prevention; not a live activation.
                var preview = PreviewHealing(p.MaxHealth, 0, support);
                RequestedHeal.Add(preview.Requested);
                Heal.Add(preview.Restored);
                HealPercent.Add(100M * preview.Restored / p.MaxHealth);
                HealingOverhealing.Add(preview.Overhealing);
                HealingRoundingAdjustment.Add(preview.RoundingAdjustment);
                if (preview.Requested > 0M)
                    HealingEfficiencyPct.Add(100M * preview.Restored / preview.Requested);
            }
            else if (support.StatAffected != StatType.Health)
                Modifier.Add(PercentagePower(p.GetBaseStat(support.StatAffected), support.Power));
        }
    }

    private Metric[] Metrics => [Power, Cost, Pool, Recovery, CostPercent, Refill, Interval,
        RawDamage, Heal, HealPercent, Modifier, RequestedHeal, HealingRoundingAdjustment,
        HealingOverhealing, HealingEfficiencyPct];

    public void Merge(SkillStats other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other)) throw new ArgumentException("Cannot merge skill statistics into themselves.", nameof(other));
        other.Validate();
        var metrics = Metrics;
        var incoming = other.Metrics;
        for (var i = 0; i < metrics.Length; i++) metrics[i].Merge(incoming[i]);
        Affordable = checked(Affordable + other.Affordable);
    }

    public void Validate() => Validate(Samples);

    public void Validate(int expectedSamples)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedSamples);
        if (Samples != expectedSamples || Cost.Count != Samples || Pool.Count != Samples || Recovery.Count != Samples)
            throw new InvalidOperationException("Skill sample counts do not reconcile.");
        if (Affordable < 0 || Affordable > Samples || CostPercent.Count > Samples || Refill.Count > Samples ||
            Interval.Count > Affordable || Interval.Count > Refill.Count)
            throw new InvalidOperationException("Skill affordability or interval counts do not reconcile.");
        if (Metrics.Any(m => m.Count > Samples || (!ReferenceEquals(m, HealingRoundingAdjustment) && m.Minimum < 0M)))
            throw new InvalidOperationException("Invalid skill measurements.");
        if ((long)RawDamage.Count + Heal.Count + Modifier.Count > Samples)
            throw new InvalidOperationException("Skill category observations exceed samples.");
        if (Heal.Count != RequestedHeal.Count || Heal.Count != HealPercent.Count || Heal.Count != HealingOverhealing.Count ||
            Heal.Count != HealingRoundingAdjustment.Count || HealingEfficiencyPct.Count > Heal.Count)
            throw new InvalidOperationException("Skill healing sample counts do not reconcile.");
        if (HealingOverhealing.Sum > RequestedHeal.Sum ||
            Math.Abs(RequestedHeal.Sum - HealingOverhealing.Sum + HealingRoundingAdjustment.Sum - Heal.Sum) > 0.000001M ||
            HealingRoundingAdjustment.Minimum < -0.5M || HealingRoundingAdjustment.Maximum > 0.5M || HealPercent.Maximum > 100M)
            throw new InvalidOperationException("Skill healing accounting does not reconcile.");
        foreach (var metric in new[] { Refill, Interval, Heal })
            if (metric.Minimum != decimal.Truncate(metric.Minimum) || metric.Maximum != decimal.Truncate(metric.Maximum) ||
                metric.Sum != decimal.Truncate(metric.Sum))
                throw new InvalidOperationException("Expected integral skill outcome measurements.");
        if (Interval.Count > 0 && Interval.Minimum < 1M)
            throw new InvalidOperationException("Invalid theoretical skill interval.");
    }
}
