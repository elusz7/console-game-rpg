using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class MonsterSkillStats
{
    public readonly Metric Power = new(), Cooldown = new(), Cost = new();
    public readonly Metric Duration = new(), RawDamage = new();

    public readonly Metric UnlockedRawDamage = new(), ReadyRawDamage = new();

    public int Unlocked, Ready;

    public int Count => Power.Count;

    public int Unavailable => Count - Unlocked;
    public int UnlockedOnCooldown => Unlocked - Ready;

    public int DamageAssignments => RawDamage.Count;
    public int SupportAssignments => Duration.Count;

    public decimal UnlockRate => Ratio(Unlocked, Count);
    public decimal ReadinessRate => Ratio(Ready, Unlocked);
    public decimal AssignmentReadinessRate => Ratio(Ready, Count);

    public void Add(Monster monster, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(skill);

        Power.Add(skill.Power);
        Cooldown.Add(skill.Cooldown);
        Cost.Add(skill.Cost);

        var unlocked = Eligible(monster, skill);
        var ready = unlocked && IsSkillReady(skill);

        if (unlocked) Unlocked++;
        if (ready) Ready++;

        if (skill is DamageSkill damage)
        {
            var rawDamage = GetRawSkillDamage(monster, damage);

            RawDamage.Add(rawDamage);

            if (unlocked)
                UnlockedRawDamage.Add(rawDamage);

            if (ready)
                ReadyRawDamage.Add(rawDamage);
        }

        if (skill is SupportSkill support)
            Duration.Add(support.Duration);
    }

    public void Merge(MonsterSkillStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge monster skill statistics into themselves.", nameof(other));

        Power.Merge(other.Power);
        Cooldown.Merge(other.Cooldown);
        Cost.Merge(other.Cost);

        Duration.Merge(other.Duration);
        RawDamage.Merge(other.RawDamage);

        UnlockedRawDamage.Merge(other.UnlockedRawDamage);
        ReadyRawDamage.Merge(other.ReadyRawDamage);

        Unlocked = checked(Unlocked + other.Unlocked);
        Ready = checked(Ready + other.Ready);
    }

    public void Validate()
    {
        if (Cooldown.Count != Count || Cost.Count != Count)
            throw new InvalidOperationException("Monster skill observations do not reconcile.");

        if (Unlocked < 0 || Unlocked > Count || Ready < 0 || Ready > Unlocked)
            throw new InvalidOperationException("Invalid monster skill readiness counters.");

        if (Duration.Count > Count || RawDamage.Count > Count ||
            (long)Duration.Count + RawDamage.Count > Count)
        {
            throw new InvalidOperationException("Monster skill category observations do not reconcile.");
        }

        if (UnlockedRawDamage.Count > RawDamage.Count ||
            UnlockedRawDamage.Count > Unlocked ||
            ReadyRawDamage.Count > UnlockedRawDamage.Count ||
            ReadyRawDamage.Count > Ready)
        {
            throw new InvalidOperationException("Monster skill damage availability does not reconcile.");
        }

        Metric[] damageMetrics = [RawDamage, UnlockedRawDamage, ReadyRawDamage];

        if (damageMetrics.Any(m => m is { Count: > 0, Minimum: < 0M }))
            throw new InvalidOperationException("Negative calculated monster skill damage.");

        if (UnlockedRawDamage.Sum > RawDamage.Sum ||
            ReadyRawDamage.Sum > UnlockedRawDamage.Sum)
        {
            throw new InvalidOperationException("Monster skill damage observations do not reconcile.");
        }

        if (UnlockedRawDamage.Count > 0 && UnlockedRawDamage.Maximum > RawDamage.Maximum)
            throw new InvalidOperationException("Unlocked skill damage exceeds assigned skill damage.");

        if (ReadyRawDamage.Count > 0 && ReadyRawDamage.Maximum > UnlockedRawDamage.Maximum)
            throw new InvalidOperationException("Ready skill damage exceeds unlocked skill damage.");
    }

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;
}