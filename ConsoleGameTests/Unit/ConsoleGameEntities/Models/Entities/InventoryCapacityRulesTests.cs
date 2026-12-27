using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities;

[TestClass]
public class InventoryCapacityRulesTests
{
    #region Capacity calculations

    [DataTestMethod]
    [DataRow(0, 3)]
    [DataRow(29, 3)]
    [DataRow(30, 3)]
    [DataRow(39, 3)]
    [DataRow(40, 4)]
    [DataRow(99, 9)]
    [DataRow(100, 10)]
    public void GetConsumableLimit_UsesMinimumAndFlooredTenPercent(int capacity, int expected)
    {
        Assert.AreEqual(expected, InventoryCapacityRules.GetConsumableLimit(capacity));
    }

    [TestMethod]
    public void GetConsumableLimit_FractionalCapacity_DoesNotRoundUp()
    {
        Assert.AreEqual(3, InventoryCapacityRules.GetConsumableLimit(39.99M));
    }

    [TestMethod]
    public void GetConsumableLimit_VeryLargeCapacity_DoesNotOverflow()
    {
        Assert.AreEqual(int.MaxValue, InventoryCapacityRules.GetConsumableLimit(decimal.MaxValue));
    }

    [TestMethod]
    public void GetConsumableLimit_NegativeCapacity_Throws()
    {
        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.GetConsumableLimit(-1M));
    }

    [TestMethod]
    public void GetCarryingWeight_CountsOnlyEquipment()
    {
        var inventory = CreateInventory();
        inventory.Items.AddRange([
            new Weapon { Weight = 5.25M },
            new Armor { Weight = 4.75M },
            new Item { Weight = 50M },
            new Consumable { Weight = 100M },
            new Valuable { Weight = 100M }
        ]);

        Assert.AreEqual(10M, InventoryCapacityRules.GetCarryingWeight(inventory));
        Assert.AreEqual(10M, inventory.GetCarryingWeight());
    }

    [TestMethod]
    public void GetCarryingWeight_EmptyInventory_ReturnsZero()
    {
        Assert.AreEqual(0M, InventoryCapacityRules.GetCarryingWeight(CreateInventory()));
    }

    #endregion

    #region Addition

    [TestMethod]
    public void CanAddItem_ExactRemainingCapacity_ReturnsTrueWithoutAttaching()
    {
        var inventory = CreateInventory(10M);
        inventory.AddItem(new Armor { Weight = 6M });
        var item = new Weapon { Weight = 4M };

        Assert.IsTrue(InventoryCapacityRules.CanAddItem(inventory, item));
        Assert.AreEqual(1, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
        Assert.AreEqual(50M, inventory.Gold);
    }

    [TestMethod]
    public void ValidateAddition_EquipmentExceedsCapacity_ThrowsOverweightException()
    {
        var inventory = CreateInventory(10M);
        inventory.AddItem(new Armor { Weight = 6M });
        var item = new Weapon { Weight = 4.01M };

        Assert.IsFalse(InventoryCapacityRules.CanAddItem(inventory, item));
        Assert.ThrowsException<OverweightException>(() => InventoryCapacityRules.ValidateAddition(inventory, item));
    }

    [TestMethod]
    public void ValidateAddition_BaseItem_PreservesExistingRemainingWeightRule()
    {
        var inventory = CreateInventory(10M);
        inventory.AddItem(new Weapon { Weight = 8M });

        Assert.IsTrue(InventoryCapacityRules.CanAddItem(inventory, new Item { Weight = 2M }));
        Assert.IsFalse(InventoryCapacityRules.CanAddItem(inventory, new Item { Weight = 2.01M }));
    }

    [TestMethod]
    public void CanAddItem_Valuable_AllowedAtFullWeight()
    {
        var inventory = CreateInventory(10M);
        inventory.AddItem(new Armor { Weight = 10M });

        Assert.IsTrue(InventoryCapacityRules.CanAddItem(inventory, new Valuable { Weight = 100M }));
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health, ConsumableType.Resource)]
    [DataRow(ConsumableType.Resource, ConsumableType.Durability)]
    [DataRow(ConsumableType.Durability, ConsumableType.Health)]
    public void CanAddItem_ConsumableLimit_IsIndependentForEachType(ConsumableType full, ConsumableType available)
    {
        var inventory = CreateInventory(0M);
        AddConsumables(inventory, full, 3);

        Assert.IsFalse(InventoryCapacityRules.CanAddItem(inventory, Potion(full)));
        Assert.IsTrue(InventoryCapacityRules.CanAddItem(inventory, Potion(available)));
        Assert.ThrowsException<ConsumableCapacityException>(() => InventoryCapacityRules.ValidateAddition(inventory, Potion(full)));
    }

    [TestMethod]
    public void CanAddItem_Consumable_AllowedAtFullEquipmentWeight()
    {
        var inventory = CreateInventory(10M);
        inventory.AddItem(new Weapon { Weight = 10M });

        Assert.IsTrue(InventoryCapacityRules.CanAddItem(inventory, Potion(ConsumableType.Health)));
    }

    [TestMethod]
    public void ValidateAddition_InvalidConsumableType_Throws()
    {
        Assert.ThrowsException<InventoryException>(() =>
            InventoryCapacityRules.ValidateAddition(CreateInventory(), Potion((ConsumableType)int.MaxValue)));
    }

    [TestMethod]
    public void ValidateAddition_NegativeCapacity_Throws()
    {
        Assert.ThrowsException<InventoryException>(() =>
            InventoryCapacityRules.ValidateAddition(CreateInventory(-1M), new Valuable()));
    }

    [TestMethod]
    public void ValidateAddition_NegativeWeight_ThrowsEvenForValuable()
    {
        Assert.ThrowsException<InventoryException>(() =>
            InventoryCapacityRules.ValidateAddition(CreateInventory(), new Valuable { Weight = -1M }));
    }

    [TestMethod]
    public void ValidateAddition_SameReference_ThrowsDuplicateItemException()
    {
        var inventory = CreateInventory();
        var item = new Weapon { Weight = 1M };
        inventory.AddItem(item);

        Assert.ThrowsException<DuplicateItemException>(() => InventoryCapacityRules.ValidateAddition(inventory, item));
    }

    [TestMethod]
    public void ValidateAddition_DifferentReferenceWithSamePersistedId_ThrowsDuplicateItemException()
    {
        var inventory = CreateInventory();
        inventory.AddItem(new Weapon { Id = 7, Weight = 1M });
        var duplicate = new Weapon { Id = 7, Weight = 1M };

        Assert.ThrowsException<DuplicateItemException>(() => InventoryCapacityRules.ValidateAddition(inventory, duplicate));
    }

    [TestMethod]
    public void CanAddItem_DistinctUnsavedItems_AreNotDuplicates()
    {
        var inventory = CreateInventory();
        inventory.AddItem(new Weapon { Weight = 1M });

        Assert.IsTrue(InventoryCapacityRules.CanAddItem(inventory, new Weapon { Weight = 1M }));
    }

    [TestMethod]
    public void ValidateAddition_InventoryForeignKeyWithoutNavigation_RejectsItem()
    {
        var item = new Weapon { InventoryId = 99 };
        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.ValidateAddition(CreateInventory(), item));
    }

    [TestMethod]
    public void ValidateAddition_MonsterForeignKeyWithoutNavigation_RejectsItem()
    {
        var item = new Weapon { MonsterId = 99 };
        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.ValidateAddition(CreateInventory(), item));
    }

    [TestMethod]
    public void ValidateAddition_InventoryNavigationWithoutForeignKey_RejectsItem()
    {
        var item = new Weapon { Inventory = CreateInventory() };
        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.ValidateAddition(CreateInventory(), item));
    }

    [TestMethod]
    public void ValidateAddition_MonsterNavigationWithoutForeignKey_RejectsItem()
    {
        var item = new Weapon { Monster = new Monster() };
        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.ValidateAddition(CreateInventory(), item));
    }

    [TestMethod]
    public void ValidateAddition_NullArguments_Throw()
    {
        Assert.ThrowsException<ArgumentNullException>(() => InventoryCapacityRules.ValidateAddition(null!, new Item()));
        Assert.ThrowsException<ArgumentNullException>(() => InventoryCapacityRules.ValidateAddition(CreateInventory(), null!));
    }

    #endregion

    #region Owned item edits

    [TestMethod]
    public void ValidateItemEdit_EquipmentWeightAtExactCapacity_AllowsChangeWithoutMutation()
    {
        var inventory = CreateInventory(10M);
        var weapon = new Weapon { Weight = 3M };
        inventory.AddItem(weapon);
        inventory.AddItem(new Armor { Weight = 4M });

        InventoryCapacityRules.ValidateItemEdit(inventory, weapon, 6M);

        Assert.AreEqual(3M, weapon.Weight);
        Assert.AreEqual(7M, inventory.GetCarryingWeight());
        Assert.AreEqual(10M, inventory.Capacity);
        Assert.AreSame(inventory, weapon.Inventory);
    }

    [TestMethod]
    public void ValidateItemEdit_EquipmentWeightExceedsCapacity_ThrowsAndRetainsOriginal()
    {
        var inventory = CreateInventory(10M);
        var weapon = new Weapon { Weight = 3M };
        inventory.AddItem(weapon);
        inventory.AddItem(new Armor { Weight = 4M });

        Assert.ThrowsException<OverweightException>(() => InventoryCapacityRules.ValidateItemEdit(inventory, weapon, 6.01M));

        Assert.AreEqual(3M, weapon.Weight);
        Assert.AreEqual(7M, inventory.GetCarryingWeight());
    }

    [TestMethod]
    public void ValidateItemEdit_OverweightInventory_AllowsUnchangedOrReducedWeight()
    {
        var inventory = CreateInventory(20M);
        var weapon = new Weapon { Weight = 12M };
        inventory.AddItem(weapon);
        inventory.Capacity = 5M;

        InventoryCapacityRules.ValidateItemEdit(inventory, weapon, 12M);
        InventoryCapacityRules.ValidateItemEdit(inventory, weapon, 10M);

        Assert.ThrowsException<OverweightException>(() => InventoryCapacityRules.ValidateItemEdit(inventory, weapon, 13M));
        Assert.AreEqual(12M, weapon.Weight);
    }

    [TestMethod]
    public void ValidateItemEdit_ValuableAndConsumableWeight_DoNotConsumeEquipmentCapacity()
    {
        var inventory = CreateInventory(1M);
        inventory.AddItem(new Armor { Weight = 1M });
        var valuable = new Valuable { Weight = 1M };
        var consumable = Potion(ConsumableType.Health);
        inventory.AddItem(valuable);
        inventory.AddItem(consumable);

        InventoryCapacityRules.ValidateItemEdit(inventory, valuable, 1000M);
        InventoryCapacityRules.ValidateItemEdit(inventory, consumable, 1000M);

        Assert.AreEqual(1M, inventory.GetCarryingWeight());
    }

    [TestMethod]
    public void ValidateItemEdit_NegativeProposedWeight_Throws()
    {
        var inventory = CreateInventory();
        var item = new Valuable();
        inventory.AddItem(item);

        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.ValidateItemEdit(inventory, item, -1M));
    }

    [TestMethod]
    public void ValidateItemEdit_ConsumableTypeUnchanged_AllowsFullCategory()
    {
        var inventory = CreateInventory(0M);
        AddConsumables(inventory, ConsumableType.Health, 3);
        var item = (Consumable)inventory.Items[0];

        InventoryCapacityRules.ValidateItemEdit(inventory, item, item.Weight, ConsumableType.Health);
    }

    [TestMethod]
    public void ValidateItemEdit_ConsumableTypeChangeToFullCategory_ThrowsWithoutMutation()
    {
        var inventory = CreateInventory(0M);
        AddConsumables(inventory, ConsumableType.Resource, 3);
        var item = Potion(ConsumableType.Health);
        inventory.AddItem(item);

        Assert.ThrowsException<ConsumableCapacityException>(() =>
            InventoryCapacityRules.ValidateItemEdit(inventory, item, item.Weight, ConsumableType.Resource));
        Assert.AreEqual(ConsumableType.Health, item.ConsumableType);
    }

    [TestMethod]
    public void ValidateItemEdit_ConsumableTypeChangeToAvailableCategory_AllowsWithoutMutation()
    {
        var inventory = CreateInventory(0M);
        AddConsumables(inventory, ConsumableType.Resource, 2);
        var item = Potion(ConsumableType.Health);
        inventory.AddItem(item);

        InventoryCapacityRules.ValidateItemEdit(inventory, item, item.Weight, ConsumableType.Resource);
        Assert.AreEqual(ConsumableType.Health, item.ConsumableType);
        Assert.AreEqual(2, inventory.Items.OfType<Consumable>().Count(c => c.ConsumableType == ConsumableType.Resource));
    }

    [TestMethod]
    public void ValidateItemEdit_InvalidProposedConsumableType_Throws()
    {
        var inventory = CreateInventory();
        var item = Potion(ConsumableType.Health);
        inventory.AddItem(item);

        Assert.ThrowsException<InventoryException>(() =>
            InventoryCapacityRules.ValidateItemEdit(inventory, item, item.Weight, (ConsumableType)int.MaxValue));
    }

    [TestMethod]
    public void ValidateItemEdit_NonConsumableWithProposedConsumableType_Throws()
    {
        var inventory = CreateInventory();
        var item = new Weapon();
        inventory.AddItem(item);

        Assert.ThrowsException<InventoryException>(() =>
            InventoryCapacityRules.ValidateItemEdit(inventory, item, item.Weight, ConsumableType.Health));
    }

    [TestMethod]
    public void ValidateItemEdit_ItemNotInInventory_Throws()
    {
        var inventory = CreateInventory();
        inventory.AddItem(new Weapon { Id = 7 });

        Assert.ThrowsException<ItemNotFoundException>(() =>
            InventoryCapacityRules.ValidateItemEdit(inventory, new Weapon { Id = 7 }, 1M));
    }

    #endregion

    #region Capacity edits

    [TestMethod]
    public void ValidateCapacityChange_NegativeCapacity_Throws()
    {
        Assert.ThrowsException<InventoryException>(() => InventoryCapacityRules.ValidateCapacityChange(CreateInventory(), -1M));
    }

    [TestMethod]
    public void ValidateCapacityChange_ExactEquipmentWeight_AllowsWithoutMutation()
    {
        var inventory = CreateInventory(20M);
        inventory.AddItem(new Weapon { Weight = 7M });
        inventory.AddItem(new Armor { Weight = 3M });

        InventoryCapacityRules.ValidateCapacityChange(inventory, 10M);

        Assert.AreEqual(20M, inventory.Capacity);
        Assert.AreEqual(10M, inventory.GetCarryingWeight());
    }

    [TestMethod]
    public void ValidateCapacityChange_BelowEquipmentWeight_ThrowsWithoutMutation()
    {
        var inventory = CreateInventory(20M);
        inventory.AddItem(new Armor { Weight = 10M });

        Assert.ThrowsException<OverweightException>(() => InventoryCapacityRules.ValidateCapacityChange(inventory, 9.99M));
        Assert.AreEqual(20M, inventory.Capacity);
    }

    [TestMethod]
    public void ValidateCapacityChange_ReductionWithExactlyAllowedConsumables_Succeeds()
    {
        var inventory = CreateInventory(100M);
        AddConsumables(inventory, ConsumableType.Health, 4);
        AddConsumables(inventory, ConsumableType.Resource, 4);

        InventoryCapacityRules.ValidateCapacityChange(inventory, 40M);
        Assert.AreEqual(100M, inventory.Capacity);
    }

    [TestMethod]
    public void ValidateCapacityChange_ReducesConsumableLimitBelowOwnedCount_Throws()
    {
        var inventory = CreateInventory(100M);
        AddConsumables(inventory, ConsumableType.Health, 4);

        Assert.ThrowsException<ConsumableCapacityException>(() => InventoryCapacityRules.ValidateCapacityChange(inventory, 39.99M));
        Assert.AreEqual(100M, inventory.Capacity);
        Assert.AreEqual(4, inventory.Items.Count);
    }

    [TestMethod]
    public void ValidateCapacityChange_ExistingEquipmentViolation_OnlyAllowsUnchangedOrIncreasedCapacity()
    {
        var inventory = CreateInventory(20M);
        inventory.AddItem(new Armor { Weight = 15M });
        inventory.Capacity = 10M;

        InventoryCapacityRules.ValidateCapacityChange(inventory, 10M);
        InventoryCapacityRules.ValidateCapacityChange(inventory, 12M);
        Assert.ThrowsException<OverweightException>(() => InventoryCapacityRules.ValidateCapacityChange(inventory, 9M));
    }

    [TestMethod]
    public void ValidateCapacityChange_ExistingConsumableViolation_OnlyRejectsWorseningReduction()
    {
        var inventory = CreateInventory(100M);
        AddConsumables(inventory, ConsumableType.Health, 6);
        inventory.Capacity = 45M;

        InventoryCapacityRules.ValidateCapacityChange(inventory, 45M);
        InventoryCapacityRules.ValidateCapacityChange(inventory, 40M);
        InventoryCapacityRules.ValidateCapacityChange(inventory, 50M);
        Assert.ThrowsException<ConsumableCapacityException>(() => InventoryCapacityRules.ValidateCapacityChange(inventory, 39M));
    }

    [TestMethod]
    public void ValidateCapacityChange_ZeroCapacityWithOnlyValuablesAndMinimumConsumables_Allows()
    {
        var inventory = CreateInventory(100M);
        inventory.AddItem(new Valuable { Weight = 999M });
        AddConsumables(inventory, ConsumableType.Health, 3);

        InventoryCapacityRules.ValidateCapacityChange(inventory, 0M);
    }

    #endregion

    #region Inventory wiring

    [TestMethod]
    public void AddItem_ValidItem_AttachesAndSetsBothOwnershipProperties()
    {
        var inventory = CreateInventory(10M);
        var item = new Weapon { Weight = 10M };

        inventory.AddItem(item);

        Assert.AreSame(item, inventory.Items.Single());
        Assert.AreSame(inventory, item.Inventory);
        Assert.AreEqual((int?)inventory.Id, item.InventoryId);
    }

    [TestMethod]
    public void AddItem_InvalidItem_DoesNotChangeInventoryOrOwnership()
    {
        var inventory = CreateInventory(10M);
        var item = new Armor { Weight = 11M };

        Assert.ThrowsException<OverweightException>(() => inventory.AddItem(item));

        Assert.AreEqual(0, inventory.Items.Count);
        Assert.IsNull(item.InventoryId);
        Assert.IsNull(item.Inventory);
        Assert.AreEqual(50M, inventory.Gold);
    }

    [TestMethod]
    public void AddItem_ConsumableLimitReached_DoesNotAttach()
    {
        var inventory = CreateInventory(0M);
        AddConsumables(inventory, ConsumableType.Health, 3);
        var item = Potion(ConsumableType.Health);

        Assert.ThrowsException<ConsumableCapacityException>(() => inventory.AddItem(item));

        Assert.AreEqual(3, inventory.Items.Count);
        Assert.IsNull(item.Inventory);
        Assert.IsNull(item.InventoryId);
    }

    [TestMethod]
    public void AddItem_OwnedItemWithUnloadedNavigation_DoesNotTransferOwnership()
    {
        var inventory = CreateInventory();
        var item = new Weapon { InventoryId = 99 };

        Assert.ThrowsException<InventoryException>(() => inventory.AddItem(item));

        Assert.AreEqual(0, inventory.Items.Count);
        Assert.AreEqual((int?)99, item.InventoryId);
        Assert.IsNull(item.Inventory);
    }

    #endregion

    private static Inventory CreateInventory(decimal capacity = 100M) =>
        new() { Id = 1, Gold = 50M, Capacity = capacity };

    private static Consumable Potion(ConsumableType type) =>
        new() { Name = "Test Potion", ConsumableType = type, Weight = 100M };

    private static void AddConsumables(Inventory inventory, ConsumableType type, int count)
    {
        for (int i = 0; i < count; i++)
            inventory.AddItem(Potion(type));
    }
}