using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class MonsterTakeDamageTests
{
    private static Monster CreateMonster(double randomRoll = 0.99)
    {
        var randomProviderMock = new Mock<IRandomProvider>();

        randomProviderMock.Setup(r => r.NextDouble()).Returns(randomRoll);
        randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => (int)(randomRoll * max));
        randomProviderMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => min + (int)(randomRoll * (max - min)));

        return new Monster(randomProviderMock.Object)
        {
            Level = 1,
            AttackPower = 100,
            DefensePower = 50,
            Resistance = 30,
            AggressionLevel = 10,
            MaxHealth = 200,
            CurrentHealth = 200,
            DodgeChance = 0
        };
    }

    private static ActiveEffect CreateBlindedEffect(decimal power)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Blinded),
            power: power,
            duration: 3);
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_ReducesHealth()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.CurrentHealth = monster.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(monster.MaxHealth - 10, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 10 damage")));
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_DefenseReducesDamage()
    {
        var monster = CreateMonster();
        monster.DefensePower = 5;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        var result = monster.TakeDamage(attack);

        Assert.IsFalse(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(5, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(monster.MaxHealth - 5, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 5 damage")));
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_DefenseGreaterThanDamage()
    {
        var monster = CreateMonster();
        monster.DefensePower = 12;
        monster.CurrentHealth = monster.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(monster.MaxHealth - 1, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 1 damage")));
    }

    [TestMethod]
    public void TakeDamage_MagicalDamage_ReducesHealth()
    {
        var monster = CreateMonster();
        monster.Resistance = 0;
        monster.CurrentHealth = monster.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(monster.MaxHealth - 10, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 10 damage")));
    }

    [TestMethod]
    public void TakeDamage_MagicalDamage_ResistanceReducesDamage()
    {
        var monster = CreateMonster();

        monster.Resistance = 5;
        monster.CurrentHealth = monster.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(monster.MaxHealth - 5, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 5 damage")));
    }

    [TestMethod]
    public void TakeDamage_MagicalDamage_ResistanceGreaterThanDamage()
    {
        var monster = CreateMonster();
        monster.Resistance = 12;
        monster.CurrentHealth = monster.MaxHealth;

        var attack = new AttackDamage(10, DamageType.Magical, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(monster.MaxHealth - 1, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 1 damage")));
    }

    [TestMethod]
    public void TakeDamage_MonsterDies()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 1;

        var attack = new AttackDamage(1000, DamageType.Magical, 0, null);

        var result = monster.TakeDamage(attack);

        Assert.IsTrue(result.TargetDied);
        Assert.AreEqual(-969, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("is now dead")));
    }

    [TestMethod]
    public void TakeDamage_Blinded_StandardDamageOnly_AppliesEntireBonusToStandard()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.CurrentHealth = monster.MaxHealth;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(185, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 15 damage")));
    }

    [TestMethod]
    public void TakeDamage_Blinded_ElementalDamageOnly_AppliesEntireBonusToElemental()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = monster.MaxHealth;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(0, DamageType.Magical, 8, ElementType.Fire);
        monster.TakeDamage(attack);

        // Fire has no matching vulnerability or resilience by default.
        Assert.AreEqual(187, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("takes 13 Fire damage")));
    }

    [TestMethod]
    public void TakeDamage_Blinded_CombinedDamage_EvenBonus_SplitsEvenly()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.CurrentHealth = monster.MaxHealth;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(6));

        var attack = new AttackDamage(10, DamageType.Martial, 8, ElementType.Fire);
        monster.TakeDamage(attack);

        // Standard: 10 + 3 = 13.
        // Elemental: 8 + 3 = 11.
        Assert.AreEqual(176, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_CombinedDamage_OddBonus_SplitsEvenlyBeforeRounding()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(10, DamageType.Martial, 8, ElementType.Fire);

        var result = monster.TakeDamage(attack);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(12.5M, result.IncomingStandardDamage);
        Assert.AreEqual(10.5M, result.IncomingElementalDamage);
        Assert.AreEqual(13, result.FinalStandardDamage);
        Assert.AreEqual(11, result.FinalElementalDamage);
        Assert.AreEqual(176, monster.CurrentHealth);
        Assert.AreEqual(10M, attack.StandardDamage);
        Assert.AreEqual(8M, attack.ElementalDamage);
    }

    [TestMethod]
    public void TakeDamage_Blinded_StandardDamage_AppliesDefenseAfterBonus()
    {
        var monster = CreateMonster();
        monster.DefensePower = 8;
        monster.CurrentHealth = monster.MaxHealth;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        // 10 + 5 - 8 = 7.
        Assert.AreEqual(193, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_ElementalDamage_AppliesResilienceAfterBonus()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.CurrentHealth = monster.MaxHealth;
        monster.Resilience = ElementType.Fire;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(1, DamageType.Magical, 8, ElementType.Fire);
        monster.TakeDamage(attack);

        // Standard: 1 + 2.5 = 3.5, reduced by Resistance 30 to minimum 1.
        // Elemental: 8 + 2.5 = 10.5, then Fire resilience halves it to 5.25.
        // Final elemental damage rounds to 5; total damage is 6.
        Assert.AreEqual(194, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_OtherElementalStatuses_DoNotApplyBlindedBonus()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.CurrentHealth = monster.MaxHealth;

        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred),
            power: 5,
            duration: 3));

        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Shocked),
            power: 5,
            duration: 3));

        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            power: 5,
            duration: 3));

        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Snared),
            power: 5,
            duration: 3));

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(190, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Blinded_RemovedBeforeAttack_AppliesNoBonus()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.CurrentHealth = monster.MaxHealth;

        var blindedEffect = CreateBlindedEffect(5);
        monster.ActiveEffectManager.Register(blindedEffect);
        monster.ActiveEffectManager.RemoveById(blindedEffect.EffectId);

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        Assert.AreEqual(190, monster.CurrentHealth);
    }

    private static ActiveEffect CreateStatusEffect(
        ElementalStatusEffectType status,
        decimal power)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(status),
            power,
            duration: 3);
    }

    [TestMethod]
    public void TakeDamage_Charred_ReducesEffectiveDefense_IncreasesDamageTaken()
    {
        var monster = CreateMonster();
        monster.DefensePower = 10;
        monster.CurrentHealth = monster.MaxHealth;

        monster.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Charred, 5));

        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        monster.TakeDamage(attack);

        // Defense: 10 - 5 Charred = 5.
        // Damage: 20 - 5 = 15.
        Assert.AreEqual(monster.MaxHealth - 15, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_Shocked_ReducesEffectiveResistance_IncreasesDamageTaken()
    {
        var monster = CreateMonster();
        monster.Resistance = 10;
        monster.CurrentHealth = monster.MaxHealth;

        monster.ActiveEffectManager.Register(
            CreateStatusEffect(ElementalStatusEffectType.Shocked, 5));

        var attack = new AttackDamage(20, DamageType.Magical, 0, null);
        monster.TakeDamage(attack);

        // Resistance: 10 - 5 Shocked = 5.
        // Damage: 20 - 5 = 15.
        Assert.AreEqual(monster.MaxHealth - 15, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_CombinedDamageExceedsIntMaxValue_CalculatesHealthSafely()
    {
        // Arrange
        var monster = CreateMonster();
        monster.CurrentHealth = 200;
        monster.DefensePower = 0;


        var attack = new AttackDamage(
            10,
            DamageType.Martial,
            int.MaxValue,
            ElementType.Fire);

        // Act
        var result = monster.TakeDamage(attack);

        // Assert
        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        Assert.AreEqual(-2147483457, monster.CurrentHealth);

        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void TakeDamage_HealthUnderflow_ClampsToIntMinValue()
    {
        // Arrange
        var monster = CreateMonster();
        monster.CurrentHealth = int.MinValue + 5;
        monster.DefensePower = 0;


        var attack = new AttackDamage(
            10,
            DamageType.Martial,
            0,
            null);

        // Act
        var result = monster.TakeDamage(attack);

        // Assert
        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.AreEqual(int.MinValue, monster.CurrentHealth);
        Assert.IsTrue(result.TargetDied);
    }

    [TestMethod]
    public void TakeDamage_BlindedBonusOverflow_DoesNotModifyHealth()
    {
        // Arrange
        var monster = CreateMonster();
        monster.CurrentHealth = 200;
        monster.DefensePower = 0;


        monster.ActiveEffectManager.Register(
            CreateBlindedEffect(decimal.MaxValue));

        var attack = new AttackDamage(
            10,
            DamageType.Martial,
            0,
            null);

        var originalHealth = monster.CurrentHealth;
        var originalActionCount = monster.ActionItems.Count;

        // Act
        Assert.ThrowsException<OverflowException>(() => monster.TakeDamage(attack));

        // Assert
        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.AreEqual(originalActionCount, monster.ActionItems.Count);
        Assert.IsFalse(monster.MoreMartialDamageTaken());
    }

    [TestMethod]
    public void TakeDamage_MartialDamage_IncrementsDamageRecord()
    {
        // Arrange
        var monster = CreateMonster();
        monster.CurrentHealth = monster.MaxHealth;
        monster.DefensePower = 0;


        var attack = new AttackDamage(
            10,
            DamageType.Martial,
            0,
            null);

        Assert.IsFalse(monster.MoreMartialDamageTaken());

        // Act
        var result = monster.TakeDamage(attack);

        // Assert
        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(190, monster.CurrentHealth);
        Assert.IsTrue(monster.MoreMartialDamageTaken());
    }

    [TestMethod]
    public void TakeDamage_MagicalDamage_IncrementsDamageRecord()
    {
        // Arrange
        var monster = CreateMonster();
        monster.CurrentHealth = monster.MaxHealth;
        monster.DefensePower = 0;
        monster.Resistance = 0;


        var martialAttack = new AttackDamage(
            10,
            DamageType.Martial,
            0,
            null);

        var magicalAttack = new AttackDamage(
            10,
            DamageType.Magical,
            0,
            null);

        // Establish a Martial advantage: Martial = 1, Magical = 0.
        monster.TakeDamage(martialAttack);

        Assert.IsTrue(monster.MoreMartialDamageTaken());

        // Act
        var result = monster.TakeDamage(magicalAttack);

        // Assert
        Assert.IsFalse(result.IsDodged);

        // Martial = 1, Magical = 1.
        Assert.IsFalse(monster.MoreMartialDamageTaken());
        Assert.AreEqual(180, monster.CurrentHealth);

        // A second Magical hit should keep Martial from being dominant.
        monster.TakeDamage(magicalAttack);

        // Martial = 1, Magical = 2.
        Assert.IsFalse(monster.MoreMartialDamageTaken());
        Assert.AreEqual(170, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_SuccessfulDodge_DoesNotReduceHealth()
    {
        var monster = CreateMonster(0.0);
        monster.DodgeChance = 0.20M;
        monster.DefensePower = 0;

        var originalHealth = monster.CurrentHealth;
        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        var result = monster.TakeDamage(attack);

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(originalHealth, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("dodged the attack")));
    }

    [TestMethod]
    public void TakeDamage_CombinedDamageDodged_PreventsStandardAndElementalDamage()
    {
        var monster = CreateMonster(0.0);
        monster.DodgeChance = 0.20M;
        monster.DefensePower = 0;

        var attack = new AttackDamage(10, DamageType.Martial, 20, ElementType.Fire);

        var result = monster.TakeDamage(attack);

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(200, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_DodgedMartialAttack_DoesNotIncrementDamageRecord()
    {
        var monster = CreateMonster(0.0);
        monster.DodgeChance = 0.20M;
        monster.DefensePower = 0;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        Assert.IsFalse(monster.MoreMartialDamageTaken());

        var result = monster.TakeDamage(attack);

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(monster.MoreMartialDamageTaken());
        Assert.AreEqual(200, monster.CurrentHealth);
    }

    ///
    /// DECIMAL DAMAGE AND EFFECTIVE MITIGATION
    ///

    [DataTestMethod]
    [DataRow(DamageType.Martial, 8)]
    [DataRow(DamageType.Magical, 4)]
    [DataRow(DamageType.Hybrid, 7)]
    public void TakeDamage_FractionalMitigation_UsesAppropriateDefenseAndRoundsAtEnd(DamageType damageType, int expectedDamage)
    {
        var monster = CreateMonster();
        monster.DefensePower = 2.75M;
        monster.Resistance = 6.5M;

        var result = monster.TakeDamage(new AttackDamage(10.25M, damageType, 0M, null));

        Assert.AreEqual(10.25M, result.IncomingStandardDamage);
        Assert.AreEqual(damageType, result.StandardDamageType);
        Assert.AreEqual(expectedDamage, result.FinalStandardDamage);
        Assert.AreEqual(200 - expectedDamage, monster.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
    }

    [DataTestMethod]
    [DataRow(false, 7)]
    [DataRow(true, 4)]
    public void TakeDamage_HybridDamage_UsesHalfOfGreaterEffectiveMitigation(bool defenseDominant, int expectedDamage)
    {
        var monster = CreateMonster();
        monster.DefensePower = defenseDominant ? 12M : 2M;
        monster.Resistance = defenseDominant ? 2M : 6M;

        var result = monster.TakeDamage(new AttackDamage(10M, DamageType.Hybrid, 0M, null));

        Assert.AreEqual(expectedDamage, result.FinalStandardDamage);
        Assert.AreEqual(200 - expectedDamage, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_SupportAndElementalModifiers_UseEffectiveDefense()
    {
        var monster = CreateMonster();
        monster.DefensePower = 10.5M;

        var skill = new SupportSkill { StatAffected = StatType.Defense, SupportEffect = SupportEffectType.Boost };
        monster.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill), 4.25M, 3, sourceSkill: skill));
        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Charred, 2.5M));

        var result = monster.TakeDamage(new AttackDamage(20.75M, DamageType.Martial, 0M, null));

        // Effective defense: 10.5 + 4.25 - 2.5 = 12.25. Damage: 8.5 -> 9.
        Assert.AreEqual(20.75M, result.IncomingStandardDamage);
        Assert.AreEqual(9, result.FinalStandardDamage);
        Assert.AreEqual(191, monster.CurrentHealth);
        Assert.AreEqual(10.5M, monster.DefensePower);
    }

    [TestMethod]
    public void TakeDamage_FractionalBlindedBonus_IsAppliedBeforeMitigationAndRounding()
    {
        var monster = CreateMonster();
        monster.DefensePower = 2.25M;
        monster.Vulnerability = ElementType.Fire;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(2.5M));

        var attack = new AttackDamage(10M, DamageType.Martial, 4.25M, ElementType.Fire);
        var result = monster.TakeDamage(attack);

        // Standard: 11.25 - 2.25 = 9. Elemental: 5.5 * 1.5 = 8.25 -> 8.
        Assert.AreEqual(11.25M, result.IncomingStandardDamage);
        Assert.AreEqual(5.5M, result.IncomingElementalDamage);
        Assert.AreEqual(9, result.FinalStandardDamage);
        Assert.AreEqual(8, result.FinalElementalDamage);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.AreEqual(183, monster.CurrentHealth);
        Assert.AreEqual(10M, attack.StandardDamage);
        Assert.AreEqual(4.25M, attack.ElementalDamage);
    }

    [TestMethod]
    public void TakeDamage_ElementalResilience_FractionalDamageRoundsToZero_LogsNegation()
    {
        var monster = CreateMonster();
        monster.Resilience = ElementType.Fire;

        var result = monster.TakeDamage(new AttackDamage(0M, DamageType.Magical, 0.75M, ElementType.Fire));

        Assert.AreEqual(0M, result.IncomingStandardDamage);
        Assert.AreEqual(0.75M, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.IsFalse(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("shrugs off the Fire damage")));
    }

    [TestMethod]
    public void TakeDamage_ElementalOnly_VulnerabilityRoundsMidpointAwayFromZero()
    {
        var monster = CreateMonster();
        monster.Vulnerability = ElementType.Fire;

        var result = monster.TakeDamage(new AttackDamage(0M, DamageType.Magical, 7M, ElementType.Fire));

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(11, result.FinalElementalDamage);
        Assert.AreEqual(189, monster.CurrentHealth);
        Assert.IsFalse(result.TargetDied);
    }

    ///
    /// DAMAGE BOUNDS AND VALIDATION
    ///

    [TestMethod]
    public void TakeDamage_BlindedBonusExceedsIntMaxValue_ClampsFinalDamageWithoutOverflow()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0M;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(int.MaxValue));

        var result = monster.TakeDamage(new AttackDamage(10M, DamageType.Martial, 0M, null));

        Assert.AreEqual(2147483657M, result.IncomingStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(-2147483447, monster.CurrentHealth);
        Assert.IsTrue(result.TargetDied);
        Assert.IsTrue(monster.MoreMartialDamageTaken());
    }

    [TestMethod]
    public void TakeDamage_NullAttack_ThrowsWithoutChangingState()
    {
        var monster = CreateMonster();

        Assert.ThrowsException<ArgumentNullException>(() => monster.TakeDamage(null!));

        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual(0, monster.ActionItems.Count);
        Assert.IsFalse(monster.MoreMartialDamageTaken());
    }

    [TestMethod]
    public void TakeDamage_InvalidAttack_ThrowsWithoutChangingState()
    {
        var monster = CreateMonster();
        var invalidAttacks = new[]
        {
            new AttackDamage(-0.5M, DamageType.Martial, 0M, null),
            new AttackDamage(10M, DamageType.Martial, -0.5M, ElementType.Fire),
            new AttackDamage(0M, DamageType.Martial, 0M, null),
            new AttackDamage(10M, (DamageType)999, 0M, null),
            new AttackDamage(10M, DamageType.Martial, 1M, null),
            new AttackDamage(10M, DamageType.Martial, 1M, (ElementType)999)
        };

        foreach (var attack in invalidAttacks)
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => monster.TakeDamage(attack));

            Assert.AreEqual(200, monster.CurrentHealth);
            Assert.AreEqual(0, monster.ActionItems.Count);
            Assert.IsFalse(monster.MoreMartialDamageTaken());
        }
    }

    [DataTestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    public void TakeDamage_InvalidDodgeRoll_ThrowsWithoutChangingState(double roll)
    {
        var monster = CreateMonster(roll);

        Assert.ThrowsException<InvalidOperationException>(() =>
            monster.TakeDamage(new AttackDamage(10M, DamageType.Martial, 0M, null)));

        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual(0, monster.ActionItems.Count);
        Assert.IsFalse(monster.MoreMartialDamageTaken());
    }

    ///
    /// EFFECTIVE DODGE AND DAMAGE HISTORY
    ///

    [DataTestMethod]
    [DataRow(0.1499, true)]
    [DataRow(0.15, false)]
    public void TakeDamage_EffectiveDodgeChance_UsesBaseChancePlusSpeed(double roll, bool expectedDodge)
    {
        var monster = CreateMonster(roll);
        monster.DodgeChance = 0.05M;
        monster.AggressionLevel = 10M;
        monster.DefensePower = 0M;

        var result = monster.TakeDamage(new AttackDamage(10M, DamageType.Martial, 0M, null));

        Assert.AreEqual(expectedDodge, result.IsDodged);
        Assert.AreEqual(expectedDodge ? 200 : 190, monster.CurrentHealth);
        Assert.AreEqual(!expectedDodge, monster.MoreMartialDamageTaken());
    }

    [TestMethod]
    public void TakeDamage_Snared_ReducesEffectiveDodgeChance()
    {
        var monster = CreateMonster(0.12);
        monster.DodgeChance = 0.05M;
        monster.AggressionLevel = 10M;
        monster.DefensePower = 0M;

        var attack = new AttackDamage(10M, DamageType.Martial, 0M, null);

        Assert.IsTrue(monster.TakeDamage(attack).IsDodged);

        monster.ActiveEffectManager.Register(CreateStatusEffect(ElementalStatusEffectType.Snared, 4M));

        Assert.IsFalse(monster.TakeDamage(attack).IsDodged);
        Assert.AreEqual(190, monster.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(0.329, true)]
    [DataRow(0.33, false)]
    public void TakeDamage_EffectiveDodgeChanceAboveCap_ClampsTo33Percent(double roll, bool expectedDodge)
    {
        var monster = CreateMonster(roll);
        monster.DodgeChance = 0.30M;
        monster.AggressionLevel = 10M;
        monster.DefensePower = 0M;

        var result = monster.TakeDamage(new AttackDamage(10M, DamageType.Martial, 0M, null));

        Assert.AreEqual(expectedDodge, result.IsDodged);
        Assert.AreEqual(expectedDodge ? 200 : 190, monster.CurrentHealth);
    }

    [TestMethod]
    public void TakeDamage_DodgedWithBlinded_PreservesAdjustedIncomingDamage()
    {
        var monster = CreateMonster(0.01);
        monster.ActiveEffectManager.Register(CreateBlindedEffect(1.5M));

        var result = monster.TakeDamage(new AttackDamage(10M, DamageType.Hybrid, 5M, ElementType.Fire));

        Assert.AreEqual(10.75M, result.IncomingStandardDamage);
        Assert.AreEqual(5.75M, result.IncomingElementalDamage);
        Assert.AreEqual(DamageType.Hybrid, result.StandardDamageType);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual(1, monster.ActionItems.Count);
    }

    [TestMethod]
    public void TakeDamage_HybridAttack_DoesNotIncrementMartialOrMagicalRecord()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0M;
        monster.Resistance = 0M;

        monster.TakeDamage(new AttackDamage(10M, DamageType.Hybrid, 0M, null));
        Assert.IsFalse(monster.MoreMartialDamageTaken());

        monster.TakeDamage(new AttackDamage(10M, DamageType.Martial, 0M, null));
        Assert.IsTrue(monster.MoreMartialDamageTaken());

        monster.TakeDamage(new AttackDamage(10M, DamageType.Hybrid, 0M, null));
        Assert.IsTrue(monster.MoreMartialDamageTaken());

        monster.TakeDamage(new AttackDamage(10M, DamageType.Magical, 0M, null));
        Assert.IsFalse(monster.MoreMartialDamageTaken());
        Assert.AreEqual(160, monster.CurrentHealth);
    }
}