using ConsoleGame.Exceptions;
using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class GenerateMonstersForDungeonTests
{
    private Mock<IMonsterDao> _monsters = null!;
    private Mock<ISkillDao> _skills = null!;
    private Mock<IMonsterSkillAssignmentService> _skillAssignment = null!;
    private Mock<IMonsterSkillSelector> _skillSelector = null!;
    private Mock<IRandomProvider> _random = null!;

    private MonsterFactory _factory = null!;

    private readonly MonsterScalingProfile _profile = new(20M, 60);

    private List<Monster> _templates = null!;
    private List<Skill> _skillTemplates = null!;

    private const int DungeonLevel = 10;

    private const MythosType Mythos = MythosType.Primordial;
    private const CreatureFamily Family = CreatureFamily.Beast;

    [TestInitialize]
    public void Setup()
    {
        _monsters = new Mock<IMonsterDao>();
        _skills = new Mock<ISkillDao>();
        _skillAssignment = new Mock<IMonsterSkillAssignmentService>();
        _skillSelector = new Mock<IMonsterSkillSelector>();
        _random = new Mock<IRandomProvider>();

        _random.Setup(r => r.Next()).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _random.Setup(r => r.NextDouble()).Returns(0.0);

        _templates = CreateCompleteTemplatePool();

        _skillTemplates =
        [
            CreateSkill("Dungeon Skill", TestSkillType.Martial)
        ];

        _monsters.Setup(d => d.GetMonstersByMaxLevelAndMythos(
                It.IsAny<int>(), It.IsAny<MythosType>()))
            .Returns(() => _templates);

        _monsters.Setup(d => d.GetMonstersByMaxLevelAndFamily(
                It.IsAny<int>(), It.IsAny<CreatureFamily>()))
            .Returns(() => _templates);

        _skills.Setup(d => d.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()))
            .Returns(() => _skillTemplates);

        _factory = new MonsterFactory(
            _monsters.Object,
            _skills.Object,
            _skillAssignment.Object,
            _skillSelector.Object,
            _random.Object,
            NullLogger<MonsterFactory>.Instance);
    }

    private static Monster CreateTemplate(ThreatLevel threat, int id, string? name = null)
    {
        var monster = MonsterDefinitionRules.Create(threat);

        monster.Id = id;
        monster.Name = name ?? $"{threat} Monster";
        monster.Description = $"Template for {monster.Name}";
        monster.Level = 1;
        monster.ThreatLevel = threat;
        monster.DamageType = DamageType.Martial;
        monster.Mythos = Mythos;
        monster.CreatureFamily = Family;

        return monster;
    }

    private static List<Monster> CreateCompleteTemplatePool()
    {
        return
        [
            CreateTemplate(ThreatLevel.Low, 1),
            CreateTemplate(ThreatLevel.Medium, 2),
            CreateTemplate(ThreatLevel.High, 3),
            CreateTemplate(ThreatLevel.Elite, 4),
            CreateTemplate(ThreatLevel.Boss, 5)
        ];
    }

    private List<Monster> Generate(
        DungeonSize size = DungeonSize.Small,
        DungeonBalance balance = DungeonBalance.Balanced,
        int level = DungeonLevel,
        MythosType? mythos = Mythos,
        CreatureFamily? family = null)
    {
        return _factory.GenerateMonstersForDungeon(
            level, size, balance, _profile, mythos, family);
    }

    private void VerifyNoGenerationCalls()
    {
        _monsters.VerifyNoOtherCalls();
        _skills.VerifyNoOtherCalls();
        _skillAssignment.VerifyNoOtherCalls();
        _skillSelector.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    private void VerifyNoRuntimeGenerationCalls()
    {
        _skills.VerifyNoOtherCalls();
        _skillAssignment.VerifyNoOtherCalls();
        _skillSelector.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    private static void AssertPopulation(
        List<Monster> monsters,
        int low,
        int medium,
        int high,
        int elite,
        int boss)
    {
        Assert.AreEqual(low + medium + high + elite + boss, monsters.Count);

        Assert.AreEqual(low, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(medium, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(high, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(elite, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(boss, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));

        Assert.AreEqual(elite, monsters.OfType<EliteMonster>().Count());
        Assert.AreEqual(boss, monsters.OfType<BossMonster>().Count());

        Assert.AreEqual(
            low + medium + high,
            monsters.Count(m => m.GetType() == typeof(Monster)));
    }

    #region Population calculations

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, 7, 4, 2, 2, 1)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun, 11, 5, 3, 3, 1)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, 15, 7, 4, 4, 1)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun, 22, 11, 6, 6, 1)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced, 22, 11, 6, 6, 1)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, 33, 17, 8, 9, 1)]
    public void GetDungeonMonsterCounts_ReturnsExpectedPopulation(
        DungeonSize size,
        DungeonBalance balance,
        int low,
        int medium,
        int high,
        int elite,
        int boss)
    {
        var counts = MonsterFactory.GetDungeonMonsterCounts(size, balance);

        Assert.AreEqual(5, counts.Count);

        Assert.AreEqual(low, counts[ThreatLevel.Low]);
        Assert.AreEqual(medium, counts[ThreatLevel.Medium]);
        Assert.AreEqual(high, counts[ThreatLevel.High]);
        Assert.AreEqual(elite, counts[ThreatLevel.Elite]);
        Assert.AreEqual(boss, counts[ThreatLevel.Boss]);

        Assert.AreEqual(
            low + medium + high + elite + boss,
            counts.Values.Sum());
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(15)]
    [DataRow(int.MaxValue)]
    public void GetDungeonMonsterCounts_InvalidSize_ThrowsArgumentOutOfRangeException(int size)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            MonsterFactory.GetDungeonMonsterCounts((DungeonSize)size, DungeonBalance.Balanced));

        Assert.AreEqual("size", exception.ParamName);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(int.MaxValue)]
    public void GetDungeonMonsterCounts_InvalidBalance_ThrowsArgumentOutOfRangeException(int balance)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            MonsterFactory.GetDungeonMonsterCounts(DungeonSize.Small, (DungeonBalance)balance));

        Assert.AreEqual("balance", exception.ParamName);
    }

    [DataTestMethod]
    [DataRow(DungeonSize.Small)]
    [DataRow(DungeonSize.Medium)]
    [DataRow(DungeonSize.Large)]
    public void GetDungeonMonsterCounts_OverrunIncreasesNonBossPopulation(DungeonSize size)
    {
        var balanced = MonsterFactory.GetDungeonMonsterCounts(size, DungeonBalance.Balanced);
        var overrun = MonsterFactory.GetDungeonMonsterCounts(size, DungeonBalance.Overrun);

        Assert.IsTrue(overrun.Values.Sum() > balanced.Values.Sum());

        Assert.AreEqual(1, balanced[ThreatLevel.Boss]);
        Assert.AreEqual(1, overrun[ThreatLevel.Boss]);

        foreach (var threat in balanced.Keys.Where(t => t != ThreatLevel.Boss))
        {
            Assert.IsTrue(overrun[threat] > balanced[threat]);
        }
    }

    [TestMethod]
    public void GetDungeonMonsterCounts_RepeatedCalls_ReturnIndependentDictionaries()
    {
        var first = MonsterFactory.GetDungeonMonsterCounts(
            DungeonSize.Small, DungeonBalance.Balanced);

        var second = MonsterFactory.GetDungeonMonsterCounts(
            DungeonSize.Small, DungeonBalance.Balanced);

        Assert.AreNotSame(first, second);

        first[ThreatLevel.Low] = 999;

        Assert.AreEqual(7, second[ThreatLevel.Low]);
    }

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun)]
    public void GetDungeonMonsterCounts_PopulationFitsDungeonRoomCapacity(
        DungeonSize size, DungeonBalance balance)
    {
        var counts = MonsterFactory.GetDungeonMonsterCounts(size, balance);

        var remainingRooms = (int)size - counts[ThreatLevel.Boss];

        var eliteCount = counts[ThreatLevel.Elite];

        var regularCount = counts[ThreatLevel.Low]
                           + counts[ThreatLevel.Medium]
                           + counts[ThreatLevel.High];

        var regularCapacity = remainingRooms * 3 - eliteCount;

        Assert.AreEqual(1, counts[ThreatLevel.Boss]);
        Assert.IsTrue(eliteCount <= remainingRooms);
        Assert.IsTrue(regularCount <= regularCapacity);
    }

    #endregion

    #region Configuration validation

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void GenerateMonstersForDungeon_LevelBelowMinimum_ThrowsBeforeAccessingDependencies(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(level: level));

        Assert.AreEqual("level", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(15)]
    [DataRow(int.MaxValue)]
    public void GenerateMonstersForDungeon_InvalidSize_ThrowsBeforeAccessingDependencies(int size)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(size: (DungeonSize)size));

        Assert.AreEqual("size", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(int.MaxValue)]
    public void GenerateMonstersForDungeon_InvalidBalance_ThrowsBeforeAccessingDependencies(int balance)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(balance: (DungeonBalance)balance));

        Assert.AreEqual("balance", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void GenerateMonstersForDungeon_InvalidMythos_ThrowsBeforeAccessingDependencies(int mythos)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(mythos: (MythosType)mythos));

        Assert.AreEqual("mythos", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void GenerateMonstersForDungeon_InvalidFamily_ThrowsBeforeAccessingDependencies(int family)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(mythos: null, family: (CreatureFamily)family));

        Assert.AreEqual("family", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_ValidMythosAndInvalidFamily_RejectsConfiguration()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(mythos: Mythos, family: (CreatureFamily)int.MaxValue));

        Assert.AreEqual("family", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_InvalidMythosAndValidFamily_RejectsConfiguration()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Generate(mythos: (MythosType)int.MaxValue, family: Family));

        Assert.AreEqual("mythos", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_NoThemeProvided_ThrowsInvalidDungeonConfiguration()
    {
        var exception = Assert.ThrowsException<InvalidDungeonConfigurationException>(() =>
            Generate(mythos: null, family: null));

        Assert.AreEqual(
            "Either mythos or creature family must be provided!",
            exception.Message);

        VerifyNoGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_NullProfile_ThrowsBeforeAccessingDependencies()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _factory.GenerateMonstersForDungeon(
                DungeonLevel,
                DungeonSize.Small,
                DungeonBalance.Balanced,
                null!,
                Mythos,
                null));

        Assert.AreEqual("profile", exception.ParamName);

        VerifyNoGenerationCalls();
    }

    #endregion

    #region Theme selection

    [TestMethod]
    public void GenerateMonstersForDungeon_MythosOnly_UsesMythosQuery()
    {
        var monsters = Generate(mythos: Mythos, family: null);

        Assert.AreEqual(16, monsters.Count);

        Assert.IsTrue(monsters.All(m => m.Mythos == Mythos));

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_FamilyOnly_UsesFamilyQuery()
    {
        var monsters = Generate(mythos: null, family: Family);

        Assert.AreEqual(16, monsters.Count);

        Assert.IsTrue(monsters.All(m => m.CreatureFamily == Family));

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndFamily(DungeonLevel, Family),
            Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_BothThemesProvided_PrioritizesMythos()
    {
        var monsters = Generate(mythos: Mythos, family: Family);

        Assert.AreEqual(16, monsters.Count);

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Once);

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndFamily(It.IsAny<int>(), It.IsAny<CreatureFamily>()),
            Times.Never);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MythosTakesPrecedence_DoesNotFilterByFamily()
    {
        var alternativeFamily = Enum.GetValues<CreatureFamily>()
            .First(family => family != Family);

        foreach (var template in _templates)
            template.CreatureFamily = alternativeFamily;

        var monsters = Generate(mythos: Mythos, family: Family);

        Assert.AreEqual(16, monsters.Count);
        Assert.IsTrue(monsters.All(m => m.CreatureFamily == alternativeFamily));

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_FamilyOnly_PreservesDifferentMythosValues()
    {
        _templates.Single(m => m.ThreatLevel == ThreatLevel.Boss).Mythos = MythosType.Sunborn;

        var monsters = Generate(mythos: null, family: Family);

        Assert.IsTrue(monsters.Any(m => m.Mythos == MythosType.Primordial));
        Assert.IsTrue(monsters.Any(m => m.Mythos == MythosType.Sunborn));
        Assert.IsTrue(monsters.All(m => m.CreatureFamily == Family));

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndFamily(DungeonLevel, Family),
            Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_BothThemesProvided_MissingMythosDoesNotFallbackToFamily()
    {
        _monsters.Setup(d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos))
            .Returns([]);

        Assert.ThrowsException<MonsterGenerationException>(() =>
            Generate(mythos: Mythos, family: Family));

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Once);

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndFamily(It.IsAny<int>(), It.IsAny<CreatureFamily>()),
            Times.Never);

        _monsters.VerifyNoOtherCalls();

        VerifyNoRuntimeGenerationCalls();
    }

    #endregion

    #region Template availability and exception safety

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMonstersForDungeon_NoAvailableTemplates_ThrowsWithoutRuntimeGeneration(bool queryByMythos)
    {
        _templates.Clear();

        var exception = Assert.ThrowsException<MonsterGenerationException>(() =>
            Generate(
                mythos: queryByMythos ? Mythos : null,
                family: queryByMythos ? null : Family));

        StringAssert.Contains(exception.Message, "No monsters available for given configuration");
        StringAssert.Contains(exception.Message, $"Level {DungeonLevel}");

        if (queryByMythos)
        {
            _monsters.Verify(
                d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
                Times.Once);
        }
        else
        {
            _monsters.Verify(
                d => d.GetMonstersByMaxLevelAndFamily(DungeonLevel, Family),
                Times.Once);
        }

        _monsters.VerifyNoOtherCalls();

        VerifyNoRuntimeGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GenerateMonstersForDungeon_MissingThreatPool_ThrowsBeforeGeneratingAnyMonsters(
        ThreatLevel missingThreat)
    {
        _templates.RemoveAll(m => m.ThreatLevel == missingThreat);

        var exception = Assert.ThrowsException<MonsterGenerationException>(() => Generate());

        StringAssert.Contains(exception.Message, "no eligible monster templates");
        StringAssert.Contains(exception.Message, missingThreat.ToString());

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Once);

        _monsters.VerifyNoOtherCalls();

        VerifyNoRuntimeGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MultipleMissingThreatPools_ReportsAllMissingThreats()
    {
        _templates.RemoveAll(m =>
            m.ThreatLevel is ThreatLevel.High or ThreatLevel.Elite or ThreatLevel.Boss);

        var exception = Assert.ThrowsException<MonsterGenerationException>(() => Generate());

        StringAssert.Contains(exception.Message, ThreatLevel.High.ToString());
        StringAssert.Contains(exception.Message, ThreatLevel.Elite.ToString());
        StringAssert.Contains(exception.Message, ThreatLevel.Boss.ToString());

        VerifyNoRuntimeGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MissingBoss_DoesNotConsumeRandomness()
    {
        _templates.RemoveAll(m => m.ThreatLevel == ThreatLevel.Boss);

        Assert.ThrowsException<MonsterGenerationException>(() => Generate());

        _random.VerifyNoOtherCalls();
        _skills.VerifyNoOtherCalls();
        _skillAssignment.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMonstersForDungeon_TemplateQueryThrows_PropagatesOriginalException(bool queryByMythos)
    {
        var expectedException = new InvalidOperationException("Monster template lookup failed.");

        if (queryByMythos)
        {
            _monsters.Setup(d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos))
                .Throws(expectedException);
        }
        else
        {
            _monsters.Setup(d => d.GetMonstersByMaxLevelAndFamily(DungeonLevel, Family))
                .Throws(expectedException);
        }

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Generate(
                mythos: queryByMythos ? Mythos : null,
                family: queryByMythos ? null : Family));

        Assert.AreSame(expectedException, exception);

        VerifyNoRuntimeGenerationCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MissingPoolThenRetry_GeneratesCompletePopulation()
    {
        var boss = _templates.Single(m => m.ThreatLevel == ThreatLevel.Boss);

        _templates.Remove(boss);

        Assert.ThrowsException<MonsterGenerationException>(() => Generate());

        VerifyNoRuntimeGenerationCalls();

        _templates.Add(boss);

        var monsters = Generate();

        AssertPopulation(monsters, 7, 4, 2, 2, 1);

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Exactly(2));

        _skills.Verify(
            d => d.GetUnassignedSkillsByMaxLevel(DungeonLevel),
            Times.Once);
    }

    #endregion

    #region Runtime population generation

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, 7, 4, 2, 2, 1)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun, 11, 5, 3, 3, 1)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, 15, 7, 4, 4, 1)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun, 22, 11, 6, 6, 1)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced, 22, 11, 6, 6, 1)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, 33, 17, 8, 9, 1)]
    public void GenerateMonstersForDungeon_SupportedConfiguration_GeneratesExpectedPopulation(
        DungeonSize size,
        DungeonBalance balance,
        int low,
        int medium,
        int high,
        int elite,
        int boss)
    {
        var monsters = Generate(size, balance);

        AssertPopulation(monsters, low, medium, high, elite, boss);

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(DungeonLevel, Mythos),
            Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(12)]
    [DataRow(15)]
    [DataRow(20)]
    [DataRow(30)]
    public void GenerateMonstersForDungeon_ValidLevel_ScalesAllMonstersToRequestedLevel(int level)
    {
        var monsters = Generate(level: level);

        Assert.IsTrue(monsters.All(m => m.Level == level));
        Assert.IsTrue(monsters.All(m => m.MaxHealth > 0));
        Assert.IsTrue(monsters.All(m => m.CurrentHealth > 0));
        Assert.IsTrue(monsters.All(m => m.CurrentHealth <= m.MaxHealth));

        _monsters.Verify(
            d => d.GetMonstersByMaxLevelAndMythos(level, Mythos),
            Times.Once);

        _skills.Verify(
            d => d.GetUnassignedSkillsByMaxLevel(level),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(30)]
    [DataRow(40)]
    public void GenerateMonstersForDungeon_LevelDoesNotChangePopulation(int level)
    {
        var monsters = Generate(level: level);

        AssertPopulation(monsters, 7, 4, 2, 2, 1);
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_OneTemplatePerThreat_AllowsTemplateReuse()
    {
        Assert.AreEqual(5, _templates.Count);

        var monsters = Generate(DungeonSize.Large, DungeonBalance.Overrun);

        AssertPopulation(monsters, 33, 17, 8, 9, 1);

        Assert.AreEqual(
            monsters.Count,
            monsters.Distinct<Monster>(ReferenceEqualityComparer.Instance).Count());
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_AlwaysGeneratesExactlyOneBoss()
    {
        var monsters = Generate(DungeonSize.Large, DungeonBalance.Overrun);

        Assert.AreEqual(1, monsters.OfType<BossMonster>().Count());
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_AllMonstersHaveUniqueNames()
    {
        var monsters = Generate(DungeonSize.Large, DungeonBalance.Overrun);

        Assert.AreEqual(
            monsters.Count,
            monsters.Select(m => m.Name).Distinct().Count());
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_DuplicateTemplateNames_StillGeneratesUniqueNames()
    {
        foreach (var template in _templates)
            template.Name = "Shared Monster Name";

        var monsters = Generate(DungeonSize.Large, DungeonBalance.Overrun);

        Assert.AreEqual(
            monsters.Count,
            monsters.Select(m => m.Name).Distinct().Count());

        Assert.IsTrue(monsters.All(m =>
            m.Name.StartsWith("Shared Monster Name ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_RepeatedGeneration_ResetsNameCounters()
    {
        var first = Generate();
        var second = Generate();

        CollectionAssert.AreEqual(
            first.Select(m => m.Name).ToArray(),
            second.Select(m => m.Name).ToArray());
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MultipleTemplates_SelectsFromIdOrderedPool()
    {
        var higherId = _templates.Single(m => m.ThreatLevel == ThreatLevel.Low);

        higherId.Id = 100;
        higherId.Name = "Higher Id Low Monster";

        var lowerId = CreateTemplate(
            ThreatLevel.Low, 10, "Lower Id Low Monster");

        // Deliberately add the lower-ID template last.
        _templates.Add(lowerId);

        // The random provider always returns zero.
        var monsters = Generate();

        var lowMonsters = monsters
            .Where(m => m.ThreatLevel == ThreatLevel.Low)
            .ToList();

        Assert.AreEqual(7, lowMonsters.Count);

        Assert.IsTrue(lowMonsters.All(m =>
            m.Name.StartsWith("Lower Id Low Monster ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MultipleTemplates_CanSelectLastTemplate()
    {
        var lowerId = _templates.Single(m => m.ThreatLevel == ThreatLevel.Low);

        lowerId.Name = "First Low Monster";

        var higherId = CreateTemplate(
            ThreatLevel.Low, 100, "Last Low Monster");

        _templates.Add(higherId);

        _random.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => max - 1);

        var monsters = Generate();

        var lowMonsters = monsters
            .Where(m => m.ThreatLevel == ThreatLevel.Low)
            .ToList();

        Assert.AreEqual(7, lowMonsters.Count);

        Assert.IsTrue(lowMonsters.All(m =>
            m.Name.StartsWith("Last Low Monster ", StringComparison.Ordinal)));
    }

    #endregion

    #region Runtime monster integrity

    [TestMethod]
    public void GenerateMonstersForDungeon_GeneratesIndependentRuntimeInstances()
    {
        var monsters = Generate();

        Assert.AreEqual(
            monsters.Count,
            monsters.Distinct<Monster>(ReferenceEqualityComparer.Instance).Count());

        foreach (var monster in monsters)
        {
            Assert.IsFalse(_templates.Any(template => ReferenceEquals(template, monster)));
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_RepeatedGeneration_DoesNotShareRuntimeInstances()
    {
        var first = Generate();
        var second = Generate();

        Assert.AreNotSame(first, second);

        foreach (var monster in first)
        {
            Assert.IsFalse(second.Any(other => ReferenceEquals(monster, other)));
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_PreservesMonsterTemplateProperties()
    {
        foreach (var template in _templates)
        {
            template.Description = $"Description for {template.Name}";
            template.DamageType = DamageType.Hybrid;
            template.IsCore = true;
        }

        var monsters = Generate();

        foreach (var monster in monsters)
        {
            var template = _templates.Single(t => t.ThreatLevel == monster.ThreatLevel);

            Assert.AreEqual(template.Description, monster.Description);
            Assert.AreEqual(template.MonsterType, monster.MonsterType);
            Assert.AreEqual(template.ThreatLevel, monster.ThreatLevel);
            Assert.AreEqual(template.Mythos, monster.Mythos);
            Assert.AreEqual(template.CreatureFamily, monster.CreatureFamily);
            Assert.AreEqual(template.DamageType, monster.DamageType);
            Assert.AreEqual(template.IsCore, monster.IsCore);
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_DoesNotModifySourceTemplates()
    {
        var snapshots = _templates.Select(template => new
        {
            Template = template,
            template.Id,
            template.Name,
            template.Description,
            template.Level,
            template.ThreatLevel,
            template.Mythos,
            template.CreatureFamily,
            template.DamageType,
            template.IsCore,
            template.MaxHealth,
            template.CurrentHealth,
            template.AttackPower,
            Skills = template.Skills,
            SkillCount = template.Skills.Count
        }).ToList();

        Generate(DungeonSize.Large, DungeonBalance.Overrun);

        foreach (var snapshot in snapshots)
        {
            var template = snapshot.Template;

            Assert.AreEqual(snapshot.Id, template.Id);
            Assert.AreEqual(snapshot.Name, template.Name);
            Assert.AreEqual(snapshot.Description, template.Description);
            Assert.AreEqual(snapshot.Level, template.Level);
            Assert.AreEqual(snapshot.ThreatLevel, template.ThreatLevel);
            Assert.AreEqual(snapshot.Mythos, template.Mythos);
            Assert.AreEqual(snapshot.CreatureFamily, template.CreatureFamily);
            Assert.AreEqual(snapshot.DamageType, template.DamageType);
            Assert.AreEqual(snapshot.IsCore, template.IsCore);
            Assert.AreEqual(snapshot.MaxHealth, template.MaxHealth);
            Assert.AreEqual(snapshot.CurrentHealth, template.CurrentHealth);
            Assert.AreEqual(snapshot.AttackPower, template.AttackPower);

            Assert.AreSame(snapshot.Skills, template.Skills);
            Assert.AreEqual(snapshot.SkillCount, template.Skills.Count);
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_DoesNotModifyTemplateCollectionOrder()
    {
        _templates.Reverse();

        var originalOrder = _templates.ToList();

        Generate();

        CollectionAssert.AreEqual(originalOrder, _templates);
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_RuntimeMonsterMutation_DoesNotModifyOtherMonsters()
    {
        var monsters = Generate();

        var lowMonsters = monsters
            .Where(m => m.ThreatLevel == ThreatLevel.Low)
            .ToList();

        var first = lowMonsters[0];
        var second = lowMonsters[1];

        var secondName = second.Name;
        var secondHealth = second.CurrentHealth;

        first.Name = "Modified Monster";
        first.CurrentHealth = 0;

        Assert.AreEqual(secondName, second.Name);
        Assert.AreEqual(secondHealth, second.CurrentHealth);

        Assert.AreNotEqual(first.Name, second.Name);
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_RuntimeMonstersStartWithoutRoomAssignments()
    {
        var monsters = Generate();

        Assert.IsTrue(monsters.All(m => m.Room == null));
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_RuntimeMonstersHaveIndependentSkillCollections()
    {
        var monsters = Generate();

        for (var i = 0; i < monsters.Count; i++)
        {
            for (var j = i + 1; j < monsters.Count; j++)
            {
                Assert.AreNotSame(monsters[i].Skills, monsters[j].Skills);
            }
        }

        foreach (var monster in monsters)
        {
            var source = _templates.Single(t => t.ThreatLevel == monster.ThreatLevel);

            Assert.AreNotSame(source.Skills, monster.Skills);
        }
    }

    #endregion

    #region Monster behavior and elemental properties

    [TestMethod]
    public void GenerateMonstersForDungeon_BossReceivesBossBehavior()
    {
        var monsters = Generate();

        var boss = monsters.OfType<BossMonster>().Single();

        Assert.AreEqual(MonsterBehaviorType.Boss, boss.BehaviorType);
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_NonBossMonstersDoNotReceiveBossBehavior()
    {
        var monsters = Generate();

        Assert.IsTrue(monsters
            .Where(m => m is not BossMonster)
            .All(m => m.BehaviorType != MonsterBehaviorType.Boss));
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_AllMonstersReceiveElementalAffinity()
    {
        var monsters = Generate();

        var validElements = Enum.GetValues<ElementType>();

        foreach (var monster in monsters)
        {
            Assert.IsTrue(
                validElements.Any(element => element == monster.Affinity),
                $"Monster {monster.Name} did not receive a valid affinity.");
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_LowThreatMonstersDoNotDealElementalDamage()
    {
        var monsters = Generate();

        foreach (var monster in monsters.Where(m => m.ThreatLevel == ThreatLevel.Low))
        {
            Assert.IsNull(monster.AttackElement);
            Assert.IsNull(monster.Vulnerability);
            Assert.IsNull(monster.Resilience);
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_MediumThreatMonstersReceiveElementalAttackOnly()
    {
        var monsters = Generate();

        foreach (var monster in monsters.Where(m => m.ThreatLevel == ThreatLevel.Medium))
        {
            Assert.IsNotNull(monster.AttackElement);
            Assert.IsTrue(monster.AttackElement == monster.Affinity);
            Assert.IsTrue(monster.ElementalPower >= 1);

            Assert.IsNull(monster.Vulnerability);
            Assert.IsNull(monster.Resilience);
        }
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_HighThreatMonstersReceiveVulnerabilityWithoutResilience()
    {
        var monsters = Generate();

        foreach (var monster in monsters.Where(m => m.ThreatLevel == ThreatLevel.High))
        {
            Assert.IsNotNull(monster.AttackElement);
            Assert.IsNotNull(monster.Vulnerability);

            Assert.IsTrue(monster.AttackElement == monster.Affinity);
            Assert.IsTrue(monster.Vulnerability != monster.Affinity);

            Assert.IsTrue(monster.ElementalPower >= 1);
            Assert.IsNull(monster.Resilience);
        }
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GenerateMonstersForDungeon_PremiumThreatMonstersReceiveFullElementalProperties(
        ThreatLevel threat)
    {
        var monsters = Generate();

        foreach (var monster in monsters.Where(m => m.ThreatLevel == threat))
        {
            Assert.IsNotNull(monster.AttackElement);
            Assert.IsNotNull(monster.Vulnerability);
            Assert.IsNotNull(monster.Resilience);

            Assert.IsTrue(monster.ElementalPower >= 1);

            Assert.IsTrue(monster.AttackElement == monster.Affinity);
            Assert.IsTrue(monster.Vulnerability != monster.Affinity);
            Assert.IsTrue(monster.Resilience != monster.Vulnerability);
        }
    }

    #endregion

    #region Skill assignment

    [TestMethod]
    public void GenerateMonstersForDungeon_LoadsSkillTemplatesOnce()
    {
        Generate(DungeonSize.Large, DungeonBalance.Overrun);

        _skills.Verify(
            d => d.GetUnassignedSkillsByMaxLevel(DungeonLevel),
            Times.Once);

        _skills.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_AssignsSkillsToEveryGeneratedMonster()
    {
        var monsters = Generate();

        foreach (var monster in monsters)
        {
            _skillAssignment.Verify(
                service => service.AssignSkills(monster, _skillTemplates),
                Times.Once);
        }

        _skillAssignment.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, 16)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun, 23)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, 31)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun, 46)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced, 46)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, 68)]
    public void GenerateMonstersForDungeon_AssignsSkillsExactlyOncePerMonster(
        DungeonSize size, DungeonBalance balance, int expectedCount)
    {
        var monsters = Generate(size, balance);

        Assert.AreEqual(expectedCount, monsters.Count);

        foreach (var monster in monsters)
        {
            _skillAssignment.Verify(
                service => service.AssignSkills(monster, _skillTemplates),
                Times.Once);
        }

        _skillAssignment.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_AssignsSkillsToRuntimeInstancesNotTemplates()
    {
        var monsters = Generate();

        foreach (var template in _templates)
        {
            _skillAssignment.Verify(
                service => service.AssignSkills(template, _skillTemplates),
                Times.Never);
        }

        foreach (var monster in monsters)
        {
            _skillAssignment.Verify(
                service => service.AssignSkills(monster, _skillTemplates),
                Times.Once);
        }

        _skillAssignment.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_EmptySkillTemplates_StillDelegatesSkillAssignment()
    {
        _skillTemplates.Clear();

        var monsters = Generate();

        AssertPopulation(monsters, 7, 4, 2, 2, 1);

        foreach (var monster in monsters)
        {
            _skillAssignment.Verify(
                service => service.AssignSkills(monster, _skillTemplates),
                Times.Once);
        }

        _skillAssignment.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonstersForDungeon_SkillLookupThrows_PropagatesOriginalException()
    {
        var expectedException = new InvalidOperationException("Skill template lookup failed.");

        _skills.Setup(d => d.GetUnassignedSkillsByMaxLevel(DungeonLevel))
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Generate());

        Assert.AreSame(expectedException, exception);

        _skills.Verify(
            d => d.GetUnassignedSkillsByMaxLevel(DungeonLevel),
            Times.Once);

        _skillAssignment.VerifyNoOtherCalls();

        Assert.IsTrue(_templates.All(m => m.Room == null));
    }

    #endregion
    
    #region Theme eligibility

[DataTestMethod]
[DataRow(10)]
[DataRow(15)]
[DataRow(20)]
[DataRow(30)]
[DataRow(int.MaxValue)]
public void GetEligibleDungeonMythos_ValidLevel_ReturnsDaoResults(int level)
{
    // Arrange
    var expected = new List<MythosType>
    {
        MythosType.Primordial,
        MythosType.Sunborn,
        MythosType.Olympian
    };

    _monsters.Setup(d => d.GetEligibleDungeonMythos(level))
        .Returns(expected);

    // Act
    var result = _factory.GetEligibleDungeonMythos(level);

    // Assert
    Assert.IsNotNull(result);

    CollectionAssert.AreEqual(expected, result);

    _monsters.Verify(d => d.GetEligibleDungeonMythos(level), Times.Once);
    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[DataTestMethod]
[DataRow(10)]
[DataRow(15)]
[DataRow(20)]
[DataRow(30)]
[DataRow(int.MaxValue)]
public void GetEligibleDungeonFamilies_ValidLevel_ReturnsDaoResults(int level)
{
    // Arrange
    var alternativeFamily = Enum.GetValues<CreatureFamily>()
        .First(family => family != Family);

    var expected = new List<CreatureFamily>
    {
        Family,
        alternativeFamily
    };

    _monsters.Setup(d => d.GetEligibleDungeonFamilies(level))
        .Returns(expected);

    // Act
    var result = _factory.GetEligibleDungeonFamilies(level);

    // Assert
    Assert.IsNotNull(result);

    CollectionAssert.AreEqual(expected, result);

    _monsters.Verify(d => d.GetEligibleDungeonFamilies(level), Times.Once);
    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[DataTestMethod]
[DataRow(int.MinValue)]
[DataRow(-1)]
[DataRow(0)]
[DataRow(1)]
[DataRow(4)]
public void GetEligibleDungeonMythos_LevelBelowMinimum_ThrowsBeforeAccessingDependencies(int level)
{
    // Act
    var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
        _factory.GetEligibleDungeonMythos(level));

    // Assert
    Assert.AreEqual("level", exception.ParamName);

    VerifyNoGenerationCalls();
}

[DataTestMethod]
[DataRow(int.MinValue)]
[DataRow(-1)]
[DataRow(0)]
[DataRow(1)]
[DataRow(4)]
public void GetEligibleDungeonFamilies_LevelBelowMinimum_ThrowsBeforeAccessingDependencies(int level)
{
    // Act
    var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
        _factory.GetEligibleDungeonFamilies(level));

    // Assert
    Assert.AreEqual("level", exception.ParamName);

    VerifyNoGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonMythos_NoEligibleThemes_ReturnsEmptyCollection()
{
    // Arrange
    _monsters.Setup(d => d.GetEligibleDungeonMythos(DungeonLevel))
        .Returns([]);

    // Act
    var result = _factory.GetEligibleDungeonMythos(DungeonLevel);

    // Assert
    Assert.IsNotNull(result);
    Assert.AreEqual(0, result.Count);

    _monsters.Verify(d => d.GetEligibleDungeonMythos(DungeonLevel), Times.Once);
    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonFamilies_NoEligibleThemes_ReturnsEmptyCollection()
{
    // Arrange
    _monsters.Setup(d => d.GetEligibleDungeonFamilies(DungeonLevel))
        .Returns([]);

    // Act
    var result = _factory.GetEligibleDungeonFamilies(DungeonLevel);

    // Assert
    Assert.IsNotNull(result);
    Assert.AreEqual(0, result.Count);

    _monsters.Verify(d => d.GetEligibleDungeonFamilies(DungeonLevel), Times.Once);
    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonMythos_DaoThrows_PropagatesOriginalException()
{
    // Arrange
    var expectedException = new InvalidOperationException(
        "Mythos eligibility query failed.");

    _monsters.Setup(d => d.GetEligibleDungeonMythos(DungeonLevel))
        .Throws(expectedException);

    // Act
    var exception = Assert.ThrowsException<InvalidOperationException>(() =>
        _factory.GetEligibleDungeonMythos(DungeonLevel));

    // Assert
    Assert.AreSame(expectedException, exception);

    _monsters.Verify(d => d.GetEligibleDungeonMythos(DungeonLevel), Times.Once);
    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonFamilies_DaoThrows_PropagatesOriginalException()
{
    // Arrange
    var expectedException = new InvalidOperationException(
        "Creature family eligibility query failed.");

    _monsters.Setup(d => d.GetEligibleDungeonFamilies(DungeonLevel))
        .Throws(expectedException);

    // Act
    var exception = Assert.ThrowsException<InvalidOperationException>(() =>
        _factory.GetEligibleDungeonFamilies(DungeonLevel));

    // Assert
    Assert.AreSame(expectedException, exception);

    _monsters.Verify(d => d.GetEligibleDungeonFamilies(DungeonLevel), Times.Once);
    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonMythos_DifferentLevels_ForwardsEachRequestedLevel()
{
    // Arrange
    _monsters.Setup(d => d.GetEligibleDungeonMythos(15))
        .Returns([MythosType.Primordial]);

    _monsters.Setup(d => d.GetEligibleDungeonMythos(10))
        .Returns([MythosType.Primordial, MythosType.Sunborn]);

    // Act
    var levelFifteen = _factory.GetEligibleDungeonMythos(15);
    var levelTen = _factory.GetEligibleDungeonMythos(10);

    // Assert
    CollectionAssert.AreEqual(
        new[] { MythosType.Primordial },
        levelFifteen);

    CollectionAssert.AreEqual(
        new[] { MythosType.Primordial, MythosType.Sunborn },
        levelTen);

    _monsters.Verify(d => d.GetEligibleDungeonMythos(15), Times.Once);
    _monsters.Verify(d => d.GetEligibleDungeonMythos(10), Times.Once);

    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonFamilies_DifferentLevels_ForwardsEachRequestedLevel()
{
    // Arrange
    var alternativeFamily = Enum.GetValues<CreatureFamily>()
        .First(family => family != Family);

    _monsters.Setup(d => d.GetEligibleDungeonFamilies(10))
        .Returns([Family]);

    _monsters.Setup(d => d.GetEligibleDungeonFamilies(15))
        .Returns([Family, alternativeFamily]);

    // Act
    var levelTen = _factory.GetEligibleDungeonFamilies(10);
    var levelFifteen = _factory.GetEligibleDungeonFamilies(15);

    // Assert
    CollectionAssert.AreEqual(
        new[] { Family },
        levelTen);

    CollectionAssert.AreEqual(
        new[] { Family, alternativeFamily },
        levelFifteen);

    _monsters.Verify(d => d.GetEligibleDungeonFamilies(10), Times.Once);
    _monsters.Verify(d => d.GetEligibleDungeonFamilies(15), Times.Once);

    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonMythos_RepeatedCalls_UsesCurrentDaoResults()
{
    // Arrange
    _monsters.SetupSequence(d => d.GetEligibleDungeonMythos(DungeonLevel))
        .Returns([MythosType.Primordial])
        .Returns([MythosType.Primordial, MythosType.Sunborn]);

    // Act
    var firstResult = _factory.GetEligibleDungeonMythos(DungeonLevel);
    var secondResult = _factory.GetEligibleDungeonMythos(DungeonLevel);

    // Assert
    CollectionAssert.AreEqual(
        new[] { MythosType.Primordial },
        firstResult);

    CollectionAssert.AreEqual(
        new[] { MythosType.Primordial, MythosType.Sunborn },
        secondResult);

    _monsters.Verify(
        d => d.GetEligibleDungeonMythos(DungeonLevel),
        Times.Exactly(2));

    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void GetEligibleDungeonFamilies_RepeatedCalls_UsesCurrentDaoResults()
{
    // Arrange
    var alternativeFamily = Enum.GetValues<CreatureFamily>()
        .First(family => family != Family);

    _monsters.SetupSequence(d => d.GetEligibleDungeonFamilies(DungeonLevel))
        .Returns([Family])
        .Returns([Family, alternativeFamily]);

    // Act
    var firstResult = _factory.GetEligibleDungeonFamilies(DungeonLevel);
    var secondResult = _factory.GetEligibleDungeonFamilies(DungeonLevel);

    // Assert
    CollectionAssert.AreEqual(
        new[] { Family },
        firstResult);

    CollectionAssert.AreEqual(
        new[] { Family, alternativeFamily },
        secondResult);

    _monsters.Verify(
        d => d.GetEligibleDungeonFamilies(DungeonLevel),
        Times.Exactly(2));

    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

[TestMethod]
public void DungeonEligibilityQueries_QueryIndependentlyWithoutInterference()
{
    // Arrange
    _monsters.Setup(d => d.GetEligibleDungeonMythos(DungeonLevel))
        .Returns([MythosType.Primordial]);

    _monsters.Setup(d => d.GetEligibleDungeonFamilies(DungeonLevel))
        .Returns([Family]);

    // Act
    var eligibleMythos = _factory.GetEligibleDungeonMythos(DungeonLevel);
    var eligibleFamilies = _factory.GetEligibleDungeonFamilies(DungeonLevel);

    // Assert
    CollectionAssert.AreEqual(
        new[] { MythosType.Primordial },
        eligibleMythos);

    CollectionAssert.AreEqual(
        new[] { Family },
        eligibleFamilies);

    _monsters.Verify(d => d.GetEligibleDungeonMythos(DungeonLevel), Times.Once);
    _monsters.Verify(d => d.GetEligibleDungeonFamilies(DungeonLevel), Times.Once);

    _monsters.VerifyNoOtherCalls();

    VerifyNoRuntimeGenerationCalls();
}

#endregion
}