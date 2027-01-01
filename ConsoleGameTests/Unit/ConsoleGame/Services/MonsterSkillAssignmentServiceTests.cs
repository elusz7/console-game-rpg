using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class MonsterSkillAssignmentServiceTests
{
    private Mock<IRandomProvider> _randomMock = null!;
    private MonsterSkillAssignmentService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _randomMock = new Mock<IRandomProvider>();

        UseMinimumRandomValues();

        _service = new MonsterSkillAssignmentService(_randomMock.Object,
            NullLogger<MonsterSkillAssignmentService>.Instance);
    }

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private void UseMinimumRandomValues()
    {
        _randomMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _randomMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);
    }

    private void UseMaximumRandomValues()
    {
        _randomMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => max - 1);
        _randomMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int _, int max) => max - 1);
    }

    private static Monster CreateMonster(ThreatLevel threat = ThreatLevel.High,
        MonsterBehaviorType behavior = MonsterBehaviorType.Offensive, DamageType damageType = DamageType.Martial,
        int level = 10)
    {
        Monster monster = threat switch
        {
            ThreatLevel.Boss => new BossMonster(new MonsterSkillSelector()),
            ThreatLevel.Elite => new EliteMonster(),
            _ => new Monster()
        };

        monster.Id = 100;
        monster.Name = "Test Monster";
        monster.Level = level;
        monster.ThreatLevel = threat;
        monster.DamageType = damageType;
        monster.AttackPower = 100;
        monster.MaxHealth = 100;
        monster.CurrentHealth = 100;
        monster.BehaviorType = threat == ThreatLevel.Boss ? MonsterBehaviorType.Boss : behavior;
        monster.Skills = [];

        return monster;
    }

    private static DamageSkill CreateDamageSkill(string name = "Test Attack", int power = 140, int requiredLevel = 1,
        DamageType damageType = DamageType.Martial, int cooldown = 3)
    {
        DamageSkill skill = damageType == DamageType.Magical
            ? new MagicSkill()
            : new MartialSkill();

        skill.Name = name;
        skill.Power = power;
        skill.RequiredLevel = requiredLevel;
        skill.DamageType = damageType;
        skill.TargetType = TargetType.SingleEnemy;
        skill.SkillCategory = SkillCategory.Basic;
        skill.Cooldown = cooldown;
        skill.Cost = 0;

        return skill;
    }

    private static SupportSkill CreateSupportSkill(string name, StatType stat, TargetType targetType = TargetType.Self,
        int power = 20, int duration = 2, int cooldown = 5)
    {
        return new SupportSkill
        {
            Name = name,
            Power = power,
            RequiredLevel = 1,
            Cost = 0,
            Duration = stat == StatType.Health ? 0 : duration,
            Cooldown = cooldown,
            TargetType = targetType,
            SkillCategory = SkillCategory.Support,
            StatAffected = stat,
            SupportEffect = targetType == TargetType.SingleEnemy
                ? SupportEffectType.Reduce
                : SupportEffectType.Boost
        };
    }

    private static UltimateSkill CreateUltimateSkill(string name = "Test Ultimate", int power = 250)
    {
        return new UltimateSkill
        {
            Name = name,
            RequiredLevel = 1,
            Power = power,
            Cooldown = 8,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Ultimate
        };
    }

    private static BossSkill CreateBossSkill(string name = "Test Signature", int power = 275, int? monsterId = null)
    {
        return new BossSkill
        {
            Name = name,
            RequiredLevel = 1,
            Power = power,
            Cooldown = 7,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Ultimate,
            MonsterId = monsterId
        };
    }

    private static List<Skill> CreateDamagePool(int count = 20)
    {
        return Enumerable.Range(1, count)
            .Select(i => (Skill)CreateDamageSkill($"Damage Skill {i}"))
            .ToList();
    }

    private static List<Skill> CreateCompletePool()
    {
        var skills = CreateDamagePool();

        foreach (var stat in new[]
                     { StatType.Attack, StatType.Magic, StatType.Defense, StatType.Resistance, StatType.Speed })
        {
            skills.Add(CreateSupportSkill($"Self {stat}", stat));
            skills.Add(CreateSupportSkill($"Reduce {stat}", stat, TargetType.SingleEnemy));
            skills.Add(CreateSupportSkill($"Ally {stat}", stat, TargetType.SingleAlly));
            skills.Add(CreateSupportSkill($"Group {stat}", stat, TargetType.AllAllies));
        }

        skills.Add(CreateSupportSkill("Self Heal", StatType.Health));
        skills.Add(CreateSupportSkill("Ally Heal", StatType.Health, TargetType.SingleAlly));
        skills.Add(CreateSupportSkill("Group Heal", StatType.Health, TargetType.AllAllies));

        skills.Add(CreateUltimateSkill("Ultimate One"));
        skills.Add(CreateUltimateSkill("Ultimate Two"));

        skills.Add(CreateBossSkill("Signature One"));
        skills.Add(CreateBossSkill("Signature Two"));
        skills.Add(CreateBossSkill("Signature Three"));
        skills.Add(CreateBossSkill("Signature Four"));

        return skills;
    }

    private static int CountRegularSkills(Monster monster)
    {
        return monster.Skills.Count(skill => skill is not (BossSkill or UltimateSkill));
    }

    private static void AssertContainsSkill(Monster monster, string name)
    {
        Assert.IsTrue(monster.Skills.Any(skill => skill.Name == name), $"Expected skill '{name}' to be assigned.");
    }

    private static void AssertDoesNotContainSkill(Monster monster, string name)
    {
        Assert.IsFalse(monster.Skills.Any(skill => skill.Name == name), $"Skill '{name}' should not be assigned.");
    }

    // -------------------------------------------------------
    // Constructor and argument validation
    // -------------------------------------------------------

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterSkillAssignmentService(null!, NullLogger<MonsterSkillAssignmentService>.Instance));
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterSkillAssignmentService(_randomMock.Object, null!));
    }

    [TestMethod]
    public void AssignSkills_NullMonster_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.AssignSkills(null!, []));
    }

    [TestMethod]
    public void AssignSkills_NullSkillPool_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.AssignSkills(CreateMonster(), null!));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void AssignSkills_InvalidMonsterLevel_ThrowsArgumentOutOfRangeException(int level)
    {
        var monster = CreateMonster(level: level);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_InvalidThreatLevel_ThrowsArgumentOutOfRangeException()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = (ThreatLevel)int.MaxValue;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_InvalidDamageType_ThrowsArgumentOutOfRangeException()
    {
        var monster = CreateMonster();
        monster.DamageType = (DamageType)int.MaxValue;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_InvalidBehaviorType_ThrowsArgumentOutOfRangeException()
    {
        var monster = CreateMonster();
        monster.BehaviorType = (MonsterBehaviorType)int.MaxValue;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.AssignSkills(monster, []));
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void AssignSkills_RegularMonsterWithSpecializedThreat_ThrowsInvalidOperationException(ThreatLevel threat)
    {
        var monster = CreateMonster();
        monster.ThreatLevel = threat;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_BossMonsterWithNonBossThreat_ThrowsInvalidOperationException()
    {
        var monster = CreateMonster(ThreatLevel.Boss);
        monster.ThreatLevel = ThreatLevel.High;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_EliteMonsterWithNonEliteThreat_ThrowsInvalidOperationException()
    {
        var monster = CreateMonster(ThreatLevel.Elite);
        monster.ThreatLevel = ThreatLevel.High;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_RegularMonsterWithBossBehavior_ThrowsInvalidOperationException()
    {
        var monster = CreateMonster();
        monster.BehaviorType = MonsterBehaviorType.Boss;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, []));
    }

    [TestMethod]
    public void AssignSkills_BossWithRegularBehavior_ThrowsInvalidOperationException()
    {
        var monster = CreateMonster(ThreatLevel.Boss);
        monster.BehaviorType = MonsterBehaviorType.Offensive;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, []));
    }

    // -------------------------------------------------------
    // Threat-based regular skill budgets
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, 0)]
    [DataRow(ThreatLevel.Medium, 1)]
    [DataRow(ThreatLevel.High, 3)]
    [DataRow(ThreatLevel.Elite, 5)]
    [DataRow(ThreatLevel.Boss, 7)]
    public void AssignSkills_MinimumRandomRoll_AssignsMinimumRegularBudget(ThreatLevel threat, int expectedCount)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, CreateDamagePool());

        Assert.AreEqual(expectedCount, CountRegularSkills(monster));
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, 1)]
    [DataRow(ThreatLevel.Medium, 3)]
    [DataRow(ThreatLevel.High, 5)]
    [DataRow(ThreatLevel.Elite, 7)]
    [DataRow(ThreatLevel.Boss, 9)]
    public void AssignSkills_MaximumRandomRoll_AssignsMaximumRegularBudget(ThreatLevel threat, int expectedCount)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, CreateDamagePool());

        Assert.AreEqual(expectedCount, CountRegularSkills(monster));
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Medium, 1, 4)]
    [DataRow(ThreatLevel.High, 3, 6)]
    [DataRow(ThreatLevel.Elite, 5, 8)]
    [DataRow(ThreatLevel.Boss, 7, 10)]
    public void AssignSkills_RegularBudget_UsesInclusiveMaximum(ThreatLevel threat, int minimum, int exclusiveMaximum)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, CreateDamagePool());

        _randomMock.Verify(r => r.Next(minimum, exclusiveMaximum), Times.Once);
    }

    [TestMethod]
    public void AssignSkills_LowThreatZeroBudget_DoesNotAssignRegularSkills()
    {
        var monster = CreateMonster(ThreatLevel.Low);

        _service.AssignSkills(monster, CreateCompletePool());

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_MultipleRegularSlots_ReservesDamageSkill()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(ThreatLevel.High, MonsterBehaviorType.Guardian);

        _service.AssignSkills(monster, CreateCompletePool());

        Assert.IsTrue(monster.Skills.Any(skill => skill is DamageSkill and not (UltimateSkill or BossSkill)));
        Assert.AreEqual(5, CountRegularSkills(monster));
    }

    // -------------------------------------------------------
    // Level eligibility
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(9, true)]
    [DataRow(10, true)]
    [DataRow(11, false)]
    [DataRow(20, false)]
    public void AssignSkills_RequiredLevel_FiltersUnavailableSkills(int requiredLevel, bool expectedAssigned)
    {
        var monster = CreateMonster(level: 10);
        var skill = CreateDamageSkill(requiredLevel: requiredLevel);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(expectedAssigned ? 1 : 0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_HighLevelMonster_CanReceiveLowLevelSkill()
    {
        var monster = CreateMonster(level: 30);
        var skill = CreateDamageSkill(requiredLevel: 1);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(1, monster.Skills.Count);
        Assert.AreEqual(1, monster.Skills[0].RequiredLevel);
    }

    // -------------------------------------------------------
    // Minimum threat eligibility
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, true)]
    [DataRow(ThreatLevel.Medium, true)]
    [DataRow(ThreatLevel.High, true)]
    [DataRow(ThreatLevel.Elite, false)]
    [DataRow(ThreatLevel.Boss, false)]
    public void AssignSkills_MinimumThreatLevel_FiltersUnavailableSkills(ThreatLevel requiredThreat,
        bool expectedAssigned)
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MinimumThreatLevel = requiredThreat;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(expectedAssigned ? 1 : 0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_NoMinimumThreatLevel_AllowsSkill()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MinimumThreatLevel = null;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_InvalidMinimumThreatLevel_IgnoresSkill()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MinimumThreatLevel = (ThreatLevel)int.MaxValue;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    // -------------------------------------------------------
    // Skill ownership
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_GeneralMonsterSkill_CanBeAssigned()
    {
        var monster = CreateMonster();
        var skill = CreateDamageSkill();

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_MatchingMonsterId_CanBeAssigned()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MonsterId = monster.Id;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DifferentMonsterId_ExcludesSkill()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MonsterId = monster.Id + 1;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_ArchetypeSkill_ExcludesSkill()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.ArchetypeId = 1;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_MixedOwnership_AssignsOnlyGeneralAndMatchingSkills()
    {
        var monster = CreateMonster();

        var general = CreateDamageSkill("General");
        var matching = CreateDamageSkill("Matching");
        var unrelated = CreateDamageSkill("Unrelated");
        var player = CreateDamageSkill("Player Skill");

        matching.MonsterId = monster.Id;
        unrelated.MonsterId = monster.Id + 1;
        player.ArchetypeId = 1;

        _service.AssignSkills(monster, [general, matching, unrelated, player]);

        Assert.AreEqual(2, monster.Skills.Count);
        AssertContainsSkill(monster, "General");
        AssertContainsSkill(monster, "Matching");
        AssertDoesNotContainSkill(monster, "Unrelated");
        AssertDoesNotContainSkill(monster, "Player Skill");
    }

    // -------------------------------------------------------
    // Invalid skill definitions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("   ")]
    public void AssignSkills_InvalidSkillName_IgnoresDefinition(string name)
    {
        var monster = CreateMonster();
        var skill = CreateDamageSkill(name);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void AssignSkills_NonPositiveSkillPower_IgnoresDefinition(int power)
    {
        var monster = CreateMonster();
        var skill = CreateDamageSkill(power: power);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void AssignSkills_InvalidRequiredLevel_IgnoresDefinition(int requiredLevel)
    {
        var monster = CreateMonster();
        var skill = CreateDamageSkill(requiredLevel: requiredLevel);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_NegativeCooldown_IgnoresDefinition()
    {
        var monster = CreateMonster();
        var skill = CreateDamageSkill(cooldown: -1);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_NegativeCost_IgnoresDefinition()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.Cost = -1;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_InvalidSkillCategory_IgnoresDefinition()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.SkillCategory = (SkillCategory)int.MaxValue;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_InvalidSkillDamageType_IgnoresDefinition()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.DamageType = (DamageType)int.MaxValue;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.AllEnemies)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void AssignSkills_DamageSkillWithUnsupportedTarget_IgnoresDefinition(TargetType targetType)
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.TargetType = targetType;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_OrdinaryDamageSkillWithWrongCategory_IgnoresDefinition()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.SkillCategory = SkillCategory.Support;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_SupportSkillWithWrongCategory_IgnoresDefinition()
    {
        var monster = CreateMonster();

        var skill = CreateSupportSkill("Buff", StatType.Attack);
        skill.SkillCategory = SkillCategory.Basic;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(0, 5)]
    [DataRow(-1, 5)]
    [DataRow(5, 5)]
    [DataRow(6, 5)]
    public void AssignSkills_InvalidSupportDuration_IgnoresDefinition(int duration, int cooldown)
    {
        var monster = CreateMonster();

        var skill = CreateSupportSkill("Invalid Buff", StatType.Attack, duration: duration, cooldown: cooldown);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_HealingSkillWithPositiveDuration_IgnoresDefinition()
    {
        var monster = CreateMonster();

        var skill = CreateSupportSkill("Invalid Heal", StatType.Health);
        skill.Duration = 2;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(TargetType.Self, SupportEffectType.Reduce)]
    [DataRow(TargetType.SingleEnemy, SupportEffectType.Boost)]
    [DataRow(TargetType.SingleAlly, SupportEffectType.Reduce)]
    [DataRow(TargetType.AllAllies, SupportEffectType.Reduce)]
    [DataRow(TargetType.AllEnemies, SupportEffectType.Reduce)]
    public void AssignSkills_InvalidSupportTargetAndEffectCombination_IgnoresDefinition(TargetType target,
        SupportEffectType effect)
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);

        var skill = CreateSupportSkill("Invalid Support", StatType.Attack, target);
        skill.SupportEffect = effect;

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_HealthReductionSkill_IgnoresDefinition()
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);
        var skill = CreateSupportSkill("Health Reduction", StatType.Health, TargetType.SingleEnemy);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_ValidAndInvalidDefinitionsMixed_OnlyAssignsValidSkills()
    {
        var monster = CreateMonster();

        var valid = CreateDamageSkill("Valid");
        var locked = CreateDamageSkill("Locked", requiredLevel: 20);
        var invalid = CreateDamageSkill("Invalid", power: -1);

        _service.AssignSkills(monster, [null!, valid, locked, invalid]);

        Assert.AreEqual(1, monster.Skills.Count);
        AssertContainsSkill(monster, "Valid");
    }

    // -------------------------------------------------------
    // Behavior compatibility
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_Berserker_OnlyReceivesRegularDamageSkills()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Berserker);

        _service.AssignSkills(monster, CreateCompletePool());

        Assert.AreEqual(5, monster.Skills.Count);
        Assert.IsTrue(monster.Skills.All(skill => skill is DamageSkill));
        Assert.IsFalse(monster.Skills.Any(skill => skill is SupportSkill));
    }

    [TestMethod]
    public void AssignSkills_BerserkerWithOnlySupportAvailable_ReceivesNoSkills()
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Berserker);

        _service.AssignSkills(monster, CreateCompletePool().OfType<SupportSkill>());

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [DataTestMethod]
    // Cautious self-support
    [DataRow(MonsterBehaviorType.Cautious, StatType.Attack, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Magic, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Defense, TargetType.Self, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Resistance, TargetType.Self, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Speed, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Health, TargetType.Self, true)]

// Cautious debuffs
    [DataRow(MonsterBehaviorType.Cautious, StatType.Attack, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Magic, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Defense, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Resistance, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Speed, TargetType.SingleEnemy, true)]

// Cautious ally support
    [DataRow(MonsterBehaviorType.Cautious, StatType.Attack, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Magic, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Defense, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Resistance, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Speed, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Health, TargetType.SingleAlly, true)]

// Cunning self-support (Martial monster)
    [DataRow(MonsterBehaviorType.Cunning, StatType.Attack, TargetType.Self, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Magic, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Defense, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Resistance, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Speed, TargetType.Self, false)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Health, TargetType.Self, true)]

