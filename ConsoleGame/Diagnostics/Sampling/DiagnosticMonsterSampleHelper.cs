using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Sampling;

public static class DiagnosticMonsterSampleHelper
{
    private static readonly ElementType[] Elements = Enum.GetValues<ElementType>();

    public readonly record struct MonsterSample(Monster Monster, bool Supplemental);

    public static List<MonsterSample> BuildSamples(IEnumerable<Monster> generated,
        Dictionary<ThreatLevel, List<Monster>> eligible, int level, System.Random random, MonsterScalingProfile scalingProfile, IRandomProvider? runtimeRandom = null)
    {
        ArgumentNullException.ThrowIfNull(generated);
        ArgumentNullException.ThrowIfNull(eligible);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(scalingProfile);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var samples = generated.Select(m => new MonsterSample(m, false)).ToList();
        var present = samples.Select(s => s.Monster.ThreatLevel).ToHashSet();

        foreach (var (threat, candidates) in eligible.OrderBy(x => x.Key))
        {
            if (present.Contains(threat) || candidates.Count == 0)
                continue;

            var template = PickMonster(candidates, random);

            samples.Add(new MonsterSample(CreateSupplementalMonster(template, level, random, scalingProfile, runtimeRandom), true));
        }

        return samples;
    }

    public static Monster PickMonster(IEnumerable<Monster> candidates, System.Random random)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(random);

        var ordered = candidates.OrderBy(m => m.Id).ToList();

        if (ordered.Count == 0)
            throw new InvalidOperationException("No monster templates available.");

        return ordered[random.Next(ordered.Count)];
    }

    public static Monster CreateStatSample(Monster template, int level, MonsterScalingProfile scalingProfile)
    {
        var monster = CreateScaledMonster(template, level, scalingProfile);

        if (monster.ThreatLevel != ThreatLevel.Low)
            monster.ElementalPower = CalculateElementalPower(monster);

        return monster;
    }

    public static Monster CreateSupplementalMonster(Monster template, int level, System.Random random, MonsterScalingProfile scalingProfile, IRandomProvider? runtimeRandom = null)
    {
        ArgumentNullException.ThrowIfNull(random);

        var monster = CreateScaledMonster(template, level, scalingProfile, runtimeRandom);

        AssignElementalProperties(monster, random);

        return monster;
    }

    private static Monster CreateScaledMonster(Monster template, int level, MonsterScalingProfile scalingProfile, IRandomProvider? runtimeRandom = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(scalingProfile);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        Monster monster = template switch
        {
            BossMonster => runtimeRandom == null ? new BossMonster() : new BossMonster(runtimeRandom),
            EliteMonster => runtimeRandom == null ? new EliteMonster() : new EliteMonster(runtimeRandom),
            _ => runtimeRandom == null ? new Monster() : new Monster(runtimeRandom)
        };

        monster.Name = template.Name;
        monster.Level = template.Level;
        monster.ThreatLevel = template.ThreatLevel;
        monster.MonsterType = template.MonsterType;
        monster.Description = template.Description;
        monster.DamageType = template.DamageType;
        monster.Skills = [];

        monster.SetLevel(level, scalingProfile);

        return monster;
    }

    private static int CalculateElementalPower(Monster monster)
    {
        return Math.Max(1, (int)Math.Round(monster.AttackPower * 0.15M, MidpointRounding.AwayFromZero));
    }

    private static void AssignElementalProperties(Monster monster, System.Random random)
    {
        monster.Affinity = Elements[random.Next(Elements.Length)];

        if (monster.ThreatLevel != ThreatLevel.Low)
        {
            monster.AttackElement = monster.Affinity;
            monster.ElementalPower = CalculateElementalPower(monster);
        }

        if (monster.ThreatLevel is ThreatLevel.High or ThreatLevel.Elite or ThreatLevel.Boss)
        {
            var pool = Elements.Where(e => e != monster.Affinity).ToArray();

            monster.Vulnerability = pool[random.Next(pool.Length)];
        }

        if (monster.ThreatLevel is ThreatLevel.Elite or ThreatLevel.Boss)
        {
            var pool = Elements.Where(e => e != monster.Vulnerability).ToArray();

            monster.Resilience = pool[random.Next(pool.Length)];
        }
    }
}