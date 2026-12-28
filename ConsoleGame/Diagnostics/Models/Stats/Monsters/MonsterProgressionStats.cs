using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Validation.MonsterLoadoutValidator;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class MonsterProgressionStats
{
    private const decimal ValidationTolerance = 0.000001M;

    public readonly Metric HP = new(), Attack = new(), Defense = new();
    public readonly Metric Resistance = new(), Speed = new(), Dodge = new(), Elemental = new();

    public readonly Metric Regular = new(), Ordinary = new(), Support = new();
    public readonly Metric Ultimate = new(), Boss = new(), Ready = new();

    public readonly Metric StrongestRatio = new(), StrongestReadyRatio = new();

    public readonly Dictionary<string, int> DamageTypes = new(), Strategies = new();
    public readonly Dictionary<string, int> Elements = new(), Supports = new();
    public readonly Dictionary<string, int> SkillDamageTypes = new(), BehaviorLoadouts = new();

    public readonly Dictionary<MonsterBehaviorType, int> Behaviors = new();
    public readonly Dictionary<ThreatLevel, int> Threats = new();
    public readonly Dictionary<MonsterStrategyKey, int> StrategyDistribution = new();

    public readonly
        Dictionary<(string Name, string Type, int Unlock, string Target, ThreatLevel? MinimumThreat), MonsterSkillStats>
        Skills = new();

    public int Count => HP.Count;

    public int SkillSamples;

    public int NoSkills, NoDamage, NoReadySkills;
    public int Locked, ThreatViolations, DuplicateNames, OwnershipViolations;
    public int MatchingDamage, OffTypeDamage, HybridDamage;
    public int InvalidElement, Overlap, InvalidTarget, InvalidSupport;

    public int RegularBudgetViolations, BelowMinimumRegularBudget;
    public int UltimateLimitViolations, BossSkillLimitViolations;
    public int HealingLimitViolations, GroupSupportViolations;
    public int DuplicateModifierViolations, BurstLimitViolations;
    public int BerserkerSupportViolations;

    public int MonstersWithUltimate, MonstersWithBossSkills;
    public int UnexpectedRegularCooldowns, UnexpectedSpecializedReadiness;

    public void Add(Monster monster, bool includeSkills)
    {
        ArgumentNullException.ThrowIfNull(monster);

        if (!Enum.IsDefined(monster.BehaviorType) ||
            !Enum.IsDefined(monster.ThreatLevel) ||
            !Enum.IsDefined(monster.DamageType))
        {
            throw new InvalidOperationException("Invalid monster progression classification.");
        }

        HP.Add(monster.MaxHealth);
        Attack.Add(monster.AttackPower);
        Defense.Add(monster.DefensePower);
        Resistance.Add(monster.Resistance);
        Speed.Add(monster.GetStat(StatType.Speed));
        Dodge.Add(100M * MonsterDodge(monster));
        Elemental.Add(monster.ElementalPower ?? 0);

        Increment(DamageTypes, monster.DamageType.ToString());

        RecordStrategyDistribution(monster);

        if (!includeSkills)
            return;

        SkillSamples++;

        Increment(Strategies, monster.BehaviorType.ToString());

        AddElementalProperties(monster);
        AddSkillLoadout(monster);
    }

    private void RecordStrategyDistribution(Monster monster)
    {
        IncrementCount(Behaviors, monster.BehaviorType);
        IncrementCount(Threats, monster.ThreatLevel);

        var key = new MonsterStrategyKey(monster.BehaviorType, monster.ThreatLevel);

        IncrementCount(StrategyDistribution, key);
    }

    private void AddElementalProperties(Monster monster)
    {
        Increment(Elements, $"Affinity={monster.Affinity.ToString()}");
        Increment(Elements, $"Attack={monster.AttackElement?.ToString() ?? "None"}");
        Increment(Elements, $"Vulnerability={monster.Vulnerability?.ToString() ?? "None"}");
        Increment(Elements, $"Resilience={monster.Resilience?.ToString() ?? "None"}");

        ValidateElements(monster, this);
    }

    private void AddSkillLoadout(Monster monster)
    {
        var unlocked = monster.Skills.Where(s => Eligible(monster, s)).ToList();

        var ordinary = unlocked.OfType<DamageSkill>().Where(IsRegular).ToList();
        var support = unlocked.OfType<SupportSkill>().ToList();
        var ultimates = unlocked.OfType<UltimateSkill>().ToList();
        var bossSkills = unlocked.OfType<BossSkill>().ToList();

        var regularCount = ordinary.Count + support.Count;
        var readyCount = unlocked.Count(IsSkillReady);

        Regular.Add(regularCount);
        Ordinary.Add(ordinary.Count);
        Support.Add(support.Count);
        Ultimate.Add(ultimates.Count);
        Boss.Add(bossSkills.Count);
        Ready.Add(readyCount);

        if (monster.Skills.Count == 0) NoSkills++;
        if (ordinary.Count == 0) NoDamage++;
        if (readyCount == 0) NoReadySkills++;

        if (ultimates.Count > 0) MonstersWithUltimate++;
        if (bossSkills.Count > 0) MonstersWithBossSkills++;

        Locked += monster.Skills.Count(s => s.RequiredLevel > monster.Level);
        ThreatViolations += monster.Skills.Count(s => !MeetsThreatRequirement(monster, s));
        OwnershipViolations += monster.Skills.Count(s => s.ArchetypeId.HasValue || s.MonsterId.HasValue);

        DuplicateNames += monster.Skills.Count -
                          monster.Skills.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        UnexpectedRegularCooldowns += ordinary.Count(s => !IsSkillReady(s)) +
                                      support.Count(s => !IsSkillReady(s));

        UnexpectedSpecializedReadiness += ultimates.Count(IsSkillReady) +
                                          bossSkills.Count(IsSkillReady);

        ValidateLoadout(monster, ordinary, support, ultimates, bossSkills, this);

        foreach (var skill in ordinary)
        {
            Increment(SkillDamageTypes, $"{monster.DamageType}/{skill.DamageType}");

            if (skill.DamageType == DamageType.Hybrid)
                HybridDamage++;
            else if (skill.DamageType == monster.DamageType)
                MatchingDamage++;
            else
                OffTypeDamage++;
        }

        AddDamageRatios(monster, ordinary);

        foreach (var skill in monster.Skills)
        {
            AddSkillRecord(monster, skill);

            Increment(BehaviorLoadouts, $"{monster.BehaviorType}/{GetSkillAssignmentCategory(skill)}");
        }
    }

    private void AddDamageRatios(Monster monster, List<DamageSkill> ordinary)
    {
        var basicDamage = GetRawBasicDamage(monster);

        if (basicDamage <= 0)
            return;

        var validDamageSkills = ordinary.Where(s => s.TargetType == TargetType.SingleEnemy)
            .Select(s => (Skill: s, Damage: GetRawSkillDamage(monster, s)))
            .ToList();

        if (validDamageSkills.Count == 0)
            return;

        StrongestRatio.Add(validDamageSkills.Max(s => s.Damage) / basicDamage);

        var ready = validDamageSkills.Where(s => IsSkillReady(s.Skill)).ToList();

        if (ready.Count > 0)
            StrongestReadyRatio.Add(ready.Max(s => s.Damage) / basicDamage);
    }

    private void AddSkillRecord(Monster monster, Skill skill)
    {
        var key = (skill.Name, skill.GetType().Name, skill.RequiredLevel, skill.TargetType.ToString(),
            skill.MinimumThreatLevel);

        Get(Skills, key).Add(monster, skill);

        if (skill is SupportSkill support)
            Increment(Supports, $"{support.StatAffected}/{support.SupportEffect}/{support.TargetType}");
    }

    public void Merge(MonsterProgressionStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge monster progression statistics into themselves.", nameof(other));

        HP.Merge(other.HP);
        Attack.Merge(other.Attack);
        Defense.Merge(other.Defense);
        Resistance.Merge(other.Resistance);
        Speed.Merge(other.Speed);
        Dodge.Merge(other.Dodge);
        Elemental.Merge(other.Elemental);

        Regular.Merge(other.Regular);
        Ordinary.Merge(other.Ordinary);
        Support.Merge(other.Support);
        Ultimate.Merge(other.Ultimate);
        Boss.Merge(other.Boss);
        Ready.Merge(other.Ready);

        StrongestRatio.Merge(other.StrongestRatio);
        StrongestReadyRatio.Merge(other.StrongestReadyRatio);

        MergeCounts(DamageTypes, other.DamageTypes);
        MergeCounts(Strategies, other.Strategies);
        MergeCounts(Elements, other.Elements);
        MergeCounts(Supports, other.Supports);
        MergeCounts(SkillDamageTypes, other.SkillDamageTypes);
        MergeCounts(BehaviorLoadouts, other.BehaviorLoadouts);
        MergeDistribution(Behaviors, other.Behaviors);
        MergeDistribution(Threats, other.Threats);
        MergeDistribution(StrategyDistribution, other.StrategyDistribution);

        foreach (var (key, stats) in other.Skills)
            Get(Skills, key).Merge(stats);

        checked
        {
            SkillSamples += other.SkillSamples;

            NoSkills += other.NoSkills;
            NoDamage += other.NoDamage;
            NoReadySkills += other.NoReadySkills;

            Locked += other.Locked;
            ThreatViolations += other.ThreatViolations;
            DuplicateNames += other.DuplicateNames;
            OwnershipViolations += other.OwnershipViolations;

            MatchingDamage += other.MatchingDamage;
            OffTypeDamage += other.OffTypeDamage;
            HybridDamage += other.HybridDamage;

            InvalidElement += other.InvalidElement;
            Overlap += other.Overlap;
            InvalidTarget += other.InvalidTarget;
            InvalidSupport += other.InvalidSupport;

            RegularBudgetViolations += other.RegularBudgetViolations;
            BelowMinimumRegularBudget += other.BelowMinimumRegularBudget;
            UltimateLimitViolations += other.UltimateLimitViolations;
            BossSkillLimitViolations += other.BossSkillLimitViolations;

            HealingLimitViolations += other.HealingLimitViolations;
            GroupSupportViolations += other.GroupSupportViolations;
            DuplicateModifierViolations += other.DuplicateModifierViolations;
            BurstLimitViolations += other.BurstLimitViolations;
            BerserkerSupportViolations += other.BerserkerSupportViolations;

            MonstersWithUltimate += other.MonstersWithUltimate;
            MonstersWithBossSkills += other.MonstersWithBossSkills;

            UnexpectedRegularCooldowns += other.UnexpectedRegularCooldowns;
            UnexpectedSpecializedReadiness += other.UnexpectedSpecializedReadiness;
        }
    }

    #region Validation

    public void Validate(int expectedSamples, bool includeSkills)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedSamples);

        if (Count != expectedSamples)
            throw new InvalidOperationException("Monster progression sample count does not reconcile.");

        var expectedSkillSamples = includeSkills ? Count : 0;

        if (SkillSamples != expectedSkillSamples)
            throw new InvalidOperationException("Monster skill sample count does not reconcile.");

        Validate();
    }

    public void Validate()
    {
        ValidateSamples();
        ValidateCombatStats();
        ValidateStrategyDistributions();
        ValidateElementalDistributions();
        ValidateSkillMetrics();
        ValidateSkillAssignments();
        ValidateSkillCounters();
        ValidateDamageRatios();
        ValidateDistributionEntries();
    }

    private void ValidateSamples()
    {
        if (SkillSamples < 0 || SkillSamples > Count)
            throw new InvalidOperationException("Invalid monster progression skill sample count.");

        Metric[] required =
        [
            HP, Attack, Defense, Resistance, Speed, Dodge, Elemental
        ];

        if (required.Any(m => m.Count != Count))
            throw new InvalidOperationException("Required monster stat observations do not reconcile.");

        Metric[] skillMetrics =
        [
            Regular, Ordinary, Support, Ultimate, Boss, Ready
        ];

        if (skillMetrics.Any(m => m.Count != SkillSamples))
            throw new InvalidOperationException("Monster skill loadout observations do not reconcile.");
    }

    private void ValidateCombatStats()
    {
        if (Count == 0)
            return;

        if (HP.Minimum <= 0M)
            throw new InvalidOperationException("Invalid monster maximum health.");

        Metric[] nonnegative =
        [
            Attack, Defense, Resistance, Speed, Dodge, Elemental
        ];

        if (nonnegative.Any(m => m.Minimum < 0M))
            throw new InvalidOperationException("Negative monster progression statistics.");

        if (Dodge.Maximum > 33M + ValidationTolerance)
            throw new InvalidOperationException("Monster dodge exceeds the expected cap.");
    }

    private void ValidateStrategyDistributions()
    {
        if (DamageTypes.Values.Sum(v => (long)v) != Count)
            throw new InvalidOperationException("Monster damage type distribution does not reconcile.");

        if (Strategies.Values.Sum(v => (long)v) != SkillSamples)
            throw new InvalidOperationException("Monster skill-sampled strategy distribution does not reconcile.");

        if (Behaviors.Values.Sum(v => (long)v) != Count ||
            Threats.Values.Sum(v => (long)v) != Count ||
            StrategyDistribution.Values.Sum(v => (long)v) != Count)
        {
            throw new InvalidOperationException("Monster progression strategy distributions do not reconcile.");
        }

        if (Behaviors.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0) ||
            Threats.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
        {
            throw new InvalidOperationException("Invalid monster progression behavior or threat distribution.");
        }

        if (StrategyDistribution.Any(pair =>
                !Enum.IsDefined(pair.Key.Behavior) ||
                !Enum.IsDefined(pair.Key.Threat) ||
                pair.Value <= 0))
        {
            throw new InvalidOperationException("Invalid monster progression strategy classification.");
        }

        var behaviorTotals = StrategyDistribution.GroupBy(pair => pair.Key.Behavior)
            .ToDictionary(group => group.Key, group => group.Sum(pair => (long)pair.Value));

        var threatTotals = StrategyDistribution.GroupBy(pair => pair.Key.Threat)
            .ToDictionary(group => group.Key, group => group.Sum(pair => (long)pair.Value));

        if (Behaviors.Count != behaviorTotals.Count ||
            Behaviors.Any(pair => behaviorTotals.GetValueOrDefault(pair.Key) != pair.Value))
        {
            throw new InvalidOperationException("Monster progression strategy behavior totals do not reconcile.");
        }

        if (Threats.Count != threatTotals.Count ||
            Threats.Any(pair => threatTotals.GetValueOrDefault(pair.Key) != pair.Value))
        {
            throw new InvalidOperationException("Monster progression strategy threat totals do not reconcile.");
        }

        foreach (var (behavior, count) in Strategies)
        {
            if (!Enum.TryParse<MonsterBehaviorType>(behavior, out var parsedBehavior) ||
                !Enum.IsDefined(parsedBehavior) ||
                count > Behaviors.GetValueOrDefault(parsedBehavior))
            {
                throw new InvalidOperationException("Invalid monster skill-sampled strategy distribution.");
            }
        }
    }

    private void ValidateElementalDistributions()
    {
        if (Elements.Values.Sum(v => (long)v) != 4L * SkillSamples)
            throw new InvalidOperationException("Monster elemental distributions do not reconcile.");

        string[] properties =
        [
            "Affinity=",
            "Attack=",
            "Vulnerability=",
            "Resilience="
        ];

        foreach (var property in properties)
        {
            var count = Elements.Where(pair => pair.Key.StartsWith(property, StringComparison.Ordinal))
                .Sum(pair => (long)pair.Value);

            if (count != SkillSamples)
                throw new InvalidOperationException($"Monster elemental distribution does not reconcile: {property}");
        }
    }

    private void ValidateSkillMetrics()
    {
        Metric[] metrics =
        [
            Regular, Ordinary, Support, Ultimate, Boss, Ready
        ];

        if (metrics.Any(m => m.Count > 0 && m.Minimum < 0M))
            throw new InvalidOperationException("Negative monster skill loadout measurements.");

        if (metrics.Any(m => m.Sum != Math.Truncate(m.Sum)))
            throw new InvalidOperationException("Fractional monster skill counts.");

        if (Regular.Sum != Ordinary.Sum + Support.Sum)
            throw new InvalidOperationException("Regular skill allocations do not reconcile.");

        if (MatchingDamage < 0 || OffTypeDamage < 0 || HybridDamage < 0)
            throw new InvalidOperationException("Negative monster damage skill classification counters.");

        if ((long)MatchingDamage + OffTypeDamage + HybridDamage != Ordinary.Sum)
            throw new InvalidOperationException("Regular damage skill classifications do not reconcile.");

        if (SkillDamageTypes.Values.Sum(v => (long)v) != Ordinary.Sum)
            throw new InvalidOperationException("Assigned damage type distribution does not reconcile.");

        if (UnexpectedRegularCooldowns > Regular.Sum)
            throw new InvalidOperationException("Unexpected regular cooldowns exceed eligible regular skills.");

        if (UnexpectedSpecializedReadiness > Ultimate.Sum + Boss.Sum)
            throw new InvalidOperationException(
                "Unexpected specialized readiness exceeds eligible specialized skills.");
    }

    private void ValidateSkillAssignments()
    {
        foreach (var stats in Skills.Values)
            stats.Validate();

        if (BehaviorLoadouts.Values.Sum(v => (long)v) != AssignedSkills)
            throw new InvalidOperationException("Monster behavior skill distribution does not reconcile.");

        if (Ready.Sum != ReadySkills)
            throw new InvalidOperationException("Monster opening readiness does not reconcile.");

        if (Ordinary.Sum + Support.Sum + Ultimate.Sum + Boss.Sum > UnlockedSkills)
            throw new InvalidOperationException("Categorized skills exceed unlocked assignments.");

        if (Supports.Values.Sum(v => (long)v) != Skills.Values.Sum(s => (long)s.Duration.Count))
            throw new InvalidOperationException("Support skill distribution does not reconcile.");

        if (SkillSamples == 0 && AssignedSkills != 0)
            throw new InvalidOperationException("Monster skill assignments recorded without skill samples.");

        if (NoSkills == SkillSamples && AssignedSkills != 0)
            throw new InvalidOperationException("Monster skill assignments contradict no-skill observations.");

        if (AssignedSkills < (long)SkillSamples - NoSkills)
            throw new InvalidOperationException("Assigned skills are below the number of monsters possessing skills.");

        if (MonstersWithUltimate > Ultimate.Sum ||
            MonstersWithBossSkills > Boss.Sum)
        {
            throw new InvalidOperationException("Monster specialized skill availability does not reconcile.");
        }

        if (Ordinary.Sum < (long)SkillSamples - NoDamage ||
            Ready.Sum < (long)SkillSamples - NoReadySkills)
        {
            throw new InvalidOperationException("Monster damage skill or readiness availability does not reconcile.");
        }
    }

    private void ValidateSkillCounters()
    {
        int[] monsterCounters =
        [
            NoSkills, NoDamage, NoReadySkills,
            InvalidElement, Overlap,
            RegularBudgetViolations, BelowMinimumRegularBudget,
            UltimateLimitViolations, BossSkillLimitViolations,
            HealingLimitViolations, GroupSupportViolations,
            DuplicateModifierViolations, BurstLimitViolations,
            BerserkerSupportViolations,
            MonstersWithUltimate, MonstersWithBossSkills
        ];

        if (monsterCounters.Any(n => n < 0 || n > SkillSamples))
            throw new InvalidOperationException("Invalid monster-level validation counters.");

        long[] assignmentCounters =
        [
            Locked, ThreatViolations, DuplicateNames, OwnershipViolations,
            InvalidTarget, InvalidSupport,
            UnexpectedRegularCooldowns, UnexpectedSpecializedReadiness
        ];

        if (assignmentCounters.Any(n => n < 0 || n > AssignedSkills))
            throw new InvalidOperationException("Invalid skill assignment validation counters.");

        if (NoSkills > NoDamage || NoSkills > NoReadySkills)
            throw new InvalidOperationException("Monsters without skills contradict damage or readiness observations.");
    }

    private void ValidateDamageRatios()
    {
        if (StrongestRatio.Count > SkillSamples ||
            StrongestReadyRatio.Count > StrongestRatio.Count)
        {
            throw new InvalidOperationException("Monster damage ratio observations do not reconcile.");
        }

        if ((StrongestRatio.Count > 0 && StrongestRatio.Minimum < 0M) ||
            (StrongestReadyRatio.Count > 0 && StrongestReadyRatio.Minimum < 0M))
        {
            throw new InvalidOperationException("Negative monster damage ratios.");
        }

        if (StrongestRatio.Count > SkillSamples - NoDamage ||
            StrongestReadyRatio.Count > SkillSamples - NoReadySkills)
        {
            throw new InvalidOperationException("Monster damage ratios exceed eligible observations.");
        }

        if (StrongestReadyRatio.Count > 0 &&
            StrongestReadyRatio.Maximum > StrongestRatio.Maximum + ValidationTolerance)
        {
            throw new InvalidOperationException(
                "Strongest ready damage ratio exceeds strongest eligible damage ratio.");
        }
    }

    private void ValidateDistributionEntries()
    {
        Dictionary<string, int>[] distributions =
        [
            DamageTypes, Strategies,
            Elements, Supports,
            SkillDamageTypes, BehaviorLoadouts
        ];

        if (distributions.Any(d => d.Any(pair =>
                string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0)))
        {
            throw new InvalidOperationException("Invalid monster progression distribution entries.");
        }
    }

    #endregion

    #region Calculated Statistics

    public long AssignedSkills => Skills.Values.Sum(s => (long)s.Count);

    public long UnlockedSkills => Skills.Values.Sum(s => (long)s.Unlocked);

    public long ReadySkills => Skills.Values.Sum(s => (long)s.Ready);

    public decimal SkillSampleCoverage => Ratio(SkillSamples, Count);

    public decimal AverageAssignedSkills => Ratio(AssignedSkills, SkillSamples);

    public decimal AverageUnlockedSkills => Ratio(UnlockedSkills, SkillSamples);

    public decimal AverageReadySkills => Ratio(ReadySkills, SkillSamples);

    public decimal AverageRegularSkills => Ratio(Regular.Sum, SkillSamples);

    public decimal AverageOrdinarySkills => Ratio(Ordinary.Sum, SkillSamples);

    public decimal AverageSupportSkills => Ratio(Support.Sum, SkillSamples);

    public decimal AverageUltimateSkills => Ratio(Ultimate.Sum, SkillSamples);

    public decimal AverageBossSkills => Ratio(Boss.Sum, SkillSamples);

    public decimal SkillUnlockRate => Ratio(UnlockedSkills, AssignedSkills);

    public decimal SkillReadinessRate => Ratio(ReadySkills, UnlockedSkills);

    public decimal NoSkillRate => Ratio(NoSkills, SkillSamples);

    public decimal NoOrdinaryDamageSkillRate => Ratio(NoDamage, SkillSamples);

    public decimal NoReadySkillRate => Ratio(NoReadySkills, SkillSamples);

    public decimal UltimateAvailability => Ratio(MonstersWithUltimate, SkillSamples);

    public decimal BossSkillAvailability => Ratio(MonstersWithBossSkills, SkillSamples);

    public decimal MatchingDamageRate => Ratio(MatchingDamage, Ordinary.Sum);

    public decimal OffTypeDamageRate => Ratio(OffTypeDamage, Ordinary.Sum);

    public decimal HybridDamageRate => Ratio(HybridDamage, Ordinary.Sum);

    public decimal RegularSkillReadinessRate => Ratio(Regular.Sum - UnexpectedRegularCooldowns, Regular.Sum);

    public decimal SpecializedSkillReadinessRate => Ratio(UnexpectedSpecializedReadiness, Ultimate.Sum + Boss.Sum);

    public decimal MeanStrongestDamageRatio => Ratio(StrongestRatio.Sum, StrongestRatio.Count);

    public decimal MeanStrongestReadyDamageRatio => Ratio(StrongestReadyRatio.Sum, StrongestReadyRatio.Count);

    public decimal BehaviorFrequency(MonsterBehaviorType behavior)
        => Ratio(Behaviors.GetValueOrDefault(behavior), Count);

    public decimal ThreatFrequency(ThreatLevel threat)
        => Ratio(Threats.GetValueOrDefault(threat), Count);

    public decimal StrategyFrequency(MonsterStrategyKey key)
        => Ratio(StrategyDistribution.GetValueOrDefault(key), Count);

    public decimal StrategyFrequencyWithinThreat(MonsterStrategyKey key)
        => Ratio(StrategyDistribution.GetValueOrDefault(key), Threats.GetValueOrDefault(key.Threat));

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