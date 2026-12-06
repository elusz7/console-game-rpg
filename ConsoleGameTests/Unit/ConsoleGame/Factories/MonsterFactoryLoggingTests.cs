
using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class MonsterFactoryLoggingTests
{
    private readonly Mock<IMonsterDao> _monsterDaoMock = new();
    private readonly Mock<ISkillDao> _skillDaoMock = new();
    private readonly Mock<IMonsterSkillSelector> _skillSelectorMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<MonsterFactory>> _loggerMock = new();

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

        _monsterFactory = new MonsterFactory(_monsterDaoMock.Object, _skillDaoMock.Object, _skillSelectorMock.Object, _randomProviderMock.Object, _loggerMock.Object);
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
        return new EliteMonster(_skillSelectorMock.Object, (MonsterBehaviorType)1)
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
        var goblin = CreateMonster("Goblin", 2, ThreatLevel.Low);
        var orc = CreateMonster("Orc", 2, ThreatLevel.Medium);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Low)).Returns([goblin]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Medium)).Returns([orc]);
    }

    private void VerifyLog(LogLevel level, string expectedMessage, Times times)
    {
        _loggerMock.Verify(logger => logger.Log(
            level,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains(expectedMessage)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    private void VerifyNoLogging()
    {
        _loggerMock.Verify(logger => logger.Log(
            It.IsAny<LogLevel>(),
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }
    
    [TestMethod]
    public void GenerateMonsters_Success_LogsGenerationParameters()
    {
        // Arrange
        SetupCampaignLevelOne();

        // Act
        _monsterFactory.GenerateMonsters(1, true, 10);

        // Assert
        VerifyLog(LogLevel.Debug, "Generating monsters for floor 1. Campaign: True, Room count: 10", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Success_LogsThreatDistribution()
    {
        // Arrange
        SetupCampaignLevelTwo();

        // Act
        var monsters = _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        Assert.AreEqual(4, monsters.Count);
        Assert.AreEqual(3, monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(1, monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));

        VerifyLog(LogLevel.Debug, "Generated 4 monsters for floor 2. Low: 3, Medium: 1, High: 0, Elite: 0, Boss: 0", Times.Once());
    }
    
    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GenerateMonsters_InvalidLevel_DoesNotLogGeneration(int level)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(level, false, 10));

        // Assert
        Assert.AreEqual("level", exception.ParamName);

        VerifyNoLogging();

        _monsterDaoMock.Verify(m => m.GetNonBossMonstersByMaxLevel(It.IsAny<int>()), Times.Never);
        _monsterDaoMock.Verify(m => m.GetMonstersByMaxLevelAndThreatLevel(It.IsAny<int>(), It.IsAny<ThreatLevel>()), Times.Never);
        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
    }
    
    [TestMethod]
    [DataRow(21)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void GenerateMonsters_InvalidCampaignLevel_DoesNotLogGeneration(int level)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterFactory.GenerateMonsters(level, true, 10));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
        StringAssert.Contains(exception.Message, "Campaign levels cannot exceed 20.");

        VerifyNoLogging();

        _monsterDaoMock.Verify(m => m.GetMonstersByMaxLevelAndThreatLevel(It.IsAny<int>(), It.IsAny<ThreatLevel>()), Times.Never);
        _monsterDaoMock.Verify(m => m.GetNonBossMonstersByMaxLevel(It.IsAny<int>()), Times.Never);
        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
    }
    
    [TestMethod]
    public void GenerateMonsters_NoMonstersSelected_DoesNotLogCompletion()
    {
        // Arrange
        var monster = CreateMonster();
        monster.AttackPower = 1000;

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(1)).Returns([monster]);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, false, 1));

        // Assert
        Assert.AreEqual("No monsters selected for combat", exception.Message);

        VerifyLog(LogLevel.Debug, "monsters for floor 1. Low:", Times.Never());

        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
    }
    
    [TestMethod]
    public void GenerateMonsters_Campaign_LogsRequestedMonsterCount()
    {
        // Arrange
        SetupCampaignLevelTwo();

        // Act
        _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        VerifyLog(LogLevel.Debug, "Generating campaign monsters for floor 2. Requested monster count: 4", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Campaign_LogsAvailableTemplatesByThreat()
    {
        // Arrange
        var goblin = CreateMonster("Goblin", 2, ThreatLevel.Low);
        var slime = CreateMonster("Slime", 2, ThreatLevel.Low);
        var orc = CreateMonster("Orc", 2, ThreatLevel.Medium);

        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Low)).Returns([goblin, slime]);
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(2, ThreatLevel.Medium)).Returns([orc]);

        // Act
        _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        VerifyLog(LogLevel.Debug, "Campaign floor 2, threat Low: Requested 3 monsters from 2 available templates.", Times.Once());
        VerifyLog(LogLevel.Debug, "Campaign floor 2, threat Medium: Requested 1 monsters from 1 available templates.", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Campaign_NoAvailableTemplates_LogsEmptyTemplatePool()
    {
        // Arrange
        _monsterDaoMock.Setup(m => m.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low)).Returns([]);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _monsterFactory.GenerateMonsters(1, true, 10));

        // Assert
        Assert.AreEqual("No monsters available for campaign level 1 with threat level Low.", exception.Message);

        VerifyLog(LogLevel.Debug, "Campaign floor 1, threat Low: Requested 2 monsters from 0 available templates.", Times.Once());
        VerifyLog(LogLevel.Debug, "monsters for floor 1. Low:", Times.Never());

        _skillDaoMock.Verify(s => s.GetUnassignedSkillsByMaxLevel(It.IsAny<int>()), Times.Never);
    }
    
    [TestMethod]
    public void GenerateMonsters_Random_LogsGenerationBudget()
    {
        // Arrange
        var monster = CreateMonster("Goblin", 3);

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(3)).Returns([monster]);

        // Act
        _monsterFactory.GenerateMonsters(3, false, 20);

        // Assert
        VerifyLog(LogLevel.Debug, "Retrieved 1 non-boss monster templates for floor 3.", Times.Once());
        VerifyLog(LogLevel.Debug, "Random monster generation budget for floor 3. Target weight: 210, Maximum monsters: 40, Maximum elites: 2", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Random_NoEligibleTemplates_LogsTerminationReason()
    {
        // Arrange
        var elite = CreateEliteMonster();

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(1)).Returns([elite]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(1, false, 10);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.IsInstanceOfType(monsters.Single(), typeof(EliteMonster));

        VerifyLog(LogLevel.Debug, "Random monster generation stopped for floor 1: No eligible monster templates remain.", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Random_NoCandidatesFit_LogsTerminationReason()
    {
        // Arrange
        var monster = CreateMonster();

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(1)).Returns([monster]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(1, false, 2);

        // Assert
        Assert.AreEqual(1, monsters.Count);

        VerifyLog(LogLevel.Debug, $"Random monster generation stopped for floor 1: No candidates fit the remaining weight budget of {0.90:F2}.", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Random_Success_LogsWeightUtilization()
    {
        // Arrange
        var monster = CreateMonster();

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(1)).Returns([monster]);

        const double expectedWeight = 6.10;
        const double expectedTargetWeight = 7.00;
        var expectedUtilization = expectedWeight / expectedTargetWeight * 100;

        // Act
        var monsters = _monsterFactory.GenerateMonsters(1, false, 2);

        // Assert
        Assert.AreEqual(1, monsters.Count);

        var expectedMessage = $"Completed random monster selection for floor 1. Monsters: 1/4, Elites: 0/1, Weight: {expectedWeight:F2}/{expectedTargetWeight:F2}, Utilization: {expectedUtilization:F2}%";

        VerifyLog(LogLevel.Debug, expectedMessage, Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_Random_TraceEnabled_LogsOnlySelectedMonsters()
    {
        // Arrange
        var goblin = CreateMonster("Goblin");
        var slime = CreateMonster("Slime");
        var orc = CreateMonster("Orc");

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(1)).Returns([goblin, slime, orc]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(1, false, 2);

        // Assert
        Assert.AreEqual(1, monsters.Count);

        var selectedMonster = monsters.Single();

        VerifyLog(LogLevel.Trace, "Selected monster ", Times.Once());
        VerifyLog(LogLevel.Trace, "Generated monster ", Times.Once());

        VerifyLog(LogLevel.Trace, $"Selected monster {selectedMonster.Name} for floor 1.", Times.Once());
        VerifyLog(LogLevel.Trace, $"Generated monster {selectedMonster.Name}.", Times.Once());

        var discardedTemplates = new[] { goblin, slime, orc }
            .Where(m => !selectedMonster.Name.StartsWith($"{m.Name} "));

        foreach (var template in discardedTemplates)
        {
            VerifyLog(LogLevel.Trace, $"Selected monster {template.Name} ", Times.Never());
            VerifyLog(LogLevel.Trace, $"Generated monster {template.Name} ", Times.Never());
        }
    }
    
    [TestMethod]
    public void GenerateMonsters_NoAvailableSkills_LogsSkippedAssignment()
    {
        // Arrange
        SetupCampaignLevelOne();

        // Act
        var monsters = _monsterFactory.GenerateMonsters(1, true, 10);

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.All(m => m.Skills.Count == 0));

        VerifyLog(LogLevel.Debug, "Retrieved 0 available skill templates for 2 monsters on floor 1.", Times.Once());
        VerifyLog(LogLevel.Debug, "Skipping additional monster skill assignment for floor 1: No skill templates available.", Times.Once());
        VerifyLog(LogLevel.Debug, "additional skills to 2 monsters on floor 1.", Times.Never());
    }
    
    [TestMethod]
    public void GenerateMonsters_SkillsAssigned_LogsAssignedSkillCount()
    {
        // Arrange
        SetupCampaignLevelTwo();

        var skill = new SupportSkill
        {
            Name = "Heal",
            RequiredLevel = 1
        };

        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(2)).Returns([skill]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        Assert.AreEqual(4, monsters.Count);
        Assert.AreEqual(4, monsters.Sum(m => m.Skills.Count));
        Assert.IsTrue(monsters.All(m => m.Skills.Any(s => s.Name == "Heal")));

        VerifyLog(LogLevel.Debug, "Retrieved 1 available skill templates for 4 monsters on floor 2.", Times.Once());
        VerifyLog(LogLevel.Debug, "Assigned 4 additional skills to 4 monsters on floor 2.", Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_TraceEnabled_LogsIndividualSkillAssignments()
    {
        // Arrange
        SetupCampaignLevelTwo();

        var skill = new SupportSkill
        {
            Name = "Heal",
            RequiredLevel = 1
        };

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        _skillDaoMock.Setup(s => s.GetUnassignedSkillsByMaxLevel(2)).Returns([skill]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        Assert.AreEqual(4, monsters.Count);

        foreach (var monster in monsters)
        {
            Assert.AreEqual(1, monster.Skills.Count);
            Assert.AreEqual("Heal", monster.Skills.Single().Name);

            VerifyLog(LogLevel.Trace, $"Assigned 1 additional skills to monster {monster.Name}. Total skills: 1", Times.Once());
            VerifyLog(LogLevel.Trace, $"Assigned skill Heal of type SupportSkill to monster {monster.Name}.", Times.Once());
        }

        VerifyLog(LogLevel.Trace, "Assigned skill Heal of type SupportSkill", Times.Exactly(4));
    }
    
    [TestMethod]
    public void GenerateMonsters_TraceEnabled_LogsElementalProperties()
    {
        // Arrange
        SetupCampaignLevelTwo();

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        var monster = monsters.Single(m => m.ThreatLevel == ThreatLevel.Medium);

        Assert.IsNotNull(monster.AttackElement);
        Assert.IsNotNull(monster.ElementalPower);
        Assert.IsNull(monster.Vulnerability);
        Assert.IsNull(monster.Resilience);

        VerifyLog(LogLevel.Trace, $"Monster {monster.Name} elemental properties. Attack element: {monster.AttackElement}, Elemental power: {monster.ElementalPower}", Times.Once());

        VerifyLog(LogLevel.Trace, "elemental properties.", Times.Exactly(monsters.Count));
    }
    
    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    public void GenerateMonsters_TraceEnabled_LogsElementalProperties(ThreatLevel threatLevel)
    {
        // Arrange
        var template = CreateMonster("Goblin", 3, threatLevel);

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);

        _monsterDaoMock.Setup(m => m.GetNonBossMonstersByMaxLevel(3)).Returns([template]);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(3, false, 1);

        // Assert
        Assert.AreEqual(1, monsters.Count);

        var monster = monsters.Single();

        var attackElement = monster.AttackElement?.ToString() ?? "(null)";
        var elementalPower = monster.ElementalPower?.ToString() ?? "(null)";
        var vulnerability = monster.Vulnerability?.ToString() ?? "(null)";
        var resilience = monster.Resilience?.ToString() ?? "(null)";

        var expectedMessage = $"Monster {monster.Name} elemental properties. Attack element: {attackElement}, Elemental power: {elementalPower}, Vulnerability: {vulnerability}, Resilience: {resilience}";

        VerifyLog(LogLevel.Trace, expectedMessage, Times.Once());
    }
    
    [TestMethod]
    public void GenerateMonsters_TraceDisabled_DoesNotLogDetailedMonsterProperties()
    {
        // Arrange
        SetupCampaignLevelTwo();

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);

        // Act
        var monsters = _monsterFactory.GenerateMonsters(2, true, 10);

        // Assert
        Assert.AreEqual(4, monsters.Count);

        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once);

        VerifyLog(LogLevel.Trace, "Generated monster ", Times.Never());
        VerifyLog(LogLevel.Trace, "elemental properties.", Times.Never());

        VerifyLog(LogLevel.Debug, "Generated 4 monsters for floor 2. Low: 3, Medium: 1, High: 0, Elite: 0, Boss: 0", Times.Once());
    }
}
