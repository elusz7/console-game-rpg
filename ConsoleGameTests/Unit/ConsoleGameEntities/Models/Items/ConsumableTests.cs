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

        public override void Heal(decimal regainedHealth)
        {
            HealedAmount += (int)regainedHealth;
            CurrentHealth += (int)regainedHealth; // simulate increase for test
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

    private static Consumable CreateRepairConsumable(int power = 5, int durability = 3)
    {
        return new Consumable
        {
            Name = "Repair Kit",
            Power = power,
            Durability = durability,
            ConsumableType = ConsumableType.Durability
        };
    }
    
    [TestMethod]
    public void Use_ThrowsInvalidTargetException()
    {
        var consumable = new Consumable();
        Assert.ThrowsException<InvalidTargetException>(consumable.Use);
    }

    [TestMethod]
    public void UseOn_Weapon_WithDurability_RepairsAndConsumes()
    {
        var player = new MockPlayer();
        var inventory = new MockInventory { Player = player };

        var weapon = new Weapon
        {
            Name = "Sword",
            Durability = 20,
            Inventory = inventory
        };

        var consumable = CreateRepairConsumable(power: 5, durability: 1);
        consumable.Inventory = inventory;

        inventory.Items.Add(consumable);

        consumable.UseOn(weapon);

        Assert.AreEqual(25, weapon.Durability);
        Assert.AreEqual(0, consumable.Durability);

        CollectionAssert.Contains(player.Actions, "Sword has been repaired by 5 durability!");
        CollectionAssert.Contains(player.Actions, "Repair Kit has been used up.");
        CollectionAssert.DoesNotContain(inventory.Items, consumable);
    }
    
    [TestMethod]
    public void UseOn_Armor_WithDurability_RepairsAndConsumes()
    {
        var armor = new Armor { Durability = 20 };
        var consumable = CreateRepairConsumable(power: 10, durability: 3);

        consumable.UseOn(armor);

        Assert.AreEqual(30, armor.Durability);
        Assert.AreEqual(2, consumable.Durability);
    }
    
    [DataTestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    public void UseOn_Equipment_WithWrongConsumableType_ThrowsWithoutConsuming(ConsumableType type)
    {
        var weapon = new Weapon { Durability = 25 };

        var consumable = new Consumable
        {
            Power = 10,
            Durability = 2,
            ConsumableType = type
        };

        Assert.ThrowsException<InvalidTargetException>(() => consumable.UseOn(weapon));

        Assert.AreEqual(25, weapon.Durability);
        Assert.AreEqual(2, consumable.Durability);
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

    [DataTestMethod]
    [DataRow(45, 10)]
    [DataRow(49, 5)]
    [DataRow(49, int.MaxValue)]
    public void UseOn_Equipment_RepairExceedsMaximum_ClampsTo50(int durability, int power)
    {
        var weapon = new Weapon { Durability = durability };
        var consumable = CreateRepairConsumable(power: power, durability: 2);

        consumable.UseOn(weapon);

        Assert.AreEqual(50, weapon.Durability);
        Assert.AreEqual(1, consumable.Durability);
    }
    
    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UseOn_FullDurabilityEquipment_ThrowsWithoutConsuming(bool isWeapon)
    {
        Item item = isWeapon ? new Weapon() : new Armor();
        item.Durability = 50;

        var consumable = CreateRepairConsumable(durability: 2);

        Assert.ThrowsException<ItemDurabilityException>(() => consumable.UseOn(item));

        Assert.AreEqual(50, item.Durability);
        Assert.AreEqual(2, consumable.Durability);
    }
    
    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UseOn_BrokenEquipment_ThrowsWithoutConsuming(bool isWeapon)
    {
        Item item = isWeapon ? new Weapon() : new Armor();
        item.Durability = 0;

        var consumable = CreateRepairConsumable(power: 50, durability: 2);

        Assert.ThrowsException<ItemDurabilityException>(() => consumable.UseOn(item));

        Assert.AreEqual(0, item.Durability);
        Assert.AreEqual(2, consumable.Durability);
    }
    
    [TestMethod]
    public void UseOn_OtherConsumable_ThrowsWithoutConsuming()
    {
        var target = new Consumable { Durability = 1 };
        var consumable = CreateRepairConsumable();

        Assert.ThrowsException<InvalidTargetException>(() => consumable.UseOn(target));

        Assert.AreEqual(1, target.Durability);
        Assert.AreEqual(3, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_Valuable_ThrowsWithoutConsuming()
    {
        var valuable = new Valuable { Durability = 1 };
        var consumable = CreateRepairConsumable();

        Assert.ThrowsException<InvalidTargetException>(() => consumable.UseOn(valuable));

        Assert.AreEqual(1, valuable.Durability);
        Assert.AreEqual(3, consumable.Durability);
    }

    [TestMethod]
    public void UseOn_GenericItem_ThrowsWithoutConsuming()
    {
        var item = new Item { Durability = 25 };
        var consumable = CreateRepairConsumable();

        Assert.ThrowsException<InvalidTargetException>(() => consumable.UseOn(item));

        Assert.AreEqual(25, item.Durability);
        Assert.AreEqual(3, consumable.Durability);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void UseOn_Equipment_ExhaustedConsumable_ThrowsWithoutRepairing(int durability)
    {
        var weapon = new Weapon { Durability = 25 };
        var consumable = CreateRepairConsumable(power: 10, durability: durability);

        Assert.ThrowsException<ItemDurabilityException>(() => consumable.UseOn(weapon));

        Assert.AreEqual(25, weapon.Durability);
        Assert.AreEqual(durability, consumable.Durability);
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
    public void UseOn_Equipment_NegativePower_ThrowsWithoutConsuming()
    {
        var weapon = new Weapon { Durability = 25 };
        var consumable = CreateRepairConsumable(power: -5, durability: 2);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => consumable.UseOn(weapon));

        Assert.AreEqual(nameof(Consumable.Power), exception.ParamName);
        Assert.AreEqual(25, weapon.Durability);
        Assert.AreEqual(2, consumable.Durability);
    }
    
    [TestMethod]
    public void UseOn_Equipment_CappedRepair_ReportsActualDurabilityRecovered()
    {
        var player = new MockPlayer();
        var inventory = new MockInventory { Player = player };

        var weapon = new Weapon
        {
            Name = "Sword",
            Durability = 48,
            Inventory = inventory
        };

        var consumable = CreateRepairConsumable(power: 10, durability: 2);

        consumable.UseOn(weapon);

        Assert.AreEqual(50, weapon.Durability);
        Assert.AreEqual(1, consumable.Durability);

        CollectionAssert.Contains(player.Actions, "Sword has been repaired by 2 durability!");
    }
    
    [TestMethod]
    public void UseOn_Equipment_MultipleRepairs_ConsumesOneChargePerUse()
    {
        var inventory = new MockInventory();
        var weapon = new Weapon { Durability = 10 };

        var consumable = CreateRepairConsumable(power: 5, durability: 3);
        consumable.Inventory = inventory;

        inventory.Items.Add(consumable);

        consumable.UseOn(weapon);

        Assert.AreEqual(15, weapon.Durability);
        Assert.AreEqual(2, consumable.Durability);
        CollectionAssert.Contains(inventory.Items, consumable);

        consumable.UseOn(weapon);

        Assert.AreEqual(20, weapon.Durability);
        Assert.AreEqual(1, consumable.Durability);
        CollectionAssert.Contains(inventory.Items, consumable);

        consumable.UseOn(weapon);

        Assert.AreEqual(25, weapon.Durability);
        Assert.AreEqual(0, consumable.Durability);
        CollectionAssert.DoesNotContain(inventory.Items, consumable);

        Assert.ThrowsException<ItemDurabilityException>(() => consumable.UseOn(weapon));

        Assert.AreEqual(25, weapon.Durability);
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