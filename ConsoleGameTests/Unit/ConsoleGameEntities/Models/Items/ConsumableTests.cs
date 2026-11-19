using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Items;

[TestClass]
public class ConsumableTests
{
    private sealed class MockPlayer : Player
    {
        private int HealedAmount { get; set; }

        public MockPlayer(int maxResource = 10)
        {
            MaxHealth = 50;
            CurrentHealth = 50;
            Archetype = new Archetype(maxResource);
        }

        public override void Heal(int regainedHealth)
        {
            HealedAmount += regainedHealth;
            CurrentHealth += regainedHealth; // simulate increase for test
        }

        public override void RecoverResource(int recoveryPower)
        {
            Archetype.RecoverResource(recoveryPower);
        }

        public List<string> Actions { get; } = new();
        public override void AddActionItem(string action) => Actions.Add(action);
    }

    private class MockInventory : Inventory
    {
        public override void RemoveItem(Item item) => Items.Remove(item);
    }

    private class MockItem : Item
    {
        private int RecoveredDurability { get; set; }

        public override void RecoverDurability(int power)
        {
            RecoveredDurability += power;
            Durability += power; // to make assertion pass
        }
    }


    [TestMethod]
    public void Use_ThrowsInvalidTargetException()
    {
        var consumable = new Consumable();
        Assert.ThrowsException<InvalidTargetException>(consumable.Use);
    }

    [TestMethod]
    public void UseOn_Item_WithDurability_RepairsAndConsumes()
    {
        var player = new MockPlayer();
        var inventory = new MockInventory { Player = player };
        var item = new MockItem { Name = "Sword", Inventory = inventory };
        var consumable = new Consumable
        {
            Name = "Repair Kit",
            Power = 5,
            Durability = 1,
            ConsumableType = ConsumableType.Durability,
            Inventory = inventory
        };

        inventory.Items.Add(consumable);

        consumable.UseOn(item);

        Assert.AreEqual(5, item.Durability);
        CollectionAssert.Contains(player.Actions, "Sword has been repaired by 5 durability!");
        CollectionAssert.Contains(player.Actions, "Repair Kit has been used up.");
        CollectionAssert.DoesNotContain(inventory.Items, consumable);
    }