// Cunning debuffs (Martial monster)
    [DataRow(MonsterBehaviorType.Cunning, StatType.Attack, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Magic, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Defense, TargetType.SingleEnemy, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Resistance, TargetType.SingleEnemy, false)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Speed, TargetType.SingleEnemy, true)]

// Cunning ally support
    [DataRow(MonsterBehaviorType.Cunning, StatType.Attack, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Magic, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Defense, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Resistance, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Speed, TargetType.SingleAlly, true)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Health, TargetType.SingleAlly, true)]
    public void AssignSkills_BehaviorSpecificSupportSkill_RespectsCompatibility(MonsterBehaviorType behavior,
        StatType stat, TargetType target, bool expectedAssigned)
    {
        var monster = CreateMonster(behavior: behavior);
        var skill = CreateSupportSkill("Test Support", stat, target);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(expectedAssigned ? 1 : 0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Assassin)]
    [DataRow(MonsterBehaviorType.Offensive)]
    [DataRow(MonsterBehaviorType.Commander)]
    [DataRow(MonsterBehaviorType.Cunning)]
    public void AssignSkills_MagicalBehavior_ReceivesCompatibleOffensiveAndMitigationSkills(
        MonsterBehaviorType behavior)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: behavior, damageType: DamageType.Magical);

        var attack = CreateSupportSkill("Attack", StatType.Attack);
        var magic = CreateSupportSkill("Magic", StatType.Magic);
        var defense = CreateSupportSkill("Defense Reduction", StatType.Defense, TargetType.SingleEnemy);
        var resistance = CreateSupportSkill("Resistance Reduction", StatType.Resistance, TargetType.SingleEnemy);

        _service.AssignSkills(monster, [attack, magic, defense, resistance]);

        Assert.AreEqual(2, monster.Skills.Count);
        AssertContainsSkill(monster, "Magic");
        AssertContainsSkill(monster, "Resistance Reduction");
        AssertDoesNotContainSkill(monster, "Attack");
        AssertDoesNotContainSkill(monster, "Defense Reduction");
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Assassin)]
    [DataRow(MonsterBehaviorType.Offensive)]
    [DataRow(MonsterBehaviorType.Commander)]
    [DataRow(MonsterBehaviorType.Cunning)]
    public void AssignSkills_HybridBehavior_AllowsBothOffensiveAndMitigationStats(MonsterBehaviorType behavior)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: behavior, damageType: DamageType.Hybrid);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Attack", StatType.Attack),
            CreateSupportSkill("Magic", StatType.Magic),
            CreateSupportSkill("Defense", StatType.Defense, TargetType.SingleEnemy),
            CreateSupportSkill("Resistance", StatType.Resistance, TargetType.SingleEnemy)
        ]);

        Assert.AreEqual(4, monster.Skills.Count);
    }

    // -------------------------------------------------------
    // Weighted damage selection
    // -------------------------------------------------------

    [DataTestMethod]
    // Martial weights: 8, 1, 2
    [DataRow(DamageType.Martial, 0, DamageType.Martial)]
    [DataRow(DamageType.Martial, 7, DamageType.Martial)]
    [DataRow(DamageType.Martial, 8, DamageType.Magical)]
    [DataRow(DamageType.Martial, 9, DamageType.Hybrid)]
    [DataRow(DamageType.Martial, 10, DamageType.Hybrid)]

    // Magical weights: 1, 8, 2
    [DataRow(DamageType.Magical, 0, DamageType.Martial)]
    [DataRow(DamageType.Magical, 1, DamageType.Magical)]
    [DataRow(DamageType.Magical, 8, DamageType.Magical)]
    [DataRow(DamageType.Magical, 9, DamageType.Hybrid)]
    [DataRow(DamageType.Magical, 10, DamageType.Hybrid)]

    // Hybrid weights: 3, 3, 6
    [DataRow(DamageType.Hybrid, 0, DamageType.Martial)]
    [DataRow(DamageType.Hybrid, 2, DamageType.Martial)]
    [DataRow(DamageType.Hybrid, 3, DamageType.Magical)]
    [DataRow(DamageType.Hybrid, 5, DamageType.Magical)]
    [DataRow(DamageType.Hybrid, 6, DamageType.Hybrid)]
    [DataRow(DamageType.Hybrid, 11, DamageType.Hybrid)]
    public void AssignSkills_DamageTypeWeights_SelectExpectedSkillAtRollBoundary(DamageType monsterDamageType, int roll,
        DamageType expectedDamageType)
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Berserker, monsterDamageType);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        var totalWeight = monsterDamageType == DamageType.Hybrid ? 12 : 11;

        _randomMock.Setup(r => r.Next(totalWeight)).Returns(roll);

        _service.AssignSkills(monster,
        [
            CreateDamageSkill("Martial", damageType: DamageType.Martial),
            CreateDamageSkill("Magical", damageType: DamageType.Magical),
            CreateDamageSkill("Hybrid", damageType: DamageType.Hybrid)
        ]);

        Assert.AreEqual(1, monster.Skills.Count);

        var selectedSkill = (DamageSkill)monster.Skills.Single();

        Assert.AreEqual(expectedDamageType, selectedSkill.DamageType);
    }

    [DataTestMethod]
    [DataRow(0, "General")]
    [DataRow(7, "General")]
    [DataRow(8, "Dedicated")]
    [DataRow(31, "Dedicated")]
    public void AssignSkills_MonsterSpecificSkill_ReceivesTripleSelectionWeight(int roll, string expectedSkill)
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Berserker);

        var general = CreateDamageSkill("General");
        var dedicated = CreateDamageSkill("Dedicated");

        dedicated.MonsterId = monster.Id;

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        // General = 8, dedicated = 24.
        _randomMock.Setup(r => r.Next(32)).Returns(roll);

        _service.AssignSkills(monster, [general, dedicated]);

        Assert.AreEqual(expectedSkill, monster.Skills.Single().Name);
    }

    // -------------------------------------------------------
    // Category weighting
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(0, "Damage")]
    [DataRow(4, "Damage")]
    [DataRow(5, "Debuff")]
    [DataRow(14, "Debuff")]
    public void AssignSkills_DisruptorCategoryWeights_SelectExpectedCategory(int roll, string expectedSkill)
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Disruptor);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        // Damage category = 5, debuff category = 10.
        _randomMock.Setup(r => r.Next(15)).Returns(roll);

        _service.AssignSkills(monster,
        [
            CreateDamageSkill("Damage"),
            CreateSupportSkill("Debuff", StatType.Attack, TargetType.SingleEnemy)
        ]);

        Assert.AreEqual(expectedSkill, monster.Skills.Single().Name);
    }

    [TestMethod]
    public void AssignSkills_UnavailableCategories_AreExcludedFromWeightedRoll()
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Guardian);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        var healingSkill = CreateSupportSkill("Ally Heal", StatType.Health, TargetType.SingleAlly);

        _service.AssignSkills(monster, [healingSkill]);

        Assert.AreEqual(1, monster.Skills.Count);

        // Only Guardian's ally-healing category weight remains.
        _randomMock.Verify(r => r.Next(8), Times.Once);
    }

    [DataTestMethod]
    [DataRow(0, "Group Buff")]
    [DataRow(9, "Group Buff")]
    [DataRow(10, "Single Buff")]
    [DataRow(15, "Single Buff")]
    public void AssignSkills_CommanderAllyBuffWeights_PreferGroupSupport(int roll, string expectedSkill)
    {
        var monster = CreateMonster(ThreatLevel.High, MonsterBehaviorType.Commander);

        _randomMock.Setup(r => r.Next(16)).Returns(roll);

        var group = CreateSupportSkill("Group Buff", StatType.Attack, TargetType.AllAllies);
        var single = CreateSupportSkill("Single Buff", StatType.Attack, TargetType.SingleAlly);

        _service.AssignSkills(monster, [group, single]);

        Assert.AreEqual(expectedSkill, monster.Skills[0].Name);
    }

    // -------------------------------------------------------
    // Healing restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Medium, 1)]
    [DataRow(ThreatLevel.High, 1)]
    [DataRow(ThreatLevel.Elite, 2)]
    [DataRow(ThreatLevel.Boss, 2)]
    public void AssignSkills_MultipleHealingDefinitions_RespectsTotalHealingLimit(ThreatLevel threat, int expectedCount)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat, MonsterBehaviorType.Tactician);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Self Heal", StatType.Health),
            CreateSupportSkill("Ally Heal", StatType.Health, TargetType.SingleAlly),
            CreateSupportSkill("Group Heal", StatType.Health, TargetType.AllAllies)
        ]);

        var healingSkills = monster.Skills.OfType<SupportSkill>().Where(skill => skill.StatAffected == StatType.Health)
            .ToList();

        Assert.AreEqual(expectedCount, healingSkills.Count);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void AssignSkills_MultipleSelfHealingDefinitions_AssignsAtMostOne(ThreatLevel threat)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat, MonsterBehaviorType.Tactician);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Self Heal One", StatType.Health, power: 10),
            CreateSupportSkill("Self Heal Two", StatType.Health, power: 20),
            CreateSupportSkill("Self Heal Three", StatType.Health, power: 30)
        ]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void AssignSkills_MultipleAllyHealingDefinitionsOfSameTargetType_AssignsAtMostOne(TargetType targetType)
    {
        var monster = CreateMonster(ThreatLevel.Elite, MonsterBehaviorType.Guardian);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Heal One", StatType.Health, targetType, power: 10),
            CreateSupportSkill("Heal Two", StatType.Health, targetType, power: 20),
            CreateSupportSkill("Heal Three", StatType.Health, targetType, power: 30)
        ]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    // -------------------------------------------------------
    // Group support restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, false)]
    [DataRow(ThreatLevel.Medium, false)]
    [DataRow(ThreatLevel.High, true)]
    [DataRow(ThreatLevel.Elite, true)]
    [DataRow(ThreatLevel.Boss, true)]
    public void AssignSkills_GroupBuff_RequiresHighThreatOrAbove(ThreatLevel threat, bool expectedAssigned)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat, MonsterBehaviorType.Commander);
        var skill = CreateSupportSkill("Group Defense", StatType.Defense, TargetType.AllAllies);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(expectedAssigned ? 1 : 0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, false)]
    [DataRow(ThreatLevel.Medium, false)]
    [DataRow(ThreatLevel.High, true)]
    [DataRow(ThreatLevel.Elite, true)]
    [DataRow(ThreatLevel.Boss, true)]
    public void AssignSkills_GroupHealing_RequiresHighThreatOrAbove(ThreatLevel threat, bool expectedAssigned)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat, MonsterBehaviorType.Guardian);
        var skill = CreateSupportSkill("Group Heal", StatType.Health, TargetType.AllAllies);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(expectedAssigned ? 1 : 0, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.High, 1)]
    [DataRow(ThreatLevel.Elite, 2)]
    [DataRow(ThreatLevel.Boss, 2)]
    public void AssignSkills_MultipleGroupBuffs_RespectsThreatBasedLimit(ThreatLevel threat, int expectedCount)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat, MonsterBehaviorType.Commander);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Group Attack", StatType.Attack, TargetType.AllAllies),
            CreateSupportSkill("Group Magic", StatType.Magic, TargetType.AllAllies),
            CreateSupportSkill("Group Defense", StatType.Defense, TargetType.AllAllies),
            CreateSupportSkill("Group Speed", StatType.Speed, TargetType.AllAllies)
        ]);

        Assert.AreEqual(expectedCount, monster.Skills.Count);
    }

    // -------------------------------------------------------
    // Modifier redundancy restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void AssignSkills_SameStatAndTargetType_AssignsOnlyOneModifier(TargetType targetType)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Modifier One", StatType.Attack, targetType, power: 10),
            CreateSupportSkill("Modifier Two", StatType.Attack, targetType, power: 20),
            CreateSupportSkill("Modifier Three", StatType.Attack, targetType, power: 30)
        ]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_SameStatWithDifferentTargetTypes_CanAssignMultipleModifiers()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Self Attack", StatType.Attack),
            CreateSupportSkill("Ally Attack", StatType.Attack, TargetType.SingleAlly),
            CreateSupportSkill("Group Attack", StatType.Attack, TargetType.AllAllies),
            CreateSupportSkill("Reduce Attack", StatType.Attack, TargetType.SingleEnemy)
        ]);

        Assert.AreEqual(4, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DifferentStatModifiers_CanAssignMultipleSkills()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Attack", StatType.Attack),
            CreateSupportSkill("Magic", StatType.Magic),
            CreateSupportSkill("Defense", StatType.Defense),
            CreateSupportSkill("Resistance", StatType.Resistance),
            CreateSupportSkill("Speed", StatType.Speed)
        ]);

        Assert.AreEqual(5, monster.Skills.Count);
    }

    // -------------------------------------------------------
    // Burst damage restrictions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Medium, 1)]
    [DataRow(ThreatLevel.High, 1)]
    [DataRow(ThreatLevel.Elite, 2)]
    [DataRow(ThreatLevel.Boss, 2)]
    public void AssignSkills_MultipleBurstDamageSkills_RespectsThreatBasedLimit(ThreatLevel threat, int expectedCount)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(threat);

        _service.AssignSkills(monster,
        [
            CreateDamageSkill("Burst One", power: 175),
            CreateDamageSkill("Burst Two", power: 180),
            CreateDamageSkill("Burst Three", power: 190),
            CreateDamageSkill("Burst Four", power: 200)
        ]);

        Assert.AreEqual(expectedCount, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DamagePowerBelowBurstThreshold_DoesNotConsumeBurstSlot()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Berserker);

        _service.AssignSkills(monster,
        [
            CreateDamageSkill("Attack One", power: 174),
            CreateDamageSkill("Attack Two", power: 174),
            CreateDamageSkill("Attack Three", power: 174),
            CreateDamageSkill("Attack Four", power: 174),
            CreateDamageSkill("Attack Five", power: 174)
        ]);

        Assert.AreEqual(5, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_BurstLimitReached_ContinuesAssigningOrdinaryDamageSkills()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Berserker);

        var pool = CreateDamagePool();

        pool.Add(CreateDamageSkill("Burst One", power: 180));
        pool.Add(CreateDamageSkill("Burst Two", power: 200));

        _service.AssignSkills(monster, pool);

        Assert.AreEqual(5, monster.Skills.Count);
        Assert.AreEqual(1, monster.Skills.Count(skill => skill.Power >= 175));
    }

    // -------------------------------------------------------
    // Ultimate assignment
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    public void AssignSkills_RegularMonster_CannotReceiveUltimate(ThreatLevel threat)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, [CreateUltimateSkill()]);

        Assert.AreEqual(0, monster.Skills.Count);

        _randomMock.Verify(r => r.Next(100), Times.Never);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void AssignSkills_SpecializedMonster_CanReceiveUltimate(ThreatLevel threat)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, [CreateUltimateSkill()]);

        Assert.AreEqual(1, monster.Skills.OfType<UltimateSkill>().Count());
    }

    [DataTestMethod]
    [DataRow(0, true)]
    [DataRow(50, true)]
    [DataRow(74, true)]
    [DataRow(75, false)]
    [DataRow(99, false)]
    public void AssignSkills_UltimateAssignmentChance_UsesSeventyFivePercentBoundary(int roll, bool expectedAssigned)
    {
        var monster = CreateMonster(ThreatLevel.Elite);

        _randomMock.Setup(r => r.Next(100)).Returns(roll);

        _service.AssignSkills(monster, [CreateUltimateSkill()]);

        Assert.AreEqual(expectedAssigned ? 1 : 0, monster.Skills.OfType<UltimateSkill>().Count());

        _randomMock.Verify(r => r.Next(100), Times.Once);
    }

    [TestMethod]
    public void AssignSkills_MultipleAvailableUltimates_AssignsAtMostOne()
    {
        var monster = CreateMonster(ThreatLevel.Elite);

        _service.AssignSkills(monster,
        [
            CreateUltimateSkill("Ultimate One"),
            CreateUltimateSkill("Ultimate Two"),
            CreateUltimateSkill("Ultimate Three")
        ]);

        Assert.AreEqual(1, monster.Skills.OfType<UltimateSkill>().Count());
    }

    [TestMethod]
    public void AssignSkills_NoEligibleUltimate_DoesNotRollAssignmentChance()
    {
        var monster = CreateMonster(ThreatLevel.Elite);

        var ultimate = CreateUltimateSkill();
        ultimate.RequiredLevel = monster.Level + 1;

        _service.AssignSkills(monster, [ultimate]);

        Assert.AreEqual(0, monster.Skills.Count);

        _randomMock.Verify(r => r.Next(100), Times.Never);
    }

    [TestMethod]
    public void AssignSkills_UltimateDoesNotConsumeRegularSkillBudget()
    {
        var monster = CreateMonster(ThreatLevel.Elite);

        var pool = CreateDamagePool();
        pool.Add(CreateUltimateSkill());

        _service.AssignSkills(monster, pool);

        Assert.AreEqual(5, CountRegularSkills(monster));
        Assert.AreEqual(1, monster.Skills.OfType<UltimateSkill>().Count());
        Assert.AreEqual(6, monster.Skills.Count);
    }

    // -------------------------------------------------------
    // Boss signature skill assignment
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    public void AssignSkills_NonBossMonster_CannotReceiveSignatureSkill(ThreatLevel threat)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, [CreateBossSkill()]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_BossMinimumRandomRoll_AssignsOneSignatureSkill()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss, CreateCompletePool());

        Assert.AreEqual(1, boss.Skills.OfType<BossSkill>().Count());
    }

    [TestMethod]
    public void AssignSkills_BossMaximumRandomRoll_AssignsThreeSignatureSkills()
    {
        UseMaximumRandomValues();

        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss, CreateCompletePool());

        Assert.AreEqual(3, boss.Skills.OfType<BossSkill>().Count());
    }

    [TestMethod]
    public void AssignSkills_BossDedicatedSignatureAvailable_PrefersDedicatedSkill()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        var general = CreateBossSkill("General Signature");
        var dedicated = CreateBossSkill("Dedicated Signature", monsterId: boss.Id);

        _service.AssignSkills(boss, [general, dedicated]);

        Assert.AreEqual(1, boss.Skills.OfType<BossSkill>().Count());
        AssertContainsSkill(boss, "Dedicated Signature");
    }

    [TestMethod]
    public void AssignSkills_BossDedicatedSignaturePoolExhausted_UsesGeneralSignatures()
    {
        UseMaximumRandomValues();

        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss,
        [
            CreateBossSkill("General One"),
            CreateBossSkill("General Two"),
            CreateBossSkill("Dedicated", monsterId: boss.Id)
        ]);

        Assert.AreEqual(3, boss.Skills.Count);
        Assert.AreEqual("Dedicated", boss.Skills[0].Name);
        AssertContainsSkill(boss, "General One");
        AssertContainsSkill(boss, "General Two");
    }

    [TestMethod]
    public void AssignSkills_SignatureBelongsToAnotherBoss_ExcludesSkill()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        var signature = CreateBossSkill("Unrelated Signature", monsterId: boss.Id + 1);

        _service.AssignSkills(boss, [signature]);

        Assert.AreEqual(0, boss.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_BossSignatureLockedByLevel_ExcludesSkill()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        var signature = CreateBossSkill();
        signature.RequiredLevel = boss.Level + 1;

        _service.AssignSkills(boss, [signature]);

        Assert.AreEqual(0, boss.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_BossSpecializedSkills_DoNotConsumeRegularBudget()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss, CreateCompletePool());

        Assert.AreEqual(7, CountRegularSkills(boss));
        Assert.AreEqual(1, boss.Skills.OfType<UltimateSkill>().Count());
        Assert.AreEqual(1, boss.Skills.OfType<BossSkill>().Count());
        Assert.AreEqual(9, boss.Skills.Count);
    }

    // -------------------------------------------------------
    // Duplicate prevention
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_SameDefinitionRepeated_AssignsOnlyOneCopy()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();

        _service.AssignSkills(monster, [skill, skill, skill]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DifferentDefinitionsWithSamePositiveId_AssignsOnlyOne()
    {
        var monster = CreateMonster();

        var first = CreateDamageSkill("First");
        var second = CreateDamageSkill("Second");

        first.Id = 25;
        second.Id = 25;

        _service.AssignSkills(monster, [first, second]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DifferentDefinitionsWithSameName_AssignsOnlyOne()
    {
        var monster = CreateMonster();

        var first = CreateDamageSkill("Heavy Strike");
        var second = CreateDamageSkill("Heavy Strike", power: 160);

        _service.AssignSkills(monster, [first, second]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_NamesDifferOnlyByCase_TreatsSkillsAsDuplicates()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster,
        [
            CreateDamageSkill("Heavy Strike"),
            CreateDamageSkill("HEAVY STRIKE"),
            CreateDamageSkill("heavy strike")
        ]);

        Assert.AreEqual(1, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DifferentDefinitionsWithZeroIds_AreNotTreatedAsDuplicates()
    {
        var monster = CreateMonster();

        var first = CreateDamageSkill("First");
        var second = CreateDamageSkill("Second");

        Assert.AreEqual(0, first.Id);
        Assert.AreEqual(0, second.Id);

        _service.AssignSkills(monster, [first, second]);

        Assert.AreEqual(2, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_RegularSkillDuplicatesSignatureName_ExcludesRegularSkill()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss,
        [
            CreateBossSkill("Cataclysm"),
            CreateDamageSkill("CATACLYSM")
        ]);

        Assert.AreEqual(1, boss.Skills.Count);
        Assert.IsInstanceOfType<BossSkill>(boss.Skills.Single());
    }

    // -------------------------------------------------------
    // Insufficient skill pools
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_EmptyPool_ReturnsEmptyLoadout()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, []);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_InsufficientEligibleSkills_AssignsAvailableSkillsWithoutDuplicates()
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(ThreatLevel.Elite);

        _service.AssignSkills(monster,
        [
            CreateDamageSkill("One"),
            CreateDamageSkill("Two")
        ]);

        Assert.AreEqual(2, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_NoRegularDamageAvailable_CanStillAssignSupportSkills()
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Guardian);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Heal", StatType.Health, TargetType.SingleAlly),
            CreateSupportSkill("Defense", StatType.Defense),
            CreateSupportSkill("Resistance", StatType.Resistance)
        ]);

        Assert.AreEqual(3, monster.Skills.Count);
        Assert.IsTrue(monster.Skills.All(skill => skill is SupportSkill));
    }

    [TestMethod]
    public void AssignSkills_AllDefinitionsIneligible_DoesNotPerformWeightedSelection()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill(requiredLevel: monster.Level + 1);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(0, monster.Skills.Count);

        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    // -------------------------------------------------------
    // Skill cloning and initialization
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_SelectedDefinition_IsCloned()
    {
        var monster = CreateMonster();

        var definition = CreateDamageSkill();
        definition.Id = 25;

        _service.AssignSkills(monster, [definition]);

        var assigned = monster.Skills.Single();

        Assert.AreNotSame(definition, assigned);
        Assert.AreEqual(definition.GetType(), assigned.GetType());
        Assert.AreEqual(definition.Name, assigned.Name);
        Assert.AreEqual(definition.Power, assigned.Power);
        Assert.AreEqual(definition.Cooldown, assigned.Cooldown);
        Assert.AreEqual(definition.RequiredLevel, assigned.RequiredLevel);
        Assert.AreEqual(definition.TargetType, assigned.TargetType);
        Assert.AreEqual(0, assigned.Id);
    }

    [TestMethod]
    public void AssignSkills_ClonedSkill_PreservesMinimumThreatRequirement()
    {
        var monster = CreateMonster();

        var definition = CreateDamageSkill();
        definition.MinimumThreatLevel = ThreatLevel.Medium;

        _service.AssignSkills(monster, [definition]);

        Assert.AreEqual(ThreatLevel.Medium, monster.Skills.Single().MinimumThreatLevel);
    }

    [TestMethod]
    public void AssignSkills_ClonedSupportSkill_PreservesSupportProperties()
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);

        var definition = CreateSupportSkill("Debuff", StatType.Defense, TargetType.SingleEnemy, duration: 3);

        _service.AssignSkills(monster, [definition]);

        var assigned = (SupportSkill)monster.Skills.Single();

        Assert.AreNotSame(definition, assigned);
        Assert.AreEqual(definition.StatAffected, assigned.StatAffected);
        Assert.AreEqual(definition.SupportEffect, assigned.SupportEffect);
        Assert.AreEqual(definition.Duration, assigned.Duration);
        Assert.AreEqual(definition.Power, assigned.Power);
    }

    [TestMethod]
    public void AssignSkills_RegularDamageSkill_IsInitializedAndReady()
    {
        var monster = CreateMonster();

        var definition = CreateDamageSkill();
        definition.ElapsedTime = 0;

        _service.AssignSkills(monster, [definition]);

        var assigned = monster.Skills.Single();

        Assert.IsFalse(assigned.IsOnCooldown);
        Assert.AreEqual(assigned.Cooldown + 1, assigned.ElapsedTime);
        Assert.AreEqual(0, definition.ElapsedTime);
    }

    [TestMethod]
    public void AssignSkills_SupportSkill_IsInitializedAndReady()
    {
        var monster = CreateMonster();

        var definition = CreateSupportSkill("Attack Buff", StatType.Attack);

        _service.AssignSkills(monster, [definition]);

        var assigned = monster.Skills.Single();

        Assert.IsFalse(assigned.IsOnCooldown);
        Assert.AreEqual(assigned.Cooldown + 1, assigned.ElapsedTime);
    }

    [TestMethod]
    public void AssignSkills_Ultimate_UsesItsOwnInitializationBehavior()
    {
        var monster = CreateMonster(ThreatLevel.Elite);
        var definition = CreateUltimateSkill();

        var expected = definition.Clone();
        expected.InitializeSkill(monster.Level);

        _service.AssignSkills(monster, [definition]);

        var assigned = (UltimateSkill)monster.Skills.Single();

        Assert.AreNotSame(definition, assigned);
        Assert.AreEqual(expected.ElapsedTime, assigned.ElapsedTime);
        Assert.AreEqual(expected.IsReady, assigned.IsReady);
        Assert.AreEqual(expected.Power, assigned.Power);
    }

    [TestMethod]
    public void AssignSkills_BossSkill_UsesItsOwnInitializationBehavior()
    {
        var boss = CreateMonster(ThreatLevel.Boss);
        var definition = CreateBossSkill();

        var expected = definition.Clone();
        expected.InitializeSkill(boss.Level);

        _service.AssignSkills(boss, [definition]);

        var assigned = (BossSkill)boss.Skills.Single();

        Assert.AreNotSame(definition, assigned);
        Assert.AreEqual(expected.ElapsedTime, assigned.ElapsedTime);
        Assert.AreEqual(expected.IsReady, assigned.IsReady);
        Assert.AreEqual(expected.Power, assigned.Power);
        Assert.AreEqual(1, assigned.Phase);
    }

    [TestMethod]
    public void AssignSkills_DoesNotModifySkillDefinitions()
    {
        var monster = CreateMonster();

        var definition = CreateDamageSkill("Original", power: 150);
        definition.Id = 99;
        definition.ElapsedTime = 1;
        definition.MonsterId = monster.Id;

        _service.AssignSkills(monster, [definition]);

        Assert.AreEqual(99, definition.Id);
        Assert.AreEqual("Original", definition.Name);
        Assert.AreEqual(150, definition.Power);
        Assert.AreEqual(1, definition.ElapsedTime);
        Assert.AreEqual(monster.Id, definition.MonsterId);
    }

    [TestMethod]
    public void AssignSkills_TwoMonstersUsingSameDefinition_HaveIndependentCooldowns()
    {
        var firstMonster = CreateMonster();
        var secondMonster = CreateMonster();

        var definition = CreateDamageSkill();

        _service.AssignSkills(firstMonster, [definition]);
        _service.AssignSkills(secondMonster, [definition]);

        var firstSkill = firstMonster.Skills.Single();
        var secondSkill = secondMonster.Skills.Single();

        Assert.AreNotSame(firstSkill, secondSkill);

        firstSkill.Reset();

        Assert.IsTrue(firstSkill.IsOnCooldown);
        Assert.IsFalse(secondSkill.IsOnCooldown);
        Assert.AreEqual(0, definition.ElapsedTime);
    }

    [TestMethod]
    public void AssignSkills_TwoMonstersUsingSameDefinition_HaveIndependentPower()
    {
        var firstMonster = CreateMonster();
        var secondMonster = CreateMonster();

        var definition = CreateDamageSkill(power: 150);

        _service.AssignSkills(firstMonster, [definition]);
        _service.AssignSkills(secondMonster, [definition]);

        firstMonster.Skills.Single().Power = 999;

        Assert.AreEqual(150, secondMonster.Skills.Single().Power);
        Assert.AreEqual(150, definition.Power);
    }

    // -------------------------------------------------------
    // Loadout replacement
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_ExistingSkills_ReplacesPreviousLoadout()
    {
        var monster = CreateMonster();

        monster.Skills.Add(CreateDamageSkill("Old Skill"));

        _service.AssignSkills(monster, [CreateDamageSkill("New Skill")]);

        Assert.AreEqual(1, monster.Skills.Count);
        AssertContainsSkill(monster, "New Skill");
        AssertDoesNotContainSkill(monster, "Old Skill");
    }

    [TestMethod]
    public void AssignSkills_RepeatedAssignment_DoesNotAccumulateSkills()
    {
        var monster = CreateMonster();
        var pool = CreateDamagePool();

        _service.AssignSkills(monster, pool);
        _service.AssignSkills(monster, pool);
        _service.AssignSkills(monster, pool);

        Assert.AreEqual(3, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_Reassignment_CreatesNewSkillInstances()
    {
        var monster = CreateMonster();
        var pool = CreateDamagePool();

        _service.AssignSkills(monster, pool);

        var previousSkills = monster.Skills.ToList();

        _service.AssignSkills(monster, pool);

        foreach (var skill in monster.Skills)
        {
            Assert.IsFalse(previousSkills.Any(previous => ReferenceEquals(previous, skill)));
        }
    }

    [TestMethod]
    public void AssignSkills_EmptyPoolWithExistingSkills_ClearsLoadout()
    {
        var monster = CreateMonster();

        monster.Skills.Add(CreateDamageSkill());

        _service.AssignSkills(monster, []);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_DoesNotModifyMonsterCombatStatsOrBehavior()
    {
        var monster = CreateMonster();

        var level = monster.Level;
        var threat = monster.ThreatLevel;
        var behavior = monster.BehaviorType;
        var damageType = monster.DamageType;
        var attackPower = monster.AttackPower;
        var currentHealth = monster.CurrentHealth;
        var maxHealth = monster.MaxHealth;
        var strategy = monster.Strategy;

        _service.AssignSkills(monster, CreateCompletePool());

        Assert.AreEqual(level, monster.Level);
        Assert.AreEqual(threat, monster.ThreatLevel);
        Assert.AreEqual(behavior, monster.BehaviorType);
        Assert.AreEqual(damageType, monster.DamageType);
        Assert.AreEqual(attackPower, monster.AttackPower);
        Assert.AreEqual(currentHealth, monster.CurrentHealth);
        Assert.AreEqual(maxHealth, monster.MaxHealth);
        Assert.AreSame(strategy, monster.Strategy);
    }

    // -------------------------------------------------------
    // Complete loadout regression
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void AssignSkills_CompletePool_ProducesUniqueAndEligibleLoadout(ThreatLevel threat)
    {
        var monster = CreateMonster(threat);

        var pool = CreateCompletePool();

        pool.Add(CreateDamageSkill("Locked", requiredLevel: monster.Level + 1));

        var unrelated = CreateDamageSkill("Unrelated");
        unrelated.MonsterId = monster.Id + 1;
        pool.Add(unrelated);

        _service.AssignSkills(monster, pool);

        Assert.AreEqual(
            monster.Skills.Count,
            monster.Skills.Select(skill => skill.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        Assert.IsTrue(monster.Skills.All(skill => skill.RequiredLevel <= monster.Level));
        Assert.IsTrue(monster.Skills.All(skill =>
            !skill.MinimumThreatLevel.HasValue || (int)skill.MinimumThreatLevel.Value <= (int)monster.ThreatLevel));

        AssertDoesNotContainSkill(monster, "Locked");
        AssertDoesNotContainSkill(monster, "Unrelated");

        if (threat != ThreatLevel.Boss)
            Assert.IsFalse(monster.Skills.Any(skill => skill is BossSkill));

        if (threat is not (ThreatLevel.Elite or ThreatLevel.Boss))
            Assert.IsFalse(monster.Skills.Any(skill => skill is UltimateSkill));
    }

    [DataTestMethod]
    [DataRow(SkillCategory.Basic)]
    [DataRow(SkillCategory.Support)]
    public void AssignSkills_SpecializedSkillsWithIncorrectCategory_AreExcluded(SkillCategory category)
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        var ultimate = CreateUltimateSkill();
        ultimate.SkillCategory = category;

        var signature = CreateBossSkill();
        signature.SkillCategory = category;

        _service.AssignSkills(monster, [ultimate, signature]);

        Assert.AreEqual(0, monster.Skills.Count);
    }

    private sealed class ThrowingCloneSkill : MartialSkill
    {
        public override MartialSkill Clone()
        {
            throw new InvalidOperationException("Simulated skill cloning failure.");
        }
    }

    [TestMethod]
    public void AssignSkills_CloningThrows_PreservesPreviousLoadout()
    {
        var monster = CreateMonster();

        var previousSkill = CreateDamageSkill("Existing Skill");

        monster.Skills.Add(previousSkill);

        var invalidSkill = new ThrowingCloneSkill
        {
            Name = "Throwing Skill",
            RequiredLevel = 1,
            Power = 140,
            Cooldown = 3,
            SkillCategory = SkillCategory.Basic,
            TargetType = TargetType.SingleEnemy,
            DamageType = DamageType.Martial
        };

        var previousLoadout = monster.Skills;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, [invalidSkill]));

        Assert.AreSame(previousLoadout, monster.Skills);
        Assert.AreEqual(1, monster.Skills.Count);
        Assert.AreSame(previousSkill, monster.Skills.Single());
    }

    [DataTestMethod]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Attack)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Magic)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Defense)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Resistance)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Speed)]
    [DataRow(MonsterBehaviorType.Cautious, StatType.Health)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Attack)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Magic)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Defense)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Resistance)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Speed)]
    [DataRow(MonsterBehaviorType.Cunning, StatType.Health)]
    public void AssignSkills_CautiousAndCunningGroupSupport_AssignsCompatibleSkill(MonsterBehaviorType behavior,
        StatType stat)
    {
        var monster = CreateMonster(ThreatLevel.High, behavior);
        var skill = CreateSupportSkill("Group Support", stat, TargetType.AllAllies);

        _service.AssignSkills(monster, [skill]);

        Assert.AreEqual(1, monster.Skills.Count);
        AssertContainsSkill(monster, "Group Support");
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void AssignSkills_Cunning_ReceivesBothOffensiveDebuffTypesRegardlessOfNaturalDamage(DamageType damageType)
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Cunning, damageType: damageType);

        var attackDebuff = CreateSupportSkill("Reduce Attack", StatType.Attack, TargetType.SingleEnemy);
        var magicDebuff = CreateSupportSkill("Reduce Magic", StatType.Magic, TargetType.SingleEnemy);

        _service.AssignSkills(monster, [attackDebuff, magicDebuff]);

        Assert.AreEqual(2, monster.Skills.Count);
        AssertContainsSkill(monster, "Reduce Attack");
        AssertContainsSkill(monster, "Reduce Magic");
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void AssignSkills_Cautious_AllowsAllDebuffsRegardlessOfNaturalDamage(DamageType damageType)
    {
        UseMaximumRandomValues();

        var monster = CreateMonster(behavior: MonsterBehaviorType.Cautious, damageType: damageType);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Reduce Attack", StatType.Attack, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Magic", StatType.Magic, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Defense", StatType.Defense, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Resistance", StatType.Resistance, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Speed", StatType.Speed, TargetType.SingleEnemy)
        ]);

        Assert.AreEqual(5, monster.Skills.Count);
    }

    [DataTestMethod]
    [DataRow(0, "Reduce Attack")]
    [DataRow(7, "Reduce Attack")]
    [DataRow(8, "Reduce Magic")]
    [DataRow(15, "Reduce Magic")]
    [DataRow(16, "Reduce Defense")]
    [DataRow(18, "Reduce Defense")]
    [DataRow(19, "Reduce Resistance")]
    [DataRow(21, "Reduce Resistance")]
    [DataRow(22, "Reduce Speed")]
    [DataRow(27, "Reduce Speed")]
    public void AssignSkills_CautiousDebuffWeights_SelectExpectedSkillAtRollBoundary(int roll, string expectedSkill)
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Cautious);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        // Attack: 8, Magic: 8, Defense: 3, Resistance: 3, Speed: 6.
        _randomMock.Setup(r => r.Next(28)).Returns(roll);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Reduce Attack", StatType.Attack, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Magic", StatType.Magic, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Defense", StatType.Defense, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Resistance", StatType.Resistance, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Speed", StatType.Speed, TargetType.SingleEnemy)
        ]);

        Assert.AreEqual(expectedSkill, monster.Skills.Single().Name);
    }

    [DataTestMethod]
    [DataRow(0, "Reduce Attack")]
    [DataRow(7, "Reduce Attack")]
    [DataRow(8, "Reduce Magic")]
    [DataRow(15, "Reduce Magic")]
    [DataRow(16, "Reduce Defense")]
    [DataRow(22, "Reduce Defense")]
    [DataRow(23, "Reduce Resistance")]
    [DataRow(29, "Reduce Resistance")]
    [DataRow(30, "Reduce Speed")]
    [DataRow(33, "Reduce Speed")]
    public void AssignSkills_CunningDebuffWeights_SelectExpectedSkillAtRollBoundary(int roll, string expectedSkill)
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Cunning, DamageType.Hybrid);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        // Attack: 8, Magic: 8, Defense: 7, Resistance: 7, Speed: 4.
        _randomMock.Setup(r => r.Next(34)).Returns(roll);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Reduce Attack", StatType.Attack, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Magic", StatType.Magic, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Defense", StatType.Defense, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Resistance", StatType.Resistance, TargetType.SingleEnemy),
            CreateSupportSkill("Reduce Speed", StatType.Speed, TargetType.SingleEnemy)
        ]);

        Assert.AreEqual(expectedSkill, monster.Skills.Single().Name);
    }

    [DataTestMethod]
