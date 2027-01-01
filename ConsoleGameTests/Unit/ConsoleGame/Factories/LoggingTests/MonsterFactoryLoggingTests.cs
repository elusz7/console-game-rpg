
using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.LoggingTests;

[TestClass]
public class MonsterFactoryLoggingTests
{
    private readonly Mock<IMonsterDao> _monsterDaoMock = new();
    private readonly Mock<ISkillDao> _skillDaoMock = new();
    private readonly Mock<IMonsterSkillAssignmentService> _skillAssignmentMock = new();
    private readonly Mock<IMonsterSkillSelector> _skillSelectorMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<MonsterFactory>> _loggerMock = new();
    private readonly MonsterScalingProfile _profile = new(20m, 60);

    private MonsterFactory _monsterFactory = null!;

    [TestInitialize]
    public void Setup()
    {
        var randomIndex = 0;

        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => randomIndex++ % max);
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(true);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);

        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>())).Returns([]);

        _monsterFactory = new MonsterFactory(_monsterDaoMock.Object, _skillDaoMock.Object, _skillAssignmentMock.Object, _skillSelectorMock.Object, _randomProviderMock.Object, _loggerMock.Object);
    }

    private static Monster CreateMonster(string name = "Goblin", int level = 1, ThreatLevel threat = ThreatLevel.Low)
    {
        return new Monster
        {
            Name = name,
            Level = level,
            ThreatLevel = threat,
            MonsterType = "TestType",
            Description = "Test",
            Skills = [],
            AttackPower = 10,
            DefensePower = 5,
            Resistance = 2,
            AggressionLevel = 1,
            MaxHealth = 100,
            DamageType = DamageType.Martial
        };
    }

    private EliteMonster CreateEliteMonster(int level = 1)
    {
        return new EliteMonster(_skillSelectorMock.Object, MonsterBehaviorType.Berserker)
        {
            Name = "Elite Goblin",
            Level = level,
            ThreatLevel = ThreatLevel.Elite,
            MonsterType = "TestType",
            Description = "Test",
            Skills = [],
            AttackPower = 10,
            DefensePower = 5,
            Resistance = 2,
            AggressionLevel = 1,
            MaxHealth = 100,
            DamageType = DamageType.Martial
        };
    }

    private void SetupCampaignLevelOne()
    {
        var goblin = CreateMonster();

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low)).Returns([goblin]);
    }

    private void SetupCampaignLevelTwo()
    {
        var goblin = CreateMonster("Goblin", 2);
        var orc = CreateMonster("Orc", 2, ThreatLevel.Medium);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Low)).Returns([goblin]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Medium)).Returns([orc]);
    }

    private const string Start = "Generating monsters for floor {FloorLevel}. Campaign: {Campaign}, Room count: {RoomCount}";
    private const string Campaign = "Generating campaign monsters for floor {FloorLevel}. Requested monster count: {RequestedMonsterCount}";
    private const string CampaignPool = "Campaign floor {FloorLevel}, threat {ThreatLevel}: Requested {RequestedMonsterCount} monsters from {AvailableTemplateCount} available templates.";
    private const string RandomPool = "Retrieved {AvailableTemplateCount} non-boss monster templates for floor {FloorLevel}.";
    private const string Budget = "Random monster generation budget for floor {FloorLevel}. Target weight: {TargetWeight}, Maximum monsters: {MaxMonsterCount}, Maximum elites: {MaxEliteCount}";
    private const string NoEligible = "Random monster generation stopped for floor {FloorLevel}: No eligible monster templates remain.";
    private const string NoFit = "Random monster generation stopped for floor {FloorLevel}: No candidates fit the remaining weight budget of {RemainingWeight:F2}.";
    private const string Selected = "Selected monster {MonsterName} for floor {FloorLevel}. Weight: {MonsterWeight:F2}, Current weight: {CurrentWeight:F2}, Remaining weight: {RemainingWeight:F2}, Elite count: {EliteCount}";
    private const string SelectionComplete = "Completed random monster selection for floor {FloorLevel}. Monsters: {MonsterCount}/{MaxMonsterCount}, Elites: {EliteCount}/{MaxEliteCount}, Weight: {CurrentWeight:F2}/{TargetWeight:F2}, Utilization: {WeightUtilization:F2}%";
    private const string Complete = "Generated {MonsterCount} monsters for floor {FloorLevel}. Low: {LowCount}, Medium: {MediumCount}, High: {HighCount}, Elite: {EliteCount}, Boss: {BossCount}";
    private const string Details = "Generated monster {MonsterName}. Level: {MonsterLevel}, Threat: {ThreatLevel}, Behavior: {BehaviorType}, Health: {MaxHealth}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}, Damage type: {DamageType}";
    private const string Elements = "Monster {MonsterName} elemental properties. Attack element: {AttackElement}, Elemental power: {ElementalPower}, Vulnerability: {Vulnerability}, Resilience: {Resilience}";

    private sealed record Entry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<Entry> Logs() => _loggerMock.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new Entry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value), (Exception?)i.Arguments[3])).ToList();

    private List<Entry> Find(string template) => Logs().Where(e => e.Template == template).ToList();

    private static void CheckEntry(Entry entry, LogLevel level, params (string Key, object? Value)[] properties)
    {
        Assert.AreEqual(level, entry.Level, entry.Template);
        Assert.IsNull(entry.Exception, entry.Template);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
    }

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var entries = Find(template);
        Assert.AreEqual(1, entries.Count, template);
        CheckEntry(entries.Single(), level, properties);
    }

    private void Absent(params string[] templates)
    {
        foreach (var template in templates)
            Assert.AreEqual(0, Find(template).Count, template);
    }

    private void Sequence(params string[] templates) => CollectionAssert.AreEqual(templates, Logs().Select(e => e.Template).ToArray());

    private void CheckCompletion(int level, List<Monster> monsters)
    {
        Check(Complete, LogLevel.Debug, ("FloorLevel", level), ("MonsterCount", monsters.Count),
            ("LowCount", monsters.Count(m => m.ThreatLevel == ThreatLevel.Low)), ("MediumCount", monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium)),
            ("HighCount", monsters.Count(m => m.ThreatLevel == ThreatLevel.High)), ("EliteCount", monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite)),
            ("BossCount", monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss)));
    }

    private void CheckDetails(List<Monster> monsters)
    {
        var details = Find(Details);
        var elements = Find(Elements);
        Assert.AreEqual(monsters.Count, details.Count);
        Assert.AreEqual(monsters.Count, elements.Count);
        for (var index = 0; index < monsters.Count; index++)
        {
            var m = monsters[index];
            CheckEntry(details[index], LogLevel.Trace, ("MonsterName", m.Name), ("MonsterLevel", m.Level), ("ThreatLevel", m.ThreatLevel), ("BehaviorType", m.BehaviorType),
                ("MaxHealth", m.MaxHealth), ("AttackPower", m.AttackPower), ("DefensePower", m.DefensePower), ("Resistance", m.Resistance), ("DamageType", m.DamageType));
            CheckEntry(elements[index], LogLevel.Trace, ("MonsterName", m.Name), ("AttackElement", m.AttackElement), ("ElementalPower", m.ElementalPower), ("Vulnerability", m.Vulnerability), ("Resilience", m.Resilience));
        }
    }

    [TestMethod]
    [DataRow(true, 10)]
    [DataRow(false, 1)]
    public void GenerateMonsters_Success_LogsStructuredGenerationParameters(bool campaign, int rooms)
    {
        SetupCampaignLevelOne();
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(1)).Returns([CreateMonster()]);

        var result = _monsterFactory.GenerateMonsters(1, campaign, rooms, _profile);

        Check(Start, LogLevel.Debug, ("FloorLevel", 1), ("Campaign", campaign), ("RoomCount", rooms));
        CheckCompletion(1, result);
    }

    [TestMethod]
    public void GenerateMonsters_Campaign_LogsRequestedCountsByThreatAndCompletionInOrder()
    {
        SetupCampaignLevelTwo();
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Low)).Returns([CreateMonster("Goblin"), CreateMonster("Slime")]);

        var result = _monsterFactory.GenerateMonsters(2, true, 10, _profile);

        Check(Campaign, LogLevel.Debug, ("FloorLevel", 2), ("RequestedMonsterCount", 4));
        var pools = Find(CampaignPool);
        Assert.AreEqual(2, pools.Count);
        CheckEntry(pools[0], LogLevel.Debug, ("FloorLevel", 2), ("ThreatLevel", ThreatLevel.Low), ("RequestedMonsterCount", 3), ("AvailableTemplateCount", 2));
        CheckEntry(pools[1], LogLevel.Debug, ("FloorLevel", 2), ("ThreatLevel", ThreatLevel.Medium), ("RequestedMonsterCount", 1), ("AvailableTemplateCount", 1));
        Check(Complete, LogLevel.Debug, ("FloorLevel", 2), ("MonsterCount", 4), ("LowCount", 3), ("MediumCount", 1), ("HighCount", 0), ("EliteCount", 0), ("BossCount", 0));
        Assert.AreEqual(4, result.Count);
        Sequence(Start, Campaign, CampaignPool, CampaignPool, Complete);
    }

    [TestMethod]
    public void GenerateMonsters_CampaignBossFloor_LogsBossCountAndElementalDetails()
    {
        var boss = new BossMonster(_randomProviderMock.Object) { Name = "Dragon", Level = 1, ThreatLevel = ThreatLevel.Boss, DamageType = DamageType.Martial };
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(10, ThreatLevel.Boss)).Returns([boss]);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        var result = _monsterFactory.GenerateMonsters(10, true, 1, _profile);

        Check(Campaign, LogLevel.Debug, ("FloorLevel", 10), ("RequestedMonsterCount", 1));
        Check(CampaignPool, LogLevel.Debug, ("FloorLevel", 10), ("ThreatLevel", ThreatLevel.Boss), ("RequestedMonsterCount", 1), ("AvailableTemplateCount", 1));
        Check(Complete, LogLevel.Debug, ("MonsterCount", 1), ("FloorLevel", 10), ("LowCount", 0), ("MediumCount", 0), ("HighCount", 0), ("EliteCount", 0), ("BossCount", 1));
        CheckDetails(result);
        Sequence(Start, Campaign, CampaignPool, Complete, Details, Elements);
    }

    [TestMethod]
    public void GenerateMonsters_CampaignMissingPool_LogsEmptyPoolWithoutCompletion()
    {
        SetupCampaignLevelTwo();
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Medium)).Returns([]);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(2, true, 10, _profile));

        var pools = Find(CampaignPool);
        Assert.AreEqual(2, pools.Count);
        CheckEntry(pools[1], LogLevel.Debug, ("FloorLevel", 2), ("ThreatLevel", ThreatLevel.Medium), ("RequestedMonsterCount", 1), ("AvailableTemplateCount", 0));
        Sequence(Start, Campaign, CampaignPool, CampaignPool);
        _skillDaoMock.Verify(d => d.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    [DataRow(1, 2, 0)]
    [DataRow(6, 14, 0)]
    [DataRow(7, 14, 2)]
    [DataRow(10, 21, 3)]
    public void GenerateMonsters_Random_LogsBudgetAndFilteredTemplateCount(int level, int rooms, int elites)
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(level)).Returns([CreateMonster(), new BossMonster(_randomProviderMock.Object) { Name = "Boss", ThreatLevel = ThreatLevel.Boss, Level = 1 }]);

        var result = _monsterFactory.GenerateMonsters(level, false, rooms, _profile);

        Check(RandomPool, LogLevel.Debug, ("FloorLevel", level), ("AvailableTemplateCount", 1));
        Check(Budget, LogLevel.Debug, ("FloorLevel", level), ("TargetWeight", level * rooms * 3.5m), ("MaxMonsterCount", rooms * 2), ("MaxEliteCount", elites));
        CheckCompletion(level, result);
        Absent(Campaign, CampaignPool, Selected, Details, Elements);
    }

    [TestMethod]
    public void GenerateMonsters_RandomEmptyPool_LogsRetrievedZeroWithoutBudgetOrCompletion()
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(2)).Returns([CreateMonster("Locked", 1, ThreatLevel.Medium)]);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(2, false, 10, _profile));

        Check(RandomPool, LogLevel.Debug, ("FloorLevel", 2), ("AvailableTemplateCount", 0));
        Sequence(Start, RandomPool);
    }

    [TestMethod]
    public void GenerateMonsters_Random_NoEligibleTemplates_LogsTerminationAndOneElite()
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(7)).Returns([CreateEliteMonster(7)]);

        var result = _monsterFactory.GenerateMonsters(7, false, 10, _profile);

        Assert.AreEqual(1, result.Count);
        Check(NoEligible, LogLevel.Debug, ("FloorLevel", 7));
        Check(SelectionComplete, LogLevel.Debug, ("MonsterCount", 1), ("EliteCount", 1), ("MaxEliteCount", 1), ("CurrentWeight", 29.945m));
        CheckCompletion(7, result);
        Sequence(Start, RandomPool, Budget, NoEligible, SelectionComplete, Complete);
    }

    [TestMethod]
    public void GenerateMonsters_Random_NoCandidatesFit_LogsActualRemainingBudgetAndUtilization()
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(3)).Returns([CreateMonster("Orc", 3, ThreatLevel.Medium)]);

        var result = _monsterFactory.GenerateMonsters(3, false, 1, _profile);

        Assert.AreEqual(1, result.Count);
        Check(NoFit, LogLevel.Debug, ("FloorLevel", 3), ("RemainingWeight", 1.95m));
        Check(SelectionComplete, LogLevel.Debug, ("FloorLevel", 3), ("MonsterCount", 1), ("MaxMonsterCount", 2), ("EliteCount", 0), ("MaxEliteCount", 0),
            ("CurrentWeight", 8.55m), ("TargetWeight", 10.5m), ("WeightUtilization", 8.55m / 10.5m * 100m));
        CheckCompletion(3, result);
        Sequence(Start, RandomPool, Budget, NoFit, SelectionComplete, Complete);
    }

    [TestMethod]
    public void GenerateMonsters_Random_NoMonstersSelected_LogsZeroSelectionButNotGenerationCompletion()
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(7)).Returns([CreateEliteMonster(7)]);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(7, false, 1, _profile));

        Check(NoFit, LogLevel.Debug, ("FloorLevel", 7), ("RemainingWeight", 24.5m));
        Check(SelectionComplete, LogLevel.Debug, ("MonsterCount", 0), ("CurrentWeight", 0m), ("TargetWeight", 24.5m), ("WeightUtilization", 0m));
        Sequence(Start, RandomPool, Budget, NoFit, SelectionComplete);
    }

    [TestMethod]
    public void GenerateMonsters_RandomTrace_LogsOnlyCommittedCandidatesAndCumulativeWeights()
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(3)).Returns([CreateMonster("Goblin"), CreateMonster("Slime")]);

        var result = _monsterFactory.GenerateMonsters(3, false, 2, _profile);

        Assert.AreEqual(3, result.Count);
        Assert.IsTrue(result.All(m => m.Name.StartsWith("Goblin ")));
        var selected = Find(Selected);
        Assert.AreEqual(3, selected.Count);
        for (var i = 0; i < result.Count; i++)
        {
            var currentWeight = (i + 1) * 5.7m;
            CheckEntry(selected[i], LogLevel.Trace, ("MonsterName", result[i].Name), ("FloorLevel", 3), ("MonsterWeight", 5.7m),
                ("CurrentWeight", currentWeight), ("RemainingWeight", 21m - currentWeight), ("EliteCount", 0));
        }
        CheckDetails(result);
        CheckCompletion(3, result);
        Sequence(Start, RandomPool, Budget, Selected, Selected, Selected, NoFit, SelectionComplete, Complete, Details, Elements, Details, Elements, Details, Elements);
    }

    [TestMethod]
    [DataRow(1, ThreatLevel.Low)]
    [DataRow(3, ThreatLevel.Medium)]
    [DataRow(5, ThreatLevel.High)]
    [DataRow(7, ThreatLevel.Elite)]
    public void GenerateMonsters_TraceEnabled_LogsActualStatsAndNullableElementalProperties(int level, ThreatLevel threat)
    {
        var template = threat == ThreatLevel.Elite ? CreateEliteMonster(1) : CreateMonster("Goblin", 1, threat);
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(level)).Returns([template]);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        var result = _monsterFactory.GenerateMonsters(level, false, 10, _profile);

        Assert.IsTrue(result.Count > 0);
        CheckDetails(result);
        CheckCompletion(level, result);
        Assert.AreEqual(result.Count, Find(Selected).Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMonsters_TraceDisabled_DoesNotLogPerMonsterDetails(bool campaign)
    {
        SetupCampaignLevelOne();
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(1)).Returns([CreateMonster()]);

        var result = _monsterFactory.GenerateMonsters(1, campaign, 1, _profile);

        Absent(Selected, Details, Elements);
        CheckCompletion(1, result);
    }

    [TestMethod]
    public void GenerateMonsters_DebugDisabled_SkipsGuardedThreatSummaryButRetainsEnabledTrace()
    {
        SetupCampaignLevelOne();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(false);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        var result = _monsterFactory.GenerateMonsters(1, true, 10, _profile);

        // Only the final Debug summary has an explicit IsEnabled guard.
        Absent(Complete);
        CheckDetails(result);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GenerateMonsters_InvalidLevel_DoesNotLogGeneration(int level)
    {
        Assert.AreEqual("level", Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(level, false, 10, _profile)).ParamName);
        Assert.AreEqual(0, Logs().Count);
        _monsterDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(21)]
    [DataRow(int.MaxValue)]
    public void GenerateMonsters_InvalidCampaignLevel_DoesNotLogGeneration(int level)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(level, true, 10, _profile));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GenerateMonsters_InvalidAdventureRoomCount_DoesNotLogGeneration(int rooms)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(1, false, rooms, _profile));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void GenerateMonsters_NullOrInvalidProfile_DoesNotLogGeneration()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _monsterFactory.GenerateMonsters(1, true, 10, null!));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(1, true, 10, new MonsterScalingProfile(0m, 60)));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMonsters_DaoFailure_PreservesOriginalExceptionWithoutCompletion(bool campaign)
    {
        var error = new InvalidOperationException("Lookup failed.");
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low)).Throws(error);
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(1)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, campaign, 10, _profile)));

        if (campaign) Sequence(Start, Campaign);
        else Sequence(Start);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMonsters_AssignmentThrows_DoesNotLogGenerationCompletion(bool campaign)
    {
        SetupCampaignLevelOne();
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(1)).Returns([CreateMonster()]);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        var failure = new InvalidOperationException("Assignment failed.");
        _skillAssignmentMock.Setup(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>())).Throws(failure);

        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, campaign, 1, _profile)));

        Absent(Complete, Details, Elements);
        Assert.AreEqual(campaign ? 0 : 1, Find(SelectionComplete).Count);
        Assert.AreEqual(campaign ? 0 : 1, Find(Selected).Count);
        _skillAssignmentMock.Verify(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()), Times.Once);
    }

    [TestMethod]
    public void GenerateMonsters_SkillLookupThrows_DoesNotLogGenerationCompletion()
    {
        SetupCampaignLevelOne();
        var error = new InvalidOperationException("Skill lookup failed.");
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(1)).Throws(error);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, true, 10, _profile)));

        Sequence(Start, Campaign, CampaignPool);
        _skillAssignmentMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonsters_EmptySkillPool_StillLogsGenerationCompletion()
    {
        SetupCampaignLevelOne();

        var result = _monsterFactory.GenerateMonsters(1, true, 10, _profile);

        CheckCompletion(1, result);
        Assert.AreEqual(2, result.Count);
        _skillAssignmentMock.Verify(a => a.AssignSkills(It.IsAny<Monster>(), It.Is<IEnumerable<Skill>>(pool => !pool.Any())), Times.Exactly(2));
    }

    [TestMethod]
    public void GenerateMonsterByThreat_Success_DoesNotLogBulkGenerationEvents()
    {
        SetupCampaignLevelOne();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        var monster = _monsterFactory.GenerateMonsterByThreat(1, ThreatLevel.Low, _profile);

        Assert.AreEqual(ThreatLevel.Low, monster.ThreatLevel);
        Assert.AreEqual(0, Logs().Count);
    }
}
