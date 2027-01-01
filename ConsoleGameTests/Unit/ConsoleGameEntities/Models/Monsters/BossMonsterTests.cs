using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class BossMonsterTests
{
    private static readonly MonsterScalingProfile ScalingProfile = new(BaseDamage: 40, MaxHealth: 100);

    private const decimal PhaseOneHealthMultiplier = 0.90M;
    private const decimal PhaseTwoHealthMultiplier = 0.70M;
    private const decimal PhaseThreeHealthMultiplier = 0.50M;

    private const decimal PhaseOneAttackMultiplier = 0.85M;
    private const decimal PhaseTwoAttackMultiplier = 0.75M;
    private const decimal PhaseThreeAttackMultiplier = 0.60M;

    private const decimal PhaseAggressionIncrease = 3M;
    private const int LethalDamage = 100000;

    ///
    /// TEST HELPERS
    ///

    private static IRandomProvider CreateRandomProvider(double randomRoll = 0.99)
    {
        var randomProviderMock = new Mock<IRandomProvider>();

        randomProviderMock.Setup(r => r.NextDouble()).Returns(randomRoll);
        randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => (int)(randomRoll * max));
        randomProviderMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => checked((int)(min + (long)(randomRoll * ((long)max - min)))));

        return randomProviderMock.Object;
    }

    private static BossMonster CreateBoss(double randomRoll = 0.99)
    {
        return new BossMonster(new MonsterSkillSelector(), CreateRandomProvider(randomRoll))
        {
            Name = "Boss",
            Level = 1,
            ThreatLevel = ThreatLevel.Boss,
            AttackPower = 100,
            DefensePower = 20,
            Resistance = 10,
            AggressionLevel = 5,
            MaxHealth = 300,
            CurrentHealth = 300,
            DodgeChance = 0,
            DamageType = DamageType.Martial,
            Skills = []
        };
    }

    private static BossMonster CreateScaledBoss(int level = 10, double randomRoll = 0.99, DamageType damageType = DamageType.Martial)
    {
        var boss = CreateBoss(randomRoll);
        boss.DamageType = damageType;

        boss.SetLevel(level, ScalingProfile);

        // Disable dodge so phase-transition tests remain deterministic.
        boss.DodgeChance = 0;

        return boss;
    }

    private static Monster CreateReferenceMonster(int level = 10, double randomRoll = 0.99,
        DamageType damageType = DamageType.Martial, MonsterScalingProfile? profile = null)
    {
        var monster = new Monster(CreateRandomProvider(randomRoll))
        {
            Name = "Reference Boss",
            Level = 1,
            ThreatLevel = ThreatLevel.Boss,
            DamageType = damageType
        };

        monster.SetLevel(level, profile ?? ScalingProfile);

        return monster;
    }

    private static BossMonster CreateBossWithElementalProperties(ElementType? attackElement = null,
        ElementType? vulnerability = null, ElementType? resilience = null, int elementalPower = 1)
    {
        var boss = CreateBoss();

        boss.AttackElement = attackElement;
        boss.Vulnerability = vulnerability;
        boss.Resilience = resilience;
        boss.ElementalPower = elementalPower;

        return boss;
    }

    private static BossMonster CreateScaledBossWithElementalProperties(ElementType? attackElement = null,
        ElementType? vulnerability = null, ElementType? resilience = null, int elementalPower = 1)
    {
        var boss = CreateScaledBoss();

        // Match production ordering: elemental properties are assigned after SetLevel.
        boss.AttackElement = attackElement;
        boss.Vulnerability = vulnerability;
        boss.Resilience = resilience;
        boss.ElementalPower = elementalPower;

        return boss;
    }

    private static decimal ExpectedLevelBonus(int level)
    {
        return level * 0.20M + Math.Max(0, level - 10) * 1.20M;
    }

    private static decimal ExpectedAttackLevelMultiplier(int level)
    {
        if (level < 10)
            return 1M;

        if (level <= 15)
            return 1.075M + (level - 10) * 0.015M;

        return 1.15M + (level - 15) * 0.006M;
    }

    private static int ExpectedIntegerStat(int value, decimal multiplier, int level)
    {
        return (int)Math.Round(Math.Max(1M, value * multiplier + ExpectedLevelBonus(level)), MidpointRounding.AwayFromZero);
    }

    private static decimal ExpectedAttackPower(decimal value, decimal multiplier, int level)
    {
        return Math.Max(1M, value * ExpectedAttackLevelMultiplier(level) * multiplier + ExpectedLevelBonus(level));
    }

    private static AttackDamage CreateLethalAttack()
    {
        return new AttackDamage(LethalDamage, DamageType.Martial, 0, null);
    }

    private static (
        int Level,
        int Phase,
        int MaxHealth,
        int CurrentHealth,
        decimal Attack,
        decimal Defense,
        decimal Resistance,
        decimal Aggression,
        decimal Dodge,
        int? ElementalPower) CaptureStats(BossMonster boss)
    {
        return (
            boss.Level,
            boss.CurrentPhase,
            boss.MaxHealth,
            boss.CurrentHealth,
            boss.AttackPower,
            boss.DefensePower,
            boss.Resistance,
            boss.AggressionLevel,
            boss.DodgeChance,
            boss.ElementalPower);
    }

    ///
    /// CONSTRUCTION AND STRATEGY
    ///

    [TestMethod]
    public void Constructor_InitializesBossStrategyAndPhase()
    {
        var boss = new BossMonster(new MonsterSkillSelector(), CreateRandomProvider());

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(MonsterBehaviorType.Boss, boss.BehaviorType);
        Assert.IsInstanceOfType(boss.Strategy, typeof(BossStrategy));
        Assert.IsFalse(boss.GoldLooted);
    }

    [TestMethod]
    public void Constructor_InitializesDefaultDodgeChance()
    {
        var boss = new BossMonster();

        Assert.AreEqual(0.01M, boss.DodgeChance, 0.000001M);
    }

    [TestMethod]
    public void SetStrategy_BossBehavior_InitializesBossStrategy()
    {
        var boss = new BossMonster();

        boss.SetStrategy(MonsterBehaviorType.Boss, new MonsterSkillSelector());

        Assert.AreEqual(MonsterBehaviorType.Boss, boss.BehaviorType);
        Assert.IsInstanceOfType(boss.Strategy, typeof(BossStrategy));
    }

    [TestMethod]
    public void SetStrategy_NonBossBehavior_ThrowsArgumentException()
    {
        var boss = CreateBoss();
        var originalStrategy = boss.Strategy;

        var invalidBehavior = Enum.GetValues<MonsterBehaviorType>().First(b => b != MonsterBehaviorType.Boss);

        var exception = Assert.ThrowsException<ArgumentException>(
            () => boss.SetStrategy(invalidBehavior, new MonsterSkillSelector()));

        Assert.AreEqual("behavior", exception.ParamName);
        Assert.AreSame(originalStrategy, boss.Strategy);
        Assert.AreEqual(MonsterBehaviorType.Boss, boss.BehaviorType);
    }

    ///
    /// PROCEDURAL SCALING
    ///

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    [DataRow(14)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(20)]
    [DataRow(30)]
    public void SetLevel_InitializesExpectedPhaseOneStats(int level)
    {
        var boss = CreateBoss();
        var reference = CreateReferenceMonster(level);

        boss.SetLevel(level, ScalingProfile);

        Assert.AreEqual(level, boss.Level);
        Assert.AreEqual(1, boss.CurrentPhase);

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseOneHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseOneAttackMultiplier, reference.Level), boss.AttackPower);
        Assert.AreEqual(reference.DefensePower, boss.DefensePower);
        Assert.AreEqual(reference.Resistance, boss.Resistance);
        Assert.AreEqual(reference.AggressionLevel, boss.AggressionLevel);
        Assert.AreEqual(reference.DodgeChance, boss.DodgeChance, 0.000001M);

        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(20)]
    public void SetLevel_SameLevelAsTemplate_InitializesRuntimeStats(int level)
    {
        var boss = CreateBoss();

        boss.Level = level;
        boss.MaxHealth = 0;
        boss.CurrentHealth = 0;
        boss.AttackPower = 0;
        boss.DefensePower = 0;
        boss.Resistance = 0;
        boss.AggressionLevel = 0;

        boss.SetLevel(level, ScalingProfile);

        Assert.AreEqual(level, boss.Level);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.IsTrue(boss.MaxHealth > 0);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.AttackPower > 0);
        Assert.IsTrue(boss.DefensePower > 0);
        Assert.IsTrue(boss.Resistance > 0);
        Assert.IsTrue(boss.AggressionLevel > 0);
    }

    [TestMethod]
    public void SetLevel_HigherReferenceDamage_IncreasesBossHealth()
    {
        var weaker = CreateBoss();
        var stronger = CreateBoss();

        weaker.SetLevel(10, new MonsterScalingProfile(40, 100));
        stronger.SetLevel(10, new MonsterScalingProfile(80, 100));

        Assert.IsTrue(stronger.MaxHealth > weaker.MaxHealth);

        Assert.AreEqual(weaker.AttackPower, stronger.AttackPower);
        Assert.AreEqual(weaker.DefensePower, stronger.DefensePower);
        Assert.AreEqual(weaker.Resistance, stronger.Resistance);
        Assert.AreEqual(weaker.AggressionLevel, stronger.AggressionLevel);
        Assert.AreEqual(weaker.DodgeChance, stronger.DodgeChance);
    }

    [TestMethod]
    public void SetLevel_HigherReferenceHealth_IncreasesBossAttack()
    {
        var weaker = CreateBoss();
        var stronger = CreateBoss();

        weaker.SetLevel(10, new MonsterScalingProfile(40, 100));
        stronger.SetLevel(10, new MonsterScalingProfile(40, 200));

        Assert.IsTrue(stronger.AttackPower > weaker.AttackPower);

        Assert.AreEqual(weaker.MaxHealth, stronger.MaxHealth);
        Assert.AreEqual(weaker.DefensePower, stronger.DefensePower);
        Assert.AreEqual(weaker.Resistance, stronger.Resistance);
        Assert.AreEqual(weaker.AggressionLevel, stronger.AggressionLevel);
        Assert.AreEqual(weaker.DodgeChance, stronger.DodgeChance);
    }

    [TestMethod]
    public void SetLevel_PreviousCombatStats_DoNotInfluenceGeneratedStats()
    {
        var first = CreateBoss();
        var second = CreateBoss();

        first.MaxHealth = 10;
        first.CurrentHealth = 5;
        first.AttackPower = 5;
        first.DefensePower = 1;
        first.Resistance = 1;
        first.AggressionLevel = 1;

        second.MaxHealth = 10000;
        second.CurrentHealth = 5000;
        second.AttackPower = 5000;
        second.DefensePower = 5000;
        second.Resistance = 5000;
        second.AggressionLevel = 100;

        first.SetLevel(10, ScalingProfile);
        second.SetLevel(10, ScalingProfile);

        Assert.AreEqual(CaptureStats(first), CaptureStats(second));
    }

    [TestMethod]
    public void SetLevel_RepeatedScaling_DoesNotCompoundStats()
    {
        var boss = CreateBoss();

        boss.SetLevel(10, ScalingProfile);

        var originalStats = CaptureStats(boss);

        boss.SetLevel(10, ScalingProfile);

        Assert.AreEqual(originalStats, CaptureStats(boss));
    }

    [TestMethod]
    public void SetLevel_PreviouslyDamagedBoss_RestoresFullHealth()
    {
        var boss = CreateScaledBoss();

        boss.CurrentHealth = 1;

        boss.SetLevel(10, ScalingProfile);

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [TestMethod]
    public void SetLevel_PreservesMonsterIdentityAndStrategy()
    {
        var boss = CreateBoss();

        boss.Id = 15;
        boss.Name = "Test Boss";
        boss.Description = "Test boss description";
        boss.DamageType = DamageType.Magical;

        var originalStrategy = boss.Strategy;
        var originalMonsterType = boss.MonsterType;

        boss.SetLevel(10, ScalingProfile);

        Assert.AreEqual(15, boss.Id);
        Assert.AreEqual("Test Boss", boss.Name);
        Assert.AreEqual("Test boss description", boss.Description);
        Assert.AreEqual(ThreatLevel.Boss, boss.ThreatLevel);
        Assert.AreEqual(DamageType.Magical, boss.DamageType);
        Assert.AreEqual(originalMonsterType, boss.MonsterType);
        Assert.AreEqual(MonsterBehaviorType.Boss, boss.BehaviorType);
        Assert.AreSame(originalStrategy, boss.Strategy);
    }

    ///
    /// STANDARD DAMAGE RESOLUTION
    ///

    [TestMethod]
    public void TakeDamage_MartialDamage_ReducesHealth()
    {
        var boss = CreateBoss();
        boss.DefensePower = 0;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 10, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("takes 10 damage")));
        Assert.AreEqual(1, boss.CurrentPhase);
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_DefenseReducesDamage()
    {
        var boss = CreateBoss();
        boss.DefensePower = 5;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 5, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("takes 5 damage")));
    }

    [TestMethod]
    public void TakeDamage_MagicalDamage_ResistanceReducesDamage()
    {
        var boss = CreateBoss();
        boss.Resistance = 7;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 3, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("takes 3 damage")));
    }

    [TestMethod]
    public void TakeDamage_HybridDamage_UsesHalfOfGreaterDefenseOrResistance()
    {
        var boss = CreateBoss();
        boss.DefensePower = 12;
        boss.Resistance = 4;

        var attack = new AttackDamage(10, DamageType.Hybrid, 0, null);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(4, result.FinalStandardDamage);
        Assert.AreEqual(296, boss.CurrentHealth);
    }

    ///
    /// BOSS PHASE PROGRESSION
    ///

    [TestMethod]
    public void TakeDamage_PhaseChange_ResetsStatsAndAddsAction()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        var originalAggression = boss.AggressionLevel;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;

        var result = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseTwoAttackMultiplier, reference.Level), boss.AttackPower);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        Assert.AreEqual(originalAggression + PhaseAggressionIncrease, boss.AggressionLevel);
        Assert.AreEqual(originalDefense + 2, boss.DefensePower);
        Assert.AreEqual(originalResistance + 1, boss.Resistance);

        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_FirstLethalHit_TransitionsToPhaseTwo()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        var result = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseTwoAttackMultiplier, reference.Level), boss.AttackPower);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_SecondLethalHit_TransitionsToPhaseThree()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        boss.TakeDamage(CreateLethalAttack());

        var result = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseThreeHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseThreeAttackMultiplier, reference.Level), boss.AttackPower);

        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 3")));
    }

    [TestMethod]
    public void TakeDamage_ThirdLethalHit_DefeatsBoss()
    {
        var boss = CreateScaledBoss();

        var firstResult = boss.TakeDamage(CreateLethalAttack());
        var secondResult = boss.TakeDamage(CreateLethalAttack());
        var thirdResult = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);
        Assert.IsTrue(thirdResult.TargetDied);

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);

        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase 4")));
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_UseOriginalBaseStats()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseOneHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseOneAttackMultiplier, reference.Level), boss.AttackPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseTwoAttackMultiplier, reference.Level), boss.AttackPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseThreeHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseThreeAttackMultiplier, reference.Level), boss.AttackPower);
    }

    [TestMethod]
    public void TakeDamage_AllPhases_TotalHealthMatchesExpectedEncounterHealth()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        long totalHealth = boss.MaxHealth;

        boss.TakeDamage(CreateLethalAttack());
        totalHealth += boss.MaxHealth;

        boss.TakeDamage(CreateLethalAttack());
        totalHealth += boss.MaxHealth;

        long expectedHealth =
            (long)ExpectedIntegerStat(reference.MaxHealth, PhaseOneHealthMultiplier, reference.Level) +
            ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level) +
            ExpectedIntegerStat(reference.MaxHealth, PhaseThreeHealthMultiplier, reference.Level);

        Assert.AreEqual(expectedHealth, totalHealth);
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_AggressionIncreasesByThreePerPhase()
    {
        var boss = CreateScaledBoss();

        var originalAggression = boss.AggressionLevel;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalAggression + 3M, boss.AggressionLevel);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalAggression + 6M, boss.AggressionLevel);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 2, 1)]
    [DataRow(DamageType.Magical, 1, 2)]
    [DataRow(DamageType.Hybrid, 1, 2)]
    public void TakeDamage_PhaseTransitions_IncreaseDefenseAndResistance(DamageType damageType,
        int defenseIncrease, int resistanceIncrease)
    {
        var boss = CreateScaledBoss(damageType: damageType);

        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalDefense + defenseIncrease, boss.DefensePower);
        Assert.AreEqual(originalResistance + resistanceIncrease, boss.Resistance);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalDefense + defenseIncrease * 2, boss.DefensePower);
        Assert.AreEqual(originalResistance + resistanceIncrease * 2, boss.Resistance);
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_PreserveLevelAndDodgeChance()
    {
        var boss = CreateScaledBoss();

        boss.DodgeChance = 0.05M;

        var originalLevel = boss.Level;
        var originalDodge = boss.DodgeChance;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalLevel, boss.Level);
        Assert.AreEqual(originalDodge, boss.DodgeChance);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalLevel, boss.Level);
        Assert.AreEqual(originalDodge, boss.DodgeChance);
    }

    [TestMethod]
    public void TakeDamage_NonLethalDamage_DoesNotChangePhase()
    {
        var boss = CreateScaledBoss();
        boss.DefensePower = 0;

        var originalAttack = boss.AttackPower;
        var originalMaxHealth = boss.MaxHealth;

        var result = boss.TakeDamage(new AttackDamage(1, DamageType.Martial, 0, null));

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalMaxHealth - 1, boss.CurrentHealth);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    ///
    /// PHASE CHANGE EVENTS
    ///

    [TestMethod]
    public void PhaseChanged_FiresOncePerSuccessfulTransition()
    {
        var boss = CreateScaledBoss();
        var phases = new List<int>();

        boss.PhaseChanged += changedBoss =>
        {
            Assert.AreSame(boss, changedBoss);
            phases.Add(changedBoss.CurrentPhase);
        };

        boss.TakeDamage(CreateLethalAttack());
        boss.TakeDamage(CreateLethalAttack());
        boss.TakeDamage(CreateLethalAttack());

        CollectionAssert.AreEqual(new[] { 2, 3 }, phases.ToArray());
    }

    [TestMethod]
    public void PhaseChanged_EventObservesCommittedPhaseStats()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        var invoked = false;

        boss.PhaseChanged += changedBoss =>
        {
            invoked = true;

            Assert.AreSame(boss, changedBoss);
            Assert.AreEqual(2, changedBoss.CurrentPhase);

            Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), changedBoss.MaxHealth);
            Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseTwoAttackMultiplier, reference.Level), changedBoss.AttackPower);
            Assert.AreEqual(changedBoss.MaxHealth, changedBoss.CurrentHealth);
        };

        boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(invoked);
    }

    [TestMethod]
    public void PhaseChanged_NonLethalDamage_DoesNotRaiseEvent()
    {
        var boss = CreateScaledBoss();
        boss.DefensePower = 0;

        var eventCount = 0;
        boss.PhaseChanged += _ => eventCount++;

        boss.TakeDamage(new AttackDamage(1, DamageType.Martial, 0, null));

        Assert.AreEqual(0, eventCount);
        Assert.AreEqual(1, boss.CurrentPhase);
    }

    [TestMethod]
    public void PhaseChanged_FinalDeath_DoesNotRaiseAdditionalEvent()
    {
        var boss = CreateScaledBoss();

        var eventCount = 0;
        boss.PhaseChanged += _ => eventCount++;

        boss.TakeDamage(CreateLethalAttack());
        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, eventCount);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, eventCount);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    [TestMethod]
    public void SetLevel_DoesNotRaisePhaseChangedEvent()
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());

        var eventCount = 0;
        boss.PhaseChanged += _ => eventCount++;

        boss.SetLevel(15, ScalingProfile);

        Assert.AreEqual(0, eventCount);
        Assert.AreEqual(1, boss.CurrentPhase);
    }

    ///
    /// BOSS SKILL PHASE SYNCHRONIZATION
    ///

    [TestMethod]
    public void TakeDamage_PhaseTransitions_UpdateAllBossSkills()
    {
        var boss = CreateScaledBoss();

        var firstSignature = new BossSkill { Name = "Signature One", Phase = 1 };
        var secondSignature = new BossSkill { Name = "Signature Two", Phase = 1 };
        var thirdSignature = new BossSkill { Name = "Signature Three", Phase = 1 };

        boss.Skills.AddRange([firstSignature, secondSignature, thirdSignature]);

        boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(boss.Skills.OfType<BossSkill>().All(s => s.Phase == 2));

        boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(boss.Skills.OfType<BossSkill>().All(s => s.Phase == 3));
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_DoNotModifyOrdinarySkillPowerOrCooldown()
    {
        var boss = CreateScaledBoss();

        var skill = new MartialSkill
        {
            Name = "Ordinary Skill",
            Power = 125,
            Cooldown = 3,
            ElapsedTime = 2
        };

        boss.Skills.Add(skill);

        boss.TakeDamage(CreateLethalAttack());
        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(125, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.IsTrue(boss.Skills.Contains(skill));
    }

    [TestMethod]
    public void SetLevel_ResetsAllBossSkillsToPhaseOne()
    {
        var boss = CreateScaledBoss();

        var firstSignature = new BossSkill { Name = "Signature One", Phase = 3 };
        var secondSignature = new BossSkill { Name = "Signature Two", Phase = 2 };

        boss.Skills.AddRange([firstSignature, secondSignature]);

        boss.SetLevel(15, ScalingProfile);

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(1, firstSignature.Phase);
        Assert.AreEqual(1, secondSignature.Phase);
    }

    [TestMethod]
    public void PhaseChanged_EventObservesUpdatedBossSkillPhases()
    {
        var boss = CreateScaledBoss();

        var signature = new BossSkill { Name = "Signature", Phase = 1 };
        boss.Skills.Add(signature);

        var invoked = false;

        boss.PhaseChanged += changedBoss =>
        {
            invoked = true;

            Assert.AreEqual(2, changedBoss.CurrentPhase);
            Assert.AreEqual(2, signature.Phase);
        };

        boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(invoked);
    }

    ///
    /// ELEMENTAL POWER PHASE SCALING
    ///

    [DataTestMethod]
    [DataRow(100)]
    [DataRow(20)]
    [DataRow(7)]
    [DataRow(1)]
    public void TakeDamage_PhaseTransitions_ScaleOriginalElementalPower(int baseElementalPower)
    {
        var boss = CreateScaledBossWithElementalProperties(
            attackElement: ElementType.Fire,
            elementalPower: baseElementalPower);

        Assert.AreEqual(baseElementalPower, boss.ElementalPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ExpectedIntegerStat(baseElementalPower, PhaseTwoAttackMultiplier, boss.Level), boss.ElementalPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ExpectedIntegerStat(baseElementalPower, PhaseThreeAttackMultiplier, boss.Level), boss.ElementalPower);
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_NullElementalPower_UsesFallbackFromOriginalAttack()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();
        boss.AttackElement = ElementType.Fire;
        boss.ElementalPower = null;

        var fallback = Math.Max(1, (int)Math.Round(reference.AttackPower * 0.15M, MidpointRounding.AwayFromZero));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ExpectedIntegerStat(fallback, PhaseTwoAttackMultiplier, boss.Level), boss.ElementalPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ExpectedIntegerStat(fallback, PhaseThreeAttackMultiplier, boss.Level), boss.ElementalPower);
    }

    [DataTestMethod]
    [DataRow(0, 2)]
    [DataRow(-10, 1)]
    public void TakeDamage_PhaseTwo_NonpositiveElementalPower_NormalizesToPositivePower(int elementalPower, int expectedPower)
    {
        var boss = CreateScaledBoss();
        boss.AttackElement = ElementType.Fire;
        boss.ElementalPower = elementalPower;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(expectedPower, boss.ElementalPower);
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_PositiveElementalPower_DoesNotFallBelowOne()
    {
        var boss = CreateScaledBoss(level: 1);
        boss.AttackElement = ElementType.Fire;
        boss.ElementalPower = 1;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(1, boss.ElementalPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(1, boss.ElementalPower);
    }

    [TestMethod]
    public void TakeDamage_PhaseTransitions_PreserveElementalIdentities()
    {
        var boss = CreateScaledBossWithElementalProperties(
            attackElement: ElementType.Fire,
            vulnerability: ElementType.Ice,
            resilience: ElementType.Nature,
            elementalPower: 20);

        boss.Affinity = ElementType.Fire;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ElementType.Fire, boss.Affinity);
        Assert.AreEqual(ElementType.Fire, boss.AttackElement);
        Assert.AreEqual(ElementType.Ice, boss.Vulnerability);
        Assert.AreEqual(ElementType.Nature, boss.Resilience);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(ElementType.Fire, boss.Affinity);
        Assert.AreEqual(ElementType.Fire, boss.AttackElement);
        Assert.AreEqual(ElementType.Ice, boss.Vulnerability);
        Assert.AreEqual(ElementType.Nature, boss.Resilience);
    }

    [TestMethod]
    public void TakeDamage_ElementalPowerChangedAfterPhaseTwo_UsesOriginalBaseForPhaseThree()
    {
        var boss = CreateScaledBoss();

        boss.ElementalPower = 100;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(77, boss.ElementalPower);

        // Simulate a later modification to the runtime elemental stat.
        boss.ElementalPower = 10;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(62, boss.ElementalPower);
    }

    ///
    /// ELEMENTAL DAMAGE WITHOUT PHASE TRANSITION
    ///

    [TestMethod]
    public void TakeDamage_ElementalDamageOnly_NoTransition()
    {
        var boss = CreateBossWithElementalProperties(
            vulnerability: ElementType.Fire,
            resilience: ElementType.Ice);

        boss.DefensePower = 1;

        var attack = new AttackDamage(0M, DamageType.Martial, 10, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 15, boss.CurrentHealth);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void TakeDamage_ElementalNeutral_AllElements(ElementType element)
    {
        var boss = CreateBossWithElementalProperties();
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10, element);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 10, boss.CurrentHealth);
    }

    ///
    /// ELEMENTAL RESILIENCE
    ///

    [TestMethod]
    public void TakeDamage_ElementalResilience_DamageHalved()
    {
        var boss = CreateBossWithElementalProperties(resilience: ElementType.Fire);
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 5, boss.CurrentHealth,
            string.Join(Environment.NewLine, boss.ActionItems.Values));
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void TakeDamage_ElementalResilience_AllElements(ElementType element)
    {
        var boss = CreateBossWithElementalProperties(resilience: element);
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10, element);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 5, boss.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_ElementalResilience_RoundsMidpointAwayFromZero()
    {
        var boss = CreateBossWithElementalProperties(resilience: ElementType.Fire);
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 7, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 4, boss.CurrentHealth);
    }

    ///
    /// ELEMENTAL VULNERABILITY
    ///

    [TestMethod]
    public void TakeDamage_ElementalVulnerability_DamageIncreased()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 15, boss.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire)]
    [DataRow(ElementType.Lightning)]
    [DataRow(ElementType.Ice)]
    [DataRow(ElementType.Nature)]
    [DataRow(ElementType.Radiance)]
    [DataRow(ElementType.Abyssal)]
    public void TakeDamage_ElementalVulnerability_AllElements(ElementType element)
    {
        var boss = CreateBossWithElementalProperties(vulnerability: element);
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10, element);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 15, boss.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_ElementalVulnerability_RoundsMidpointAwayFromZero()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 7, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 11, boss.CurrentHealth);
    }

    ///
    /// ELEMENTAL DAMAGE PHASE TRANSITIONS
    ///

    [TestMethod]
    public void TakeDamage_ElementalDamageTriggers_TransitionToPhaseTwo()
    {
        var boss = CreateScaledBossWithElementalProperties(vulnerability: ElementType.Fire);
        var reference = CreateReferenceMonster();

        boss.DefensePower = 1;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(0M, DamageType.Martial, 100, ElementType.Fire);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_CombinedStandardAndElemental_TriggersTransition()
    {
        var boss = CreateScaledBossWithElementalProperties(vulnerability: ElementType.Fire);
        var reference = CreateReferenceMonster();

        boss.DefensePower = 0;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(50, DamageType.Martial, 100, ElementType.Fire);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_ElementalDamage_SingleTransitionPerAttack()
    {
        var boss = CreateScaledBossWithElementalProperties(vulnerability: ElementType.Fire);

        boss.DefensePower = 1;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(0M, DamageType.Martial, 10000, ElementType.Fire);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(1, boss.ActionItems.Values.Count(a => a.Contains("entered phase")));
    }

    [TestMethod]
    public void TakeDamage_ElementalDamage_DefeatsFinalPhase()
    {
        var boss = CreateScaledBossWithElementalProperties(vulnerability: ElementType.Fire);

        boss.DefensePower = 1;

        var attack = new AttackDamage(0M, DamageType.Martial, LethalDamage, ElementType.Fire);

        var firstResult = boss.TakeDamage(attack);
        var secondResult = boss.TakeDamage(attack);
        var thirdResult = boss.TakeDamage(attack);

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);
        Assert.IsTrue(thirdResult.TargetDied);

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    [TestMethod]
    public void TakeDamage_CombinedDamage_DefeatsFinalPhase()
    {
        var boss = CreateScaledBossWithElementalProperties(vulnerability: ElementType.Fire);

        var firstResult = boss.TakeDamage(CreateLethalAttack());
        var secondResult = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);

        var combinedAttack = new AttackDamage(50000, DamageType.Martial, 50000, ElementType.Fire);

        var result = boss.TakeDamage(combinedAttack);

        Assert.IsTrue(result.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    [TestMethod]
    public void TakeDamage_ElementalResilience_LethalDamageStillTriggersTransition()
    {
        var boss = CreateScaledBossWithElementalProperties(resilience: ElementType.Fire);

        boss.DefensePower = 1;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(0M, DamageType.Martial, 100, ElementType.Fire);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_NullResilienceAndVulnerability_IsNeutral()
    {
        var boss = CreateBossWithElementalProperties();

        boss.DefensePower = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 10, boss.CurrentHealth);
    }

    ///
    /// DIRECT ELEMENTAL DAMAGE / DAMAGE OVER TIME
    ///

    [TestMethod]
    public void ApplyElementalDamage_NonLethalDamage_DoesNotChangePhase()
    {
        var boss = CreateScaledBoss();

        var originalHealth = boss.CurrentHealth;

        var result = boss.ApplyElementalDamage(10, ElementType.Fire);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(1, result.BossPhaseAfter);
        Assert.IsFalse(result.BossPhaseTransitioned);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(originalHealth - 10, boss.CurrentHealth);
    }

    [TestMethod]
    public void ApplyElementalDamage_FirstLethalTick_TransitionsToPhaseTwo()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        var result = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(2, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [TestMethod]
    public void ApplyElementalDamage_SecondLethalTick_TransitionsToPhaseThree()
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        var result = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(2, result.BossPhaseBefore);
        Assert.AreEqual(3, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseThreeHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [TestMethod]
    public void ApplyElementalDamage_ThirdLethalTick_DefeatsBoss()
    {
        var boss = CreateScaledBoss();

        var firstResult = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);
        var secondResult = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);
        var thirdResult = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);
        Assert.IsTrue(thirdResult.TargetDied);

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    [TestMethod]
    public void ApplyElementalDamage_LethalTick_RaisesPhaseChangedEvent()
    {
        var boss = CreateScaledBoss();
        var phases = new List<int>();

        boss.PhaseChanged += changedBoss => phases.Add(changedBoss.CurrentPhase);

        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        CollectionAssert.AreEqual(new[] { 2 }, phases.ToArray());
    }

    [TestMethod]
    public void ApplyElementalDamage_PhaseTransition_UpdatesBossSkills()
    {
        var boss = CreateScaledBoss();

        var signature = new BossSkill { Name = "Signature", Phase = 1 };
        boss.Skills.Add(signature);

        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(2, signature.Phase);

        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(3, signature.Phase);
    }

    [TestMethod]
    public void TakeDamage_AndApplyElementalDamage_ShareSamePhaseProgression()
    {
        var boss = CreateScaledBoss();

        var firstResult = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(firstResult.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);

        var secondResult = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.IsFalse(secondResult.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);

        var thirdResult = boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(thirdResult.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    ///
    /// PHASE TRANSITION OVERFLOW PROTECTION
    ///

    [TestMethod]
    public void PhaseChange_AggressionOverflow_PreservesPhaseStats()
    {
        var boss = CreateScaledBoss();

        boss.AggressionLevel = decimal.MaxValue;
        boss.CurrentHealth = 1;

        var originalMaxHealth = boss.MaxHealth;
        var originalAttack = boss.AttackPower;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;
        var originalAggression = boss.AggressionLevel;
        var originalElementalPower = boss.ElementalPower;

        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalDefense, boss.DefensePower);
        Assert.AreEqual(originalResistance, boss.Resistance);
        Assert.AreEqual(originalAggression, boss.AggressionLevel);
        Assert.AreEqual(originalElementalPower, boss.ElementalPower);

        // Damage occurred before the phase transition failed.
        Assert.IsTrue(boss.CurrentHealth <= 0);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void PhaseChange_DefenseOverflow_PreservesPhaseStats()
    {
        var boss = CreateScaledBoss();

        boss.DefensePower = decimal.MaxValue;
        boss.CurrentHealth = 1;

        var originalMaxHealth = boss.MaxHealth;
        var originalAttack = boss.AttackPower;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;
        var originalAggression = boss.AggressionLevel;
        var originalElementalPower = boss.ElementalPower;

        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalDefense, boss.DefensePower);
        Assert.AreEqual(originalResistance, boss.Resistance);
        Assert.AreEqual(originalAggression, boss.AggressionLevel);
        Assert.AreEqual(originalElementalPower, boss.ElementalPower);

        Assert.IsTrue(boss.CurrentHealth <= 0);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void PhaseChange_ResistanceOverflow_PreservesPhaseStats()
    {
        var boss = CreateScaledBoss();

        boss.Resistance = decimal.MaxValue;
        boss.CurrentHealth = 1;

        var originalMaxHealth = boss.MaxHealth;
        var originalAttack = boss.AttackPower;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;
        var originalAggression = boss.AggressionLevel;
        var originalElementalPower = boss.ElementalPower;

        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalDefense, boss.DefensePower);
        Assert.AreEqual(originalResistance, boss.Resistance);
        Assert.AreEqual(originalAggression, boss.AggressionLevel);
        Assert.AreEqual(originalElementalPower, boss.ElementalPower);

        Assert.IsTrue(boss.CurrentHealth <= 0);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void PhaseChange_StatOverflow_DoesNotRaisePhaseChangedEvent()
    {
        var boss = CreateScaledBoss();

        boss.AggressionLevel = decimal.MaxValue;
        boss.CurrentHealth = 1;

        var eventCount = 0;
        boss.PhaseChanged += _ => eventCount++;

        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        Assert.AreEqual(0, eventCount);
        Assert.AreEqual(1, boss.CurrentPhase);
    }

    [TestMethod]
    public void PhaseChange_StatOverflow_DoesNotModifyBossSkillPhase()
    {
        var boss = CreateScaledBoss();

        var signature = new BossSkill { Name = "Signature", Phase = 1 };
        boss.Skills.Add(signature);

        boss.DefensePower = decimal.MaxValue;
        boss.CurrentHealth = 1;

        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(1, signature.Phase);
    }

    ///
    /// SET LEVEL VALIDATION AND FAILURE SAFETY
    ///

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void SetLevel_InvalidLevel_DoesNotResetPhase(int invalidLevel)
    {
        var boss = CreateScaledBoss();
        var reference = CreateReferenceMonster();

        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.AreEqual(2, boss.CurrentPhase);

        var originalStats = CaptureStats(boss);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => boss.SetLevel(invalidLevel, ScalingProfile));

        Assert.AreEqual(originalStats, CaptureStats(boss));

        // The next lethal hit must advance to phase three.
        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseThreeHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseThreeAttackMultiplier, reference.Level), boss.AttackPower);
    }

    [TestMethod]
    public void SetLevel_NullScalingProfile_DoesNotResetPhase()
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());

        var originalStats = CaptureStats(boss);

        Assert.ThrowsException<ArgumentNullException>(
            () => boss.SetLevel(15, null!));

        Assert.AreEqual(originalStats, CaptureStats(boss));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(3, boss.CurrentPhase);
    }

    [DataTestMethod]
    [DataRow(0, 100)]
    [DataRow(-1, 100)]
    [DataRow(40, 0)]
    [DataRow(40, -1)]
    [DataRow(0, 0)]
    public void SetLevel_InvalidScalingProfile_DoesNotResetPhase(int baseDamage, int maxHealth)
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());

        var originalStats = CaptureStats(boss);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
        {
            var profile = new MonsterScalingProfile(baseDamage, maxHealth);
            boss.SetLevel(15, profile);
        });

        Assert.AreEqual(originalStats, CaptureStats(boss));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(3, boss.CurrentPhase);
    }

    [TestMethod]
    public void SetLevel_BaseStatOverflow_DoesNotResetPhase()
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());

        var originalStats = CaptureStats(boss);

        var overflowProfile = new MonsterScalingProfile(int.MaxValue, 100);

        Assert.ThrowsException<OverflowException>(
            () => boss.SetLevel(10, overflowProfile));

        Assert.AreEqual(originalStats, CaptureStats(boss));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(3, boss.CurrentPhase);
    }

    [TestMethod]
    public void SetLevel_InvalidLevel_DoesNotResetBossSkillPhases()
    {
        var boss = CreateScaledBoss();

        var signature = new BossSkill { Name = "Signature", Phase = 1 };
        boss.Skills.Add(signature);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, signature.Phase);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => boss.SetLevel(0, ScalingProfile));

        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(2, signature.Phase);
    }

    ///
    /// NEW ENCOUNTER INITIALIZATION
    ///

    [TestMethod]
    public void SetLevel_ResetsBaseStatsForNewEncounter()
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, boss.CurrentPhase);

        var newProfile = new MonsterScalingProfile(60, 150);
        var reference = CreateReferenceMonster(15, profile: newProfile);

        boss.SetLevel(15, newProfile);

        Assert.AreEqual(15, boss.Level);
        Assert.AreEqual(1, boss.CurrentPhase);

        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseOneHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseOneAttackMultiplier, reference.Level), boss.AttackPower);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        boss.DodgeChance = 0;
        boss.ClearActionItems();

        // Phase two must use the newly generated base stats.
        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseTwoHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseTwoAttackMultiplier, reference.Level), boss.AttackPower);

        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(ExpectedIntegerStat(reference.MaxHealth, PhaseThreeHealthMultiplier, reference.Level), boss.MaxHealth);
        Assert.AreEqual(ExpectedAttackPower(reference.AttackPower, PhaseThreeAttackMultiplier, reference.Level), boss.AttackPower);
    }

    [TestMethod]
    public void SetLevel_PreviouslyDefeatedBoss_StartsNewThreePhaseEncounter()
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());
        boss.TakeDamage(CreateLethalAttack());

        var originalDeath = boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(originalDeath.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.IsTrue(boss.CurrentHealth <= 0);

        boss.SetLevel(15, ScalingProfile);
        boss.DodgeChance = 0;

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        var firstResult = boss.TakeDamage(CreateLethalAttack());
        var secondResult = boss.TakeDamage(CreateLethalAttack());
        var thirdResult = boss.TakeDamage(CreateLethalAttack());

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);
        Assert.IsTrue(thirdResult.TargetDied);
        Assert.AreEqual(3, boss.CurrentPhase);
    }

    [TestMethod]
    public void SetLevel_NewEncounter_ResetsAccumulatedPhaseMitigationAndAggression()
    {
        var boss = CreateScaledBoss();

        boss.TakeDamage(CreateLethalAttack());
        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(3, boss.CurrentPhase);

        var reference = CreateReferenceMonster(15);

        boss.SetLevel(15, ScalingProfile);

        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(reference.DefensePower, boss.DefensePower);
        Assert.AreEqual(reference.Resistance, boss.Resistance);
        Assert.AreEqual(reference.AggressionLevel, boss.AggressionLevel);
    }

    [TestMethod]
    public void SetLevel_NewEncounter_RecapturesNewElementalPower()
    {
        var boss = CreateScaledBoss();

        boss.ElementalPower = 100;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(77, boss.ElementalPower);

        boss.SetLevel(15, ScalingProfile);
        boss.DodgeChance = 0;

        // Simulate MonsterFactory assigning elemental properties.
        boss.ElementalPower = 40;

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(39, boss.ElementalPower);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(3, boss.CurrentPhase);
        Assert.AreEqual(33, boss.ElementalPower);
    }

    ///
    /// ATTACK VALIDATION
    ///

    [TestMethod]
    public void Attack_NullTarget_ThrowsArgumentNullException()
    {
        var boss = CreateBoss();

        var originalHealth = boss.CurrentHealth;
        var originalActionCount = boss.ActionItems.Count;

        Assert.ThrowsException<ArgumentNullException>(
            () => boss.Attack(null!, []));

        Assert.AreEqual(originalHealth, boss.CurrentHealth);
        Assert.AreEqual(originalActionCount, boss.ActionItems.Count);
    }

    ///
    /// GOLD REWARDS
    ///

    [DataTestMethod]
    [DataRow(1, false, 6)]
    [DataRow(5, false, 50)]
    [DataRow(10, false, 150)]
    [DataRow(10, true, 225)]
    [DataRow(15, false, 300)]
    [DataRow(15, true, 450)]
    [DataRow(20, false, 500)]
    [DataRow(20, true, 750)]
    public void CalculateGoldReward_ValidLevel_ReturnsExpectedReward(int level, bool bossOnlyFloor, int expectedReward)
    {
        var boss = new BossMonster
        {
            Level = level
        };

        var reward = boss.CalculateGoldReward(bossOnlyFloor);

        Assert.AreEqual((decimal)expectedReward, reward);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    public void CalculateGoldReward_InvalidLevel_ThrowsException(int level)
    {
        var boss = new BossMonster
        {
            Level = level
        };

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => boss.CalculateGoldReward(false));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CalculateGoldReward_MaximumLevel_DoesNotOverflow(bool bossOnlyFloor)
    {
        var boss = new BossMonster
        {
            Level = int.MaxValue
        };

        decimal expectedReward = bossOnlyFloor
            ? 6917529037304758266.0M
            : 4611686024869838844.0M;

        var result = boss.CalculateGoldReward(bossOnlyFloor);

        Assert.AreEqual(expectedReward, result);
    }

    [TestMethod]
    public void CalculateGoldReward_DifferentScalingProfiles_ReturnSameReward()
    {
        var weaker = CreateBoss();
        var stronger = CreateBoss();

        weaker.SetLevel(10, new MonsterScalingProfile(40, 100));
        stronger.SetLevel(10, new MonsterScalingProfile(80, 200));

        Assert.AreEqual(weaker.CalculateGoldReward(false), stronger.CalculateGoldReward(false));
        Assert.AreEqual(weaker.CalculateGoldReward(true), stronger.CalculateGoldReward(true));
    }

    [TestMethod]
    public void CalculateGoldReward_PhaseTransitions_DoNotChangeReward()
    {
        var boss = CreateScaledBoss();

        var originalReward = boss.CalculateGoldReward(true);

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalReward, boss.CalculateGoldReward(true));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalReward, boss.CalculateGoldReward(true));

        boss.TakeDamage(CreateLethalAttack());

        Assert.AreEqual(originalReward, boss.CalculateGoldReward(true));
    }

    [TestMethod]
    public void CalculateGoldReward_DoesNotMarkGoldAsLooted()
    {
        var boss = CreateScaledBoss();

        Assert.IsFalse(boss.GoldLooted);

        boss.CalculateGoldReward(true);

        Assert.IsFalse(boss.GoldLooted);
    }

    ///
    /// DODGE BEHAVIOR
    ///

    [TestMethod]
    public void TakeDamage_SuccessfulDodge_DoesNotReduceHealth()
    {
        var boss = CreateBoss(0.0);

        boss.DodgeChance = 0.20M;

        var originalHealth = boss.CurrentHealth;

        var attack = new AttackDamage(100, DamageType.Martial, 0, null);

        var result = boss.TakeDamage(attack);

        Assert.IsTrue(result.IsDodged);
        Assert.AreEqual(originalHealth, boss.CurrentHealth);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("dodged the attack")));
    }

    [TestMethod]
    public void TakeDamage_FailedDodge_ReducesHealth()
    {
        var boss = CreateBoss();

        boss.DodgeChance = 0.20M;
        boss.DefensePower = 0;

        var originalHealth = boss.CurrentHealth;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(originalHealth - 10, boss.CurrentHealth);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("dodged the attack")));
    }

    [TestMethod]
    public void TakeDamage_DodgedLethalAttack_DoesNotTriggerPhaseTransition()
    {
        var boss = CreateScaledBoss(randomRoll: 0.0);

        boss.DodgeChance = 0.20M;
        boss.CurrentHealth = 1;

        var eventCount = 0;
        boss.PhaseChanged += _ => eventCount++;

        var result = boss.TakeDamage(CreateLethalAttack());

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(result.TargetDied);

        Assert.AreEqual(1, boss.CurrentHealth);
        Assert.AreEqual(1, boss.CurrentPhase);
        Assert.AreEqual(0, eventCount);

        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    ///
    /// LEVEL SCALING BOUNDARIES AND DECIMAL PRECISION
    ///

    [DataTestMethod]
    [DataRow(9, 1.0, 1.8)]
    [DataRow(10, 1.075, 2.0)]
    [DataRow(11, 1.09, 3.4)]
    [DataRow(15, 1.15, 9.0)]
    [DataRow(16, 1.156, 10.4)]
    [DataRow(30, 1.24, 30.0)]
    public void SetLevel_AllPhases_ApplyExpectedLevelScaling(int level, double attackFactor, double levelBonus)
    {
        var boss = CreateScaledBoss(level);
        var reference = CreateReferenceMonster(level);

        boss.AttackElement = ElementType.Fire;
        boss.ElementalPower = 17;

        var healthMultipliers = new[] { 0.90M, 0.70M, 0.50M };
        var attackMultipliers = new[] { 0.85M, 0.75M, 0.60M };

        for (var phase = 1; phase <= 3; phase++)
        {
            var expectedHealth = (int)Math.Round(reference.MaxHealth * healthMultipliers[phase - 1] + (decimal)levelBonus, MidpointRounding.AwayFromZero);
            var expectedAttack = reference.AttackPower * (decimal)attackFactor * attackMultipliers[phase - 1] + (decimal)levelBonus;
            var expectedElementalPower = phase == 1
                ? 17
                : (int)Math.Round(17M * attackMultipliers[phase - 1] + (decimal)levelBonus, MidpointRounding.AwayFromZero);

            Assert.AreEqual(phase, boss.CurrentPhase);
            Assert.AreEqual(expectedHealth, boss.MaxHealth);
            Assert.AreEqual(expectedHealth, boss.CurrentHealth);
            Assert.AreEqual(expectedAttack, boss.AttackPower);
            Assert.AreEqual(expectedElementalPower, boss.ElementalPower);

            if (phase < 3)
                Assert.IsFalse(boss.TakeDamage(CreateLethalAttack()).TargetDied);
        }
    }

    [TestMethod]
    public void TakeDamage_FractionalMitigation_RoundsOnlyAtFinalResolution()
    {
        var boss = CreateBoss();
        boss.DefensePower = 2.75M;
        boss.Resistance = 4.5M;
        boss.Resilience = ElementType.Fire;

        var result = boss.TakeDamage(new AttackDamage(10.5M, DamageType.Hybrid, 7M, ElementType.Fire));

        Assert.AreEqual(10.5M, result.IncomingStandardDamage);
        Assert.AreEqual(7M, result.IncomingElementalDamage);
        Assert.AreEqual(8, result.FinalStandardDamage);
        Assert.AreEqual(4, result.FinalElementalDamage);
        Assert.AreEqual(288, boss.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
    }

    [TestMethod]
    public void ApplyElementalDamage_Resilience_NegatesDamageWithoutTransition()
    {
        var boss = CreateScaledBoss();
        boss.Resilience = ElementType.Fire;
        boss.CurrentHealth = 1;

        var result = boss.ApplyElementalDamage(100M, ElementType.Fire);

        Assert.AreEqual(100M, result.InitialDamage);
        Assert.AreEqual(0M, result.MitigatedDamage);
        Assert.AreEqual(0, result.FinalDamage);
        Assert.AreEqual(1, result.TargetHealthBefore);
        Assert.AreEqual(1, result.TargetHealthAfter);
        Assert.AreEqual(1, boss.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
        Assert.IsFalse(result.BossPhaseTransitioned);
    }

    [TestMethod]
    public void ApplyElementalDamage_Vulnerability_PreservesFractionalDamageUntilRounding()
    {
        var boss = CreateBoss();
        boss.Vulnerability = ElementType.Fire;

        var result = boss.ApplyElementalDamage(7M, ElementType.Fire);

        Assert.AreEqual(7M, result.InitialDamage);
        Assert.AreEqual(10.5M, result.MitigatedDamage);
        Assert.AreEqual(11, result.FinalDamage);
        Assert.AreEqual(3.5M, result.DamageAmplified);
        Assert.AreEqual(0.5M, result.RoundingAdjustment);
        Assert.AreEqual(289, boss.CurrentHealth);
        Assert.IsFalse(result.BossPhaseTransitioned);
    }

    [TestMethod]
    public void ApplyElementalDamage_LethalTick_AccountsForOldPhaseHealthAndOverkill()
    {
        var boss = CreateScaledBoss();
        boss.CurrentHealth = 5;

        var result = boss.ApplyElementalDamage(12M, ElementType.Fire);

        Assert.IsTrue(result.HasHealthAccounting);
        Assert.AreEqual(5, result.TargetHealthBefore);
        Assert.AreEqual(-7, result.TargetHealthAfter);
        Assert.AreEqual(5, result.ActualHealthRemoved);
        Assert.AreEqual(7, result.Overkill);
        Assert.AreEqual(1, result.BossPhaseBefore);
        Assert.AreEqual(2, result.BossPhaseAfter);
        Assert.IsTrue(result.BossPhaseTransitioned);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
    }

    [TestMethod]
    public void ApplyElementalDamage_FinalLethalTick_ReportsDeathWithoutAdditionalPhase()
    {
        var boss = CreateScaledBoss();

        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);
        boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        var result = boss.ApplyElementalDamage(LethalDamage, ElementType.Fire);

        Assert.AreEqual(3, result.BossPhaseBefore);
        Assert.AreEqual(3, result.BossPhaseAfter);
        Assert.IsFalse(result.BossPhaseTransitioned);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }
}