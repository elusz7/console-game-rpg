using System.Text;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Factories;

public class MonsterFactory(
    IMonsterDao monsterDao,
    ISkillDao skillDao,
    IMonsterSkillAssignmentService skillAssignmentService,
    IMonsterSkillSelector skillSelector,
    IRandomProvider randomProvider,
    ILogger<MonsterFactory> logger) : IMonsterFactory
{
    private readonly IMonsterDao _monsterDao = monsterDao ?? throw new ArgumentNullException(nameof(monsterDao));
    private readonly ISkillDao _skillDao = skillDao ?? throw new ArgumentNullException(nameof(skillDao));

    private readonly IMonsterSkillAssignmentService _skillAssignmentService =
        skillAssignmentService ?? throw new ArgumentNullException(nameof(skillAssignmentService));

    private readonly IMonsterSkillSelector _skillSelector =
        skillSelector ?? throw new ArgumentNullException(nameof(skillSelector));

    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly ILogger<MonsterFactory> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private static readonly MonsterBehaviorType[] MonsterBehaviors =
    [
        .. Enum.GetValues<MonsterBehaviorType>()
            .Where(behavior => behavior != MonsterBehaviorType.Boss)
    ];

    private static readonly ElementType[] ElementTypes = Enum.GetValues<ElementType>();

    private const decimal ElementalPowerMultiplier = 0.15M;
    private const int MinimumElementalPower = 1;

    private const decimal DungeonMonstersPerRoom = 1.50M;
    private const decimal DungeonOverrunMultiplier = 1.50M;


    public List<Monster> GenerateMonsters(int level, bool campaign, int roomCount, MonsterScalingProfile profile)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(profile);

        switch (campaign)
        {
            case true when level > 20:
                throw new ArgumentOutOfRangeException(nameof(level), "Campaign levels cannot exceed 20.");
            case false:
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomCount);
                break;
        }

        profile.Validate();

        _logger.LogDebug("Generating monsters for floor {FloorLevel}. Campaign: {Campaign}, Room count: {RoomCount}",
            level, campaign, roomCount);

        var nameCounts = new Dictionary<string, int>();

        var selectedMonsters = campaign
            ? GenerateCampaignMonsters(level, nameCounts, profile)
            : GenerateRandomMonsters(level, nameCounts, roomCount, profile);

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
                    "Generated monster {MonsterName}. Level: {MonsterLevel}, Threat: {ThreatLevel}, Behavior: {BehaviorType}, Health: {MaxHealth}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}, Damage type: {DamageType}",
                    monster.Name, monster.Level, monster.ThreatLevel, monster.BehaviorType, monster.MaxHealth,
                    monster.AttackPower,
                    monster.DefensePower, monster.Resistance, monster.DamageType);

                _logger.LogTrace(
                    "Monster {MonsterName} elemental properties. Attack element: {AttackElement}, Elemental power: {ElementalPower}, Vulnerability: {Vulnerability}, Resilience: {Resilience}",
                    monster.Name, monster.AttackElement, monster.ElementalPower, monster.Vulnerability,
                    monster.Resilience);
            }
        }

        return selectedMonsters;
    }

    private List<Monster> GenerateCampaignMonsters(int level, Dictionary<string, int> nameCounts,
        MonsterScalingProfile profile)
    {
        var monsters = new List<Monster>();

        var monstersForLevel = GenerateMonstersForLevel(level);

        _logger.LogDebug(
            "Generating campaign monsters for floor {FloorLevel}. Requested monster count: {RequestedMonsterCount}",
            level, monstersForLevel.Values.Sum());

        foreach (var (threatLevel, monsterCount) in monstersForLevel)
        {
            List<Monster> availableMonsters;

            using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateLookup))
                availableMonsters = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(level, threatLevel);

            _logger.LogDebug(
                "Campaign floor {FloorLevel}, threat {ThreatLevel}: Requested {RequestedMonsterCount} monsters from {AvailableTemplateCount} available templates.",
                level, threatLevel, monsterCount, availableMonsters.Count);

            if (availableMonsters.Count == 0)
                throw new InvalidOperationException(
                    $"No monsters available for campaign level {level} with threat level {threatLevel}.");

            for (int i = 0; i < monsterCount; i++)
            {
                Monster randomMonsterBase;

                using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateSelection))
                    randomMonsterBase = availableMonsters[_randomProvider.Next(availableMonsters.Count)];

                monsters.Add(CreateMonster(randomMonsterBase, level, nameCounts, profile));
            }
        }

        return monsters;
    }

    private List<Monster> GenerateRandomMonsters(int level, Dictionary<string, int> nameCounts, int roomCount,
        MonsterScalingProfile profile)
    {
        List<Monster> allAvailableMonsters;

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateLookup))
            allAvailableMonsters = _monsterDao.GetNonBossMonstersByMaxLevel(level);

        List<Monster> availableMonsters;

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateSelection))
        {
            availableMonsters = [.. allAvailableMonsters.Where(m => m.ThreatLevel == ThreatLevel.Low)];

            if (level > 2)
                availableMonsters.AddRange(allAvailableMonsters.Where(m => m.ThreatLevel == ThreatLevel.Medium));
            if (level > 4)
                availableMonsters.AddRange(allAvailableMonsters.Where(m => m.ThreatLevel == ThreatLevel.High));
            if (level > 6)
                availableMonsters.AddRange(allAvailableMonsters.Where(m => m.ThreatLevel == ThreatLevel.Elite));
        }

        _logger.LogDebug("Retrieved {AvailableTemplateCount} non-boss monster templates for floor {FloorLevel}.",
            availableMonsters.Count, level);

        if (availableMonsters.Count == 0)
            throw new InvalidOperationException($"No non-boss monsters available for level {level}.");

        var targetWeight = level * (decimal)roomCount * 3.5M;
        var maxMonsterCount = checked(roomCount * 2);
        var maxEliteCount = level < 7 ? 0 : Math.Max(1, roomCount / 7);
        _logger.LogDebug(
            "Random monster generation budget for floor {FloorLevel}. Target weight: {TargetWeight}, Maximum monsters: {MaxMonsterCount}, Maximum elites: {MaxEliteCount}",
            level, targetWeight, maxMonsterCount, maxEliteCount);

        var monsters = new List<Monster>();
        var currentWeight = 0.0M;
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

                    var monster = CreateMonster(monsterBase, level, candidateNameCounts, profile);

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
                _logger.LogTrace(
                    "Selected monster {MonsterName} for floor {FloorLevel}. Weight: {MonsterWeight:F2}, Current weight: {CurrentWeight:F2}, Remaining weight: {RemainingWeight:F2}, Elite count: {EliteCount}",
                    selected.Monster.Name, level, selected.Weight, currentWeight, targetWeight - currentWeight,
                    eliteCount);
            }

            // Only retain the naming changes for the selected monster.
            nameCounts.Clear();

            foreach (var (name, count) in selected.NameCounts)
                nameCounts[name] = count;
        }

        var utilization = targetWeight > 0M ? currentWeight / targetWeight * 100M : 0M;

        _logger.LogDebug(
            "Completed random monster selection for floor {FloorLevel}. Monsters: {MonsterCount}/{MaxMonsterCount}, Elites: {EliteCount}/{MaxEliteCount}, Weight: {CurrentWeight:F2}/{TargetWeight:F2}, Utilization: {WeightUtilization:F2}%",
            level, monsters.Count, maxMonsterCount, eliteCount, maxEliteCount, currentWeight, targetWeight,
            utilization);

        return monsters;
    }


    private Monster CreateMonster(Monster monsterBase, int level, Dictionary<string, int> nameCounts,
        MonsterScalingProfile profile)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterRuntimeConstruction);

        var newMonster = monsterBase switch
        {
            BossMonster => SetBaseProperties(new BossMonster(_randomProvider), monsterBase, nameCounts),
            EliteMonster => SetBaseProperties(new EliteMonster(_randomProvider), monsterBase, nameCounts),
            _ => SetBaseProperties(new Monster(_randomProvider), monsterBase, nameCounts)
        };

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterStatGeneration))
            newMonster.SetLevel(level, profile);

        var behavior = newMonster is BossMonster ? MonsterBehaviorType.Boss : GetRandomBehavior();

        newMonster.SetStrategy(behavior, _skillSelector);

        SetElementalProperties(newMonster);

        return newMonster;
    }

    private T SetBaseProperties<T>(T monster, Monster monsterBase, Dictionary<string, int> nameCounts) where T : Monster
    {
        monster.Name = GetMonsterName(monsterBase.Name, nameCounts);
        monster.Level = monsterBase.Level;
        monster.ThreatLevel = monsterBase.ThreatLevel;
        monster.MonsterType = monsterBase.MonsterType;
        monster.Mythos = monsterBase.Mythos;
        monster.CreatureFamily = monsterBase.CreatureFamily;
        monster.Description = monsterBase.Description;
        monster.Skills = [];
        monster.DamageType = monsterBase.DamageType;
        monster.IsCore = monsterBase.IsCore;

        return monster;
    }


    private void SetElementalProperties(Monster monster)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterElementAssignment);

        ArgumentNullException.ThrowIfNull(monster);

        // Every monster receives an elemental affinity for ingredient drops.
        var affinity = GetRandomElement();
        monster.Affinity = affinity;

        // Low-threat monsters do not deal elemental damage.
        if (monster.ThreatLevel == ThreatLevel.Low)
            return;

        var elementalPower = Math.Max(MinimumElementalPower,
            (int)Math.Round(monster.AttackPower * ElementalPowerMultiplier, MidpointRounding.AwayFromZero));

        monster.AttackElement = affinity;
        monster.ElementalPower = elementalPower;

        // Medium-threat monsters do not have vulnerabilities.
        if (monster.ThreatLevel == ThreatLevel.Medium)
            return;

        monster.Vulnerability = GetRandomElement(affinity);

        // High-threat monsters do not have elemental resilience.
        if (monster.ThreatLevel == ThreatLevel.High)
            return;

        monster.Resilience = GetRandomElement(monster.Vulnerability.Value);
    }

    private MonsterBehaviorType GetRandomBehavior()
    {
        return MonsterBehaviors[_randomProvider.Next(MonsterBehaviors.Length)];
    }

    private ElementType GetRandomElement()
    {
        return ElementTypes[_randomProvider.Next(ElementTypes.Length)];
    }

    private ElementType GetRandomElement(ElementType excludedElement)
    {
        var eligibleElements = ElementTypes.Where(element => element != excludedElement).ToArray();

        if (eligibleElements.Length == 0)
            throw new InvalidOperationException("No eligible elements remain.");

        return eligibleElements[_randomProvider.Next(eligibleElements.Length)];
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

    internal static int GetCampaignMonsterCount(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (level > 20)
            throw new ArgumentOutOfRangeException(nameof(level), "Campaign levels cannot exceed 20.");

        return GenerateMonstersForLevel(level).Values.Sum();
    }

    private static Dictionary<ThreatLevel, int> GenerateMonstersForLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (level > 20)
            throw new ArgumentOutOfRangeException(nameof(level), "Campaign levels cannot exceed 20.");

        // The first boss occupies its own dedicated floor.
        if (level == 10)
            return new Dictionary<ThreatLevel, int> { [ThreatLevel.Boss] = 1 };

        var result = new Dictionary<ThreatLevel, int>
        {
            [ThreatLevel.Low] = 2 + Math.Min(level, 26 - level) / 2,
            [ThreatLevel.Medium] = level >= 2 ? 1 + level / 4 : 0,
            [ThreatLevel.High] = level >= 3 ? 1 + (level - 3) / 5 : 0,
            [ThreatLevel.Elite] = level >= 11 ? 1 + (level - 11) / 4 : 0,
            [ThreatLevel.Boss] = level >= 10 && level % 5 == 0 ? 1 : 0
        };

        return result.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    private static decimal CalculateMonsterWeight(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Level);

        var threatMultiplier = monster.ThreatLevel switch
        {
            ThreatLevel.Low => 1.00M,
            ThreatLevel.Medium => 1.50M,
            ThreatLevel.High => 2.00M,
            ThreatLevel.Elite => 2.65M,
            _ => throw new ArgumentOutOfRangeException(nameof(monster), $"Invalid {monster.ThreatLevel}")
        };

        var baseWeight = 1.50M + monster.Level * 1.40M;

        return baseWeight * threatMultiplier;
    }


    private void SetMonsterSkills(int level, List<Monster> selectedMonsters)
    {
        List<Skill> skills;

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterSkillTemplateLookup))
            skills = _skillDao.GetUnassignedSkillsByMaxLevel(level);

        foreach (var monster in selectedMonsters)
        {
            using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillAssignment);

            _skillAssignmentService.AssignSkills(monster, skills);
        }
    }


    public Monster GenerateMonsterByThreat(int level, ThreatLevel threat, MonsterScalingProfile profile)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(profile);

        if (!Enum.IsDefined(threat))
            throw new ArgumentOutOfRangeException(nameof(threat));

        profile.Validate();

        List<Monster> templates;

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateLookup))
            templates = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(level, threat);

        Monster selectedTemplate;

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateSelection))
        {
            templates = [.. templates.OrderBy(m => m.Id)];

            if (templates.Count == 0)
                throw new InvalidOperationException($"No eligible {threat} monster at level {level}.");

            selectedTemplate = templates[_randomProvider.Next(templates.Count)];
        }

        var monster = CreateMonster(selectedTemplate, level, new Dictionary<string, int>(), profile);

        SetMonsterSkills(level, [monster]);

        return monster;
    }

    public List<Monster> GenerateMonstersForDungeon(int level, DungeonSize size, DungeonBalance balance,
        MonsterScalingProfile profile, MythosType? mythos, CreatureFamily? family)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);

        if (!Enum.IsDefined(size))
            throw new ArgumentOutOfRangeException(nameof(size));
        if (!Enum.IsDefined(balance))
            throw new ArgumentOutOfRangeException(nameof(balance));

        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));
        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));
        if (mythos == null && family == null)
            throw new InvalidDungeonConfigurationException("Either mythos or creature family must be provided!");

        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();

        _logger.LogDebug(
            "Generating monsters for dungeon at level {DungeonLevel}. Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}",
            level, size, balance, mythos, family);

        var requestedCounts = GetDungeonMonsterCounts(size, balance);

        _logger.LogDebug(
            "Dungeon monster population for level {DungeonLevel}. Total: {RequestedMonsterCount}, Low: {LowCount}, Medium: {MediumCount}, High: {HighCount}, Elite: {EliteCount}, Boss: {BossCount}",
            level,
            requestedCounts.Values.Sum(),
            requestedCounts[ThreatLevel.Low],
            requestedCounts[ThreatLevel.Medium],
            requestedCounts[ThreatLevel.High],
            requestedCounts[ThreatLevel.Elite],
            requestedCounts[ThreatLevel.Boss]);

        List<Monster> availableMonsters;

        // When both are provided, Mythos takes precedence over CreatureFamily.
        using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateLookup))
        {
            availableMonsters = mythos.HasValue
                ? _monsterDao.GetMonstersByMaxLevelAndMythos(level, mythos.Value)
                : _monsterDao.GetMonstersByMaxLevelAndFamily(level, family!.Value);
        }

        _logger.LogDebug(
            "Retrieved {AvailableTemplateCount} monster templates for dungeon at level {DungeonLevel}. Mythos: {Mythos}, Creature family: {CreatureFamily}",
            availableMonsters.Count, level, mythos, family);

        if (availableMonsters.Count == 0)
        {
            throw new MonsterGenerationException(
                $"No monsters available for given configuration: Level {level}, Mythos: {mythos?.ToString() ?? "Not Provided"}, Family: {family?.ToString() ?? "Not Provided"}.");
        }

        // Build all threat pools before generating any runtime monsters.
        var threatPools = availableMonsters
            .OrderBy(m => m.Id)
            .GroupBy(m => m.ThreatLevel)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var (threatLevel, requestedCount) in requestedCounts)
        {
            var availableCount = threatPools.TryGetValue(threatLevel, out var templates)
                ? templates.Count
                : 0;

            _logger.LogDebug(
                "Dungeon threat pool {ThreatLevel}. Requested monsters: {RequestedMonsterCount}, Available templates: {AvailableTemplateCount}",
                threatLevel, requestedCount, availableCount);
        }

        // Reject incomplete configurations before consuming generation randomness.
        var missingThreats = requestedCounts
            .Where(entry => entry.Value > 0 && !threatPools.ContainsKey(entry.Key))
            .Select(entry => entry.Key)
            .ToList();

        if (missingThreats.Count > 0)
        {
            _logger.LogWarning(
                "Dungeon monster generation rejected for level {DungeonLevel}. Missing threat templates: {MissingThreatLevels}",
                level, string.Join(", ", missingThreats));

            throw new MonsterGenerationException(
                $"Dungeon configuration has no eligible monster templates for the following threat levels: {string.Join(", ", missingThreats)}.");
        }

        var nameCounts = new Dictionary<string, int>();
        var generatedMonsters = new List<Monster>(requestedCounts.Values.Sum());

        foreach (var (threatLevel, requestedCount) in requestedCounts)
        {
            if (requestedCount == 0)
                continue;

            generatedMonsters.AddRange(
                GenerateDungeonMonstersByThreat(
                    level, requestedCount, threatPools[threatLevel], nameCounts, profile));
        }

        SetMonsterSkills(level, generatedMonsters);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var threatCounts = generatedMonsters
                .GroupBy(m => m.ThreatLevel)
                .ToDictionary(group => group.Key, group => group.Count());

            _logger.LogDebug(
                "Generated {MonsterCount} monsters for dungeon at level {DungeonLevel}. Low: {LowCount}, Medium: {MediumCount}, High: {HighCount}, Elite: {EliteCount}, Boss: {BossCount}",
                generatedMonsters.Count,
                level,
                threatCounts.GetValueOrDefault(ThreatLevel.Low),
                threatCounts.GetValueOrDefault(ThreatLevel.Medium),
                threatCounts.GetValueOrDefault(ThreatLevel.High),
                threatCounts.GetValueOrDefault(ThreatLevel.Elite),
                threatCounts.GetValueOrDefault(ThreatLevel.Boss));
        }

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var monster in generatedMonsters)
            {
                _logger.LogTrace(
                    "Generated dungeon monster {MonsterName}. Level: {MonsterLevel}, Threat: {ThreatLevel}, Behavior: {BehaviorType}, Health: {MaxHealth}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}, Damage type: {DamageType}",
                    monster.Name, monster.Level, monster.ThreatLevel, monster.BehaviorType,
                    monster.MaxHealth, monster.AttackPower, monster.DefensePower,
                    monster.Resistance, monster.DamageType);

                _logger.LogTrace(
                    "Dungeon monster {MonsterName} elemental properties. Attack element: {AttackElement}, Elemental power: {ElementalPower}, Vulnerability: {Vulnerability}, Resilience: {Resilience}",
                    monster.Name, monster.AttackElement, monster.ElementalPower,
                    monster.Vulnerability, monster.Resilience);
            }
        }

        return generatedMonsters;
    }

    internal static Dictionary<ThreatLevel, int> GetDungeonMonsterCounts(DungeonSize size, DungeonBalance balance)
    {
        if (!Enum.IsDefined(size))
            throw new ArgumentOutOfRangeException(nameof(size));

        if (!Enum.IsDefined(balance))
            throw new ArgumentOutOfRangeException(nameof(balance));

        var balanceMultiplier = balance == DungeonBalance.Overrun
            ? DungeonOverrunMultiplier
            : 1.00M;

        var nonBossCount = (int)((int)size * DungeonMonstersPerRoom * balanceMultiplier);

        var remainingCount = nonBossCount;

        var lowCount = Math.Max(1, remainingCount / 2);
        remainingCount -= lowCount;

        var mediumCount = Math.Max(1, remainingCount / 2);
        remainingCount -= mediumCount;

        var highCount = Math.Max(1, remainingCount / 2);
        remainingCount -= highCount;

        var eliteCount = remainingCount;

        return new Dictionary<ThreatLevel, int>
        {
            [ThreatLevel.Low] = lowCount,
            [ThreatLevel.Medium] = mediumCount,
            [ThreatLevel.High] = highCount,
            [ThreatLevel.Elite] = eliteCount,
            [ThreatLevel.Boss] = 1
        };
    }

    private List<Monster> GenerateDungeonMonstersByThreat(int level, int count,
        List<Monster> availableMonsters, Dictionary<string, int> nameCounts,
        MonsterScalingProfile profile)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentNullException.ThrowIfNull(availableMonsters);

        if (count == 0)
            return [];

        if (availableMonsters.Count == 0)
            throw new MonsterGenerationException(
                "No eligible monster templates are available for the requested dungeon threat level.");

        var monsters = new List<Monster>(count);

        for (var i = 0; i < count; i++)
        {
            Monster monsterBase;

            using (DiagnosticProfiler.Measure(ProfileArea.MonsterTemplateSelection))
                monsterBase = availableMonsters[_randomProvider.Next(availableMonsters.Count)];

            monsters.Add(CreateMonster(monsterBase, level, nameCounts, profile));
        }

        return monsters;
    }
    
    public List<MythosType> GetEligibleDungeonMythos(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);

        return _monsterDao.GetEligibleDungeonMythos(level);
    }

    public List<CreatureFamily> GetEligibleDungeonFamilies(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);

        return _monsterDao.GetEligibleDungeonFamilies(level);
    }
}