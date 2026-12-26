using static ConsoleGame.Diagnostics.Combat.DiagnosticRuneEffectHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class WeaponRuneStats
{
    public readonly Metric Raw = new(), Effective = new();
    public readonly Metric DamageDifference = new();

    public readonly Metric NeutralDamage = new();
    public readonly Metric VulnerableDamage = new();
    public readonly Metric ResilientDamage = new();

    public int Neutral, Vulnerable, Resilient;

    public int Count => Raw.Count;

    public void Add(WeaponRuneEffect effect)
    {
        Raw.Add(effect.Raw);
        Effective.Add(effect.Effective);
        DamageDifference.Add(effect.DamageDifference);

        if (effect.Resilient)
        {
            Resilient++;
            ResilientDamage.Add(effect.Effective);
        }
        else if (effect.Vulnerable)
        {
            Vulnerable++;
            VulnerableDamage.Add(effect.Effective);
        }
        else
        {
            Neutral++;
            NeutralDamage.Add(effect.Effective);
        }
    }

    public void Validate(int expectedSamples)
    {
        if (Count != expectedSamples)
            throw new InvalidOperationException("Weapon rune samples do not reconcile.");

        if (Effective.Count != Count || DamageDifference.Count != Count)
            throw new InvalidOperationException("Weapon rune damage observations do not reconcile.");

        if (Neutral < 0 || Vulnerable < 0 || Resilient < 0 ||
            (long)Neutral + Vulnerable + Resilient != Count)
            throw new InvalidOperationException("Weapon rune elemental interactions do not reconcile.");

        if (NeutralDamage.Count != Neutral ||
            VulnerableDamage.Count != Vulnerable ||
            ResilientDamage.Count != Resilient)
            throw new InvalidOperationException("Conditional weapon rune damage observations do not reconcile.");

        if (Effective.Sum != NeutralDamage.Sum + VulnerableDamage.Sum + ResilientDamage.Sum)
            throw new InvalidOperationException("Weapon rune damage distributions do not reconcile.");

        if (DamageDifference.Sum != Effective.Sum - Raw.Sum)
            throw new InvalidOperationException("Weapon rune damage difference does not reconcile.");

        if (Count == 0) return;

        if (Raw.Minimum < 0 || Effective.Minimum < 0)
            throw new InvalidOperationException("Negative weapon rune damage recorded.");

        if (Raw.Minimum != Raw.Maximum)
            throw new InvalidOperationException("Rune power changed within a fixed definition and tier.");

        if (NeutralDamage.Count > 0 &&
            (NeutralDamage.Minimum != Raw.Minimum || NeutralDamage.Maximum != Raw.Maximum))
            throw new InvalidOperationException("Neutral elemental damage differs from raw rune power.");

        if (VulnerableDamage.Count > 0 && VulnerableDamage.Minimum < Raw.Minimum)
            throw new InvalidOperationException("Vulnerability reduced weapon rune damage.");

        if (ResilientDamage.Count > 0 && ResilientDamage.Maximum > Raw.Maximum)
            throw new InvalidOperationException("Resilience increased weapon rune damage.");
    }
}