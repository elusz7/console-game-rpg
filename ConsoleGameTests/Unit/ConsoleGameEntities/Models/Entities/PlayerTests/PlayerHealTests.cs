using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities.PlayerTests;

[TestClass]
public class PlayerHealTests
{
    private static Player CreatePlayer()
    {
        var player = new Player
        {
            CurrentHealth = 100,
            MaxHealth = 100,
            DodgeChance = 0
        };

        var archetype = new Archetype(10)
        {
            Name = "Test",
            ArchetypeType = ArchetypeType.Martial,
            AttackMultiplier = 1.5m,
            MagicMultiplier = 1.2m,
            DefenseMultiplier = 1.0m,
            ResistanceMultiplier = 0.5m,
            SpeedMultiplier = 2.0m,
            ResourceMultiplier = 3.0m,
            ResourceName = "Energy",
            RecoveryGrowth = 1,
            HealthBase = 10
        };

        var inventory = new Inventory
        {
            Id = 1,
            Gold = 100,
            Capacity = 36.2M,
            Items = []
        };

        player.Archetype = archetype;
        player.Inventory = inventory;
        inventory.Player = player;

        return player;
    }

    private static ActiveEffect CreateFrozenEffect(int power)
    {
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            power: power,
            duration: 3);
    }
    
    [TestMethod]
    public void Heal_HealthAboveMaximum_DoesNotReduceHealth()
    {
        // Arrange
        var player = CreatePlayer();
        player.CurrentHealth = 120;
        player.MaxHealth = 100;

        // Act
        player.Heal(30);

        // Assert
        Assert.AreEqual(120, player.CurrentHealth);

        Assert.IsTrue(player.ActionItems.Values.Any(
            action => action.Contains(
                "You healed for 0 health! [120 / 100]")));
    }

    [TestMethod]
    public void Heal_HealthRestored()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        player.Heal(30);

        Assert.AreEqual(80, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("healed for 30")));
    }

    [TestMethod]
    public void Heal_HealthDoesNotExceedMax()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 90;

        player.Heal(30);

        Assert.AreEqual(player.CurrentHealth, player.MaxHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("healed for 10")));
    }

    [TestMethod]
    public void Heal_FrozenReducesHealingReceived()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        player.ActiveEffectManager.Register(
            CreateFrozenEffect(power: 10));

        player.Heal(30);

        Assert.AreEqual(70, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("healed for 20")));
    }
    
    [TestMethod]
    public void Heal_FrozenCanReduceHealingToZero()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        player.ActiveEffectManager.Register(
            CreateFrozenEffect(power: 30));

        player.Heal(20);

        Assert.AreEqual(50, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("healed for 0")));
    }
    
    [TestMethod]
    public void Heal_FrozenReductionAppliedBeforeMaxHealthCap()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 90;

        player.ActiveEffectManager.Register(
            CreateFrozenEffect(power: 10));

        player.Heal(30);

        Assert.AreEqual(100, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("healed for 10")));
    }
    
    [TestMethod]
    public void Heal_RemovingFrozenRestoresNormalHealing()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        var frozen = CreateFrozenEffect(power: 10);
        player.ActiveEffectManager.Register(frozen);
        player.ActiveEffectManager.RemoveById(frozen.EffectId);

        player.Heal(30);

        Assert.AreEqual(80, player.CurrentHealth);
    }
    
    [TestMethod]
    public void Heal_NegativeAmountThrows()
    {
        var player = CreatePlayer();

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => player.Heal(-1));
        Assert.AreEqual("requested", exception.ParamName);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActionItems.Count);
    }
    
    [TestMethod]
    public void Heal_AtMaxHealthDoesNotIncreaseHealth()
    {
        var player = CreatePlayer();

        player.Heal(30);

        Assert.AreEqual(100, player.CurrentHealth);
        Assert.IsTrue(player.ActionItems.Values.Any(a => a.Contains("healed for 0")));
    }

    [TestMethod]
    public void Heal_ZeroAmount_ReportsNoHealing()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        player.Heal(0);

        Assert.AreEqual(50, player.CurrentHealth);
        Assert.AreEqual("You healed for 0 health! [50 / 100]", player.ActionItems.Values.Single());
    }

    [DataTestMethod]
    [DataRow(49, 0)]
    [DataRow(50, 1)]
    [DataRow(149, 1)]
    [DataRow(150, 2)]
    public void Heal_FractionalAmount_RoundsAwayFromZero(int hundredths, int expectedHealing)
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;

        player.Heal(hundredths / 100M);

        Assert.AreEqual(50 + expectedHealing, player.CurrentHealth);
        Assert.AreEqual($"You healed for {expectedHealing} health! [{player.CurrentHealth} / 100]", player.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_FrozenReduction_PrecedesFractionalRounding()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 50;
        player.ActiveEffectManager.Register(CreateFrozenEffect(10));

        player.Heal(10.5M);

        Assert.AreEqual(51, player.CurrentHealth);
        Assert.AreEqual("You healed for 1 health! [51 / 100]", player.ActionItems.Values.Single());
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Heal_InvalidMaximumHealth_ThrowsWithoutMutation(int maximumHealth)
    {
        var player = CreatePlayer();
        player.MaxHealth = maximumHealth;
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => player.Heal(10));

        Assert.AreEqual("maximumHealth", exception.ParamName);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [TestMethod]
    public void Heal_VeryLargeRequest_CapsAtMaximumHealth()
    {
        var player = CreatePlayer();
        player.CurrentHealth = 1;
        player.MaxHealth = int.MaxValue;

        player.Heal(decimal.MaxValue);

        Assert.AreEqual(int.MaxValue, player.CurrentHealth);
        Assert.AreEqual($"You healed for {int.MaxValue - 1} health! [{int.MaxValue} / {int.MaxValue}]", player.ActionItems.Values.Single());
    }

    [TestMethod]
    public void Heal_ExtremeHealthDeficit_ClampsRestoredAmountWithoutOverflow()
    {
        var player = CreatePlayer();
        player.CurrentHealth = int.MinValue;
        player.MaxHealth = int.MaxValue;

        player.Heal(decimal.MaxValue);

        Assert.AreEqual(-1, player.CurrentHealth);
        Assert.AreEqual($"You healed for {int.MaxValue} health! [-1 / {int.MaxValue}]", player.ActionItems.Values.Single());
    }
}
