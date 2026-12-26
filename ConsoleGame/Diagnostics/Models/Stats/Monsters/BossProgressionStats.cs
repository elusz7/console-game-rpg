using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class BossProgressionStats
{
    private const decimal ValidationTolerance = 0.000001M;

    public readonly MonsterProgressionStats[] Phases =
        Enumerable.Range(0, MAXIMUM_PHASES).Select(_ => new MonsterProgressionStats()).ToArray();

    public readonly Metric TotalHP = new(), Reward = new();

    public readonly Metric[] BossSkillDamage = CreatePhaseMetrics();
    public readonly Metric[] UltimateSkillDamage = CreatePhaseMetrics();
    public readonly Metric[] StrongestBossSkillDamage = CreatePhaseMetrics();
    public readonly Metric[] StrongestBossSkillRatio = CreatePhaseMetrics();
    public readonly Metric[] BasicAttackDamage = CreatePhaseMetrics();

    public readonly Metric[] SignatureCount = CreatePhaseMetrics();
    public readonly Metric[] UltimateCount = CreatePhaseMetrics();

    public int Completed;

    private static Metric[] CreatePhaseMetrics()
    {
        return Enumerable.Range(0, MAXIMUM_PHASES).Select(_ => new Metric()).ToArray();
    }

    public void Add(BossMonster boss, bool bossOnlyFloor)
    {
        ArgumentNullException.ThrowIfNull(boss);

        Reward.Add(boss.CalculateGoldReward(bossOnlyFloor));

        long total = 0;

        EvaluatePhases(boss, (currentBoss, phase) =>
        {
            if (phase is < 1 or > MAXIMUM_PHASES)
                throw new InvalidOperationException("Invalid boss progression phase.");

            var index = phase - 1;

            Phases[index].Add(currentBoss, includeSkills: false);

            total = checked(total + currentBoss.MaxHealth);

            var basicDamage = GetRawBasicDamage(currentBoss);

            BasicAttackDamage[index].Add(basicDamage);

            var signatures = currentBoss.Skills.OfType<BossSkill>()
                .Where(s => Eligible(currentBoss, s))
                .Select(s => GetRawSkillDamage(currentBoss, s))
                .ToList();

            var ultimates = currentBoss.Skills.OfType<UltimateSkill>()
                .Where(s => Eligible(currentBoss, s))
                .Select(s => GetRawSkillDamage(currentBoss, s))
                .ToList();

            SignatureCount[index].Add(signatures.Count);
            UltimateCount[index].Add(ultimates.Count);

            foreach (var damage in signatures)
                BossSkillDamage[index].Add(damage);

            foreach (var damage in ultimates)
                UltimateSkillDamage[index].Add(damage);

            if (signatures.Count > 0)
            {
                var strongestDamage = signatures.Max();

                StrongestBossSkillDamage[index].Add(strongestDamage);

                if (basicDamage > 0M)
                    StrongestBossSkillRatio[index].Add(strongestDamage / basicDamage);
            }
        });

        TotalHP.Add(total);
        Completed = checked(Completed + 1);
    }

    public void Merge(BossProgressionStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge boss progression statistics into themselves.", nameof(other));
        
        other.Validate(other.Completed);

        Completed = checked(Completed + other.Completed);

        TotalHP.Merge(other.TotalHP);
        Reward.Merge(other.Reward);

        for (var i = 0; i < MAXIMUM_PHASES; i++)
        {
            Phases[i].Merge(other.Phases[i]);

            BossSkillDamage[i].Merge(other.BossSkillDamage[i]);
            UltimateSkillDamage[i].Merge(other.UltimateSkillDamage[i]);

            StrongestBossSkillDamage[i].Merge(other.StrongestBossSkillDamage[i]);
            StrongestBossSkillRatio[i].Merge(other.StrongestBossSkillRatio[i]);

            BasicAttackDamage[i].Merge(other.BasicAttackDamage[i]);

            SignatureCount[i].Merge(other.SignatureCount[i]);
            UltimateCount[i].Merge(other.UltimateCount[i]);
        }
    }

    public void Validate(int expectedBosses)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedBosses);

        ValidateSamples(expectedBosses);
        ValidatePhaseCollections();
        ValidatePhases();
        ValidateTotals();
    }

    private void ValidateSamples(int expectedBosses)
    {
        if (Completed < 0 || Completed != expectedBosses)
            throw new InvalidOperationException("Completed boss transitions do not reconcile.");

        if (TotalHP.Count != Completed || Reward.Count != Completed)
            throw new InvalidOperationException("Boss reward or total health observations do not reconcile.");

        if (Completed > 0 && (TotalHP.Minimum <= 0M || Reward.Minimum < 0M))
            throw new InvalidOperationException("Invalid boss progression health or reward measurements.");
    }

    private void ValidatePhaseCollections()
    {
        Metric[][] collections =
        [
            BossSkillDamage,
            UltimateSkillDamage,
            StrongestBossSkillDamage,
            StrongestBossSkillRatio,
            BasicAttackDamage,
            SignatureCount,
            UltimateCount
        ];

        if (Phases.Length != MAXIMUM_PHASES || collections.Any(c => c.Length != MAXIMUM_PHASES))
            throw new InvalidOperationException("Invalid boss progression phase collections.");
    }

    private void ValidatePhases()
    {
        for (var i = 0; i < MAXIMUM_PHASES; i++)
        {
            Phases[i].Validate(Completed, includeSkills: false);

            ValidatePhaseSamples(i);
            ValidatePhaseDamage(i);
            ValidatePhaseSkills(i);
        }
    }

    private void ValidatePhaseSamples(int index)
    {
        Metric[] required =
        [
            BasicAttackDamage[index],
            SignatureCount[index],
            UltimateCount[index]
        ];

        if (required.Any(m => m.Count != Completed))
            throw new InvalidOperationException($"Boss phase {index + 1} observations do not reconcile.");

        if (StrongestBossSkillDamage[index].Count > Completed ||
            StrongestBossSkillRatio[index].Count > StrongestBossSkillDamage[index].Count)
        {
            throw new InvalidOperationException($"Boss phase {index + 1} strongest skill observations do not reconcile.");
        }
    }

    private void ValidatePhaseDamage(int index)
    {
        Metric[] damageMetrics =
        [
            BasicAttackDamage[index],
            BossSkillDamage[index],
            UltimateSkillDamage[index],
            StrongestBossSkillDamage[index],
            StrongestBossSkillRatio[index]
        ];

        if (damageMetrics.Any(m => m.Count > 0 && m.Minimum < 0M))
            throw new InvalidOperationException($"Boss phase {index + 1} contains negative damage measurements.");

        var signatures = BossSkillDamage[index];
        var strongest = StrongestBossSkillDamage[index];

        if (signatures.Count == 0 && strongest.Count != 0)
            throw new InvalidOperationException($"Boss phase {index + 1} strongest signature recorded without signatures.");

        if (strongest.Count > signatures.Count)
            throw new InvalidOperationException($"Boss phase {index + 1} strongest signature observations exceed assigned signatures.");

        if (strongest.Count > 0 && strongest.Maximum > signatures.Maximum + ValidationTolerance)
            throw new InvalidOperationException($"Boss phase {index + 1} strongest signature exceeds recorded signature damage.");

        if (strongest.Sum > signatures.Sum + ValidationTolerance)
            throw new InvalidOperationException($"Boss phase {index + 1} strongest signature totals exceed recorded signature damage.");
    }

    private void ValidatePhaseSkills(int index)
    {
        var signatures = SignatureCount[index];
        var ultimates = UltimateCount[index];

        if ((signatures.Count > 0 && signatures.Minimum < 0M) ||
            (ultimates.Count > 0 && ultimates.Minimum < 0M))
        {
            throw new InvalidOperationException($"Boss phase {index + 1} contains negative skill counts.");
        }

        if (BossSkillDamage[index].Count != signatures.Sum ||
            UltimateSkillDamage[index].Count != ultimates.Sum)
        {
            throw new InvalidOperationException($"Boss phase {index + 1} skill observations do not reconcile.");
        }

        if (signatures.Sum == 0M && StrongestBossSkillDamage[index].Count != 0)
            throw new InvalidOperationException($"Boss phase {index + 1} signature observations do not reconcile.");

        if (BasicAttackDamage[index].Count > 0 &&
            BasicAttackDamage[index].Maximum == 0M &&
            StrongestBossSkillRatio[index].Count != 0)
        {
            throw new InvalidOperationException($"Boss phase {index + 1} damage ratios recorded without positive basic damage.");
        }
        
        if (signatures.Count > 0 && signatures.Minimum > 0M &&
            StrongestBossSkillDamage[index].Count != Completed)
        {
            throw new InvalidOperationException(
                $"Boss phase {index + 1} is missing strongest signature observations.");
        }

        if (signatures.Count > 0 && signatures.Minimum > 0M &&
            BasicAttackDamage[index].Minimum > 0M &&
            StrongestBossSkillRatio[index].Count != Completed)
        {
            throw new InvalidOperationException(
                $"Boss phase {index + 1} is missing strongest signature damage ratios.");
        }
    }

    private void ValidateTotals()
    {
        var totalPhaseHealth = Phases.Sum(p => p.HP.Sum);

        if (Math.Abs(TotalHP.Sum - totalPhaseHealth) > ValidationTolerance)
            throw new InvalidOperationException("Total boss phase health does not reconcile.");
    }
}