using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class MonsterHealTests
{
    private static Monster CreateMonster()
    {
        return new Monster(new Mock<IRandomProvider>(MockBehavior.Strict).Object)
        {
            Name = "Goblin",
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

    private static ActiveEffect CreateFrozenEffect(decimal power, int duration = 3)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            power: power,
            duration: duration);
    }

    [TestMethod]
    public void Heal_Success()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = monster.MaxHealth - 30;

        monster.Heal(20);

        Assert.AreEqual(monster.MaxHealth - 10, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 20 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_HitsMaximum()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = monster.MaxHealth - 10;

        monster.Heal(20);

        Assert.AreEqual(monster.MaxHealth, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 10 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_FrozenReducesHealingReceived()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        monster.ActiveEffectManager.Register(
            CreateFrozenEffect(power: 10));

        monster.Heal(30);

        Assert.AreEqual(120, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("heals for 20")));
    }

    [TestMethod]
    public void Heal_FrozenCanReduceHealingToZero()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        monster.ActiveEffectManager.Register(
            CreateFrozenEffect(power: 30));

        monster.Heal(20);

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("heals for 0")));
    }

    [TestMethod]
    public void Heal_FrozenReductionAppliedBeforeMaxHealthCap()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 190;

        monster.ActiveEffectManager.Register(
            CreateFrozenEffect(power: 10));

        monster.Heal(30);

        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains("heals for 10")));
    }

    [TestMethod]
    public void Heal_RemovingFrozenRestoresNormalHealing()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        var frozen = CreateFrozenEffect(power: 10);
        monster.ActiveEffectManager.Register(frozen);
        monster.ActiveEffectManager.RemoveById(frozen.EffectId);

        monster.Heal(30);

        Assert.AreEqual(130, monster.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(-1.0)]
    [DataRow(-0.25)]
    public void Heal_NegativeAmountThrows(double amount)
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => monster.Heal((decimal)amount));

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    // ── Decimal healing and maximum health ──

    [DataTestMethod]
    [DataRow(0.25, 0)]
    [DataRow(0.49, 0)]
    [DataRow(0.5, 1)]
    [DataRow(1.49, 1)]
    [DataRow(1.5, 2)]
    [DataRow(10.75, 11)]
    public void Heal_FractionalAmount_RoundsMidpointAwayFromZero(double requested, int restored)
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        monster.Heal((decimal)requested);

        Assert.AreEqual(100 + restored, monster.CurrentHealth);
        Assert.AreEqual($"Goblin heals for {restored} health!", monster.ActionItems.Values.Single());
    }

    [DataTestMethod]
    [DataRow(0.5, 0.1, 0)]
    [DataRow(1.0, 0.5, 1)]
    [DataRow(2.75, 1.25, 2)]
    [DataRow(10.5, 0.25, 10)]
    public void Heal_FractionalFrozenReduction_AppliesBeforeRounding(double requested, double reduction, int restored)
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        var frozen = CreateFrozenEffect((decimal)reduction);
        monster.ActiveEffectManager.Register(frozen);

        monster.Heal((decimal)requested);

        Assert.AreEqual(100 + restored, monster.CurrentHealth);
        Assert.AreEqual($"Goblin heals for {restored} health!", monster.ActionItems.Values.Single());
        Assert.AreEqual((decimal)reduction, frozen.Power);
        Assert.AreEqual(3, frozen.RemainingDuration);
    }

    [TestMethod]
    public void Heal_FractionalAmountNearMaximum_RestoresOnlyMissingHealth()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 199;
        monster.ActiveEffectManager.Register(CreateFrozenEffect(0.25M));

        monster.Heal(2.75M);

        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 1 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_ZeroAmount_DoesNotChangeHealth()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        monster.ActiveEffectManager.Register(CreateFrozenEffect(10M));

        monster.Heal(0M);

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 0 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_AtMaximumHealth_DoesNotIncreaseHealth()
    {
        var monster = CreateMonster();

        monster.Heal(20.5M);

        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 0 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_HealthAboveMaximum_DoesNotReduceHealth()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 210;

        monster.Heal(20M);

        Assert.AreEqual(210, monster.CurrentHealth);
        Assert.AreEqual(200, monster.MaxHealth);
        Assert.AreEqual("Goblin heals for 0 health!", monster.ActionItems.Values.Single());
    }

    // ── Active effect interactions ──

    [TestMethod]
    public void Heal_FrozenStrongerEffect_UsesUpdatedPowerWithoutStacking()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        monster.ActiveEffectManager.Register(CreateFrozenEffect(5.25M));
        monster.ActiveEffectManager.Register(CreateFrozenEffect(10.5M));

        monster.Heal(20M);

        Assert.AreEqual(110, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 10 health!", monster.ActionItems.Values.Single());
        Assert.AreEqual(1, monster.ActiveEffectManager.GetByType(ActiveEffectType.ElementalStatus).Count);
    }

    [TestMethod]
    public void Heal_FrozenWeakerEffect_DoesNotReplaceStrongerReduction()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        monster.ActiveEffectManager.Register(CreateFrozenEffect(10M));
        monster.ActiveEffectManager.Register(CreateFrozenEffect(5M));

        monster.Heal(20M);

        Assert.AreEqual(110, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 10 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_ExpiredFrozenEffect_RestoresNormalHealing()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        monster.ActiveEffectManager.Register(CreateFrozenEffect(10M, duration: 1));

        monster.Heal(20M);
        Assert.AreEqual(110, monster.CurrentHealth);

        monster.ActiveEffectManager.TickTurnBased();

        monster.Heal(20M);
        Assert.AreEqual(130, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 20 health!", monster.ActionItems.Values.Last());
    }

    [TestMethod]
    public void Heal_UnrelatedElementalStatuses_DoNotReduceHealing()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        foreach (var status in Enum.GetValues<ElementalStatusEffectType>().Where(s => s != ElementalStatusEffectType.Frozen))
        {
            monster.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus,
                new ElementalStatusEffectKey(status), 10M, 3));
        }

        monster.Heal(20M);

        Assert.AreEqual(120, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 20 health!", monster.ActionItems.Values.Single());
    }

    // ── Validation and numerical limits ──

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Heal_InvalidMaximumHealth_ThrowsWithoutChangingState(int maxHealth)
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        monster.MaxHealth = maxHealth;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => monster.Heal(20M));

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual(maxHealth, monster.MaxHealth);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    [TestMethod]
    public void Heal_MaximumDecimalAmount_ClampsToMissingHealthWithoutOverflow()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;

        monster.Heal(decimal.MaxValue);

        Assert.AreEqual(200, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 100 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_MaximumFrozenPower_BlocksHealingWithoutOverflow()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 100;
        monster.ActiveEffectManager.Register(CreateFrozenEffect(decimal.MaxValue));

        monster.Heal(decimal.MaxValue);

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual("Goblin heals for 0 health!", monster.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_DeficitExceedsIntMaxValue_ClampsRestoredAmountWithoutOverflow()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = int.MinValue;

        monster.Heal(decimal.MaxValue);

        // The deficit is larger than an int, but one healing result is limited to int.MaxValue.
        Assert.AreEqual(-1, monster.CurrentHealth);
        Assert.AreEqual($"Goblin heals for {int.MaxValue} health!", monster.ActionItems.Values.Single());
        Assert.AreEqual(200, monster.MaxHealth);
    }
}