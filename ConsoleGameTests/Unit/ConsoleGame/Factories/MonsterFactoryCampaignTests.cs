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

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class MonsterFactoryCampaignTests
{
    private readonly Mock<IMonsterDao> _monsterDaoMock = new();
    private readonly Mock<ISkillDao> _skillDaoMock = new();
    private readonly Mock<IMonsterSkillAssignmentService> _skillAssignmentMock = new();
    private readonly Mock<IMonsterSkillSelector> _skillSelectorMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private Mock<ILogger<MonsterFactory>> _loggerMock = null!;
    private readonly MonsterScalingProfile _profile = new(20m, 60);
    private MonsterFactory _monsterFactory = null!;

    private static readonly ElementType[] ValidElements =
    [
        ElementType.Fire,
        ElementType.Ice,
        ElementType.Lightning,
        ElementType.Nature,
        ElementType.Radiance,
        ElementType.Abyssal
    ];

    [TestInitialize]
    public void Setup()
    {
        var elementIndex = 0;

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => elementIndex++ % max);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _loggerMock = new Mock<ILogger<MonsterFactory>>();
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Debug)).Returns(true);
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Trace)).Returns(true);

        _monsterFactory = new MonsterFactory(
            _monsterDaoMock.Object,
            _skillDaoMock.Object,
            _skillAssignmentMock.Object,
            _skillSelectorMock.Object,
            _randomProviderMock.Object,
            _loggerMock.Object);
    }

    private static Monster CreateMonster(string name, int level, ThreatLevel threat,
        DamageType damageType = DamageType.Martial)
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
            DamageType = damageType
        };
    }

    private BossMonster CreateBossMonster(int level, params Skill[] skills)
    {
        return new BossMonster(_skillSelectorMock.Object)
        {
            Name = "Dragon",
            Level = level,
            ThreatLevel = ThreatLevel.Boss,
            MonsterType = "TestType",
            Description = "Test",
            Skills = [.. skills],
            AttackPower = 10,
            DefensePower = 5,
            Resistance = 2,
            AggressionLevel = 1,
            MaxHealth = 100,
            DamageType = DamageType.Martial
        };
    }

    private static void AssertValidElementalProperties(Monster monster)
    {
        Assert.IsTrue(monster.Affinity is { } affinity && ValidElements.Contains(affinity));

        // Low threat: no elemental attack properties
        if (monster.ThreatLevel == ThreatLevel.Low)
        {
            Assert.IsNull(monster.AttackElement);
            Assert.IsNull(monster.ElementalPower);
            Assert.IsNull(monster.Vulnerability);
            Assert.IsNull(monster.Resilience);
            return;
        }

        // Medium+: AttackElement and ElementalPower
        Assert.IsTrue(monster.AttackElement.HasValue);
        Assert.AreEqual(monster.Affinity, monster.AttackElement);
        Assert.IsTrue(ValidElements.Contains(monster.AttackElement.Value));
        var expectedPower = Math.Max(1, (int)Math.Round(monster.AttackPower * 0.15M, MidpointRounding.AwayFromZero));
        Assert.AreEqual(expectedPower, monster.ElementalPower,
            $"ElementalPower {monster.ElementalPower} should be {expectedPower} for AttackPower {monster.AttackPower}");

        // High+: Vulnerability
        if (monster.ThreatLevel >= ThreatLevel.High)
        {
            Assert.IsTrue(monster.Vulnerability.HasValue);
            Assert.IsTrue(ValidElements.Contains(monster.Vulnerability.Value));
            Assert.AreNotEqual(monster.AttackElement, monster.Vulnerability);
        }
        else
        {
            Assert.IsNull(monster.Vulnerability);
        }

        // Elite/Boss: Resilience
        if (monster.ThreatLevel >= ThreatLevel.Elite)
        {
            Assert.IsTrue(monster.Resilience.HasValue);
            Assert.IsTrue(ValidElements.Contains(monster.Resilience.Value));
            Assert.AreNotEqual(monster.Resilience, monster.Vulnerability);
        }
        else
        {
            Assert.IsNull(monster.Resilience);
        }
    }

    [TestMethod]
    public void GenerateMonsters_CampaignLevel21_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(21, true, 10, _profile));
    }

    [TestMethod]
    public void GenerateMonsters_CampaignMode_ReturnsExpectedMonsters()
    {
        // Arrange
        var level = 2;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);

        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low))
            .Returns([lowMonster]);
        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);

        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.IsTrue(monsters.All(m => m.Level == level));
        Assert.IsTrue(monsters.All(m => m.MonsterType == "TestType"));

        foreach (var m in monsters)
            AssertValidElementalProperties(m);
    }

    [TestMethod]
    public void GenerateMonsters_CampaignMode_ThrowsWhenThreatHasNoAvailableMonsters()
    {
        // Arrange
        var level = 1;
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low))
            .Returns([]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(() =>
            _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile));
    }

    [TestMethod]
    public void GenerateMonsters_NamesDuplicateBaseMonstersSequentially()
    {
        var level = 1;
        var monster = CreateMonster("Goblin", level, ThreatLevel.Low);

        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(
                level, It.IsAny<ThreatLevel>()))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.Any(m => m.Name.StartsWith("Goblin I the ")));
        Assert.IsTrue(monsters.Any(m => m.Name.StartsWith("Goblin II the ")));
    }

    [TestMethod]
    public void GenerateMonsters_NamesDifferentBaseMonstersIndependently()
    {
        var level = 2;

        var goblin = CreateMonster("Goblin", level, ThreatLevel.Low);
        var orc = CreateMonster("Orc", level, ThreatLevel.Medium);

        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(
                level, ThreatLevel.Low))
            .Returns([goblin]);

        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(
                level, ThreatLevel.Medium))
            .Returns([orc]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        Assert.AreEqual(4, monsters.Count);

        Assert.IsTrue(monsters.Any(m => m.Name.StartsWith("Goblin I the ")));
        Assert.IsTrue(monsters.Any(m => m.Name.StartsWith("Goblin II the ")));
        Assert.IsTrue(monsters.Any(m => m.Name.StartsWith("Goblin III the ")));

        Assert.IsTrue(monsters.Any(m => m.Name.StartsWith("Orc I the ")));
    }


    private List<Monster> GenerateCampaignMonsters(int level, Monster monster, List<Skill> availableSkills)
    {
        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(
                level, It.IsAny<ThreatLevel>()))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns(availableSkills);


        return _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);
    }


    [TestMethod]
    public void GenerateMonsters_NoAvailableSkills_GeneratesSuccessfully()
    {
        var level = 1;
        var monster = CreateMonster("Goblin", level, ThreatLevel.Low);

        var availableSkills = new List<Skill>();

        var monsters = GenerateCampaignMonsters(level, monster, availableSkills);

        Assert.IsTrue(monsters.Count > 0);

        Assert.IsTrue(monsters.All(m => m.Skills.Count == 0));
        foreach (var generated in monsters)
            _skillAssignmentMock.Verify(a => a.AssignSkills(generated, It.Is<IEnumerable<Skill>>(pool => !pool.Any())), Times.Once);
    }

    // --- GenerateMonstersForLevel level range tests ---

    [TestMethod]
    public void GenerateMonsters_InvalidLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterFactory.GenerateMonsters(0, campaign: true, roomCount: 10, _profile));

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterFactory.GenerateMonsters(-1, campaign: true, roomCount: 10, _profile));

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterFactory.GenerateMonsters(21, campaign: true, roomCount: 10, _profile));
    }

    [TestMethod]
    public void GenerateMonsters_Level3_IntroducesHighThreat()
    {
        // Arrange
        var level = 3;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);
        var highMonster = CreateMonster("Troll", level, ThreatLevel.High);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low)).Returns([lowMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.High))
            .Returns([highMonster]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GenerateMonsters_Level6_NoEliteYet()
    {
        // Arrange
        var level = 6;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);
        var highMonster = CreateMonster("Troll", level, ThreatLevel.High);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low)).Returns([lowMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.High))
            .Returns([highMonster]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(5, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(2, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GenerateMonsters_Level9_MaxPreBossComposition()
    {
        // Arrange
        var level = 9;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);
        var highMonster = CreateMonster("Troll", level, ThreatLevel.High);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low)).Returns([lowMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.High))
            .Returns([highMonster]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(6, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(2, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GenerateMonsters_Level11_FirstPostBossLevel()
    {
        // Arrange
        var level = 11;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);
        var highMonster = CreateMonster("Troll", level, ThreatLevel.High);
        var eliteMonster = CreateEliteMonster(level);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low)).Returns([lowMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.High))
            .Returns([highMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Elite))
            .Returns([eliteMonster]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(7, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(2, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(0, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GenerateMonsters_Level15_IncludesBoss()
    {
        // Arrange
        var level = 15;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);
        var highMonster = CreateMonster("Troll", level, ThreatLevel.High);
        var eliteMonster = CreateEliteMonster(level);
        var bossMonster = CreateBossMonster(level);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low)).Returns([lowMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.High))
            .Returns([highMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Elite))
            .Returns([eliteMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Boss))
            .Returns([bossMonster]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(7, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(4, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(2, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GenerateMonsters_Level20_MaxLevelComposition()
    {
        // Arrange
        var level = 20;
        var lowMonster = CreateMonster("Goblin", level, ThreatLevel.Low);
        var mediumMonster = CreateMonster("Orc", level, ThreatLevel.Medium);
        var highMonster = CreateMonster("Troll", level, ThreatLevel.High);
        var eliteMonster = CreateEliteMonster(level);
        var bossMonster = CreateBossMonster(level);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Low)).Returns([lowMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Medium))
            .Returns([mediumMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.High))
            .Returns([highMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Elite))
            .Returns([eliteMonster]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Boss))
            .Returns([bossMonster]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(5, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(6, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(4, monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.Elite));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    private EliteMonster CreateEliteMonster(int level, params Skill[] skills)
    {
        return new EliteMonster(
            _skillSelectorMock.Object,
            MonsterBehaviorType.Berserker)
        {
            Name = "Warlord",
            Level = level,
            ThreatLevel = ThreatLevel.Elite,
            MonsterType = "TestType",
            Description = "Test",
            Skills = [.. skills],
            AttackPower = 10,
            DefensePower = 5,
            Resistance = 2,
            AggressionLevel = 1,
            MaxHealth = 100,
            DamageType = DamageType.Martial
        };
    }

    [TestMethod]
    public void GenerateMonsters_CampaignMode_Level10GeneratesOnlyBoss()
    {
        // Arrange
        var level = 10;
        var boss = CreateBossMonster(level);

        _monsterDaoMock
            .Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(
                level, ThreatLevel.Boss))
            .Returns([boss]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        // Act
        var monsters = _monsterFactory.GenerateMonsters(
            level, campaign: true, roomCount: 10, _profile);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.IsInstanceOfType<BossMonster>(monsters[0]);
        Assert.AreEqual(ThreatLevel.Boss, monsters[0].ThreatLevel);
    }

    [TestMethod]
    public void Constructor_NullSkillAssignmentService_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new MonsterFactory(_monsterDaoMock.Object, _skillDaoMock.Object, null!, _skillSelectorMock.Object, _randomProviderMock.Object, _loggerMock.Object));

        Assert.AreEqual("skillAssignmentService", exception.ParamName);
    }

    [TestMethod]
    public void GenerateMonsters_Campaign_DelegatesOncePerGeneratedMonsterWithSharedPool()
    {
        const int level = 1;
        var template = CreateMonster("Goblin", level, ThreatLevel.Low);
        var pool = new List<Skill> { new MartialSkill { Name = "Slash", RequiredLevel = 1 } };
        var assigned = new List<Monster>();
        _skillAssignmentMock.Setup(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()))
            .Callback<Monster, IEnumerable<Skill>>((monster, skills) =>
            {
                Assert.AreSame(pool, skills);
                Assert.AreEqual(level, monster.Level);
                Assert.IsNotNull(monster.Strategy);
                Assert.IsTrue(monster.Affinity is { } affinity && ValidElements.Contains(affinity));
                Assert.AreEqual(0, monster.Skills.Count);
                monster.Skills.Add(pool[0].Clone());
                assigned.Add(monster);
            });

        var monsters = GenerateCampaignMonsters(level, template, pool);

        Assert.AreEqual(2, monsters.Count);
        CollectionAssert.AreEqual(monsters, assigned);
        Assert.IsTrue(monsters.All(m => m.Skills.Single().Name == "Slash"));
        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(level), Times.Once);
        _skillAssignmentMock.Verify(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()), Times.Exactly(monsters.Count));
        foreach (var monster in monsters)
            _skillAssignmentMock.Verify(a => a.AssignSkills(monster, pool), Times.Once);
    }

    [TestMethod]
    public void GenerateMonsters_Boss_IgnoresTemplateSkillsAndDelegatesGeneralPool()
    {
        const int level = 10;
        var oldSkill = new BossSkill { Name = "Old Signature" };
        var boss = CreateBossMonster(level, oldSkill);
        var pool = new List<Skill> { new BossSkill { Name = "New Signature", RequiredLevel = 1 } };
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(level, ThreatLevel.Boss)).Returns([boss]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns(pool);
        _skillAssignmentMock.Setup(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()))
            .Callback<Monster, IEnumerable<Skill>>((monster, skills) =>
            {
                Assert.IsInstanceOfType<BossMonster>(monster);
                Assert.AreEqual(MonsterBehaviorType.Boss, monster.BehaviorType);
                AssertValidElementalProperties(monster);
                Assert.AreEqual(0, monster.Skills.Count);
                Assert.AreSame(pool, skills);
                monster.Skills.Add(pool[0].Clone());
            });

        var generated = _monsterFactory.GenerateMonsters(level, true, 10, _profile).Single();

        Assert.AreEqual("New Signature", generated.Skills.Single().Name);
        Assert.AreSame(oldSkill, boss.Skills.Single());
        _skillAssignmentMock.Verify(a => a.AssignSkills(generated, pool), Times.Once);
    }

    [TestMethod]
    public void GenerateMonsters_NoCampaignTemplates_DoesNotInvokeAssignment()
    {
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low)).Returns([]);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, true, 10, _profile));

        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
        _skillAssignmentMock.Verify(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()), Times.Never);
    }

    [TestMethod]
    [DataRow("monsterDao")]
    [DataRow("skillDao")]
    [DataRow("skillSelector")]
    [DataRow("randomProvider")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => new MonsterFactory(
            parameter == "monsterDao" ? null! : _monsterDaoMock.Object,
            parameter == "skillDao" ? null! : _skillDaoMock.Object,
            _skillAssignmentMock.Object,
            parameter == "skillSelector" ? null! : _skillSelectorMock.Object,
            parameter == "randomProvider" ? null! : _randomProviderMock.Object,
            parameter == "logger" ? null! : _loggerMock.Object));

        Assert.AreEqual(parameter, error.ParamName);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMonsters_NullProfile_DoesNotAccessDependencies(bool campaign)
    {
        Assert.AreEqual("profile", Assert.ThrowsException<ArgumentNullException>(() => _monsterFactory.GenerateMonsters(1, campaign, 10, null!)).ParamName);
        _monsterDaoMock.VerifyNoOtherCalls();
        _skillDaoMock.VerifyNoOtherCalls();
        _skillAssignmentMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(0, 60)]
    [DataRow(-1, 60)]
    [DataRow(20, 0)]
    [DataRow(20, -1)]
    public void GenerateMonsters_InvalidScalingProfile_DoesNotAccessDependencies(int baseDamage, int maxHealth)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(1, true, 10, new MonsterScalingProfile(baseDamage, maxHealth)));
        _monsterDaoMock.VerifyNoOtherCalls();
        _skillDaoMock.VerifyNoOtherCalls();
        _skillAssignmentMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(1, 2, 0, 0, 0, 0)]
    [DataRow(2, 3, 1, 0, 0, 0)]
    [DataRow(3, 3, 1, 1, 0, 0)]
    [DataRow(4, 4, 2, 1, 0, 0)]
    [DataRow(5, 4, 2, 1, 0, 0)]
    [DataRow(6, 5, 2, 1, 0, 0)]
    [DataRow(7, 5, 2, 1, 0, 0)]
    [DataRow(8, 6, 3, 2, 0, 0)]
    [DataRow(9, 6, 3, 2, 0, 0)]
    [DataRow(10, 0, 0, 0, 0, 1)]
    [DataRow(11, 7, 3, 2, 1, 0)]
    [DataRow(12, 8, 4, 2, 1, 0)]
    [DataRow(13, 8, 4, 3, 1, 0)]
    [DataRow(14, 8, 4, 3, 1, 0)]
    [DataRow(15, 7, 4, 3, 2, 1)]
    [DataRow(16, 7, 5, 3, 2, 0)]
    [DataRow(17, 6, 5, 3, 2, 0)]
    [DataRow(18, 6, 5, 4, 2, 0)]
    [DataRow(19, 5, 5, 4, 3, 0)]
    [DataRow(20, 5, 6, 4, 3, 1)]
    public void GenerateMonsters_CampaignFloor_CompositionAndDaoRequestsMatchSchedule(int level, int low, int medium, int high, int elite, int boss)
    {
        var schedule = new Dictionary<ThreatLevel, int> { [ThreatLevel.Low] = low, [ThreatLevel.Medium] = medium, [ThreatLevel.High] = high, [ThreatLevel.Elite] = elite, [ThreatLevel.Boss] = boss };
        foreach (var (threat, count) in schedule)
        {
            if (count == 0) continue;
            var template = TemplateFor(threat, 1);
            _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(level, threat)).Returns([template]);
        }
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(level)).Returns([]);

        // Campaign composition does not depend on the number of rooms.
        var monsters = _monsterFactory.GenerateMonsters(level, true, 0, _profile);

        Assert.AreEqual(schedule.Values.Sum(), monsters.Count);
        foreach (var (threat, count) in schedule)
        {
            Assert.AreEqual(count, monsters.Count(m => m.ThreatLevel == threat), threat.ToString());
            _monsterDaoMock.Verify(d => d.GetMonstersByMaxLevelAndThreatLevel(level, threat), Times.Exactly(count == 0 ? 0 : 1));
        }
        Assert.AreEqual(elite, monsters.OfType<EliteMonster>().Count());
        Assert.AreEqual(boss, monsters.OfType<BossMonster>().Count());
        Assert.IsTrue(monsters.All(m => m.Level == level && m.CurrentHealth == m.MaxHealth && m.MaxHealth > 0));
        Assert.IsTrue(monsters.Where(m => m is not BossMonster).All(m => m.BehaviorType != MonsterBehaviorType.Boss));
        foreach (var monster in monsters)
            AssertValidElementalProperties(monster);
        _monsterDaoMock.Verify(d => d.GetNonBossMonstersByMaxLevel(It.IsAny<int>()), Times.Never);
        _skillDaoMock.Verify(d => d.GetUnassignedSkillsByMaxLevel(level), Times.Once);
    }

    private Monster TemplateFor(ThreatLevel threat, int level) => threat switch
    {
        ThreatLevel.Elite => CreateEliteMonster(level),
        ThreatLevel.Boss => CreateBossMonster(level),
        _ => CreateMonster(threat.ToString(), level, threat)
    };

    [TestMethod]
    public void GenerateMonsters_RepeatedCalls_CreateIndependentRuntimeMonstersAndRestartNames()
    {
        var template = CreateMonster("Goblin", 1, ThreatLevel.Low);
        template.Id = 31;
        template.IsCore = true;
        template.CurrentHealth = 0;
        template.Description = "Original template";
        template.AttackElement = ElementType.Ice;
        template.Skills.Add(new MartialSkill { Name = "Template skill" });
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low)).Returns([template]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(1)).Returns([]);

        var first = _monsterFactory.GenerateMonsters(1, true, 10, _profile);
        first[0].CurrentHealth = 0;
        first[0].Skills.Add(new MartialSkill { Name = "Runtime skill" });
        var second = _monsterFactory.GenerateMonsters(1, true, 10, _profile);

        Assert.AreNotSame(first[0], first[1]);
        Assert.AreNotSame(first[0].Skills, first[1].Skills);
        Assert.AreEqual(0, first[1].Skills.Count);
        foreach (var monster in second)
        {
            Assert.AreNotSame(template, monster);
            Assert.IsFalse(first.Any(m => ReferenceEquals(m, monster)));
            Assert.AreEqual(0, monster.Id);
            Assert.AreEqual("Original template", monster.Description);
            Assert.IsTrue(monster.IsCore);
            Assert.AreEqual(monster.MaxHealth, monster.CurrentHealth);
            Assert.AreEqual(0, monster.Skills.Count);
            Assert.IsNull(monster.AttackElement);
        }
        Assert.IsTrue(second[0].Name.StartsWith("Goblin I the "));
        Assert.IsTrue(second[1].Name.StartsWith("Goblin II the "));
        Assert.AreEqual(31, template.Id);
        Assert.AreEqual("Goblin", template.Name);
        Assert.AreEqual(0, template.CurrentHealth);
        Assert.AreEqual(ElementType.Ice, template.AttackElement);
        Assert.AreEqual("Template skill", template.Skills.Single().Name);
    }

    [TestMethod]
    public void GenerateMonsters_LaterThreatPoolEmpty_DoesNotAssignPartialSelection()
    {
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Low)).Returns([CreateMonster("Goblin", 1, ThreatLevel.Low)]);
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Medium)).Returns([]);

        var error = Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(2, true, 10, _profile));

        StringAssert.Contains(error.Message, "threat level Medium");
        _skillDaoMock.VerifyNoOtherCalls();
        _skillAssignmentMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GenerateMonsterByThreat_UsesRequestedThreatAndAssignsRuntimeMonster(ThreatLevel threat)
    {
        const int level = 25;
        var template = TemplateFor(threat, 1);
        var pool = new List<Skill> { new MartialSkill { Name = "Slash" } };
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(level, threat)).Returns([template]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(level)).Returns(pool);

        var monster = _monsterFactory.GenerateMonsterByThreat(level, threat, _profile);

        Assert.AreNotSame(template, monster);
        Assert.AreEqual(template.GetType(), monster.GetType());
        Assert.AreEqual(threat, monster.ThreatLevel);
        Assert.AreEqual(level, monster.Level);
        Assert.IsTrue(monster.Name.StartsWith(template.Name + " I the "));
        Assert.IsNotNull(monster.Strategy);
        Assert.AreEqual(monster.MaxHealth, monster.CurrentHealth);
        AssertValidElementalProperties(monster);
        _monsterDaoMock.Verify(d => d.GetMonstersByMaxLevelAndThreatLevel(level, threat), Times.Once);
        _skillDaoMock.Verify(d => d.GetUnassignedSkillsByMaxLevel(level), Times.Once);
        _skillAssignmentMock.Verify(a => a.AssignSkills(monster, pool), Times.Once);
    }

    [TestMethod]
    public void GenerateMonsterByThreat_SortsTemplatesByIdBeforeSelection()
    {
        var higher = CreateMonster("Higher", 1, ThreatLevel.Low);
        higher.Id = 20;
        var lower = CreateMonster("Lower", 1, ThreatLevel.Low);
        lower.Id = 10;
        var templates = new List<Monster> { higher, lower };
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low)).Returns(templates);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(1)).Returns([]);
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);

        var monster = _monsterFactory.GenerateMonsterByThreat(1, ThreatLevel.Low, _profile);

        Assert.IsTrue(monster.Name.StartsWith("Lower I the "));
        CollectionAssert.AreEqual(new[] { higher, lower }, templates);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GenerateMonsterByThreat_InvalidLevel_ThrowsBeforeDao(int level)
    {
        Assert.AreEqual("level", Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsterByThreat(level, ThreatLevel.Low, _profile)).ParamName);
        _monsterDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonsterByThreat_InvalidThreat_ThrowsBeforeDao()
    {
        Assert.AreEqual("threat", Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsterByThreat(1, (ThreatLevel)999, _profile)).ParamName);
        _monsterDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonsterByThreat_NullOrInvalidProfile_ThrowsBeforeDao()
    {
        Assert.AreEqual("profile", Assert.ThrowsException<ArgumentNullException>(() => _monsterFactory.GenerateMonsterByThreat(1, ThreatLevel.Low, null!)).ParamName);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsterByThreat(1, ThreatLevel.Low, new MonsterScalingProfile(0m, 60)));
        _monsterDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonsterByThreat_NoEligibleTemplates_DoesNotRetrieveSkills()
    {
        _monsterDaoMock.Setup(d => d.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.Elite)).Returns([]);

        var error = Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsterByThreat(5, ThreatLevel.Elite, _profile));

        Assert.AreEqual("No eligible Elite monster at level 5.", error.Message);
        _skillDaoMock.VerifyNoOtherCalls();
        _skillAssignmentMock.VerifyNoOtherCalls();
    }
}