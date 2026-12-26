using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGame.Diagnostics.Combat.DiagnosticRuneEffectHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class RuneProgressionValidator
{
    public static void ValidateDefinitions(List<Rune> runes, RunePowerSample[] powers)
    {
        ArgumentNullException.ThrowIfNull(runes);
        ArgumentNullException.ThrowIfNull(powers);

        if (runes.Count == 0)
            throw new InvalidOperationException("No recipe-linked rune definitions found.");

        if (runes.Any(r => r is not (WeaponRune or ArmorRune)))
            throw new InvalidOperationException("Unsupported rune definition.");

        if (runes.Any(r => r.Power < 0 || !Enum.IsDefined(r.Element) || !Enum.IsDefined(r.Rarity)))
            throw new InvalidOperationException("Invalid rune definition.");

        if (runes.Select(r => r.Id).Distinct().Count() != runes.Count)
            throw new InvalidOperationException("Duplicate rune definition IDs.");

        if (powers.Length != checked(runes.Count * MAXIMUM_RUNE_TIER))
            throw new InvalidOperationException("Rune power sample count does not reconcile.");

        foreach (var rune in runes)
        {
            var samples = powers.Where(p => p.Rune.Id == rune.Id)
                .OrderBy(p => p.Tier).ToList();

            if (!samples.Select(p => p.Tier).SequenceEqual(Enumerable.Range(1, MAXIMUM_RUNE_TIER)))
                throw new InvalidOperationException($"Invalid tier coverage for rune {rune.Name}.");

            for (var i = 0; i < samples.Count; i++)
            {
                if (samples[i].Power < 0)
                    throw new InvalidOperationException($"Negative power for rune {rune.Name}.");

                if (i > 0 && samples[i].Power < samples[i - 1].Power)
                    throw new InvalidOperationException($"Rune {rune.Name} loses power at a higher tier.");
            }
        }
    }

    public static void ValidateLevel(int level, RunePowerSample[] powers,
        Dictionary<ThreatLevel, int> expectedMonsters,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), WeaponRuneStats> weapons,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> armor)
    {
        var expectedWeaponRows = powers.Where(p => p.Rune is WeaponRune)
            .SelectMany(p => expectedMonsters.Keys.Select(t => (p.Rune.Id, p.Tier, t)))
            .ToHashSet();

        var expectedArmorRows = powers.Where(p => p.Rune is ArmorRune)
            .SelectMany(p => expectedMonsters.Keys.Select(t => (p.Rune.Id, p.Tier, t)))
            .ToHashSet();

        if (!expectedWeaponRows.SetEquals(weapons.Keys))
            throw new InvalidOperationException($"Level {level}: weapon rune rows do not reconcile.");

        if (!expectedArmorRows.SetEquals(armor.Keys))
            throw new InvalidOperationException($"Level {level}: armor rune rows do not reconcile.");

        var powerLookup = powers.ToDictionary(p => (p.Rune.Id, p.Tier), p => p.Power);

        foreach (var (key, stats) in weapons)
        {
            stats.Validate(expectedMonsters[key.Threat]);

            var power = powerLookup[(key.RuneId, key.Tier)];

            if (stats.Raw.Minimum != power || stats.Raw.Maximum != power)
                throw new InvalidOperationException($"Level {level}/{key}: incorrect weapon rune power.");
        }

        foreach (var (key, stats) in armor)
        {
            stats.Validate(expectedMonsters[key.Threat]);

            var power = powerLookup[(key.RuneId, key.Tier)];

            if (stats.Raw.Minimum != power || stats.Raw.Maximum != power)
                throw new InvalidOperationException($"Level {level}/{key}: incorrect armor rune power.");
        }

        ValidateWeaponPopulations(level, powers, weapons);
        ValidateArmorPopulations(level, powers, armor);
    }

    private static void ValidateWeaponPopulations(int level, RunePowerSample[] powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), WeaponRuneStats> rows)
    {
        var elements = powers.Where(p => p.Rune is WeaponRune)
            .ToDictionary(p => (p.Rune.Id, p.Tier), p => p.Rune.Element);

        var groups = rows.GroupBy(x => (x.Key.Threat, Element: elements[(x.Key.RuneId, x.Key.Tier)]));

        foreach (var group in groups)
        {
            var reference = group.First().Value;

            foreach (var (_, stats) in group)
            {
                if (stats.Neutral != reference.Neutral ||
                    stats.Vulnerable != reference.Vulnerable ||
                    stats.Resilient != reference.Resilient)
                    throw new InvalidOperationException($"Level {level}/{group.Key}: weapon rune elemental populations differ.");
            }
        }
    }

    private static void ValidateArmorPopulations(int level, RunePowerSample[] powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> rows)
    {
        var elements = powers.Where(p => p.Rune is ArmorRune)
            .ToDictionary(p => (p.Rune.Id, p.Tier), p => p.Rune.Element);

        foreach (var group in rows.GroupBy(x => x.Key.Threat))
        {
            var reference = group.First().Value;

            foreach (var (_, stats) in group)
            {
                if (stats.Incoming.Sum != reference.Incoming.Sum ||
                    stats.IncomingHits != reference.IncomingHits)
                    throw new InvalidOperationException($"Level {level}/{group.Key}: armor rune incoming populations differ.");
            }
        }

        var elementalGroups = rows.GroupBy(x => (x.Key.Threat, Element: elements[(x.Key.RuneId, x.Key.Tier)]));

        foreach (var group in elementalGroups)
        {
            var reference = group.First().Value;

            foreach (var (_, stats) in group)
            {
                if (stats.Matched != reference.Matched ||
                    stats.MatchedIncoming.Sum != reference.MatchedIncoming.Sum)
                    throw new InvalidOperationException($"Level {level}/{group.Key}: armor rune matching populations differ.");
            }
        }
    }
}