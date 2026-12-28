using ConsoleGame.Diagnostics.Models;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticRuneEffectHelper
{
    public const int MAXIMUM_RUNE_TIER = 3;
    public const int BENCHMARK_ARMOR_SLOTS = 4;

    public readonly record struct WeaponRuneEffect(int Raw, decimal Effective, bool Vulnerable, bool Resilient)
    {
        public bool Neutral => !Vulnerable && !Resilient;

        public decimal DamageDifference => Effective - Raw;
    }

    public readonly record struct ArmorRuneEffect(decimal Incoming, bool Matched, decimal PreventedOne, decimal PreventedFour)
    {
        public bool ElementalAttack => Incoming > 0;

        public decimal RemainingOne => Incoming - PreventedOne;
        public decimal RemainingFour => Incoming - PreventedFour;

        public decimal AdditionalPrevention => PreventedFour - PreventedOne;

        public bool FullyPreventedOne => Matched && RemainingOne == 0;
        public bool FullyPreventedFour => Matched && RemainingFour == 0;
    }

    public static RunePowerSample[] CreatePowerSamples(IEnumerable<Rune> runes)
    {
        ArgumentNullException.ThrowIfNull(runes);

        return runes.SelectMany(r => Enumerable.Range(1, MAXIMUM_RUNE_TIER)
            .Select(tier => new RunePowerSample(r, tier, r.Use(tier)))).ToArray();
    }

    public static WeaponRuneEffect EvaluateWeapon(WeaponRune rune, int power, Monster monster)
    {
        ArgumentNullException.ThrowIfNull(rune);
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegative(power);

        var resilient = monster.Resilience == rune.Element;
        var vulnerable = !resilient && monster.Vulnerability == rune.Element;

        var effective = DamageCalculator.CalculateMonsterPrimordialDamage(power, rune.Element, monster.Resilience, monster.Vulnerability);

        if (effective < 0)
            throw new InvalidOperationException("Weapon rune produced negative elemental damage.");

        return new WeaponRuneEffect(power, effective, vulnerable, resilient);
    }

    public static ArmorRuneEffect EvaluateArmor(ArmorRune rune, int power, Monster monster)
    {
        ArgumentNullException.ThrowIfNull(rune);
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegative(power);

        var incoming = monster.ElementalPower ?? 0;

        if (incoming < 0)
            throw new InvalidOperationException("Monster has negative elemental power.");

        var matched = incoming > 0 && monster.AttackElement == rune.Element;

        if (!matched)
            return new ArmorRuneEffect(incoming, false, 0, 0);

        var remainingOne = DamageCalculator.CalculatePlayerPrimordialDamage(incoming, power);
        var remainingFour = DamageCalculator.CalculatePlayerPrimordialDamage(incoming, checked(power * BENCHMARK_ARMOR_SLOTS));

        var preventedOne = incoming - remainingOne;
        var preventedFour = incoming - remainingFour;

        if (preventedOne < 0 || preventedFour < preventedOne || preventedFour > incoming)
            throw new InvalidOperationException("Invalid armor rune mitigation.");

        return new ArmorRuneEffect(incoming, true, preventedOne, preventedFour);
    }
}