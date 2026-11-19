using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities;

[TestClass]
public class InventoryTests
{
    private static Inventory CreateInventory(int gold = 100, decimal capacity = 100.0M)
    {
        return new Inventory
        {
            Id = 1,
            Gold = gold,
            Capacity = capacity,
            Items = []
        };
    }

    private static Item CreateItem(decimal value = 42.0M, decimal weight = 10.2M)
    {
        return new Item
        {
            Id = 1,
            Name = "Sword",
            Value = value,
            Description = "A sharp blade.",
            Durability = 100,
            Weight = weight,
            RequiredLevel = 1
        };
    }

    private static Consumable CreateConsumable()
    {
        return new Consumable
        {
            Name = "Test Consumable",
            Value = 10,
            RequiredLevel = 1,
            Durability = 1
        };
    }

    private static Valuable CreateValuable()
    {
        return new Valuable
        {
            Name = "Test Valuable",
            Value = 1000,
            RequiredLevel = 1,
            Durability = 1
        };
    }

    [TestMethod]
    public void AddItem_AddsItemToInventory()
    {
        // Arrange
        var inventory = CreateInventory();
        var item = CreateItem();

        // Act
        inventory.AddItem(item);

        // Assert
        Assert.IsTrue(inventory.Items.Contains(item));
    }

    [TestMethod]
    public void AddItem_ThrowsException_WhenOverCapacity()
    {
        var inventory = CreateInventory(capacity: 5M);
        var item = CreateItem(weight: 10.6M);

        Assert.ThrowsException<OverweightException>(() => inventory.AddItem(item));
    }
    
    [TestMethod]
    public void AddItem_ThrowsException_WhenItemBelongsToAnotherInventory()
    {
        // Arrange
        var firstInventory = CreateInventory();
        var secondInventory = new Inventory
        {
            Id = 2,
            Gold = 100,
            Capacity = 100M,
            Items = []
        };

        var item = CreateItem();
        firstInventory.AddItem(item);

        // Act / Assert
        Assert.ThrowsException<InventoryException>(
            () => secondInventory.AddItem(item));

        Assert.IsTrue(firstInventory.Items.Contains(item));
        Assert.IsFalse(secondInventory.Items.Contains(item));
        Assert.AreSame(firstInventory, item.Inventory);
    }
    
    [TestMethod]
    public void AddItem_ThrowsException_WhenItemAlreadyExists()
    {
        // Arrange
        var inventory = CreateInventory();
        var item = CreateConsumable();

        inventory.AddItem(item);

        // Act / Assert
        Assert.ThrowsException<DuplicateItemException>(
            () => inventory.AddItem(item));

        Assert.AreEqual(1, inventory.Items.Count);
    }

    [TestMethod]
    public void RemoveItem_RemovesItemAndClearsOwnership()
    {
        // Arrange
        var inventory = CreateInventory();
        var item = CreateItem();

        inventory.AddItem(item);

        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual(inventory.Id, item.InventoryId);

        // Act
        inventory.RemoveItem(item);

        // Assert
        Assert.IsFalse(inventory.Items.Contains(item));
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }
    
    [TestMethod]
    public void Sell_RemovesItemAndClearsOwnership()
    {
        // Arrange
        var inventory = CreateInventory();
        var item = CreateValuable();

        inventory.AddItem(item);

        // Act
        inventory.Sell(item);

        // Assert
        Assert.IsFalse(inventory.Items.Contains(item));
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }
    
    [TestMethod]
    public void Sell_ThrowsException_WhenItemNotInInventory_DoesNotAddGold()
    {
        // Arrange
        var inventory = CreateInventory(gold: 100);
        var item = CreateValuable();
        var originalGold = inventory.Gold;

        // Act
        Assert.ThrowsException<ItemNotFoundException>(
            () => inventory.Sell(item));

        // Assert
        Assert.AreEqual(originalGold, inventory.Gold);
    }

    [TestMethod]
    public void AddConsumable()
    {
        //arrange
        var inventory = CreateInventory();
        var consumable = CreateConsumable();

        inventory.AddItem(consumable);

        Assert.IsTrue(inventory.ContainsConsumables());
    }

    [TestMethod]
    public void AddConsumable_CapacityIgnored()
    {
        var inventory = CreateInventory(capacity: 15);
        var item = CreateItem(weight: 15);
        var consumable = CreateConsumable();

        inventory.AddItem(item);
        inventory.AddItem(consumable);

        Assert.IsTrue(inventory.ContainsConsumables());
    }

