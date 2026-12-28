using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class MonsterFloorStats
{
    private const decimal ValidationTolerance = 0.000001M;

    // Floor population
    public readonly Metric Count = new();

    // Combined floor statistics
    public readonly Metric HP = new(), Attack = new();
    public readonly Metric StandardAttack = new(), ElementalAttack = new();
    public readonly Metric Defense = new(), Resistance = new(), Speed = new();

    // Generated monster distributions
    public readonly Dictionary<MonsterBehaviorType, long> Behaviors = new();
    public readonly Dictionary<ThreatLevel, long> Threats = new();
    public readonly Dictionary<MonsterStrategyKey, long> Strategies = new();
    public readonly Dictionary<DamageType, long> DamageTypes = new();

    // Number of floors containing each strategy
    public readonly Dictionary<MonsterStrategyKey, long> StrategyFloorPresence = new();

    public int Samples => Count.Count;

    public long TotalMonsters => checked((long)Count.Sum);

    #region Calculated Statistics

    public decimal AverageMonstersPerFloor => Ratio(TotalMonsters, Samples);

    public decimal AverageHPPerMonster => Ratio(HP.Sum, TotalMonsters);
    public decimal AverageAttackPerMonster => Ratio(Attack.Sum, TotalMonsters);

    public decimal AverageStandardAttackPerMonster => Ratio(StandardAttack.Sum, TotalMonsters);
    public decimal AverageElementalAttackPerMonster => Ratio(ElementalAttack.Sum, TotalMonsters);

    public decimal AverageDefensePerMonster => Ratio(Defense.Sum, TotalMonsters);
    public decimal AverageResistancePerMonster => Ratio(Resistance.Sum, TotalMonsters);
    public decimal AverageSpeedPerMonster => Ratio(Speed.Sum, TotalMonsters);

    public decimal ElementalAttackShare => Ratio(ElementalAttack.Sum, Attack.Sum);

    public decimal BehaviorFrequency(MonsterBehaviorType behavior)
        => Ratio(Behaviors.GetValueOrDefault(behavior), TotalMonsters);

    public decimal ThreatFrequency(ThreatLevel threat)
        => Ratio(Threats.GetValueOrDefault(threat), TotalMonsters);

    public decimal StrategyFrequency(MonsterStrategyKey key)
        => Ratio(Strategies.GetValueOrDefault(key), TotalMonsters);

    public decimal StrategyFrequencyWithinThreat(MonsterStrategyKey key)
        => Ratio(Strategies.GetValueOrDefault(key), Threats.GetValueOrDefault(key.Threat));

    public decimal StrategyFloorPresenceRate(MonsterStrategyKey key)
        => Ratio(StrategyFloorPresence.GetValueOrDefault(key), Samples);

    public decimal AverageStrategyMonstersPerFloor(MonsterStrategyKey key)
        => Ratio(Strategies.GetValueOrDefault(key), Samples);

    public decimal AverageStrategyMonstersPerPresentFloor(MonsterStrategyKey key)
        => Ratio(Strategies.GetValueOrDefault(key), StrategyFloorPresence.GetValueOrDefault(key));

    #endregion

    #region Floor Observation

    public void Add(IEnumerable<Monster> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var monsters = source.ToList();

        ValidateFloor(monsters);

        var standardAttack = monsters.Sum(m => m.AttackPower);
        var elementalAttack = monsters.Sum(m => (decimal)(m.ElementalPower ?? 0));

        Count.Add(monsters.Count);

        HP.Add(monsters.Sum(m => (decimal)m.MaxHealth));

        StandardAttack.Add(standardAttack);
        ElementalAttack.Add(elementalAttack);
        Attack.Add(standardAttack + elementalAttack);

        Defense.Add(monsters.Sum(m => m.DefensePower));
        Resistance.Add(monsters.Sum(m => m.Resistance));
        Speed.Add(monsters.Sum(m => m.GetStat(StatType.Speed)));

        RecordDistributions(monsters);
    }

    private static void ValidateFloor(IReadOnlyList<Monster> monsters)
    {
        if (monsters.Count == 0)
            throw new InvalidOperationException("Cannot record an empty monster floor.");

        var references = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        foreach (var monster in monsters)
        {
            ArgumentNullException.ThrowIfNull(monster);

            if (!references.Add(monster))
                throw new InvalidOperationException("Duplicate monster instance in generated floor.");

            if (monster.MaxHealth <= 0 ||
                monster.AttackPower < 0M ||
                monster.DefensePower < 0M ||
                monster.Resistance < 0M ||
                monster.GetStat(StatType.Speed) < 0M ||
                (monster.ElementalPower ?? 0) < 0)
            {
                throw new InvalidOperationException("Invalid generated monster statistics.");
            }

            if (!Enum.IsDefined(monster.BehaviorType) ||
                !Enum.IsDefined(monster.ThreatLevel) ||
                !Enum.IsDefined(monster.DamageType))
            {
                throw new InvalidOperationException("Invalid generated monster classification.");
            }
        }
    }

    private void RecordDistributions(IEnumerable<Monster> monsters)
    {
        var presentStrategies = new HashSet<MonsterStrategyKey>();

        foreach (var monster in monsters)
        {
            var key = new MonsterStrategyKey(monster.BehaviorType, monster.ThreatLevel);

            Increment(Behaviors, monster.BehaviorType);
            Increment(Threats, monster.ThreatLevel);
            Increment(Strategies, key);
            Increment(DamageTypes, monster.DamageType);

            presentStrategies.Add(key);
        }

        foreach (var key in presentStrategies)
            Increment(StrategyFloorPresence, key);
    }

    #endregion

    #region Merging

    public void Merge(MonsterFloorStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge monster floor statistics into themselves.", nameof(other));

        Count.Merge(other.Count);

        HP.Merge(other.HP);
        Attack.Merge(other.Attack);

        StandardAttack.Merge(other.StandardAttack);
        ElementalAttack.Merge(other.ElementalAttack);

        Defense.Merge(other.Defense);
        Resistance.Merge(other.Resistance);
        Speed.Merge(other.Speed);

        MergeCounts(Behaviors, other.Behaviors);
        MergeCounts(Threats, other.Threats);
        MergeCounts(Strategies, other.Strategies);
        MergeCounts(DamageTypes, other.DamageTypes);

        MergeCounts(StrategyFloorPresence, other.StrategyFloorPresence);
    }

    #endregion

    #region Validation

    public void Validate(int expectedSamples)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedSamples);

        ValidateSamples(expectedSamples);
        ValidateMeasurements();
        ValidateDistributions();
        ValidateStrategyDistributions();
        ValidateStrategyFloorPresence();
    }

    private void ValidateSamples(int expectedSamples)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Monster floor sample count does not reconcile.");

        Metric[] required =
        [
            HP, Attack,
            StandardAttack, ElementalAttack,
            Defense, Resistance, Speed
        ];

        if (required.Any(m => m.Count != Samples))
            throw new InvalidOperationException("Monster floor observations do not reconcile.");
    }

    private void ValidateMeasurements()
    {
        if (Count.Sum != Math.Truncate(Count.Sum))
            throw new InvalidOperationException("Monster floor population contains fractional monsters.");

        if (Samples == 0)
        {
            if (TotalMonsters != 0)
                throw new InvalidOperationException("Generated monsters recorded without floor observations.");

            return;
        }

        if (Count.Minimum <= 0M || HP.Minimum <= 0M)
            throw new InvalidOperationException("Invalid monster floor population or health.");

        Metric[] nonnegative =
        [
            Attack, StandardAttack, ElementalAttack,
            Defense, Resistance, Speed
        ];

        if (nonnegative.Any(m => m.Minimum < 0M))
            throw new InvalidOperationException("Negative monster floor combat statistics.");

        if (TotalMonsters < Samples)
            throw new InvalidOperationException("Generated monster population is below observed floor count.");

        if (HP.Sum < TotalMonsters)
            throw new InvalidOperationException("Generated monster health is below monster population.");

        if (Math.Abs(Attack.Sum - StandardAttack.Sum - ElementalAttack.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Monster floor attack power does not reconcile.");

        if (StandardAttack.Maximum > Attack.Maximum + ValidationTolerance ||
            ElementalAttack.Maximum > Attack.Maximum + ValidationTolerance)
        {
            throw new InvalidOperationException("Monster floor attack components exceed combined attack power.");
        }
    }

    private void ValidateDistributions()
    {
        ValidateEnumDistribution(Behaviors, TotalMonsters, "behavior");
        ValidateEnumDistribution(Threats, TotalMonsters, "threat");
        ValidateEnumDistribution(DamageTypes, TotalMonsters, "damage type");
    }

    private void ValidateStrategyDistributions()
    {
        if (Strategies.Any(pair =>
                !Enum.IsDefined(pair.Key.Behavior) ||
                !Enum.IsDefined(pair.Key.Threat) ||
                pair.Value <= 0))
        {
            throw new InvalidOperationException("Invalid generated monster strategy distribution.");
        }

        if (Strategies.Values.Sum() != TotalMonsters)
            throw new InvalidOperationException("Generated monster strategy distribution does not reconcile.");

        var behaviorTotals = Strategies.GroupBy(pair => pair.Key.Behavior)
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.Value));

        var threatTotals = Strategies.GroupBy(pair => pair.Key.Threat)
            .ToDictionary(group => group.Key, group => group.Sum(pair => pair.Value));

        if (!DistributionsMatch(Behaviors, behaviorTotals))
            throw new InvalidOperationException("Generated strategy behavior totals do not reconcile.");

        if (!DistributionsMatch(Threats, threatTotals))
            throw new InvalidOperationException("Generated strategy threat totals do not reconcile.");
    }

    private void ValidateStrategyFloorPresence()
    {
        if (!Strategies.Keys.ToHashSet().SetEquals(StrategyFloorPresence.Keys))
            throw new InvalidOperationException("Generated strategy and floor presence keys do not reconcile.");

        foreach (var (key, presence) in StrategyFloorPresence)
        {
            if (presence <= 0 || presence > Samples)
                throw new InvalidOperationException("Invalid generated strategy floor presence.");

            if (presence > Strategies.GetValueOrDefault(key))
                throw new InvalidOperationException("Strategy floor presence exceeds generated monster count.");
        }

        // Every nonempty floor must contain at least one strategy.
        if (StrategyFloorPresence.Values.Sum() < Samples)
            throw new InvalidOperationException("Generated strategy floor coverage does not reconcile.");

        // Multiple strategies may be present on the same floor.
        // Total strategy presence may therefore exceed Samples.
    }

    private static void ValidateEnumDistribution<TKey>(Dictionary<TKey, long> distribution, long expected, string category)
        where TKey : struct, Enum
    {
        if (distribution.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
            throw new InvalidOperationException($"Invalid generated monster {category} distribution.");

        if (distribution.Values.Sum() != expected)
            throw new InvalidOperationException($"Generated monster {category} distribution does not reconcile.");
    }

    private static bool DistributionsMatch<TKey>(Dictionary<TKey, long> first, Dictionary<TKey, long> second)
        where TKey : notnull
    {
        return first.Count == second.Count &&
               first.All(pair => second.TryGetValue(pair.Key, out var count) && count == pair.Value);
    }

    #endregion

    #region Helpers

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;

    private static void Increment<TKey>(Dictionary<TKey, long> dictionary, TKey key, long amount = 1L)
        where TKey : notnull
    {
        dictionary[key] = checked(dictionary.GetValueOrDefault(key) + amount);
    }

    private static void MergeCounts<TKey>(Dictionary<TKey, long> target, Dictionary<TKey, long> source)
        where TKey : notnull
    {
        foreach (var (key, count) in source)
            Increment(target, key, count);
    }

    #endregion
}