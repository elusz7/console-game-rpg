using System.Text;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Factories;

public class MonsterFactory(IMonsterDao monsterDao, ISkillDao skillDao, IMonsterSkillSelector skillSelector,
    IRandomProvider randomProvider, ILogger<MonsterFactory> logger) : IMonsterFactory
{
    private readonly IMonsterDao _monsterDao = monsterDao ?? throw new ArgumentNullException(nameof(monsterDao));
    private readonly ISkillDao _skillDao = skillDao ?? throw new ArgumentNullException(nameof(skillDao));

    private readonly IMonsterSkillSelector _skillSelector =
        skillSelector ?? throw new ArgumentNullException(nameof(skillSelector));

    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly ILogger<MonsterFactory> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private static readonly ElementType[] ElementTypes =
    [
        ElementType.Fire,
        ElementType.Ice,
        ElementType.Lightning,
        ElementType.Nature,
        ElementType.Radiance,
        ElementType.Abyssal
    ];

    // Dictionary to hold the number of monsters for each threat level in each campaign level
    private readonly Dictionary<int, Dictionary<ThreatLevel, int>> _campaignMonsters = Enumerable.Range(1, 20)
        .ToDictionary(level => level, GenerateMonstersForLevel);


    public List<Monster> GenerateMonsters(int level, bool campaign, int roomCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (campaign && level > 20)
            throw new ArgumentOutOfRangeException(nameof(level), "Campaign levels cannot exceed 20.");
        
        if (!campaign)
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomCount);

        _logger.LogDebug("Generating monsters for floor {FloorLevel}. Campaign: {Campaign}, Room count: {RoomCount}",
            level, campaign, roomCount);

        var nameCounts = new Dictionary<string, int>();

        var selectedMonsters = campaign
            ? GenerateCampaignMonsters(level, nameCounts)
            : GenerateRandomMonsters(level, nameCounts, roomCount);

        if (selectedMonsters.Count == 0)
            throw new InvalidOperationException("No monsters selected for combat");

        SetMonsterSkills(level, selectedMonsters);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var threatCounts = selectedMonsters.GroupBy(m => m.ThreatLevel).ToDictionary(g => g.Key, g => g.Count());

            _logger.LogDebug(
                "Generated {MonsterCount} monsters for floor {FloorLevel}. Low: {LowCount}, Medium: {MediumCount}, High: {HighCount}, Elite: {EliteCount}, Boss: {BossCount}",
                selectedMonsters.Count, level,
                threatCounts.GetValueOrDefault(ThreatLevel.Low),
                threatCounts.GetValueOrDefault(ThreatLevel.Medium),
                threatCounts.GetValueOrDefault(ThreatLevel.High),
                threatCounts.GetValueOrDefault(ThreatLevel.Elite),
                threatCounts.GetValueOrDefault(ThreatLevel.Boss));
        }

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var monster in selectedMonsters)
            {
                _logger.LogTrace(
                    "Generated monster {MonsterName}. Level: {MonsterLevel}, Threat: {ThreatLevel}, Health: {MaxHealth}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}, Damage type: {DamageType}",
                    monster.Name, monster.Level, monster.ThreatLevel, monster.MaxHealth, monster.AttackPower,
                    monster.DefensePower, monster.Resistance, monster.DamageType);

                _logger.LogTrace(
                    "Monster {MonsterName} elemental properties. Attack element: {AttackElement}, Elemental power: {ElementalPower}, Vulnerability: {Vulnerability}, Resilience: {Resilience}",
                    monster.Name, monster.AttackElement, monster.ElementalPower, monster.Vulnerability,
                    monster.Resilience);
            }
        }

        return selectedMonsters;
    }

    private List<Monster> GenerateCampaignMonsters(int level, Dictionary<string, int> nameCounts)
    {
        var monsters = new List<Monster>();

        if (!_campaignMonsters.TryGetValue(level, out var monstersForLevel))
            return monsters;

        _logger.LogDebug(
            "Generating campaign monsters for floor {FloorLevel}. Requested monster count: {RequestedMonsterCount}",
            level, monstersForLevel.Values.Sum());

        foreach (var (threatLevel, monsterCount) in monstersForLevel)
        {
            var availableMonsters = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(level, threatLevel);

            _logger.LogDebug(
                "Campaign floor {FloorLevel}, threat {ThreatLevel}: Requested {RequestedMonsterCount} monsters from {AvailableTemplateCount} available templates.",
                level, threatLevel, monsterCount, availableMonsters.Count);

            if (availableMonsters.Count == 0)
                throw new InvalidOperationException(
                    $"No monsters available for campaign level {level} with threat level {threatLevel}.");

            for (int i = 0; i < monsterCount; i++)
            {
                var randomMonsterBase = availableMonsters[_randomProvider.Next(availableMonsters.Count)];

                monsters.Add(CreateMonster(randomMonsterBase, level, nameCounts));
            }
        }

        return monsters;
    }


    private List<Monster> GenerateRandomMonsters(int level, Dictionary<string, int> nameCounts, int roomCount)
    {
        var availableMonsters = _monsterDao.GetNonBossMonstersByMaxLevel(level);

        _logger.LogDebug("Retrieved {AvailableTemplateCount} non-boss monster templates for floor {FloorLevel}.",
            availableMonsters.Count, level);

        if (availableMonsters.Count == 0)
            throw new InvalidOperationException($"No non-boss monsters available for level {level}.");

        var targetWeight = checked(level * roomCount) * 3.5;
        var maxMonsterCount = roomCount * 2;
        var maxEliteCount = Math.Max(1, roomCount / 10);

        _logger.LogDebug(
            "Random monster generation budget for floor {FloorLevel}. Target weight: {TargetWeight}, Maximum monsters: {MaxMonsterCount}, Maximum elites: {MaxEliteCount}",
            level, targetWeight, maxMonsterCount, maxEliteCount);

        var monsters = new List<Monster>();
        var currentWeight = 0.0;
        var eliteCount = 0;

        while (currentWeight < targetWeight && monsters.Count < maxMonsterCount)
        {
            var remainingWeight = targetWeight - currentWeight;

            // Once the Elite limit is reached, exclude Elite monsters.
            var eligibleBases = availableMonsters
                .Where(m => m is not EliteMonster || eliteCount < maxEliteCount)
                .ToList();

            if (eligibleBases.Count == 0)
            {
                _logger.LogDebug(
                    "Random monster generation stopped for floor {FloorLevel}: No eligible monster templates remain.",
                    level);

                break;
            }

            // Create leveled candidates so their actual generated stats
            // are used when calculating weight.
            var candidates = eligibleBases.Select(monsterBase =>
                {
                    var candidateNameCounts = new Dictionary<string, int>(nameCounts);

                    var monster = CreateMonster(monsterBase, level, candidateNameCounts);

                    return (Monster: monster, NameCounts: candidateNameCounts);
                })
                .Select(candidate => (
                    candidate.Monster,
                    candidate.NameCounts,
                    Weight: CalculateMonsterWeight(candidate.Monster)))
                .Where(candidate => candidate.Weight <= remainingWeight)
                .ToList();

            if (candidates.Count == 0)
            {
                _logger.LogDebug(
                    "Random monster generation stopped for floor {FloorLevel}: No candidates fit the remaining weight budget of {RemainingWeight:F2}.",
                    level, remainingWeight);

                break;
            }

            var selected = candidates[_randomProvider.Next(candidates.Count)];

            monsters.Add(selected.Monster);
            currentWeight += selected.Weight;

            if (selected.Monster is EliteMonster)
                eliteCount++;

            if (_logger.IsEnabled(LogLevel.Trace))
            {
                _logger.LogTrace("Selected monster {MonsterName} for floor {FloorLevel}. Weight: {MonsterWeight:F2}, Current weight: {CurrentWeight:F2}, Remaining weight: {RemainingWeight:F2}, Elite count: {EliteCount}",
                    selected.Monster.Name, level, selected.Weight, currentWeight, targetWeight - currentWeight, eliteCount);
            }
            // Only retain the naming changes for the selected monster.
            nameCounts.Clear();

            foreach (var (name, count) in selected.NameCounts)
                nameCounts[name] = count;
        }

        var utilization = targetWeight > 0 ? currentWeight / targetWeight * 100 : 0;

        _logger.LogDebug(
            "Completed random monster selection for floor {FloorLevel}. Monsters: {MonsterCount}/{MaxMonsterCount}, Elites: {EliteCount}/{MaxEliteCount}, Weight: {CurrentWeight:F2}/{TargetWeight:F2}, Utilization: {WeightUtilization:F2}%",
            level, monsters.Count, maxMonsterCount, eliteCount, maxEliteCount, currentWeight, targetWeight,
            utilization);

        return monsters;
    }

    private Monster CreateMonster(Monster monsterBase, int level, Dictionary<string, int> nameCounts)
    {
        var newMonster = monsterBase switch
        {
            BossMonster => SetBaseProperties(
                new BossMonster(_skillSelector), monsterBase, nameCounts),

            EliteMonster => SetBaseProperties(
                new EliteMonster(_skillSelector, (MonsterBehaviorType)_randomProvider.Next(1, 6)),
                monsterBase, nameCounts),

            _ => SetBaseProperties(new Monster
            {
                Strategy = Monster.GetStrategyFor(
                    (MonsterBehaviorType)_randomProvider.Next(1, 6), _skillSelector)
            }, monsterBase, nameCounts)
        };

        newMonster.SetLevel(level);
        SetElementalProperties(newMonster);

        return newMonster;
    }

    private T SetBaseProperties<T>(T monster, Monster monsterBase, Dictionary<string, int> nameCounts) where T : Monster
    {
        monster.Name = GetMonsterName(monsterBase.Name, nameCounts);
        monster.Level = monsterBase.Level;
        monster.ThreatLevel = monsterBase.ThreatLevel;
        monster.MonsterType = monsterBase.MonsterType;
        monster.Description = monsterBase.Description;
        monster.Skills = [.. monsterBase.Skills.Select(skill => skill.Clone())];
        monster.AttackPower = monsterBase.AttackPower;
        monster.DefensePower = monsterBase.DefensePower;
        monster.Resistance = monsterBase.Resistance;
        monster.AggressionLevel = monsterBase.AggressionLevel;
        monster.MaxHealth = monsterBase.MaxHealth;
        monster.DamageType = monsterBase.DamageType;
        monster.IsCore = monsterBase.IsCore;

        return monster;
    }

    private void SetElementalProperties(Monster monster)
    {
        //set up random elements so that even if the base monster is pulled several times, the elements will be different
        //the only difference requirements: vulnerability can't equal resilience or attack element
        var attackElement = GetRandomElement();

        var vulnerability = GetRandomElement();
        while (attackElement == vulnerability)
        {
            vulnerability = GetRandomElement(); //vulnerability can't equal attack element
        }

        var resilience = GetRandomElement();
        while (vulnerability == resilience)
        {
            resilience = GetRandomElement(); //resilience can't equal vulnerability, but attack element is fine
        }

        // ElementalPower = 15% of AttackPower, minimum 1
        var elementalPower = Math.Max(
            1,
            (int)Math.Round(monster.AttackPower * 0.15,
                MidpointRounding.AwayFromZero));

        //add elemental properties to monsters based on their threat level
        switch (monster.ThreatLevel)
        {
            case ThreatLevel.Boss:
            case ThreatLevel.Elite:
                monster.Resilience = resilience;
                goto case ThreatLevel.High;

            case ThreatLevel.High:
                monster.Vulnerability = vulnerability;
                goto case ThreatLevel.Medium;

            case ThreatLevel.Medium:
                monster.AttackElement = attackElement;
                monster.ElementalPower = elementalPower;
                break;

            case ThreatLevel.Low:
            default:
                break;
        }
    }

    private ElementType GetRandomElement()
    {
        return ElementTypes[_randomProvider.Next(ElementTypes.Length)];
    }

    private string GetMonsterName(string baseName, Dictionary<string, int> nameCounts)
    {
        string[] modifiers =
        [
            "Fierce", "Arcane", "Twisted", "Burning", "Rotting",
            "Grizzled", "Cackling", "Frostbitten", "Shadowed", "Lucky",
            "Silent", "Enraged", "Giggling", "Eldritch", "Cracked",
            "Slippery", "Vicious", "Bloody", "Ancient", "Frantic"
        ];

        // Ensure we always start at 1
        int count = nameCounts.GetValueOrDefault(baseName, 0);

        count++; // increment before using
        nameCounts[baseName] = count;

        var numeral = count <= 3999 ? ToRoman(count) : count.ToString();
        var modifier = modifiers[_randomProvider.Next(modifiers.Length)];

        return $"{baseName} {numeral} the {modifier}";
    }

    private static string ToRoman(int number)
    {
        if (number < 1 || number > 3999)
            throw new ArgumentOutOfRangeException(nameof(number), "Value must be between 1 and 3999.");

        var romanNumerals = new[]
        {
            (1000, "M"),
            (900, "CM"),
            (500, "D"),
            (400, "CD"),
            (100, "C"),
            (90, "XC"),
            (50, "L"),
            (40, "XL"),
            (10, "X"),
            (9, "IX"),
            (5, "V"),
            (4, "IV"),
            (1, "I")
        };

        var result = new StringBuilder();

        foreach (var (value, numeral) in romanNumerals)
        {
            while (number >= value)
            {
                result.Append(numeral);
                number -= value;
            }
        }

        return result.ToString();
    }

    private void SetMonsterSkills(int level, List<Monster> monsters)
    {
        var allSkills = _skillDao.GetUnassignedSkillsByMaxLevel(level);

        _logger.LogDebug(
            "Retrieved {AvailableSkillCount} available skill templates for {MonsterCount} monsters on floor {FloorLevel}.",
            allSkills.Count, monsters.Count, level);

        if (allSkills.Count == 0)
        {
            _logger.LogDebug(
                "Skipping additional monster skill assignment for floor {FloorLevel}: No skill templates available.",
                level);

            return;
        }

        var assignedSkillCount = 0;

        foreach (var monster in monsters)
        {
            var previousSkillCount = monster.Skills.Count;

            AssignSkillsToMonster(monster, allSkills);

            assignedSkillCount += monster.Skills.Count - previousSkillCount;
        }

        _logger.LogDebug(
            "Assigned {AssignedSkillCount} additional skills to {MonsterCount} monsters on floor {FloorLevel}.",
            assignedSkillCount, monsters.Count, level);
    }

    private void AssignSkillsToMonster(Monster monster, List<Skill> allSkills)
    {
        var selectedSkills = new List<Skill>();

        int currentAttackSkillCount = monster.Skills.Count(s => s is MartialSkill || s is MagicSkill);
        int currentSupportSkillCount = monster.Skills.Count(s => s is SupportSkill);
        int currentUltimateSkillCount = monster.Skills.Count(s => s is UltimateSkill);
        int currentBossSkillCount = monster.Skills.Count(s => s is BossSkill);

        int attackSkillDeficit = Math.Max(0, monster.Level + (monster.Level / 2) - currentAttackSkillCount);
        int supportSkillDeficit = Math.Max(0, monster.Level / 2 - currentSupportSkillCount);

        var martialSkills = GetAvailableSkills<MartialSkill>(allSkills, monster);
        var magicSkills = GetAvailableSkills<MagicSkill>(allSkills, monster);
        var supportSkills = GetAvailableSkills<SupportSkill>(allSkills, monster);
        var ultimateSkills = GetAvailableSkills<UltimateSkill>(allSkills, monster);
        var bossSkills = GetAvailableSkills<BossSkill>(allSkills, monster);

        AssignBossSkills(monster, bossSkills, currentBossSkillCount, selectedSkills);
        AssignUltimateSkill(monster, ultimateSkills, currentUltimateSkillCount, selectedSkills);
        AssignAttackSkills(monster, martialSkills, magicSkills, attackSkillDeficit, selectedSkills);
        AssignSupportSkills(monster, supportSkills, supportSkillDeficit, selectedSkills);

        monster.Skills.AddRange(selectedSkills);

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            _logger.LogTrace("Assigned {AssignedSkillCount} additional skills to monster {MonsterName}. Total skills: {TotalSkillCount}, Attack skill deficit before assignment: {AttackSkillDeficit}, Support skill deficit before assignment: {SupportSkillDeficit}",
                selectedSkills.Count, monster.Name, monster.Skills.Count, attackSkillDeficit, supportSkillDeficit);

            foreach (var skill in selectedSkills)
            {
                _logger.LogTrace("Assigned skill {SkillName} of type {SkillType} to monster {MonsterName}.", skill.Name, skill.GetType().Name, monster.Name);
            }
        }
    }

    private static List<Skill> GetAvailableSkills<TSkill>(List<Skill> allSkills, Monster monster) where TSkill : Skill
    {
        return allSkills
            .OfType<TSkill>()
            .Where(skill =>
                skill.RequiredLevel <= monster.Level &&
                monster.Skills.All(existing => existing.Name != skill.Name))
            .Cast<Skill>()
            .ToList();
    }

    private void AssignBossSkills(Monster monster, List<Skill> bossSkills, int currentBossSkillCount,
        List<Skill> selectedSkills)
    {
        if (monster is not BossMonster)
            return;

        int deficit = 3 - currentBossSkillCount;

        AddRandomSkills(bossSkills, deficit, monster, selectedSkills);
    }

    private void AssignUltimateSkill(Monster monster, List<Skill> ultimateSkills, int currentUltimateSkillCount,
        List<Skill> selectedSkills)
    {
        if (monster is not EliteMonster || currentUltimateSkillCount >= 1)
            return;

        AddRandomSkills(ultimateSkills, 1, monster, selectedSkills);
    }

    private void AssignAttackSkills(Monster monster, List<Skill> martialSkills, List<Skill> magicSkills, int deficit,
        List<Skill> selectedSkills)
    {
        if (deficit <= 0)
            return;

        var usableSkills = monster.DamageType switch
        {
            DamageType.Martial => martialSkills,
            DamageType.Magical => magicSkills,
            DamageType.Hybrid => [.. martialSkills, .. magicSkills],
            _ => throw new ArgumentOutOfRangeException(nameof(monster), monster.DamageType,
                "Unsupported monster damage type.")
        };

        AddRandomSkills(usableSkills, deficit, monster, selectedSkills);
    }

    private void AssignSupportSkills(Monster monster, List<Skill> supportSkills, int deficit,
        List<Skill> selectedSkills)
    {
        AddRandomSkills(supportSkills, deficit, monster, selectedSkills);
    }

    private void AddRandomSkills(List<Skill> availableSkills, int count, Monster monster, List<Skill> selectedSkills)
    {
        for (int i = 0; i < count && availableSkills.Count > 0; i++)
        {
            var selected = availableSkills[_randomProvider.Next(availableSkills.Count)];

            var clone = selected.Clone();
            clone.InitializeSkill(monster.Level);

            selectedSkills.Add(clone);
            availableSkills.Remove(selected);
        }
    }
    
    internal static int GetCampaignMonsterCount(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (level > 20)
            throw new ArgumentOutOfRangeException(nameof(level), "Campaign levels cannot exceed 20.");

        return GenerateMonstersForLevel(level).Values.Sum();
    }

    internal static Dictionary<ThreatLevel, int> GenerateMonstersForLevel(int level)
    {
        var result = new Dictionary<ThreatLevel, int>();

        // Base values with level-based scaling logic
        if (level < 10)
        {
            result[ThreatLevel.Low] = Math.Min(10, 2 + (level / 2));
            result[ThreatLevel.Medium] = level >= 2 ? 1 + (level / 4) : 0;
            result[ThreatLevel.High] = level >= 3 ? 1 + (level - 3) / 4 : 0;
            result[ThreatLevel.Elite] = level >= 6 ? (level - 5) / 5 : 0;
        }
        else if (level == 10)
        {
            result[ThreatLevel.Boss] = 1;
        }
        else
        {
            result[ThreatLevel.Low] = 10 - Math.Min(5, (level - 10) / 2); // taper off
            result[ThreatLevel.Medium] = 2 + (level - 10) / 3;
            result[ThreatLevel.High] = 1 + (level - 10) / 3;
            result[ThreatLevel.Elite] = 1 + (level - 10) / 4;
            result[ThreatLevel.Boss] = (level % 5 == 0) ? 1 : 0; // Boss every 5 levels
        }

        // Remove zero entries for cleanliness
        return result.Where(kv => kv.Value > 0)
            .ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    private static double CalculateMonsterWeight(Monster monster)
    {
        return (monster.AttackPower * 0.40)
               + (monster.DefensePower * 0.30)
               + (monster.Resistance * 0.30);
    }
}