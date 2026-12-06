using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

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

    private static ActiveEffect CreateBlindedEffect(int power)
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
    public void TakeDamage_Blinded_CombinedDamage_OddBonus_GivesExtraPointToStandard()
    {
        var monster = CreateMonster();
        monster.DefensePower = 0;
        monster.ActiveEffectManager.Register(CreateBlindedEffect(5));

        var attack = new AttackDamage(10, DamageType.Martial, 8, ElementType.Fire);

        var result = monster.TakeDamage(attack);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(13, result.FinalStandardDamage);
        Assert.AreEqual(10, result.FinalElementalDamage);
        Assert.AreEqual(177, monster.CurrentHealth);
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

        // Standard: 1 + 3 = 4, reduced by Resistance 30 to minimum 1.
        // Elemental: 8 + 2 = 10, then Fire resilience halves it to 5.
        // Total: 1 + 5 = 6.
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
        int power)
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

        var expectedHealth = (int)Math.Max(
            int.MinValue,
            200L - (long)result.FinalStandardDamage
                 - result.FinalElementalDamage);
        Assert.AreEqual(expectedHealth, monster.CurrentHealth);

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
            CreateBlindedEffect(int.MaxValue));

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
        monster.DodgeChance = 20;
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
        monster.DodgeChance = 20;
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
        monster.DodgeChance = 20;
        monster.DefensePower = 0;

        var attack = new AttackDamage(10, DamageType.Martial, 0, null);

        Assert.IsFalse(monster.MoreMartialDamageTaken());

        var result = monster.TakeDamage(attack);

        Assert.IsTrue(result.IsDodged);
        Assert.IsFalse(monster.MoreMartialDamageTaken());
        Assert.AreEqual(200, monster.CurrentHealth);
    }
}