// Cautious: Attack 3, Magic 3, Defense 8, Resistance 8, Speed 4.
    [DataRow(MonsterBehaviorType.Cautious, 26, 0, "Attack")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 2, "Attack")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 3, "Magic")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 5, "Magic")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 6, "Defense")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 13, "Defense")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 14, "Resistance")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 21, "Resistance")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 22, "Speed")]
    [DataRow(MonsterBehaviorType.Cautious, 26, 25, "Speed")]

// Cunning: Attack 7, Magic 7, Defense 3, Resistance 3, Speed 5.
    [DataRow(MonsterBehaviorType.Cunning, 25, 0, "Attack")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 6, "Attack")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 7, "Magic")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 13, "Magic")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 14, "Defense")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 16, "Defense")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 17, "Resistance")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 19, "Resistance")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 20, "Speed")]
    [DataRow(MonsterBehaviorType.Cunning, 25, 24, "Speed")]
    public void AssignSkills_AllyBuffWeights_SelectExpectedSkillAtRollBoundary(MonsterBehaviorType behavior,
        int totalWeight, int roll, string expectedSkill)
    {
        var monster = CreateMonster(ThreatLevel.Low, behavior);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);
        _randomMock.Setup(r => r.Next(totalWeight)).Returns(roll);

        _service.AssignSkills(monster,
        [
            CreateSupportSkill("Attack", StatType.Attack, TargetType.SingleAlly),
            CreateSupportSkill("Magic", StatType.Magic, TargetType.SingleAlly),
            CreateSupportSkill("Defense", StatType.Defense, TargetType.SingleAlly),
            CreateSupportSkill("Resistance", StatType.Resistance, TargetType.SingleAlly),
            CreateSupportSkill("Speed", StatType.Speed, TargetType.SingleAlly)
        ]);

        Assert.AreEqual(expectedSkill, monster.Skills.Single().Name);
    }

    // -------------------------------------------------------
    // Additional boundary and exception-safety regressions
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(128)]
    [DataRow(129)]
    public void AssignSkills_WeightedPoolAtAllocationBoundary_SelectsLastCandidate(int count)
    {
        var monster = CreateMonster(ThreatLevel.Low, MonsterBehaviorType.Berserker);
        UseMaximumRandomValues();
        var pool = CreateDamagePool(count);

        _service.AssignSkills(monster, pool);

        Assert.AreEqual(pool.Last().Name, monster.Skills.Single().Name);
        _randomMock.Verify(r => r.Next(count * 8), Times.Once);
    }

    [TestMethod]
    public void AssignSkills_EnumeratesDefinitionsOnlyOnce()
    {
        var monster = CreateMonster();
        var enumerations = 0;

        IEnumerable<Skill> Pool()
        {
            enumerations++;
            if (enumerations > 1) throw new InvalidOperationException("Pool enumerated more than once.");
            yield return CreateDamageSkill("First");
            yield return CreateDamageSkill("Second");
            yield return CreateDamageSkill("Third");
        }

        _service.AssignSkills(monster, Pool());

        Assert.AreEqual(1, enumerations);
        Assert.AreEqual(3, monster.Skills.Count);
    }

    [TestMethod]
    public void AssignSkills_PoolEnumerationFails_PreservesLoadoutAndDoesNotRoll()
    {
        var monster = CreateMonster();
        var previous = CreateDamageSkill("Existing");
        monster.Skills.Add(previous);
        var originalLoadout = monster.Skills;
        var error = new InvalidOperationException("Pool enumeration failed.");

        IEnumerable<Skill> Pool()
        {
            yield return CreateDamageSkill("New");
            throw error;
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, Pool())));

        Assert.AreSame(originalLoadout, monster.Skills);
        Assert.AreSame(previous, monster.Skills.Single());
        _randomMock.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
        _randomMock.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [DataTestMethod]
    [DataRow("TargetType")]
    [DataRow("StatAffected")]
    [DataRow("SupportEffect")]
    public void AssignSkills_InvalidSupportEnum_ExcludesDefinition(string property)
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Tactician);
        var skill = CreateSupportSkill("Invalid", StatType.Attack);

        switch (property)
        {
            case "TargetType": skill.TargetType = (TargetType)int.MaxValue; break;
            case "StatAffected": skill.StatAffected = (StatType)int.MaxValue; break;
            case "SupportEffect": skill.SupportEffect = (SupportEffectType)int.MaxValue; break;
            default: Assert.Fail("Unknown property."); break;
        }

        _service.AssignSkills(monster, [skill, CreateDamageSkill("Valid")]);

        Assert.AreEqual("Valid", monster.Skills.Single().Name);
    }

    [DataTestMethod]
    [DataRow(0, 1)]
    [DataRow(int.MaxValue, int.MaxValue)]
    public void AssignSkills_RegularCooldownBoundary_InitializesWithoutOverflow(int cooldown, int elapsed)
    {
        var monster = CreateMonster();
        var definition = CreateDamageSkill(cooldown: cooldown);

        _service.AssignSkills(monster, [definition]);

        var assigned = monster.Skills.Single();
        Assert.AreEqual(elapsed, assigned.ElapsedTime);
        Assert.IsFalse(assigned.IsOnCooldown);
        Assert.AreEqual(0, definition.ElapsedTime);
    }

    [TestMethod]
    public void AssignSkills_SignatureAndUltimateShareId_PrefersSignatureAndSkipsUltimateRoll()
    {
        var boss = CreateMonster(ThreatLevel.Boss);
        var signature = CreateBossSkill();
        signature.Id = 41;
        var ultimate = CreateUltimateSkill();
        ultimate.Id = signature.Id;

        _service.AssignSkills(boss, [ultimate, signature]);

        Assert.IsInstanceOfType(boss.Skills.Single(), typeof(BossSkill));
        _randomMock.Verify(r => r.Next(100), Times.Never);
    }

    private sealed class ThrowingInitializationSkill : MartialSkill
    {
        public override MartialSkill Clone()
        {
            var clone = new ThrowingInitializationSkill { DamageType = DamageType };
            CopyTo(clone);
            return clone;
        }

        public override void InitializeSkill(int level) => throw new InvalidOperationException("Simulated initialization failure.");
    }

    [TestMethod]
    public void AssignSkills_InitializationFailsAfterFirstClone_PreservesCompletePreviousLoadout()
    {
        var monster = CreateMonster();
        var old = CreateDamageSkill("Existing");
        monster.Skills.Add(old);
        var originalLoadout = monster.Skills;
        var valid = CreateDamageSkill("Valid");
        var invalid = new ThrowingInitializationSkill
        {
            Name = "Throwing", RequiredLevel = 1, Power = 140, Cooldown = 3,
            SkillCategory = SkillCategory.Basic, TargetType = TargetType.SingleEnemy, DamageType = DamageType.Martial
        };

        var error = Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, [valid, invalid]));

        Assert.AreEqual("Simulated initialization failure.", error.Message);
        Assert.AreSame(originalLoadout, monster.Skills);
        Assert.AreSame(old, monster.Skills.Single());
        Assert.AreEqual(0, valid.ElapsedTime);
        Assert.AreEqual(0, invalid.ElapsedTime);
    }
}