    [TestMethod]
    public void UseOn_Item_WithWrongType_Throws()
    {
        var item = new MockItem();

        var consumable = new Consumable
        {
            Name = "Potion",
            Power = 10,
            Durability = 1,
            ConsumableType = ConsumableType.Health
        };

        Assert.ThrowsException<InvalidTargetException>(
            () => consumable.UseOn(item));

        Assert.AreEqual(1, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Player_HealsAndConsumes()
    {
        var player = new MockPlayer();
        var inventory = new MockInventory { Player = player };
        var consumable = new Consumable
        {
            Name = "Health Potion",
            Power = 20,
            Durability = 1,
            ConsumableType = ConsumableType.Health,
            Inventory = inventory
        };

        inventory.Items.Add(consumable);
        consumable.UseOn(player);

        Assert.AreEqual(70, player.CurrentHealth);
        CollectionAssert.Contains(player.Actions, "Health Potion has been used up.");
        CollectionAssert.DoesNotContain(inventory.Items, consumable);
    }

    [TestMethod]
    public void UseOn_Player_ResourceRecovery_Works()
    {
        var player = new MockPlayer(50);
        player.Archetype.UseResource(40);
        var inventory = new MockInventory { Player = player };
        var consumable = new Consumable
        {
            Name = "Mana Flask",
            Power = 15,
            Durability = 1,
            ConsumableType = ConsumableType.Resource,
            Inventory = inventory
        };

        inventory.Items.Add(consumable);
        consumable.UseOn(player);

        Assert.AreEqual(25, player.Archetype.CurrentResource);
        CollectionAssert.Contains(player.Actions, "Mana Flask has been used up.");
        CollectionAssert.DoesNotContain(inventory.Items, consumable);
    }

    [TestMethod]
    public void UseOn_Player_WithWrongType_Throws()
    {
        var player = new MockPlayer();

        var consumable = new Consumable
        {
            Name = "Wrench",
            Power = 5,
            Durability = 1,
            ConsumableType = ConsumableType.Durability
        };

        Assert.ThrowsException<InvalidTargetException>(
            () => consumable.UseOn(player));

        Assert.AreEqual(1, consumable.Durability);
    }

    [TestMethod]
    public void CalculateValue_ProducesExpectedRange()
    {
        var consumable = new Consumable
        {
            RequiredLevel = 5,
            Durability = 3,
            Power = 10
        };

        consumable.CalculateValue();

        Assert.IsTrue(
            consumable.Value is >= 36.9M and <= 43.4M,
            $"Unexpected consumable value: {consumable.Value}");
    }

    [TestMethod]
    public void CalculateStatsByLevel_SetsDurabilityAndPower()
    {
        var consumable = new Consumable
        {
            RequiredLevel = 5,
            ConsumableType = ConsumableType.Resource
        };

        consumable.CalculateStatsByLevel();

        Assert.AreEqual(3, consumable.Durability);
        Assert.IsTrue(consumable.Power is >= 10 and <= 20);
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health, 40, 10)]
    [DataRow(ConsumableType.Durability, 15, 10)]
    [DataRow(ConsumableType.Resource, 30, 10)]
    public void CalculateLevelByStats_Works(ConsumableType type, int power, int expectedLevel)
    {
        var consumable = new Consumable
        {
            Power = power,
            ConsumableType = type
        };

        consumable.CalculateLevelByStats();

        Assert.AreEqual(expectedLevel, consumable.RequiredLevel);
    }

    [TestMethod]
    public void UseOn_Item_AtMaximumDurability_DoesNotExceedMaximum()
    {
        var item = new Item { Name = "Sword", Durability = 100 };
        var consumable = new Consumable
        {
            Name = "Repair Kit",
            Power = 10,
            Durability = 2,
            ConsumableType = ConsumableType.Durability
        };

        consumable.UseOn(item);

        Assert.AreEqual(100, item.Durability);
        Assert.AreEqual(1, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Item_WithWrongType_DoesNotConsumeConsumable()
    {
        var item = new Item();
        var consumable = new Consumable
        {
            Name = "Health Potion",
            Durability = 2,
            ConsumableType = ConsumableType.Health
        };

        Assert.ThrowsException<InvalidTargetException>(() => consumable.UseOn(item));

        Assert.AreEqual(2, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Item_ExhaustedConsumable_ThrowsWithoutRepairing()
    {
        var item = new Item
        {
            Name = "Sword",
            Durability = 50
        };

        var consumable = new Consumable
        {
            Power = 10,
            Durability = 0,
            ConsumableType = ConsumableType.Durability
        };

        Assert.ThrowsException<ItemDurabilityException>(() => consumable.UseOn(item));

        Assert.AreEqual(50, item.Durability);
        Assert.AreEqual(0, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Player_ExhaustedConsumable_ThrowsWithoutHealing()
    {
        var player = new MockPlayer();

        var consumable = new Consumable
        {
            Power = 20,
            Durability = 0,
            ConsumableType = ConsumableType.Health
        };

        var originalHealth = player.CurrentHealth;

        Assert.ThrowsException<ItemDurabilityException>(() => consumable.UseOn(player));

        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(0, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Item_NegativePower_ThrowsWithoutConsuming()
    {
        var item = new Item { Durability = 50 };

        var consumable = new Consumable
        {
            Power = -5,
            Durability = 2,
            ConsumableType = ConsumableType.Durability
        };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => consumable.UseOn(item));

        Assert.AreEqual(50, item.Durability);
        Assert.AreEqual(2, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Player_NegativePower_ThrowsWithoutConsuming()
    {
        var player = new MockPlayer();

        var consumable = new Consumable
        {
            Power = -10,
            Durability = 2,
            ConsumableType = ConsumableType.Health
        };

        var originalHealth = player.CurrentHealth;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => consumable.UseOn(player));

        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(2, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Item_RepairFailure_DoesNotConsumeConsumable()
    {
        var item = new Item
        {
            Durability = 50
        };

        var consumable = new Consumable
        {
            Power = -5,
            Durability = 2,
            ConsumableType = ConsumableType.Durability
        };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => consumable.UseOn(item));

        Assert.AreEqual(50, item.Durability);
        Assert.AreEqual(2, consumable.Durability);
    }
}