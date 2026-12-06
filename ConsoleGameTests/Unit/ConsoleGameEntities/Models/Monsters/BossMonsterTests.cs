using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class BossMonsterTests
{
    private static BossMonster CreateBoss(double randomRoll = 0.99)
    {
        var randomProviderMock = new Mock<IRandomProvider>();

        randomProviderMock.Setup(r => r.NextDouble()).Returns(randomRoll);
        randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => (int)(randomRoll * max));
        randomProviderMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int max) => min + (int)(randomRoll * (max - min)));

        return new BossMonster(new MonsterSkillSelector(), randomProviderMock.Object)
        {
            Name = "Boss",
            Level = 1,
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

    private static BossMonster CreateBossWithElementalProperties(
        ElementType? attackElement = null,
        ElementType? vulnerability = null,
        ElementType? resilience = null,
        int elementalPower = 1)
    {
        var boss = CreateBoss();
        boss.AttackElement = attackElement;
        boss.Vulnerability = vulnerability;
        boss.Resilience = resilience;
        boss.ElementalPower = elementalPower;
        return boss;
    }

    [TestMethod]
    public void Constructor_InitializesBaseStats()
    {
        var boss = CreateBoss();
        Assert.AreEqual(300, boss.MaxHealth);
        Assert.AreEqual(100, boss.AttackPower);
        Assert.AreEqual("Boss", boss.Name);
        Assert.IsInstanceOfType(boss.Strategy, typeof(BossStrategy));
    }
    
    [TestMethod]
    public void TakeDamage_MartialDamage_ReducesHealth()
    {
        var boss = CreateBoss();
        boss.DefensePower = 0;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 10, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("takes 10 damage")));
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_DefenseReducesDamage()
    {
        var boss = CreateBoss();
        boss.DefensePower = 5;
        boss.CurrentHealth = boss.MaxHealth;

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
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 3, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("takes 3 damage")));
    }

    [TestMethod]
    public void TakeDamage_HybridDamage_UsesMinimumOfDefenseOrResistance()
    {
        var boss = CreateBoss();
        boss.DefensePower = 8;
        boss.Resistance = 4;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Hybrid, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 6, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("takes 6 damage")));
    }

    [TestMethod]
    public void TakeDamage_PhaseChange_ResetsStatsAndAddsAction()
    {
        var boss = CreateBoss();
        boss.CurrentHealth = 1;
        boss.MaxHealth = 100;
        boss.AttackPower = 50;
        boss.DefensePower = 10;
        boss.Resistance = 5;
        boss.DamageType = DamageType.Martial;

        var originalAggression = boss.AggressionLevel;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        boss.TakeDamage(attack);

        Assert.IsTrue(boss.AggressionLevel > originalAggression);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.DefensePower > 10);
        Assert.IsTrue(boss.Resistance > 5);
        Assert.IsTrue(boss.AttackPower < 50); // scaled down
        Assert.IsTrue(boss.MaxHealth < 100); // scaled down
    }
    
    [TestMethod]
    public void TakeDamage_FirstLethalHit_TransitionsToPhaseTwo()
    {
        var boss = CreateBoss();
        var originalMaxHealth = boss.MaxHealth;

        var attack = new AttackDamage(100000, DamageType.Martial, 0, null);

        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual((int)(originalMaxHealth * 0.75), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_SecondLethalHit_TransitionsToPhaseThree()
    {
        var boss = CreateBoss();
        var originalMaxHealth = boss.MaxHealth;

        var attack = new AttackDamage(100000, DamageType.Martial, 0, null);

        boss.TakeDamage(attack);
        var result = boss.TakeDamage(attack);

        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual((int)(originalMaxHealth * 0.50), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 3")));
    }

    [TestMethod]
    public void TakeDamage_ThirdLethalHit_DefeatsBoss()
    {
        var boss = CreateBoss();

        var attack = new AttackDamage(100000, DamageType.Martial, 0, null);

        var firstResult = boss.TakeDamage(attack);
        var secondResult = boss.TakeDamage(attack);
        var thirdResult = boss.TakeDamage(attack);

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);
        Assert.IsTrue(thirdResult.TargetDied);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    // ── Elemental Damage: No Transition ──

    [TestMethod]
    public void TakeDamage_ElementalDamageOnly_NoTransition()
    {
        var boss = CreateBossWithElementalProperties(
            vulnerability: ElementType.Fire,
            resilience: ElementType.Ice);
        boss.DefensePower = 1;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 10, ElementType.Fire);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 15, boss.CurrentHealth);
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
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 10, element);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 10, boss.CurrentHealth);
    }

    // ── Elemental Damage: Resilience (0.5×) ──
    [TestMethod]
    public void TakeDamage_ElementalResilience_DamageHalved()
    {
        var boss = CreateBossWithElementalProperties(resilience: ElementType.Fire);
        boss.DefensePower = 1;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 10, ElementType.Fire);

        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 5, boss.CurrentHealth, string.Join(Environment.NewLine, boss.ActionItems.Values));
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
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 10, element);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 5, boss.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_ElementalResilience_TruncatesDamage()
    {
        var boss = CreateBossWithElementalProperties(resilience: ElementType.Fire);
        boss.DefensePower = 1;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 7, ElementType.Fire);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 3, boss.CurrentHealth);
    }

    // ── Elemental Damage: Vulnerability (1.5×) ──

    [TestMethod]
    public void TakeDamage_ElementalVulnerability_DamageIncreased()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;
        boss.CurrentHealth = boss.MaxHealth;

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
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 10, element);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 15, boss.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_ElementalVulnerability_TruncatesDamage()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 7, ElementType.Fire);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 10, boss.CurrentHealth);
    }

    // ── Elemental Damage: Triggers Phase Transition ──

    [TestMethod]
    public void TakeDamage_ElementalDamageTriggers_TransitionToPhaseTwo()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;
        var originalMaxHealth = boss.MaxHealth;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 100, ElementType.Fire);
        boss.TakeDamage(attack);

        Assert.AreEqual((int)(originalMaxHealth * 0.75), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_CombinedStandardAndElemental_TriggersTransition()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        var originalMaxHealth = boss.MaxHealth;
        boss.DefensePower = 0;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(50, DamageType.Martial, 100, ElementType.Fire);
        boss.TakeDamage(attack);

        Assert.AreEqual((int)(originalMaxHealth * 0.75), boss.MaxHealth);
        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void TakeDamage_ElementalDamage_SingleTransitionPerAttack()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 10000, ElementType.Fire);
        boss.TakeDamage(attack);

        var phaseCount = boss.ActionItems.Values.Count(a => a.Contains("entered phase"));
        Assert.AreEqual(1, phaseCount);
    }

    // ── Elemental Damage: Defeats Final Phase ──

    [TestMethod]
    public void TakeDamage_ElementalDamage_DefeatsFinalPhase()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 1;

        // Enter phase two.
        var attack = new AttackDamage(1, DamageType.Martial, 100000, ElementType.Fire);
        var firstResult = boss.TakeDamage(attack);
        var secondResult = boss.TakeDamage(attack);

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);

        // Final lethal elemental hit should defeat the boss.
        var result = boss.TakeDamage(attack);

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    [TestMethod]
    public void TakeDamage_CombinedDamage_DefeatsFinalPhase()
    {
        var boss = CreateBossWithElementalProperties(vulnerability: ElementType.Fire);
        boss.DefensePower = 0;

        // Enter phase two.
        var attack = new AttackDamage(100000, DamageType.Martial, 0, null);
        var firstResult = boss.TakeDamage(attack);
        var secondResult = boss.TakeDamage(attack);

        Assert.IsFalse(firstResult.TargetDied);
        Assert.IsFalse(secondResult.TargetDied);

        // Final combined hit should defeat the boss.
        var combinedAttack = new AttackDamage(50000, DamageType.Martial, 50000, ElementType.Fire);

        var result = boss.TakeDamage(combinedAttack);

        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(boss.CurrentHealth <= 0);
    }

    // ── Elemental Damage: Resilience and Phase Transition ──
    [TestMethod]
    public void TakeDamage_ElementalResilience_LethalDamageStillTriggersTransition()
    {
        var boss = CreateBossWithElementalProperties(resilience: ElementType.Fire);
        boss.DefensePower = 1;
        boss.CurrentHealth = 1;

        var attack = new AttackDamage(1, DamageType.Martial, 100, ElementType.Fire);
        boss.TakeDamage(attack);

        // 100 Fire damage halved to 50, plus 1 standard damage = 51 total;
        // health goes from 1 to -50, triggering transition.
        // After transition, health is restored to new max (75% of previous).
        Assert.IsTrue(boss.CurrentHealth > 1);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("entered phase")));
    }

    // ── Elemental Damage: Null Properties Are Neutral ──

    [TestMethod]
    public void TakeDamage_NullResilienceAndVulnerability_IsNeutral()
    {
        var boss = CreateBossWithElementalProperties();
        boss.DefensePower = 1;
        boss.CurrentHealth = boss.MaxHealth;

        var attack = new AttackDamage(1, DamageType.Martial, 10, ElementType.Fire);
        boss.TakeDamage(attack);

        Assert.AreEqual(boss.MaxHealth - 1 - 10, boss.CurrentHealth);
    }
    
    [TestMethod]
    public void PhaseChange_AggressionOverflow_PreservesPhaseStats()
    {
        // Arrange
        var boss = CreateBoss();
        boss.AggressionLevel = int.MaxValue;
        boss.CurrentHealth = 1;

        var originalMaxHealth = boss.MaxHealth;
        var originalAttack = boss.AttackPower;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;
        var originalAggression = boss.AggressionLevel;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        // Assert
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalDefense, boss.DefensePower);
        Assert.AreEqual(originalResistance, boss.Resistance);
        Assert.AreEqual(originalAggression, boss.AggressionLevel);

        Assert.IsTrue(boss.CurrentHealth <= 0);

        Assert.IsFalse(boss.ActionItems.Values.Any(
            a => a.Contains("entered phase 2")));
    }

    [TestMethod]
    public void PhaseChange_DefenseOverflow_PreservesPhaseStats()
    {
        // Arrange
        var boss = CreateBoss();
        boss.DefensePower = int.MaxValue;
        boss.CurrentHealth = 1;

        var originalMaxHealth = boss.MaxHealth;
        var originalAttack = boss.AttackPower;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;
        var originalAggression = boss.AggressionLevel;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        // Assert
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalDefense, boss.DefensePower);
        Assert.AreEqual(originalResistance, boss.Resistance);
        Assert.AreEqual(originalAggression, boss.AggressionLevel);

        Assert.IsTrue(boss.CurrentHealth <= 0);

        Assert.IsFalse(boss.ActionItems.Values.Any(
            a => a.Contains("entered phase 2")));
    }
    
    [TestMethod]
    public void PhaseChange_ResistanceOverflow_PreservesPhaseStats()
    {
        // Arrange
        var boss = CreateBoss();
        boss.Resistance = int.MaxValue;
        boss.CurrentHealth = 1;

        var originalMaxHealth = boss.MaxHealth;
        var originalAttack = boss.AttackPower;
        var originalDefense = boss.DefensePower;
        var originalResistance = boss.Resistance;
        var originalAggression = boss.AggressionLevel;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => boss.ApplyElementalDamage(100, ElementType.Fire));

        // Assert
        Assert.AreEqual(originalMaxHealth, boss.MaxHealth);
        Assert.AreEqual(originalAttack, boss.AttackPower);
        Assert.AreEqual(originalDefense, boss.DefensePower);
        Assert.AreEqual(originalResistance, boss.Resistance);
        Assert.AreEqual(originalAggression, boss.AggressionLevel);

        Assert.IsTrue(boss.CurrentHealth <= 0);

        Assert.IsFalse(boss.ActionItems.Values.Any(
            a => a.Contains("entered phase 2")));
    }
    
    [TestMethod]
    public void SetLevel_InvalidLevel_DoesNotResetPhase()
    {
        // Arrange
        var boss = CreateBoss();

        // Transition from phase 1 to phase 2.
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.IsTrue(boss.ActionItems.Values.Any(
            a => a.Contains("entered phase 2")));

        var phaseTwoMaxHealth = boss.MaxHealth;
        var phaseTwoAttack = boss.AttackPower;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => boss.SetLevel(0));

        // Assert - invalid leveling preserves current phase stats.
        Assert.AreEqual(phaseTwoMaxHealth, boss.MaxHealth);
        Assert.AreEqual(phaseTwoAttack, boss.AttackPower);

        // The next lethal hit should transition to phase 3,
        // not restart phase 2.
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.IsTrue(boss.ActionItems.Values.Any(
            a => a.Contains("entered phase 3")));

        Assert.AreEqual(150, boss.MaxHealth);
        Assert.AreEqual(50, boss.AttackPower);
    }

    [TestMethod]
    public void SetLevel_ResetsBaseStatsForNewEncounter()
    {
        // Arrange
        var boss = CreateBoss();

        // Move to phase 2 so the boss already has phase history.
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        Assert.AreEqual(225, boss.MaxHealth);
        Assert.AreEqual(75, boss.AttackPower);

        // Act - initialize a new encounter at level 2.
        boss.SetLevel(2);

        var newBaseHealth = boss.MaxHealth;
        var newBaseAttack = boss.AttackPower;

        Assert.AreEqual(2, boss.Level);
        Assert.AreEqual(newBaseHealth, boss.CurrentHealth);

        // Trigger the first phase change of the new encounter.
        boss.ApplyElementalDamage(100000, ElementType.Fire);

        // Assert - phase 2 uses the NEW base stats.
        Assert.AreEqual(
            (int)(newBaseHealth * 0.75),
            boss.MaxHealth);

        Assert.AreEqual(
            (int)(newBaseAttack * 0.75),
            boss.AttackPower);

        Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth);

        Assert.IsTrue(boss.ActionItems.Values.Any(
            a => a.Contains("entered phase 2")));
    }
    
    [TestMethod]
    public void Attack_NullTarget_ThrowsArgumentNullException()
    {
        // Arrange
        var boss = CreateBoss();

        var originalHealth = boss.CurrentHealth;
        var originalActionCount = boss.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => boss.Attack(null!));

        // Assert
        Assert.AreEqual(originalHealth, boss.CurrentHealth);
        Assert.AreEqual(originalActionCount, boss.ActionItems.Count);
    }
    
    [DataTestMethod]
    [DataRow(1, false, 6)]
    [DataRow(5, false, 50)]
    [DataRow(10, false, 150)]
    [DataRow(10, true, 225)]
    [DataRow(15, false, 300)]
    [DataRow(15, true, 450)]
    [DataRow(20, false, 500)]
    [DataRow(20, true, 750)]
    public void CalculateGoldReward_ValidLevel_ReturnsExpectedReward(
        int level,
        bool bossOnlyFloor,
        int expectedReward)
    {
        var boss = new BossMonster
        {
            Level = level
        };

        var reward = boss.CalculateGoldReward(bossOnlyFloor);

        Assert.AreEqual(expectedReward, reward);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    public void CalculateGoldReward_InvalidLevel_ThrowsException(
        int level)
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
    public void CalculateGoldReward_MaximumLevel_DoesNotOverflow(
        bool bossOnlyFloor)
    {
        // Arrange
        var boss = new BossMonster
        {
            Level = int.MaxValue
        };

        decimal expectedReward = bossOnlyFloor
            ? 6917529037304758266.0M
            : 4611686024869838844.0M;

        // Act
        var result = boss.CalculateGoldReward(bossOnlyFloor);

        // Assert
        Assert.AreEqual(expectedReward, result);
    }
    
    [TestMethod]
    public void TakeDamage_SuccessfulDodge_DoesNotReduceHealth()
    {
        var boss = CreateBoss(0.0);
        boss.DodgeChance = 20;
        var originalHealth = boss.CurrentHealth;

        var attack = new AttackDamage(100, DamageType.Martial, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(originalHealth, boss.CurrentHealth);
        Assert.IsTrue(boss.ActionItems.Values.Any(a => a.Contains("dodged the attack")));
    }

    [TestMethod]
    public void TakeDamage_FailedDodge_ReducesHealth()
    {
        var boss = CreateBoss();
        boss.DodgeChance = 20;
        boss.DefensePower = 0;

        var originalHealth = boss.CurrentHealth;
        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        boss.TakeDamage(attack);

        Assert.AreEqual(originalHealth - 10, boss.CurrentHealth);
        Assert.IsFalse(boss.ActionItems.Values.Any(a => a.Contains("dodged the attack")));
    }
}