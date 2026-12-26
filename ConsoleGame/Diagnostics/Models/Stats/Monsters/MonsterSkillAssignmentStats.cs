using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class MonsterSkillAssignmentStats
{
    // Population observations
    public long TotalFloors;
    public long TotalMonsters;
    public long TotalAssignments;

    // Runtime skill ownership
    public long UniqueSkillInstances;
    public long SharedSkillInstances;
    public long DuplicateSkillReferences;

    // Affected populations
    public long MonstersWithoutSkills;
    public long MonstersWithSharedSkills;
    public long MonstersWithDuplicateSkillReferences;

    public long FloorsWithSharedSkills;
    public long FloorsWithDuplicateSkillReferences;

    // Assignment distributions
    public readonly Dictionary<string, int> AssignedSkillNames = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> SharedSkillNames = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> DuplicateSkillNames = new(StringComparer.OrdinalIgnoreCase);

    #region Calculated Statistics

    public long MonstersWithSkills => TotalMonsters - MonstersWithoutSkills;

    public long CrossMonsterSharedAssignments => SharedSkillInstances - DuplicateSkillReferences;

    public decimal AverageMonstersPerFloor => Ratio(TotalMonsters, TotalFloors);

    public decimal AverageAssignmentsPerFloor => Ratio(TotalAssignments, TotalFloors);

    public decimal AverageAssignmentsPerMonster => Ratio(TotalAssignments, TotalMonsters);

    public decimal AverageAssignmentsPerSkilledMonster => Ratio(TotalAssignments, MonstersWithSkills);

    public decimal UniqueInstanceRate => Ratio(UniqueSkillInstances, TotalAssignments);

    public decimal SharedInstanceRate => Ratio(SharedSkillInstances, TotalAssignments);

    public decimal CrossMonsterSharingRate => Ratio(CrossMonsterSharedAssignments, TotalAssignments);

    public decimal DuplicateReferenceRate => Ratio(DuplicateSkillReferences, TotalAssignments);

    public decimal MonstersWithoutSkillsRate => Ratio(MonstersWithoutSkills, TotalMonsters);

    public decimal MonstersWithSharedSkillsRate => Ratio(MonstersWithSharedSkills, TotalMonsters);

    public decimal MonstersWithDuplicateReferencesRate => Ratio(MonstersWithDuplicateSkillReferences, TotalMonsters);

    public decimal FloorsWithSharedSkillsRate => Ratio(FloorsWithSharedSkills, TotalFloors);

    public decimal FloorsWithDuplicateReferencesRate => Ratio(FloorsWithDuplicateSkillReferences, TotalFloors);

    public bool HasSharedSkillInstances => SharedSkillInstances > 0;

    public bool HasCrossMonsterSharing => CrossMonsterSharedAssignments > 0;

    public bool HasDuplicateSkillReferences => DuplicateSkillReferences > 0;

    #endregion

    #region Floor Observation

    public void AddFloor(IEnumerable<Monster> monsters)
    {
        ArgumentNullException.ThrowIfNull(monsters);

        var floorMonsters = monsters.ToList();

        ValidateFloorMonsters(floorMonsters);

        var runtimeSkills = new Dictionary<Skill, Monster>(ReferenceEqualityComparer.Instance);

        var affectedMonsters = new HashSet<Monster>(ReferenceEqualityComparer.Instance);
        var duplicateReferenceMonsters = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        TotalFloors++;

        foreach (var monster in floorMonsters)
        {
            TotalMonsters++;
            TotalAssignments += monster.Skills.Count;

            if (monster.Skills.Count == 0)
                MonstersWithoutSkills++;

            var monsterSkills = new HashSet<Skill>(ReferenceEqualityComparer.Instance);

            foreach (var skill in monster.Skills)
            {
                Increment(AssignedSkillNames, skill.Name);

                if (!monsterSkills.Add(skill))
                {
                    DuplicateSkillReferences++;
                    SharedSkillInstances++;

                    duplicateReferenceMonsters.Add(monster);

                    Increment(DuplicateSkillNames, skill.Name);
                    Increment(SharedSkillNames, skill.Name);

                    continue;
                }

                if (runtimeSkills.TryGetValue(skill, out var owner))
                {
                    SharedSkillInstances++;

                    affectedMonsters.Add(owner);
                    affectedMonsters.Add(monster);

                    Increment(SharedSkillNames, skill.Name);
                }
                else
                {
                    runtimeSkills.Add(skill, monster);

                    UniqueSkillInstances++;
                }
            }
        }

        MonstersWithSharedSkills += affectedMonsters.Count;
        MonstersWithDuplicateSkillReferences += duplicateReferenceMonsters.Count;

        if (affectedMonsters.Count > 0)
            FloorsWithSharedSkills++;

        if (duplicateReferenceMonsters.Count > 0)
            FloorsWithDuplicateSkillReferences++;
    }

    private static void ValidateFloorMonsters(IReadOnlyList<Monster> monsters)
    {
        var references = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        foreach (var monster in monsters)
        {
            ArgumentNullException.ThrowIfNull(monster);

            if (!references.Add(monster))
                throw new InvalidOperationException("Duplicate monster instance in skill assignment observation.");

            foreach (var skill in monster.Skills)
            {
                ArgumentNullException.ThrowIfNull(skill);

                if (string.IsNullOrWhiteSpace(skill.Name))
                    throw new InvalidOperationException("Monster skill assignment contains an unnamed skill.");
            }
        }
    }

    #endregion

    #region Merging

    public void Merge(MonsterSkillAssignmentStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge monster skill assignment statistics into themselves.", nameof(other));

        checked
        {
            TotalFloors += other.TotalFloors;
            TotalMonsters += other.TotalMonsters;
            TotalAssignments += other.TotalAssignments;

            UniqueSkillInstances += other.UniqueSkillInstances;
            SharedSkillInstances += other.SharedSkillInstances;
            DuplicateSkillReferences += other.DuplicateSkillReferences;

            MonstersWithoutSkills += other.MonstersWithoutSkills;
            MonstersWithSharedSkills += other.MonstersWithSharedSkills;
            MonstersWithDuplicateSkillReferences += other.MonstersWithDuplicateSkillReferences;

            FloorsWithSharedSkills += other.FloorsWithSharedSkills;
            FloorsWithDuplicateSkillReferences += other.FloorsWithDuplicateSkillReferences;
        }

        MergeCounts(AssignedSkillNames, other.AssignedSkillNames);
        MergeCounts(SharedSkillNames, other.SharedSkillNames);
        MergeCounts(DuplicateSkillNames, other.DuplicateSkillNames);
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateCounters();
        ValidateAssignments();
        ValidateAffectedPopulations();
        ValidateDistributions();
    }

    private void ValidateCounters()
    {
        long[] counters =
        [
            TotalFloors, TotalMonsters, TotalAssignments,

            UniqueSkillInstances, SharedSkillInstances, DuplicateSkillReferences,

            MonstersWithoutSkills, MonstersWithSharedSkills,
            MonstersWithDuplicateSkillReferences,

            FloorsWithSharedSkills, FloorsWithDuplicateSkillReferences
        ];

        if (counters.Any(value => value < 0))
            throw new InvalidOperationException("Negative monster skill assignment quantities.");

        if (TotalFloors == 0 && (TotalMonsters != 0 || TotalAssignments != 0))
            throw new InvalidOperationException("Monster skill assignments recorded without floor observations.");
    }

    private void ValidateAssignments()
    {
        if (UniqueSkillInstances + SharedSkillInstances != TotalAssignments)
            throw new InvalidOperationException("Monster runtime skill instances do not reconcile.");

        if (SharedSkillInstances > TotalAssignments)
            throw new InvalidOperationException("Shared skill instances exceed total assignments.");

        if (DuplicateSkillReferences > SharedSkillInstances)
            throw new InvalidOperationException("Duplicate skill references exceed repeated runtime skill assignments.");

        if (MonstersWithoutSkills > TotalMonsters)
            throw new InvalidOperationException("Monsters without skills exceed total monsters.");

        if (TotalAssignments < MonstersWithSkills)
            throw new InvalidOperationException("Skill assignments are below the number of monsters possessing skills.");

        if (MonstersWithSkills == 0 && TotalAssignments != 0)
            throw new InvalidOperationException("Skill assignments recorded without monsters possessing skills.");

        if (TotalAssignments > 0 && UniqueSkillInstances == 0)
            throw new InvalidOperationException("Skill assignments recorded without unique runtime instances.");
    }

    private void ValidateAffectedPopulations()
    {
        if (MonstersWithSharedSkills > MonstersWithSkills ||
            MonstersWithDuplicateSkillReferences > MonstersWithSkills)
        {
            throw new InvalidOperationException("Affected monster populations exceed monsters possessing skills.");
        }

        if (FloorsWithSharedSkills > TotalFloors ||
            FloorsWithDuplicateSkillReferences > TotalFloors)
        {
            throw new InvalidOperationException("Affected floor observations exceed total floors.");
        }

        if (CrossMonsterSharedAssignments == 0 &&
            (MonstersWithSharedSkills != 0 || FloorsWithSharedSkills != 0))
        {
            throw new InvalidOperationException("Affected populations recorded without cross-monster skill sharing.");
        }

        if (CrossMonsterSharedAssignments > 0 &&
            (MonstersWithSharedSkills < 2 || FloorsWithSharedSkills == 0))
        {
            throw new InvalidOperationException("Cross-monster skill sharing is missing affected populations.");
        }

        if (DuplicateSkillReferences == 0 &&
            (MonstersWithDuplicateSkillReferences != 0 || FloorsWithDuplicateSkillReferences != 0))
        {
            throw new InvalidOperationException("Affected populations recorded without duplicate skill references.");
        }

        if (DuplicateSkillReferences > 0 &&
            (MonstersWithDuplicateSkillReferences == 0 || FloorsWithDuplicateSkillReferences == 0))
        {
            throw new InvalidOperationException("Duplicate skill references are missing affected populations.");
        }

        if (FloorsWithSharedSkills > MonstersWithSharedSkills / 2 ||
            FloorsWithSharedSkills > CrossMonsterSharedAssignments)
        {
            throw new InvalidOperationException("Shared skill floor observations do not reconcile.");
        }

        if (MonstersWithDuplicateSkillReferences > DuplicateSkillReferences ||
            FloorsWithDuplicateSkillReferences > MonstersWithDuplicateSkillReferences)
        {
            throw new InvalidOperationException("Duplicate skill reference observations do not reconcile.");
        }
    }

    private void ValidateDistributions()
    {
        ValidateDistribution(AssignedSkillNames, TotalAssignments, "assigned");
        ValidateDistribution(SharedSkillNames, SharedSkillInstances, "shared");
        ValidateDistribution(DuplicateSkillNames, DuplicateSkillReferences, "duplicate");

        foreach (var (name, count) in SharedSkillNames)
        {
            if (count > AssignedSkillNames.GetValueOrDefault(name))
                throw new InvalidOperationException($"Shared skill observations exceed assignments for '{name}'.");
        }

        foreach (var (name, count) in DuplicateSkillNames)
        {
            if (count > SharedSkillNames.GetValueOrDefault(name))
                throw new InvalidOperationException($"Duplicate skill observations exceed repeated references for '{name}'.");
        }
    }

    private static void ValidateDistribution(Dictionary<string, int> distribution, long expected, string category)
    {
        if (distribution.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0))
            throw new InvalidOperationException($"Invalid monster {category} skill distribution entries.");

        if (distribution.Values.Sum(count => (long)count) != expected)
            throw new InvalidOperationException($"Monster {category} skill distribution does not reconcile.");
    }

    #endregion

    #region Helpers

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;

    #endregion
}