    [TestMethod]
    public void AddValuable_CapacityIgnored()
    {
        var inventory = CreateInventory(capacity: 15);
        var item = CreateItem(weight: 15);
        var valuable = CreateValuable();

        inventory.AddItem(item);
        inventory.AddItem(valuable);

        Assert.IsTrue(inventory.Items.Contains(valuable));
    }

    [TestMethod]
    public void Buy_Success()
    {
        var inventory = CreateInventory();
        var item = CreateItem(value: 10);
        int expectedGold = inventory.Gold - (int)Math.Round(item.GetBuyPrice());

        inventory.Buy(item);

        Assert.AreEqual(expectedGold, inventory.Gold);
        Assert.IsTrue(inventory.Items.Contains(item));
    }
    
    [TestMethod]
    public void Buy_ThrowsException_NotEnoughCapacity()
    {
        var inventory = CreateInventory();
        var item = CreateItem(weight: 250M);

        var ex = Assert.ThrowsException<ItemPurchaseException>(() => inventory.Buy(item));

        StringAssert.Contains(ex.Message, "Will exceed carrying capacity");
    }
    
    [TestMethod]
    public void Buy_InsufficientCapacity_DoesNotDeductGoldOrAssignOwnership()
    {
        // Arrange
        var inventory = CreateInventory(gold: 100, capacity: 5M);
        var item = CreateItem(value: 25M, weight: 10M);
        var originalGold = inventory.Gold;

        // Act
        Assert.ThrowsException<ItemPurchaseException>(
            () => inventory.Buy(item));

        // Assert
        Assert.AreEqual(originalGold, inventory.Gold);
        Assert.IsFalse(inventory.Items.Contains(item));
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }

    [TestMethod]
    public void Sell_Success()
    {
        var inventory = CreateInventory();
        var item = CreateValuable();

        inventory.AddItem(item);

        var expectedGold =
            inventory.Gold + (int)Math.Round(item.GetSellPrice());

        inventory.Sell(item);

        Assert.AreEqual(expectedGold, inventory.Gold);
        Assert.IsFalse(inventory.Items.Contains(item));
    }
    
    [TestMethod]
    public void AddItem_NullItem_ThrowsArgumentNullException()
    {
        var inventory = CreateInventory();

        Assert.ThrowsException<ArgumentNullException>(
            () => inventory.AddItem(null!));
    }

    [TestMethod]
    public void RemoveItem_NullItem_ThrowsArgumentNullException()
    {
        var inventory = CreateInventory();

        Assert.ThrowsException<ArgumentNullException>(
            () => inventory.RemoveItem(null!));
    }

    [TestMethod]
    public void Buy_NullItem_ThrowsArgumentNullException()
    {
        var inventory = CreateInventory();

        Assert.ThrowsException<ArgumentNullException>(
            () => inventory.Buy(null!));
    }

    [TestMethod]
    public void Sell_NullItem_ThrowsArgumentNullException()
    {
        var inventory = CreateInventory();

        Assert.ThrowsException<ArgumentNullException>(
            () => inventory.Sell(null!));
    }

    [TestMethod]
    public void AddItem_NegativeWeight_ThrowsWithoutAddingItem()
    {
        var inventory = CreateInventory();
        var item = CreateItem(weight: -5M);

        Assert.ThrowsException<InventoryException>(
            () => inventory.AddItem(item));

        Assert.IsFalse(inventory.Items.Contains(item));
        Assert.IsNull(item.Inventory);
    }

    [TestMethod]
    public void AddItem_NegativeCapacity_ThrowsWithoutAddingItem()
    {
        var inventory = CreateInventory(capacity: -1M);
        var item = CreateItem();

        Assert.ThrowsException<InventoryException>(
            () => inventory.AddItem(item));

        Assert.IsFalse(inventory.Items.Contains(item));
    }

    [TestMethod]
    public void Sell_GoldOverflow_DoesNotRemoveItem()
    {
        var inventory = CreateInventory(gold: int.MaxValue);
        var item = CreateValuable();

        inventory.AddItem(item);

        Assert.ThrowsException<OverflowException>(
            () => inventory.Sell(item));

        Assert.AreEqual(int.MaxValue, inventory.Gold);
        Assert.IsTrue(inventory.Items.Contains(item));
        Assert.AreSame(inventory, item.Inventory);
    }
    
