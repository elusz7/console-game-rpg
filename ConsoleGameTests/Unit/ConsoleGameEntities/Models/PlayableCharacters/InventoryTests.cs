
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters;

[TestClass]
public class InventoryTests
{
    private static Inventory CreateInventory(decimal gold = 100, decimal capacity = 100.0M)
    {
        return new Inventory
        {
            Id = 1,
            Gold = gold,
            Capacity = capacity,
            Items = []
        };
    }

    private static Weapon CreateItem(decimal value = 42.0M, decimal weight = 10.2M)
    {
        return new Weapon
        {
            Id = 1,
            Name = "Sword",
            Value = value,
            Description = "A sharp blade.",
            Durability = Item.MAX_DURABILITY,
            ItemType = nameof(Weapon),
            DamageType = DamageType.Martial,
            AttackPower = 10,
            Weight = weight,
            RequiredLevel = 1
        };
    }

    private static Consumable CreateConsumable()
    {
        return new Consumable
        {
            Name = "Test Consumable",
            Description = "A potion.",
            ItemType = nameof(Consumable),
            ConsumableType = ConsumableType.Health,
            Power = 5,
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
            Description = "A gemstone.",
            ItemType = nameof(Valuable),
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
        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual(inventory.Id, item.InventoryId);
        Assert.AreEqual(100M, inventory.Gold);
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
        consumable.Weight = 10M;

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
        valuable.Weight = 10M;

        inventory.AddItem(item);
        inventory.AddItem(valuable);

        Assert.IsTrue(inventory.Items.Contains(valuable));
    }

    [TestMethod]
    public void Buy_Success()
    {
        var inventory = CreateInventory();
        var item = CreateItem(value: 10.25M);
        var expectedGold = inventory.Gold - GoldCalculator.Round(item.GetBuyPrice());

        inventory.Buy(item);

        Assert.AreEqual(expectedGold, inventory.Gold);
        Assert.AreEqual(89.75M, inventory.Gold);
        Assert.IsTrue(inventory.Items.Contains(item));
        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual(inventory.Id, item.InventoryId);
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

        var expectedGold = inventory.Gold + item.GetSellPrice();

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
        var inventory = CreateInventory(gold: decimal.MaxValue);
        var item = CreateValuable();

        inventory.AddItem(item);

        Assert.ThrowsException<OverflowException>(() => inventory.Sell(item));

        Assert.AreEqual(decimal.MaxValue, inventory.Gold);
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
            consumable.ConsumableType = ConsumableType.Health;

            inventory.AddItem(consumable);
        }

        var extraConsumable = CreateConsumable();
        extraConsumable.ConsumableType = ConsumableType.Health;

        // Act
        Assert.ThrowsException<ConsumableCapacityException>(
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
    public void CreateEquippedRune_ValidInventoryRune_CreatesEquippedRuneWithCorrectProperties()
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
        Assert.AreEqual(2, inventoryRune.Quantity);
        Assert.AreEqual(0, inventoryRune.EquippedRunes.Count);
    }

    #region Ownership and Capacity Regression Tests

    [TestMethod]
    public void AddItem_DifferentReferencesWithSamePersistedId_RejectsDuplicateWithoutMutation()
    {
        var inventory = CreateInventory();
        var original = CreateItem();
        var duplicate = CreateItem();
        inventory.AddItem(original);

        Assert.ThrowsException<DuplicateItemException>(() => inventory.AddItem(duplicate));

        Assert.AreSame(original, inventory.Items.Single());
        Assert.AreSame(inventory, original.Inventory);
        Assert.IsNull(duplicate.Inventory);
        Assert.IsNull(duplicate.InventoryId);
        Assert.AreEqual(100M, inventory.Gold);
    }

    [TestMethod]
    public void AddItem_DistinctUnsavedItemsWithZeroId_AreNotDuplicates()
    {
        var inventory = CreateInventory();
        var first = CreateItem();
        var second = CreateItem();
        first.Id = second.Id = 0;

        inventory.AddItem(first);
        inventory.AddItem(second);

        CollectionAssert.AreEqual(new Item[] { first, second }, inventory.Items);
        Assert.AreSame(inventory, first.Inventory);
        Assert.AreSame(inventory, second.Inventory);
        Assert.AreEqual(inventory.Id, first.InventoryId);
        Assert.AreEqual(inventory.Id, second.InventoryId);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AddItem_OwnerForeignKeyWithoutNavigation_RejectsTransfer(bool inventoryOwner)
    {
        var inventory = CreateInventory();
        var item = CreateItem();
        if (inventoryOwner)
            item.InventoryId = 2;
        else
            item.MonsterId = 3;

        Assert.ThrowsException<InventoryException>(() => inventory.AddItem(item));

        Assert.AreEqual(0, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.Monster);
        Assert.AreEqual(inventoryOwner ? 2 : null, item.InventoryId);
        Assert.AreEqual(inventoryOwner ? null : 3, item.MonsterId);
        Assert.AreEqual(100M, inventory.Gold);
    }

    [TestMethod]
    public void AddItem_CumulativeEquipmentWeight_AllowsExactCapacityAndRejectsExcess()
    {
        var inventory = CreateInventory(capacity: 10M);
        var weapon = CreateItem(weight: 6.25M);
        var armor = new Armor { Id = 2, Name = "Armor", Weight = 3.75M };
        var excess = CreateItem(weight: 0.01M);
        excess.Id = 3;

        inventory.AddItem(weapon);
        inventory.AddItem(armor);
        Assert.ThrowsException<OverweightException>(() => inventory.AddItem(excess));

        Assert.AreEqual(10M, inventory.GetCarryingWeight());
        Assert.AreEqual(2, inventory.Items.Count);
        Assert.IsNull(excess.Inventory);
        Assert.IsNull(excess.InventoryId);

        inventory.RemoveItem(armor);
        inventory.AddItem(excess);

        Assert.AreEqual(6.26M, inventory.GetCarryingWeight());
        Assert.AreSame(inventory, excess.Inventory);
    }

    [TestMethod]
    public void GetCarryingWeight_OnlyCountsWeaponsAndArmor()
    {
        var inventory = CreateInventory(capacity: 10M);
        inventory.AddItem(CreateItem(weight: 5M));
        inventory.AddItem(new Armor { Id = 2, Weight = 4M });
        inventory.AddItem(new Item { Id = 3, Weight = 1M });
        var consumable = CreateConsumable();
        consumable.Weight = 99M;
        var valuable = CreateValuable();
        valuable.Weight = 99M;

        inventory.AddItem(consumable);
        inventory.AddItem(valuable);

        Assert.AreEqual(9M, inventory.GetCarryingWeight());
        Assert.AreEqual(5, inventory.Items.Count);
    }

    [TestMethod]
    public void AddItem_BaseItem_StillChecksRemainingCapacityWithoutAddingCarryingWeight()
    {
        var inventory = CreateInventory(capacity: 10M);
        inventory.AddItem(CreateItem(weight: 8M));

        var fitting = new Item { Id = 2, Name = "Base item", Weight = 2M };
        var oversized = new Item { Id = 3, Name = "Oversized item", Weight = 2.01M };

        inventory.AddItem(fitting);
        Assert.ThrowsException<OverweightException>(() => inventory.AddItem(oversized));

        Assert.AreEqual(8M, inventory.GetCarryingWeight());
        Assert.AreSame(inventory, fitting.Inventory);
        Assert.IsNull(oversized.Inventory);
        Assert.IsNull(oversized.InventoryId);
    }

    [TestMethod]
    [DataRow(0, 3)]
    [DataRow(39, 3)]
    [DataRow(40, 4)]
    [DataRow(100, 10)]
    public void AddItem_ConsumableLimit_IsEnforcedSeparatelyPerType(int capacity, int limit)
    {
        var inventory = CreateInventory(capacity: capacity);
        foreach (var type in Enum.GetValues<ConsumableType>())
        {
            for (int i = 0; i < limit; i++)
            {
                var item = CreateConsumable();
                item.ConsumableType = type;
                item.Weight = 100M;
                inventory.AddItem(item);
            }

            var extra = CreateConsumable();
            extra.ConsumableType = type;
            Assert.ThrowsException<ConsumableCapacityException>(() => inventory.AddItem(extra));
            Assert.IsNull(extra.Inventory);
            Assert.IsNull(extra.InventoryId);
        }

        Assert.AreEqual(limit * Enum.GetValues<ConsumableType>().Length, inventory.Items.Count);
        Assert.AreEqual(0M, inventory.GetCarryingWeight());
        Assert.AreEqual(100M, inventory.Gold);
    }

    [TestMethod]
    public void AddItem_InvalidConsumableType_DoesNotAttach()
    {
        var inventory = CreateInventory();
        var item = CreateConsumable();
        item.ConsumableType = (ConsumableType)int.MaxValue;

        Assert.ThrowsException<InventoryException>(() => inventory.AddItem(item));

        Assert.AreEqual(0, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }

    [TestMethod]
    public void AddItem_LargeCapacity_DoesNotOverflowConsumableLimit()
    {
        var inventory = CreateInventory(capacity: decimal.MaxValue);
        var item = CreateConsumable();

        inventory.AddItem(item);

        Assert.AreSame(item, inventory.Items.Single());
        Assert.AreSame(inventory, item.Inventory);
    }

    [TestMethod]
    public void ContainsConsumables_LastConsumableRemoved_ReturnsFalse()
    {
        var inventory = CreateInventory();
        var consumable = CreateConsumable();
        inventory.AddItem(CreateValuable());
        Assert.IsFalse(inventory.ContainsConsumables());

        inventory.AddItem(consumable);
        Assert.IsTrue(inventory.ContainsConsumables());

        inventory.RemoveItem(consumable);
        Assert.IsFalse(inventory.ContainsConsumables());
        Assert.IsInstanceOfType<Valuable>(inventory.Items.Single());
    }

    [TestMethod]
    public void RemoveItem_ReleasedItem_CanBeAddedToAnotherInventory()
    {
        var first = CreateInventory();
        var second = CreateInventory();
        second.Id = 2;
        var item = CreateItem();

        first.AddItem(item);
        first.RemoveItem(item);
        second.AddItem(item);

        Assert.AreEqual(0, first.Items.Count);
        Assert.AreSame(item, second.Items.Single());
        Assert.AreSame(second, item.Inventory);
        Assert.AreEqual(second.Id, item.InventoryId);
        Assert.AreEqual(100M, first.Gold);
        Assert.AreEqual(100M, second.Gold);
    }

    #endregion

    #region Purchase and Sale Regression Tests

    [TestMethod]
    public void Buy_ExactGoldAndCapacity_LeavesZeroGoldAndAttachesItem()
    {
        var inventory = CreateInventory(gold: 10.25M, capacity: 5M);
        var item = CreateItem(value: 10.25M, weight: 5M);

        inventory.Buy(item);

        Assert.AreEqual(0M, inventory.Gold);
        Assert.AreEqual(5M, inventory.GetCarryingWeight());
        Assert.AreSame(item, inventory.Items.Single());
        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual(inventory.Id, item.InventoryId);
    }

    [TestMethod]
    public void Buy_ConsumableLimitReached_PreservesGoldAndOwnership()
    {
        var inventory = CreateInventory(capacity: 10M);
        for (int i = 0; i < 3; i++)
            inventory.AddItem(CreateConsumable());
        var item = CreateConsumable();

        var ex = Assert.ThrowsException<ItemPurchaseException>(() => inventory.Buy(item));

        StringAssert.Contains(ex.Message, "cannot carry more");
        Assert.AreEqual(100M, inventory.Gold);
        Assert.AreEqual(3, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }

    [TestMethod]
    public void Buy_ItemOwnedByAnotherInventory_LeavesBothInventoriesUnchanged()
    {
        var owner = CreateInventory();
        var buyer = CreateInventory();
        buyer.Id = 2;
        var item = CreateItem(value: 10M);
        owner.AddItem(item);

        Assert.ThrowsException<ItemPurchaseException>(() => buyer.Buy(item));

        Assert.AreEqual(100M, owner.Gold);
        Assert.AreEqual(100M, buyer.Gold);
        Assert.AreSame(item, owner.Items.Single());
        Assert.AreEqual(0, buyer.Items.Count);
        Assert.AreSame(owner, item.Inventory);
        Assert.AreEqual(owner.Id, item.InventoryId);
    }

    // Controlled quotes exercise the inventory's own validation and rounding,
    // independently of the individual item pricing formulas.
    private sealed class QuotedPriceItem(decimal buyPrice, decimal sellPrice) : Item
    {
        public override decimal GetBuyPrice() => buyPrice;
        public override decimal GetSellPrice() => sellPrice;
    }

    [TestMethod]
    public void Buy_FractionalQuote_RoundsToCentsBeforeDeduction()
    {
        var inventory = CreateInventory();
        var item = new QuotedPriceItem(10.005M, 0M) { Name = "Quoted item" };

        inventory.Buy(item);

        Assert.AreEqual(89.99M, inventory.Gold);
        Assert.AreSame(inventory, item.Inventory);
    }

    [TestMethod]
    public void Buy_NegativeQuote_RejectsWithoutMutation()
    {
        var inventory = CreateInventory();
        var item = new QuotedPriceItem(-1M, 0M) { Name = "Quoted item" };

        Assert.ThrowsException<ItemPurchaseException>(() => inventory.Buy(item));

        Assert.AreEqual(100M, inventory.Gold);
        Assert.AreEqual(0, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }

    [TestMethod]
    public void Sell_FractionalQuote_RoundsToCentsBeforeCredit()
    {
        var inventory = CreateInventory();
        var item = new QuotedPriceItem(0M, 10.005M) { Name = "Quoted item" };
        inventory.AddItem(item);

        inventory.Sell(item);

        Assert.AreEqual(110.01M, inventory.Gold);
        Assert.AreEqual(0, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }

    [TestMethod]
    public void Sell_NegativeQuote_RejectsWithoutMutation()
    {
        var inventory = CreateInventory();
        var item = new QuotedPriceItem(0M, -1M) { Name = "Quoted item" };
        inventory.AddItem(item);

        Assert.ThrowsException<InventoryException>(() => inventory.Sell(item));

        Assert.AreEqual(100M, inventory.Gold);
        Assert.AreSame(item, inventory.Items.Single());
        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual(inventory.Id, item.InventoryId);
    }

    #endregion

    #region Rune Sale Regression Tests

    private static (Item Sold, Item Kept, InventoryRune Stack, EquippedRune SoldRune, EquippedRune KeptRune)
        CreateRunedEquipmentPair(Inventory inventory, bool armor)
    {
        Item sold = armor
            ? new Armor { Id = 1, Name = "Sold Armor", Value = 20M, Weight = 1M, Durability = 10 }
            : new Weapon { Id = 1, Name = "Sold Weapon", Value = 20M, Weight = 1M, Durability = 10 };
        Item kept = armor
            ? new Armor { Id = 2, Name = "Kept Armor", Value = 20M, Weight = 1M, Durability = 10 }
            : new Weapon { Id = 2, Name = "Kept Weapon", Value = 20M, Weight = 1M, Durability = 10 };

        Rune rune = armor ? new ArmorRune() : new WeaponRune { Duration = 3 };
        rune.Id = 32;
        rune.Name = "Fire Rune";
        rune.Power = 2;
        rune.Element = ElementType.Fire;
        rune.Rarity = RarityLevel.Common;

        inventory.AddItem(sold);
        inventory.AddItem(kept);
        for (int i = 0; i < 3; i++)
            inventory.AddRune(rune, 2);

        var stack = inventory.Runes.Single();
        var soldRune = inventory.CreateEquippedRune(stack);
        var keptRune = inventory.CreateEquippedRune(stack);
        AttachRune(sold, stack, soldRune);
        AttachRune(kept, stack, keptRune);

        return (sold, kept, stack, soldRune, keptRune);
    }

    private static void AttachRune(Item item, InventoryRune stack, EquippedRune rune)
    {
        switch (item)
        {
            case Weapon weapon:
                rune.Weapon = weapon;
                break;
            case Armor armor:
                rune.Armor = armor;
                break;
        }

        ((IEquippable)item).EquipRune(rune);
        stack.AddEquippedRune(rune);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Sell_RunedEquipment_CreditsRuneValueAndConsumesOnlySoldCopy(bool armor)
    {
        var inventory = CreateInventory();
        var (sold, kept, stack, soldRune, keptRune) = CreateRunedEquipmentPair(inventory, armor);

        // 20 gold at 10/50 durability resells for 8.60; tier-2 common rune adds 6.
        Assert.AreEqual(14.60M, sold.GetSellPrice());
        inventory.Sell(sold);

        Assert.AreEqual(114.60M, inventory.Gold);
        Assert.AreSame(kept, inventory.Items.Single());
        Assert.IsNull(sold.Inventory);
        Assert.IsNull(sold.InventoryId);
        Assert.IsNull(((IEquippable)sold).EquippedRune);
        Assert.AreSame(keptRune, ((IEquippable)kept).EquippedRune);
        Assert.AreSame(stack, inventory.Runes.Single());
        Assert.AreEqual(2, stack.Quantity);
        Assert.AreEqual(1, stack.GetNumberOfUnequippedCopies());
        Assert.AreSame(keptRune, stack.EquippedRunes.Single());
        Assert.IsFalse(stack.EquippedRunes.Contains(soldRune));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Sell_RunedEquipment_LastCopy_LeavesZeroQuantityRuntimeStack(bool armor)
    {
        var inventory = CreateInventory();
        var (sold, kept, stack, _, _) = CreateRunedEquipmentPair(inventory, armor);
        inventory.Sell(kept);
        inventory.RemoveRune(stack.RuneId, stack.Tier, 1);

        inventory.Sell(sold);

        Assert.AreEqual(129.20M, inventory.Gold);
        Assert.AreEqual(0, inventory.Items.Count);
        Assert.AreSame(stack, inventory.Runes.Single());
        Assert.AreEqual(0, stack.Quantity);
        Assert.AreEqual(0, stack.EquippedRunes.Count);
        Assert.IsNull(((IEquippable)sold).EquippedRune);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Sell_RunedEquipment_GoldOverflow_PreservesAllOwnershipAndAttachments(bool armor)
    {
        var inventory = CreateInventory(gold: decimal.MaxValue);
        var (sold, kept, stack, soldRune, keptRune) = CreateRunedEquipmentPair(inventory, armor);

        Assert.ThrowsException<OverflowException>(() => inventory.Sell(sold));

        Assert.AreEqual(decimal.MaxValue, inventory.Gold);
        CollectionAssert.AreEqual(new[] { sold, kept }, inventory.Items);
        Assert.AreSame(inventory, sold.Inventory);
        Assert.AreEqual(inventory.Id, sold.InventoryId);
        Assert.AreSame(soldRune, ((IEquippable)sold).EquippedRune);
        Assert.AreSame(keptRune, ((IEquippable)kept).EquippedRune);
        Assert.AreEqual(3, stack.Quantity);
        CollectionAssert.AreEqual(new[] { soldRune, keptRune }, stack.EquippedRunes);
    }

    [TestMethod]
    [DataRow("missing stack")]
    [DataRow("missing attachment")]
    [DataRow("insufficient quantity")]
    public void Sell_InvalidRuneOwnership_RejectsWithoutMutatingExistingState(string invalidState)
    {
        var inventory = CreateInventory();
        var (sold, kept, stack, soldRune, keptRune) = CreateRunedEquipmentPair(inventory, armor: false);
        switch (invalidState)
        {
            case "missing stack":
                inventory.Runes.Remove(stack);
                break;
            case "missing attachment":
                stack.EquippedRunes.Remove(soldRune);
                break;
            case "insufficient quantity":
                stack.Quantity = 1; // Two equipped copies, only one recorded.
                break;
        }

        var originalStacks = inventory.Runes.ToArray();
        var originalAttachments = stack.EquippedRunes.ToArray();
        int originalQuantity = stack.Quantity;

        Assert.ThrowsException<InventoryException>(() => inventory.Sell(sold));

        Assert.AreEqual(100M, inventory.Gold);
        CollectionAssert.AreEqual(new[] { sold, kept }, inventory.Items);
        Assert.AreSame(inventory, sold.Inventory);
        Assert.AreEqual(inventory.Id, sold.InventoryId);
        Assert.AreSame(soldRune, ((IEquippable)sold).EquippedRune);
        Assert.AreSame(keptRune, ((IEquippable)kept).EquippedRune);
        Assert.AreEqual(originalQuantity, stack.Quantity);
        CollectionAssert.AreEqual(originalAttachments, stack.EquippedRunes);
        CollectionAssert.AreEqual(originalStacks, inventory.Runes);
    }

    #endregion
}