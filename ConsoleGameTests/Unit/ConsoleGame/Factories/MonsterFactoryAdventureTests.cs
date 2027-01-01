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
public class MonsterFactoryAdventureTests
{
    private readonly Mock<IMonsterDao> _monsterDaoMock = new();
    private readonly Mock<ISkillDao> _skillDaoMock = new();
    private readonly Mock<IMonsterSkillAssignmentService> _skillAssignmentMock = new();
    private readonly Mock<IMonsterSkillSelector> _skillSelectorMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly MonsterScalingProfile _profile = new(20m, 60);
    private Mock<ILogger<MonsterFactory>> _loggerMock = null!;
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

    private EliteMonster CreateEliteMonster(int level, params Skill[] skills)
    {
        return new EliteMonster(
            _skillSelectorMock.Object, MonsterBehaviorType.Berserker)
        {
            Name = "Elite Goblin",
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
    public void GenerateMonsters_ZeroLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(0, false, 10, _profile));
    }

    [TestMethod]
    public void GenerateMonsters_NegativeLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(-5, false, 10, _profile));
    }

    [TestMethod]
    public void GenerateMonsters_NonCampaignMode_GeneratesAvailableMonsters()
    {
        // Arrange
        var level = 3;
        var monster1 = CreateMonster("Orc", level, ThreatLevel.Medium);
        var availableMonsters = new List<Monster>
        {
            monster1
        };

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns(availableMonsters);

        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        // Assert
        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m => m.Name.StartsWith("Orc")));

        foreach (var monster in monsters)
        {
            if (monster.ThreatLevel == ThreatLevel.Low)
            {
                Assert.IsNull(monster.AttackElement);
                Assert.IsNull(monster.ElementalPower);
                Assert.IsNull(monster.Vulnerability);
                Assert.IsNull(monster.Resilience);
            }
            else
            {
                Assert.IsTrue(monster.AttackElement.HasValue);
                Assert.IsTrue(ValidElements.Contains(monster.AttackElement.Value));
                var expectedPower = Math.Max(1,
                    (int)Math.Round(monster.AttackPower * 0.15M, MidpointRounding.AwayFromZero));
                Assert.AreEqual(expectedPower, monster.ElementalPower,
                    $"ElementalPower {monster.ElementalPower} should be {expectedPower} for AttackPower {monster.AttackPower}");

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
        }
    }

    [TestMethod]
    public void GenerateMonsters_NonCampaignMode_ThrowsIfNoMonsters()
    {
        // Arrange
        var level = 1;
        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(() =>
            _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile));
    }


    [TestMethod]
    public void GenerateMonsters_AssignsValidAttackElement()
    {
        var level = 3;
        var monster = CreateMonster("Orc", level, ThreatLevel.Medium);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);

        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.AttackElement.HasValue &&
            ValidElements.Contains(m.AttackElement.Value)));
    }

    [TestMethod]
    public void GenerateMonsters_AssignsValidVulnerability()
    {
        var level = 5;
        var monster = CreateMonster("Orc", level, ThreatLevel.High);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);

        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.Vulnerability.HasValue &&
            ValidElements.Contains(m.Vulnerability.Value)));
    }

    [TestMethod]
    public void GenerateMonsters_AssignsValidResilience()
    {
        var level = 7;
        var monster = CreateEliteMonster(level);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);

        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.Resilience.HasValue &&
            ValidElements.Contains(m.Resilience.Value)));
    }

    [TestMethod]
    public void GenerateMonsters_AttackElementAndVulnerabilityAreDifferent()
    {
        var level = 5;
        var monster = CreateMonster("Orc", level, ThreatLevel.High);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);

        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.AttackElement != m.Vulnerability));
    }

    [TestMethod]
    public void GenerateMonsters_ResilienceElementAndVulnerabilityAreDifferent()
    {
        var level = 7;
        var monster = CreateEliteMonster(level);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.Resilience != m.Vulnerability));
    }

    [TestMethod]
    public void GenerateMonsters_AssignsValidElementalPower()
    {
        var level = 3;
        var monster = CreateMonster("Orc", level, ThreatLevel.Medium);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.ElementalPower.HasValue &&
            m.ElementalPower.Value == Math.Max(
                1,
                (int)Math.Round(
                    m.AttackPower * 0.15M,
                    MidpointRounding.AwayFromZero))));
    }

    [TestMethod]
    public void GenerateMonsters_LowThreat_HasAffinityButNoElementalAttackProperties()
    {
        var level = 3;
        var monster = CreateMonster("Goblin", level, ThreatLevel.Low);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m.Affinity is { } affinity && ValidElements.Contains(affinity) && !m.AttackElement.HasValue &&
            !m.ElementalPower.HasValue &&
            !m.Vulnerability.HasValue &&
            !m.Resilience.HasValue));
    }

    [TestMethod]
    public void GenerateMonsters_MediumThreat_HasNoVulnerabilityOrResilience()
    {
        var level = 3;
        var monster = CreateMonster("Orc", level, ThreatLevel.Medium);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m is { AttackElement: not null, ElementalPower: not null, Vulnerability: null, Resilience: null }));
    }

    [TestMethod]
    public void GenerateMonsters_HighThreat_HasNoResilience()
    {
        var level = 5;
        var monster = CreateMonster("Orc", level, ThreatLevel.High);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m =>
            m is { AttackElement: not null, ElementalPower: not null, Vulnerability: not null, Resilience: null }));
    }


    [DataTestMethod]
    [DataRow(3)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void GenerateMonsters_ElementalPowerIs15PercentOfAttackPower(int level)
    {
        var template = CreateMonster("Orc", level, ThreatLevel.Medium);
        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(level)).Returns([template]);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns([]);

        var generated = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, _profile);

        Assert.IsTrue(generated.Count > 0);
        foreach (var monster in generated)
            Assert.AreEqual(Math.Max(1, (int)Math.Round(monster.AttackPower * 0.15M, MidpointRounding.AwayFromZero)), monster.ElementalPower);
    }

    [TestMethod]
    public void GenerateMonsters_LowAttackPower_ElementalPowerIsAtLeast1()
    {
        // Arrange: Use Medium threat so monsters have ElementalPower
        var level = 3;
        var monster = CreateMonster("Goblin", level, ThreatLevel.Medium);
        // A small positive profile makes the unrounded elemental power less than one.

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        var monsters = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 10, new MonsterScalingProfile(20m, 4));

        // Act & Assert: At the minimum generated AttackPower, ElementalPower should be at least 1
        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m => m.ElementalPower!.Value == 1),
            "ElementalPower should be at least 1 for medium-threat monsters with elemental properties");
    }

    [TestMethod]
    public void GenerateMonsters_AttackElementCanEqualResilience()
    {
        // Arrange
        var level = 7;
        var monster = CreateEliteMonster(level);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);

        // Affinity: Fire (index 0 of 6). Vulnerability: Ice (index 1 of 5).
        // Resilience: Fire (index 0 of 5 after Ice is excluded).
        var excludedElementIndex = 0;
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => max == 5 && excludedElementIndex++ == 0 ? 1 : 0);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        // Act
        var generated = _monsterFactory.GenerateMonsters(
            level, campaign: false, roomCount: 2, _profile);

        // Assert
        var elite = generated.Single();

        Assert.AreEqual(ElementType.Fire, elite.AttackElement);
        Assert.AreEqual(ElementType.Ice, elite.Vulnerability);
        Assert.AreEqual(ElementType.Fire, elite.Resilience);

        Assert.AreEqual(elite.AttackElement, elite.Resilience);
    }


    [TestMethod]
    public void GenerateMonsters_DoesNotExceedTwiceTheRoomCount()
    {
        // Arrange
        var level = 10;
        var roomCount = 2;
        var monster = CreateMonster("Goblin", level, ThreatLevel.Low);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        // Act
        var generated = _monsterFactory.GenerateMonsters(
            level, campaign: false, roomCount, _profile);

        // Assert
        Assert.AreEqual(roomCount * 2, generated.Count);
    }

    [DataTestMethod]
    [DataRow(2, 1)]
    [DataRow(9, 1)]
    [DataRow(10, 1)]
    [DataRow(13, 1)]
    [DataRow(14, 2)]
    [DataRow(20, 2)]
    [DataRow(21, 3)]
    public void GenerateMonsters_EliteCountDoesNotExceedRoomLimit(
        int roomCount,
        int expectedEliteCount)
    {
        // Arrange
        var level = 10;
        var elite = CreateEliteMonster(level);

        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([elite]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        // Act
        var generated = _monsterFactory.GenerateMonsters(
            level, campaign: false, roomCount, _profile);

        // Assert
        Assert.AreEqual(
            expectedEliteCount,
            generated.Count(m => m.ThreatLevel == ThreatLevel.Elite));

        Assert.AreEqual(expectedEliteCount, generated.Count);
    }


    [TestMethod]
    public void GenerateMonsters_StopsWhenNoCandidateFitsRemainingBudget()
    {
        // Arrange
        var level = 3;
        var roomCount = 1;

        var monster = CreateMonster("Orc", level, ThreatLevel.Medium);


        _monsterDaoMock
            .Setup(m => m.GetNonBossMonstersByMaxLevel(level))
            .Returns([monster]);

        _skillDaoMock
            .Setup(s => s.GetUnassignedSkillsByMaxLevel(level))
            .Returns([]);


        // Act
        var generated = _monsterFactory.GenerateMonsters(
            level, campaign: false, roomCount, _profile);

        // Assert
        Assert.AreEqual(1, generated.Count);
        Assert.IsTrue(generated[0].Name.StartsWith("Orc"));
    }

    [TestMethod]
    public void GenerateMonsters_Adventure_AssignsOnlySelectedMonstersWithSharedPool()
    {
        const int level = 1;
        var templates = new List<Monster> { CreateMonster("Goblin", level, ThreatLevel.Low), CreateMonster("Slime", level, ThreatLevel.Low) };
        var oldSkill = new SupportSkill { Name = "Old Skill" };
        foreach (var template in templates)
            template.Skills.Add(oldSkill);
        var pool = new List<Skill> { new MartialSkill { Name = "Slash", RequiredLevel = 1 } };
        var assigned = new List<Monster>();
        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(level)).Returns(templates);
        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(level)).Returns(pool);
        _skillAssignmentMock.Setup(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()))
            .Callback<Monster, IEnumerable<Skill>>((monster, skills) =>
            {
                Assert.AreSame(pool, skills);
                Assert.AreEqual(0, monster.Skills.Count);
                Assert.AreEqual(level, monster.Level);
                Assert.IsNotNull(monster.Strategy);
                Assert.IsTrue(monster.Affinity is { } affinity && ValidElements.Contains(affinity));
                monster.Skills.Add(pool[0].Clone());
                assigned.Add(monster);
            });

        var generated = _monsterFactory.GenerateMonsters(level, campaign: false, roomCount: 2, _profile);

        Assert.AreEqual(2, generated.Count);
        CollectionAssert.AreEqual(generated, assigned);
        Assert.IsTrue(generated.All(m => m.Skills.Single().Name == "Slash"));
        Assert.IsTrue(templates.All(m => ReferenceEquals(m.Skills.Single(), oldSkill)));
        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(level), Times.Once);
        _skillAssignmentMock.Verify(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()), Times.Exactly(generated.Count));
    }

    [DataTestMethod]
    [DataRow(1, ThreatLevel.Medium)]
    [DataRow(2, ThreatLevel.Medium)]
    [DataRow(4, ThreatLevel.High)]
    [DataRow(6, ThreatLevel.Elite)]
    public void GenerateMonsters_ThreatNotUnlocked_RejectsPoolContainingOnlyLockedThreat(int level, ThreatLevel threat)
    {
        var template = threat == ThreatLevel.Elite ? CreateEliteMonster(level) : CreateMonster("Locked", level, threat);
        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(level)).Returns([template]);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(level, false, 10, _profile));

        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
        _skillAssignmentMock.Verify(a => a.AssignSkills(It.IsAny<Monster>(), It.IsAny<IEnumerable<Skill>>()), Times.Never);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GenerateMonsters_InvalidAdventureRoomCount_Throws(int roomCount)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(1, false, roomCount, _profile));
        Assert.AreEqual("roomCount", exception.ParamName);
        _monsterDaoMock.Verify(m => m.GetNonBossMonstersByMaxLevel(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    [DataRow(2, ThreatLevel.Medium)]
    [DataRow(4, ThreatLevel.High)]
    [DataRow(6, ThreatLevel.Elite)]
    [DataRow(20, ThreatLevel.Boss)]
    public void GenerateMonsters_MixedPool_ExcludesLockedThreatsAndBosses(int level, ThreatLevel excluded)
    {
        var low = CreateMonster("Goblin", 1, ThreatLevel.Low);
        Monster locked = excluded switch
        {
            ThreatLevel.Elite => CreateEliteMonster(1),
            ThreatLevel.Boss => new BossMonster(_randomProviderMock.Object) { Name = "Boss", Level = 1, ThreatLevel = ThreatLevel.Boss, DamageType = DamageType.Martial },
            _ => CreateMonster("Locked", 1, excluded)
        };
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(level)).Returns([low, locked]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(level)).Returns([]);

        var result = _monsterFactory.GenerateMonsters(level, false, 10, _profile);

        Assert.IsTrue(result.Count > 0);
        Assert.IsTrue(result.All(m => m.ThreatLevel == ThreatLevel.Low && m.Level == level));
        _monsterDaoMock.Verify(d => d.GetNonBossMonstersByMaxLevel(level), Times.Once);
        _monsterDaoMock.Verify(d => d.GetMonstersByMaxLevelAndThreatLevel(It.IsAny<int>(), It.IsAny<ThreatLevel>()), Times.Never);
    }

    [TestMethod]
    [DataRow(3, ThreatLevel.Medium)]
    [DataRow(5, ThreatLevel.High)]
    [DataRow(7, ThreatLevel.Elite)]
    public void GenerateMonsters_ThreatUnlockBoundary_AllowsNewThreat(int level, ThreatLevel threat)
    {
        var template = threat == ThreatLevel.Elite ? CreateEliteMonster(1) : CreateMonster("Unlocked", 1, threat);
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(level)).Returns([template]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(level)).Returns([]);

        var monsters = _monsterFactory.GenerateMonsters(level, false, 10, _profile);

        Assert.IsTrue(monsters.Count > 0);
        Assert.IsTrue(monsters.All(m => m.ThreatLevel == threat && m.Level == level));
    }

    [TestMethod]
    [DataRow(1, 1, 1)]
    [DataRow(1, 2, 2)]
    [DataRow(3, 1, 1)]
    [DataRow(3, 2, 3)]
    [DataRow(10, 2, 4)]
    public void GenerateMonsters_LowThreatPool_RespectsCountAndWeightLimits(int level, int rooms, int expected)
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(level)).Returns([CreateMonster("Goblin", 1, ThreatLevel.Low)]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(level)).Returns([]);

        var result = _monsterFactory.GenerateMonsters(level, false, rooms, _profile);

        Assert.AreEqual(expected, result.Count);
        Assert.IsTrue(result.Count <= rooms * 2);
        Assert.IsTrue(result.Sum(m => 1.50m + m.Level * 1.40m) <= level * rooms * 3.5m);
    }

    [TestMethod]
    public void GenerateMonsters_EliteCapReached_ContinuesSelectingEligibleLowThreatMonsters()
    {
        const int level = 7, rooms = 7;
        var elite = CreateEliteMonster(1);
        var low = CreateMonster("Goblin", 1, ThreatLevel.Low);
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(level)).Returns([low, elite]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(level)).Returns([]);
        // Two candidates are initially eligible; select the elite first.
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => max - 1);

        var result = _monsterFactory.GenerateMonsters(level, false, rooms, _profile);

        Assert.IsInstanceOfType<EliteMonster>(result.First());
        Assert.AreEqual(1, result.OfType<EliteMonster>().Count());
        Assert.IsTrue(result.Skip(1).Any());
        Assert.IsTrue(result.Skip(1).All(m => m.ThreatLevel == ThreatLevel.Low));
    }

    [TestMethod]
    public void GenerateMonsters_RejectedCandidates_DoNotConsumeNameNumbers()
    {
        var low = CreateMonster("Goblin", 1, ThreatLevel.Low);
        var other = CreateMonster("Slime", 1, ThreatLevel.Low);
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(3)).Returns([low, other]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(3)).Returns([]);
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);

        var result = _monsterFactory.GenerateMonsters(3, false, 2, _profile);

        Assert.AreEqual(3, result.Count);
        Assert.IsTrue(result[0].Name.StartsWith("Goblin I the "));
        Assert.IsTrue(result[1].Name.StartsWith("Goblin II the "));
        Assert.IsTrue(result[2].Name.StartsWith("Goblin III the "));
        Assert.AreEqual(result.Count, result.Select(m => m.Name).Distinct().Count());
        Assert.AreEqual("Goblin", low.Name);
        Assert.AreEqual("Slime", other.Name);
    }

    [TestMethod]
    public void GenerateMonsters_NoCandidateFitsInitialBudget_DoesNotRetrieveSkills()
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(7)).Returns([CreateEliteMonster(1)]);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(7, false, 1, _profile));

        Assert.AreEqual("No monsters selected for combat", exception.Message);
        _skillDaoMock.VerifyNoOtherCalls();
        _skillAssignmentMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonsters_RoomCountOverflow_ThrowsBeforeSkillAssignment()
    {
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(1)).Returns([CreateMonster("Goblin", 1, ThreatLevel.Low)]);

        Assert.ThrowsException<OverflowException>(() => _monsterFactory.GenerateMonsters(1, false, int.MaxValue, _profile));
        _skillDaoMock.VerifyNoOtherCalls();
        _skillAssignmentMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateMonsters_SkillDaoFailure_PropagatesOriginalExceptionWithoutAssignment()
    {
        var error = new InvalidOperationException("Skill lookup failed.");
        _monsterDaoMock.Setup(d => d.GetNonBossMonstersByMaxLevel(1)).Returns([CreateMonster("Goblin", 1, ThreatLevel.Low)]);
        _skillDaoMock.Setup(d => d.GetUnassignedSkillsByMaxLevel(1)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, false, 1, _profile)));
        _skillAssignmentMock.VerifyNoOtherCalls();
    }
}