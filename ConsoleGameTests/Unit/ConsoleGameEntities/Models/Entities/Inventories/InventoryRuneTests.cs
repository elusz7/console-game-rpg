
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Runes;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities.Inventories;

[TestClass]
public class InventoryRuneTests
{
    private static InventoryRune CreateInventoryRune(int quantity = 3)
    {
        return new InventoryRune
        {
            InventoryId = 1,
            RuneId = 1,
            Tier = 2,
            Quantity = quantity
        };
    }
    
    private static EquippedRune CreateEquippedRune(
        InventoryRune inventoryRune)
    {
        return new EquippedRune
        {
            InventoryRune = inventoryRune,
            InventoryId = inventoryRune.InventoryId,
            RuneId = inventoryRune.RuneId,
            Tier = inventoryRune.Tier
        };
    }

    [TestMethod]
    public void AddEquippedRune_ValidRune_AddsToCollection()
    {
        var inventoryRune = CreateInventoryRune();
        var equippedRune = CreateEquippedRune(inventoryRune);

        inventoryRune.AddEquippedRune(equippedRune);

        Assert.AreEqual(1, inventoryRune.EquippedRunes.Count);
        CollectionAssert.Contains(
            inventoryRune.EquippedRunes, equippedRune);
        Assert.AreEqual(3, inventoryRune.Quantity);
    }

    [TestMethod]
    public void RemoveEquippedRune_ExistingRune_RemovesAndDecrementsQuantity()
    {
        var inventoryRune = CreateInventoryRune();
        var equippedRune = CreateEquippedRune(inventoryRune);

        inventoryRune.AddEquippedRune(equippedRune);

        inventoryRune.RemoveEquippedRune(equippedRune);

        Assert.AreEqual(0, inventoryRune.EquippedRunes.Count);
        Assert.AreEqual(2, inventoryRune.Quantity);
    }

    [TestMethod]
    public void GetNumberOfUnequippedCopies_NoEquippedRunes_ReturnsQuantity()
    {
        var inventoryRune = CreateInventoryRune(quantity: 5);

        var result = inventoryRune.GetNumberOfUnequippedCopies();

        Assert.AreEqual(5, result);
    }

    [TestMethod]
    [DataRow(5, 1, 4)]
    [DataRow(5, 3, 2)]
    [DataRow(5, 5, 0)]
    [DataRow(1, 1, 0)]
    public void GetNumberOfUnequippedCopies_WithEquippedRunes_ReturnsExpected(
        int quantity,
        int equippedCount,
        int expected)
    {
        var inventoryRune = CreateInventoryRune(quantity);

        for (int i = 0; i < equippedCount; i++)
        {
            inventoryRune.AddEquippedRune(CreateEquippedRune(inventoryRune));
        }

        var result = inventoryRune.GetNumberOfUnequippedCopies();

        Assert.AreEqual(expected, result);
    }
    
    [TestMethod]
    public void RemoveEquippedRune_NonexistentRune_ThrowsRuneNotFoundException()
    {
        // Arrange
        var inventoryRune = CreateInventoryRune(quantity: 3);
        var nonexistentRune = CreateEquippedRune(inventoryRune);

        // Act
        Assert.ThrowsException<RuneNotFoundException>(
            () => inventoryRune.RemoveEquippedRune(nonexistentRune));

        // Assert
        Assert.AreEqual(3, inventoryRune.Quantity);
        Assert.AreEqual(0, inventoryRune.EquippedRunes.Count);
    }
    
    
    [TestMethod]
    public void AddEquippedRune_NoAvailableCopies_ThrowsInventoryException()
    {
        var inventoryRune = CreateInventoryRune(quantity: 1);
        inventoryRune.AddEquippedRune(CreateEquippedRune(inventoryRune));

        Assert.ThrowsException<InventoryException>(
            () => inventoryRune.AddEquippedRune(CreateEquippedRune(inventoryRune)));

        Assert.AreEqual(1, inventoryRune.EquippedRunes.Count);
        Assert.AreEqual(1, inventoryRune.Quantity);
    }

    [TestMethod]
    public void AddEquippedRune_DuplicateRune_ThrowsEquippedRuneException()
    {
        var inventoryRune = CreateInventoryRune(quantity: 2);
        var equippedRune = CreateEquippedRune(inventoryRune);

        inventoryRune.AddEquippedRune(equippedRune);

        Assert.ThrowsException<EquippedRuneException>(
            () => inventoryRune.AddEquippedRune(equippedRune));

        Assert.AreEqual(1, inventoryRune.EquippedRunes.Count);
        Assert.AreEqual(2, inventoryRune.Quantity);
    }

    [TestMethod]
    public void AddEquippedRune_NullRune_ThrowsArgumentNullException()
    {
        var inventoryRune = CreateInventoryRune();

        Assert.ThrowsException<ArgumentNullException>(
            () => inventoryRune.AddEquippedRune(null!));

        Assert.AreEqual(0, inventoryRune.EquippedRunes.Count);
        Assert.AreEqual(3, inventoryRune.Quantity);
    }

}
