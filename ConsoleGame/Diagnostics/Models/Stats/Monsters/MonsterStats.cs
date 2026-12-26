using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class MonsterStats
{
    private const decimal ValidationTolerance = 0.000001M;

    // Health and effective combat statistics
    public readonly Metric HP = new(), Attack = new(), Magic = new();
    public readonly Metric Defense = new(), Resistance = new(), Speed = new();
    public readonly Metric Dodge = new(), Elemental = new();

    // Raw attack damage
    public readonly Metric Basic = new(), Regular = new(), Ultimate = new(), Signature = new();

    public readonly Metric BasicStandard = new(), BasicElemental = new();

    // Strongest skill damage relative to basic attacks
    public readonly Metric RegularRatio = new(), UltimateRatio = new(), SignatureRatio = new();

    // Sample origins
    public int Campaign, Supplemental;

    // Existing distributions
    public readonly Dictionary<string, int> Types = new(), Behaviors = new();

    // Threat and strategy distributions
    public readonly Dictionary<ThreatLevel, int> Threats = new();
    public readonly Dictionary<MonsterStrategyKey, int> Strategies = new();

    public int Count => HP.Count;

    #region Calculated Statistics

    public decimal CampaignShare => Ratio(Campaign, Count);

    public decimal SupplementalShare => Ratio(Supplemental, Count);

    public decimal MeanBasicDamage => Ratio(Basic.Sum, Basic.Count);

    public decimal MeanRegularDamage => Ratio(Regular.Sum, Regular.Count);

    public decimal MeanUltimateDamage => Ratio(Ultimate.Sum, Ultimate.Count);

    public decimal MeanSignatureDamage => Ratio(Signature.Sum, Signature.Count);

    public decimal BasicElementalDamageShare => Ratio(BasicElemental.Sum, Basic.Sum);

    public decimal RegularSkillAvailability => Ratio(Regular.Count, Count);

    public decimal UltimateSkillAvailability => Ratio(Ultimate.Count, Count);

    public decimal SignatureSkillAvailability => Ratio(Signature.Count, Count);

    public decimal MeanRegularDamageRatio => Ratio(RegularRatio.Sum, RegularRatio.Count);

    public decimal MeanUltimateDamageRatio => Ratio(UltimateRatio.Sum, UltimateRatio.Count);

    public decimal MeanSignatureDamageRatio => Ratio(SignatureRatio.Sum, SignatureRatio.Count);

    public decimal ThreatFrequency(ThreatLevel threat)
        => Ratio(Threats.GetValueOrDefault(threat), Count);

    public decimal StrategyFrequency(MonsterStrategyKey key)
        => Ratio(Strategies.GetValueOrDefault(key), Count);

    public decimal StrategyFrequencyWithinThreat(MonsterStrategyKey key)
        => Ratio(Strategies.GetValueOrDefault(key), Threats.GetValueOrDefault(key.Threat));

    #endregion

    #region Monster Observation

    public void Add(Monster m, bool supplemental)
    {
        ArgumentNullException.ThrowIfNull(m);

        RecordCombatStats(m);
        RecordDamage(m);
        RecordDistributions(m);

        if (supplemental)
            Supplemental++;
        else
            Campaign++;
    }

    private void RecordCombatStats(Monster m)
    {
        HP.Add(m.MaxHealth);

        Attack.Add(m.GetStat(StatType.Attack));
        Magic.Add(m.GetStat(StatType.Magic));

        Defense.Add(m.GetStat(StatType.Defense));
        Resistance.Add(m.GetStat(StatType.Resistance));

        Speed.Add(m.GetStat(StatType.Speed));

        Dodge.Add(100M * MonsterDodge(m));

        Elemental.Add(m.ElementalPower ?? 0);
    }

    private void RecordDamage(Monster m)
    {
        var attack = m.CreateBasicAttackDamage();

        var basicDamage = attack.StandardDamage + attack.ElementalDamage;

        BasicStandard.Add(attack.StandardDamage);
        BasicElemental.Add(attack.ElementalDamage);
        Basic.Add(basicDamage);

        var skills = MonsterSkills(m).ToList();

        RecordSkillDamage(Regular, RegularRatio, skills.Where(IsRegular).Select(s => Raw(s.CreateAttackDamage(m))), basicDamage);

        RecordSkillDamage(Ultimate, UltimateRatio, skills.OfType<UltimateSkill>().Select(s => Raw(s.CreateAttackDamage(m))), basicDamage);

        RecordSkillDamage(Signature, SignatureRatio, skills.OfType<BossSkill>().Select(s => Raw(s.CreateAttackDamage(m))), basicDamage);
    }

    private static void RecordSkillDamage(Metric damageMetric, Metric ratioMetric, IEnumerable<decimal> source, decimal basicDamage)
    {
        var damageValues = source.ToList();

        if (damageValues.Count == 0)
            return;

        var strongest = damageValues.Max();

        damageMetric.Add(strongest);

        if (basicDamage > 0M)
            ratioMetric.Add(strongest / basicDamage);
    }

    private void RecordDistributions(Monster m)
    {
        Increment(Types, m.DamageType.ToString());
        Increment(Behaviors, m.BehaviorType.ToString());

        IncrementCount(Threats, m.ThreatLevel);

        var key = new MonsterStrategyKey(m.BehaviorType, m.ThreatLevel);

        IncrementCount(Strategies, key);
    }

    #endregion

    #region Merging

    public void Merge(MonsterStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge monster statistics into themselves.", nameof(other));

        // Health and effective combat statistics
        HP.Merge(other.HP);

        Attack.Merge(other.Attack);
        Magic.Merge(other.Magic);

        Defense.Merge(other.Defense);
        Resistance.Merge(other.Resistance);

        Speed.Merge(other.Speed);
        Dodge.Merge(other.Dodge);
        Elemental.Merge(other.Elemental);

        // Raw attack damage
        Basic.Merge(other.Basic);
        BasicStandard.Merge(other.BasicStandard);
        BasicElemental.Merge(other.BasicElemental);

        Regular.Merge(other.Regular);
        Ultimate.Merge(other.Ultimate);
        Signature.Merge(other.Signature);

        // Skill damage ratios
        RegularRatio.Merge(other.RegularRatio);
        UltimateRatio.Merge(other.UltimateRatio);
        SignatureRatio.Merge(other.SignatureRatio);

        // Sample origins
        checked
        {
            Campaign += other.Campaign;
            Supplemental += other.Supplemental;
        }

        // Distributions
        MergeCounts(Types, other.Types);
        MergeCounts(Behaviors, other.Behaviors);

        MergeDistribution(Threats, other.Threats);
        MergeDistribution(Strategies, other.Strategies);
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateSamples();
        ValidateCombatStats();
        ValidateBasicDamage();
        ValidateSkillDamage();
        ValidateDistributions();
    }

    public void Validate(int expectedSamples)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedSamples);

        if (Count != expectedSamples)
            throw new InvalidOperationException("Monster statistic sample count does not reconcile.");

        Validate();
    }

    private void ValidateSamples()
    {
        if (Campaign < 0 || Supplemental < 0)
            throw new InvalidOperationException("Negative monster sample origin counters.");

        if (Count != (long)Campaign + Supplemental)
            throw new InvalidOperationException("Monster sample origins do not reconcile.");

        Metric[] required =
        [
            HP, Attack, Magic,
            Defense, Resistance, Speed,
            Dodge, Elemental,
            Basic, BasicStandard, BasicElemental
        ];

        if (required.Any(m => m.Count != Count))
            throw new InvalidOperationException("Monster statistic sample counts do not reconcile.");
    }

    private void ValidateCombatStats()
    {
        if (Count == 0)
            return;

        if (HP.Minimum <= 0M)
            throw new InvalidOperationException("Invalid monster maximum health.");

        Metric[] nonnegative =
        [
            Attack, Magic, Defense, Resistance,
            Speed, Dodge, Elemental
        ];

        if (nonnegative.Any(m => m.Minimum < 0M))
            throw new InvalidOperationException("Negative monster combat statistics.");

        if (Dodge.Maximum > 33M + ValidationTolerance)
            throw new InvalidOperationException("Monster dodge probability exceeds the expected cap.");
    }

    private void ValidateBasicDamage()
    {
        if (Count == 0)
            return;

        if (Basic.Minimum < 0M ||
            BasicStandard.Minimum < 0M ||
            BasicElemental.Minimum < 0M)
        {
            throw new InvalidOperationException("Negative monster basic attack damage.");
        }

        if (Math.Abs(Basic.Sum - BasicStandard.Sum - BasicElemental.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Monster basic attack damage does not reconcile.");

        if (BasicStandard.Maximum > Basic.Maximum + ValidationTolerance ||
            BasicElemental.Maximum > Basic.Maximum + ValidationTolerance)
        {
            throw new InvalidOperationException("Monster basic damage components exceed combined damage.");
        }
    }

    private void ValidateSkillDamage()
    {
        ValidateSkillCategory(Regular, RegularRatio, "regular");
        ValidateSkillCategory(Ultimate, UltimateRatio, "ultimate");
        ValidateSkillCategory(Signature, SignatureRatio, "signature");
    }

    private void ValidateSkillCategory(Metric damage, Metric ratio, string category)
    {
        if (damage.Count > Count)
            throw new InvalidOperationException($"Monster {category} skill observations exceed monster samples.");

        if (ratio.Count > damage.Count)
            throw new InvalidOperationException($"Monster {category} skill ratio observations exceed damage observations.");

        if (damage.Count > 0 && damage.Minimum < 0M)
            throw new InvalidOperationException($"Negative monster {category} skill damage.");

        if (ratio.Count > 0 && ratio.Minimum < 0M)
            throw new InvalidOperationException($"Negative monster {category} skill damage ratio.");

        if (damage.Count == 0 && ratio.Count != 0)
            throw new InvalidOperationException($"Monster {category} ratios recorded without skill damage.");

        if (Count > 0 && Basic.Maximum == 0M && ratio.Count != 0)
            throw new InvalidOperationException($"Monster {category} ratios recorded without positive basic damage.");
    }

    private void ValidateDistributions()
    {
        if (Types.Values.Sum(count => (long)count) != Count ||
            Behaviors.Values.Sum(count => (long)count) != Count)
        {
            throw new InvalidOperationException("Monster type or behavior distributions do not reconcile.");
        }

        if (Types.Values.Any(count => count <= 0) ||
            Behaviors.Values.Any(count => count <= 0))
        {
            throw new InvalidOperationException("Invalid monster type or behavior distributions.");
        }

        if (Threats.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
            throw new InvalidOperationException("Invalid monster threat distribution.");

        if (Strategies.Any(pair =>
                !Enum.IsDefined(pair.Key.Behavior) ||
                !Enum.IsDefined(pair.Key.Threat) ||
                pair.Value <= 0))
        {
            throw new InvalidOperationException("Invalid monster strategy distribution.");
        }

        if (Threats.Values.Sum(count => (long)count) != Count ||
            Strategies.Values.Sum(count => (long)count) != Count)
        {
            throw new InvalidOperationException("Monster threat or strategy distributions do not reconcile.");
        }

        ValidateStrategyDistributions();
    }

    private void ValidateStrategyDistributions()
    {
        var behaviorTotals = Strategies.GroupBy(pair => pair.Key.Behavior.ToString())
            .ToDictionary(group => group.Key, group => group.Sum(pair => (long)pair.Value));

        var threatTotals = Strategies.GroupBy(pair => pair.Key.Threat)
            .ToDictionary(group => group.Key, group => group.Sum(pair => (long)pair.Value));

        if (Behaviors.Count != behaviorTotals.Count ||
            Behaviors.Any(pair => behaviorTotals.GetValueOrDefault(pair.Key) != pair.Value))
        {
            throw new InvalidOperationException("Monster strategy behavior totals do not reconcile.");
        }

        if (Threats.Count != threatTotals.Count ||
            Threats.Any(pair => threatTotals.GetValueOrDefault(pair.Key) != pair.Value))
        {
            throw new InvalidOperationException("Monster strategy threat totals do not reconcile.");
        }
    }

    #endregion

    #region Helpers

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;

    private static void IncrementCount<TKey>(Dictionary<TKey, int> dictionary, TKey key, int amount = 1)
        where TKey : notnull
    {
        dictionary[key] = checked(dictionary.GetValueOrDefault(key) + amount);
    }

    private static void MergeDistribution<TKey>(Dictionary<TKey, int> target, Dictionary<TKey, int> source)
        where TKey : notnull
    {
        foreach (var (key, count) in source)
            IncrementCount(target, key, count);
    }

    #endregion
}