using ConsoleGameEntities.Models.PlayableCharacters;
using SurvivalMetric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models;

public sealed class Survival
{
    public const decimal MaximumDodgeChance = 0.33M;

    public readonly SurvivalMetric Damage = new(),
        Expected = new(),
        HpPercent = new(),
        DeathHits = new(),
        DeathTries = new(),
        HpLeft = new();

    public int One, Two, Three, Quarter, Half, ThreeQuarters, Zero;

    public int Count => Damage.Count;

    public void Add(Player p, decimal damage)
    {
        ArgumentNullException.ThrowIfNull(p);

        Add(p.MaxHealth, p.GetEffectiveDodgeChance(), damage);
    }

    public void Add(int maximumHealth, decimal dodgeChance, decimal damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumHealth);
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        if (dodgeChance is < 0M or > MaximumDodgeChance)
            throw new ArgumentOutOfRangeException(nameof(dodgeChance));

        var hitChance = 1M - dodgeChance;
        var percent = 100M * damage / maximumHealth;

        Damage.Add(damage);
        Expected.Add(damage * hitChance);
        HpPercent.Add(percent);
        HpLeft.Add(Math.Max(0M, maximumHealth - damage));

        if (damage >= maximumHealth) One++;
        if (damage >= maximumHealth * 0.50M) Two++;
        if (damage * 3M >= maximumHealth) Three++;

        if (percent >= 25M) Quarter++;
        if (percent >= 50M) Half++;
        if (percent >= 75M) ThreeQuarters++;

        if (damage == 0M)
        {
            Zero++;
            return;
        }

        var hits = Math.Ceiling(maximumHealth / damage);

        DeathHits.Add(hits);
        DeathTries.Add(hits / hitChance);
    }

    public void Merge(Survival other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Damage.Merge(other.Damage);
        Expected.Merge(other.Expected);
        HpPercent.Merge(other.HpPercent);
        DeathHits.Merge(other.DeathHits);
        DeathTries.Merge(other.DeathTries);
        HpLeft.Merge(other.HpLeft);

        One = checked(One + other.One);
        Two = checked(Two + other.Two);
        Three = checked(Three + other.Three);

        Quarter = checked(Quarter + other.Quarter);
        Half = checked(Half + other.Half);
        ThreeQuarters = checked(ThreeQuarters + other.ThreeQuarters);

        Zero = checked(Zero + other.Zero);
    }

    public void Validate(int maximumSamples)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSamples);

        var count = Count;

        if (count > maximumSamples)
            throw new InvalidOperationException("Survival samples exceed maximum expected observations.");

        if (Expected.Count != count || HpPercent.Count != count || HpLeft.Count != count)
            throw new InvalidOperationException("Required survival observations do not reconcile.");

        if (One < 0 || Two < 0 || Three < 0 ||
            Quarter < 0 || Half < 0 || ThreeQuarters < 0 || Zero < 0)
        {
            throw new InvalidOperationException("Negative survival counters recorded.");
        }

        if (One > Two || Two > Three || Three > count)
            throw new InvalidOperationException("Lethal hit observations do not reconcile.");

        if (ThreeQuarters > Half || Half > Quarter || Quarter > count)
            throw new InvalidOperationException("Damage threshold observations do not reconcile.");

        if (One > ThreeQuarters)
            throw new InvalidOperationException("One-hit lethality exceeds 75% damage observations.");

        if (Two != Half)
            throw new InvalidOperationException("Two-hit lethality does not reconcile with 50% damage observations.");

        if (Three > Quarter)
            throw new InvalidOperationException("Three-hit lethality does not reconcile with damage thresholds.");

        if (Zero > count)
            throw new InvalidOperationException("Zero damage observations exceed survival samples.");

        if (Quarter + (long)Zero > count)
            throw new InvalidOperationException("Zero damage and damage threshold observations overlap.");

        if (DeathHits.Count + (long)Zero != count)
            throw new InvalidOperationException("Survival hit requirements do not reconcile.");

        if (DeathTries.Count != DeathHits.Count)
            throw new InvalidOperationException("Survival attempt observations do not reconcile.");

        if (count == 0)
            return;

        if (Damage.Minimum < 0M || Expected.Minimum < 0M ||
            HpPercent.Minimum < 0M || HpLeft.Minimum < 0M)
        {
            throw new InvalidOperationException("Negative survival measurements recorded.");
        }

        if (Expected.Sum > Damage.Sum + 0.000001M)
            throw new InvalidOperationException("Expected damage exceeds landed damage.");

        if (Expected.Sum < Damage.Sum * (1M - MaximumDodgeChance) - 0.000001M)
            throw new InvalidOperationException("Expected damage violates maximum dodge probability.");

        if (DeathHits is { Count: > 0, Minimum: < 1M })
            throw new InvalidOperationException("Invalid lethal hit requirement.");

        if (DeathTries is { Count: > 0, Minimum: < 1M })
            throw new InvalidOperationException("Invalid lethal attempt requirement.");

        if (DeathTries.Sum + 0.000001M < DeathHits.Sum)
            throw new InvalidOperationException("Expected lethal attempts cannot be fewer than landed hits.");

        if (DeathHits.Count > 0 && DeathHits.Maximum == 1M && One != DeathHits.Count)
            throw new InvalidOperationException("One-hit lethality does not reconcile with lethal hit requirements.");

        if (DeathHits.Count > 0 && DeathHits.Minimum > 1M && One != 0)
            throw new InvalidOperationException("One-hit lethality contradicts minimum lethal hit requirements.");

        if (DeathHits.Count > 0 && DeathHits.Maximum <= 2M && Two != DeathHits.Count)
            throw new InvalidOperationException("Two-hit lethality does not reconcile with lethal hit requirements.");

        if (DeathHits.Count > 0 && DeathHits.Minimum > 2M && Two != 0)
            throw new InvalidOperationException("Two-hit lethality contradicts minimum lethal hit requirements.");

        if (DeathHits.Count > 0 && DeathHits.Maximum <= 3M && Three != DeathHits.Count)
            throw new InvalidOperationException("Three-hit lethality does not reconcile with lethal hit requirements.");

        if (DeathHits.Count > 0 && DeathHits.Minimum > 3M && Three != 0)
            throw new InvalidOperationException("Three-hit lethality contradicts minimum lethal hit requirements.");
    }
}