    [TestMethod]
    public void AddItem_ItemOwnedByMonster_ThrowsInventoryException()
    {
        // Arrange
        var inventory = CreateInventory();
        var monster = new Monster();
        var item = CreateItem();

        item.Monster = monster;

        // Act
        Assert.ThrowsException<InventoryException>(
            () => inventory.AddItem(item));

        // Assert
        Assert.IsFalse(inventory.Items.Contains(item));
        Assert.IsNull(item.Inventory);
        Assert.AreSame(monster, item.Monster);
    }
    
    [TestMethod]
    public void AddItem_ConsumableLimitReached_ThrowsInventoryException()
    {
        // Arrange
        var inventory = CreateInventory(capacity: 20M);

        for (var i = 0; i < 3; i++)
        {
            var consumable = CreateConsumable();
            consumable.ConsumableType = ModelEnums.ConsumableType.Health;

            inventory.AddItem(consumable);
        }

        var extraConsumable = CreateConsumable();
        extraConsumable.ConsumableType = ModelEnums.ConsumableType.Health;

        // Act
        Assert.ThrowsException<InventoryException>(
            () => inventory.AddItem(extraConsumable));

        // Assert
        Assert.AreEqual(3, inventory.Items.Count);
        Assert.IsFalse(inventory.Items.Contains(extraConsumable));
        Assert.IsNull(extraConsumable.Inventory);
        Assert.IsNull(extraConsumable.InventoryId);
    }
    
    [TestMethod]
    public void Buy_DuplicateItem_DoesNotDeductGold()
    {
        // Arrange
        var inventory = CreateInventory(gold: 100);
        var item = CreateItem(value: 20M);

        inventory.AddItem(item);

        var originalGold = inventory.Gold;

        // Act
        Assert.ThrowsException<ItemPurchaseException>(
            () => inventory.Buy(item));

        // Assert
        Assert.AreEqual(originalGold, inventory.Gold);
        Assert.AreEqual(1, inventory.Items.Count);
        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual(inventory.Id, item.InventoryId);
    }
    
    [TestMethod]
    public void Buy_InsufficientGold_DoesNotAddItem()
    {
        // Arrange
        var inventory = CreateInventory(gold: 10);
        var item = CreateItem(value: 63M);

        var originalGold = inventory.Gold;

        // Act
        Assert.ThrowsException<ItemPurchaseException>(
            () => inventory.Buy(item));

        // Assert
        Assert.AreEqual(originalGold, inventory.Gold);
        Assert.IsFalse(inventory.Items.Contains(item));
        Assert.AreEqual(0, inventory.Items.Count);

        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }
    
    [TestMethod]
    public void RemoveItem_MissingItem_DoesNotModifyOwnership()
    {
        // Arrange
        var ownerInventory = CreateInventory();

        var otherInventory = new Inventory
        {
            Id = 2,
            Gold = 100,
            Capacity = 100M,
            Items = []
        };

        var item = CreateItem();

        ownerInventory.AddItem(item);

        // Act
        Assert.ThrowsException<ItemNotFoundException>(
            () => otherInventory.RemoveItem(item));

        // Assert
        Assert.IsTrue(ownerInventory.Items.Contains(item));
        Assert.IsFalse(otherInventory.Items.Contains(item));

        Assert.AreEqual(1, ownerInventory.Items.Count);
        Assert.AreEqual(0, otherInventory.Items.Count);

        Assert.AreSame(ownerInventory, item.Inventory);
        Assert.AreEqual(ownerInventory.Id, item.InventoryId);
    }
    
    [TestMethod]
    public void EquipRune_ValidInventoryRune_CreatesEquippedRuneWithCorrectProperties()
    {
        // Arrange
        var inventory = new Inventory { Id = 1 };
    
        var inventoryRune = new InventoryRune
        {
            RuneId = 5,
            Tier = 3,
            Quantity = 2
        };
    
        // Act
        var equippedRune = inventory.CreateEquippedRune(inventoryRune);
    
        // Assert
        Assert.IsNotNull(equippedRune);
        Assert.AreEqual(inventory.Id, equippedRune.InventoryId);
        Assert.AreSame(inventoryRune, equippedRune.InventoryRune);
        Assert.AreEqual(inventoryRune.RuneId, equippedRune.RuneId);
        Assert.AreEqual(inventoryRune.Tier, equippedRune.Tier);
    }
}