using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Items;

[TestClass]
public class ArmorTests
{
    private static Mock<IRandomProvider> CreateRandomMock()
    {
        var randomMock = new Mock<IRandomProvider>();

        // Always pass enchantment and reforging failure rolls.
        randomMock
            .Setup(r => r.NextDouble())
            .Returns(1.0);

        return randomMock;
    }
    
    private static Armor CreateArmor(decimal value = 100, int requiredLevel = 1, int defensePower = 10,
        int resistancePower = 10, int durability = 10)
    {
        return new Armor
        {
            Name = "Test Armor",
            Value = value,
            RequiredLevel = requiredLevel,
            Durability = durability,
            DefensePower = defensePower,
            Resistance = resistancePower
        };
    }

    private static Inventory CreateInventory(int gold = 1000)
    {
        return new Inventory { Gold = gold };
    }

    [TestMethod]
    public void GetPurificationPrice_ReturnsHalfValue()
    {
        var armor = CreateArmor(value: 200);
        Assert.AreEqual(100, armor.GetPurificationPrice());
    }

    [TestMethod]
    public void GetEnchantmentPrice_ReturnsValue()
    {
        var armor = CreateArmor(value: 200);
        Assert.AreEqual(200, armor.GetEnchantmentPrice());
    }

    [TestMethod]
    public void Curse_SetsCursedTrue()
    {
        var armor = CreateArmor();
        armor.Curse();
        Assert.IsTrue(armor.IsCursed());
    }

    [TestMethod]
    public void TargetCursed_SetsCursedFalse()
    {
        var armor = CreateArmor();
        armor.Curse();
        armor.TargetCursed();
        Assert.IsFalse(armor.IsCursed());
    }

    [TestMethod]
    public void Equip_SetsEquippedTrue()
    {
        var armor = CreateArmor();
        armor.Equip();
        Assert.IsTrue(armor.IsEquipped());
    }

    [TestMethod]
    public void Unequip_SetsEquippedFalse()
    {
        var armor = CreateArmor();
        armor.Equip();
        armor.Unequip();
        Assert.IsFalse(armor.IsEquipped());
    }

    [TestMethod]
    public void Enchant_ThrowsIfNotInInventory()
    {
        var armor = CreateArmor();
        Assert.ThrowsException<ItemEnchantmentException>(armor.Enchant);
    }

    [TestMethod]
    public void Enchant_ThrowsIfNotEnoughGold()
    {
        var armor = CreateArmor(value: 100);
        armor.Inventory = CreateInventory(gold: 10); // Price will be 100
        Assert.ThrowsException<ItemEnchantmentException>(armor.Enchant);
    }

    [TestMethod]
    public void Enchant_Success_UpdatesStatsValueAndGold()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        // New level = 3; stat pool = 5; defense +2, resistance +3.
        randomMock
            .Setup(r => r.Next(3, 7))
            .Returns(5);

        randomMock
            .Setup(r => r.Next(1, 5))
            .Returns(2);

        var armor = new Armor(randomMock.Object)
        {
            Name = "Test Armor",
            Value = 100M,
            RequiredLevel = 2,
            Durability = 10,
            DefensePower = 10,
            Resistance = 10
        };

        var inventory = CreateInventory(gold: 1000);
        armor.Inventory = inventory;

        // Act
        armor.Enchant();

        // Assert
        Assert.AreEqual(3, armor.RequiredLevel);
        Assert.AreEqual(12, armor.DefensePower);
        Assert.AreEqual(13, armor.Resistance);
        Assert.AreNotEqual(100M, armor.Value);
        Assert.AreEqual(900, inventory.Gold);
    }

    [TestMethod]
    public void Purify_ThrowsIfNotCursed()
    {
        var armor = CreateArmor();
        Assert.ThrowsException<ItemPurificationException>(armor.Purify);
    }

    [TestMethod]
    public void Purify_ThrowsIfNotInInventory()
    {
        var armor = CreateArmor();
        armor.Curse();
        Assert.ThrowsException<ItemPurificationException>(armor.Purify);
    }

    [TestMethod]
    public void Purify_ThrowsIfNotEnoughGold()
    {
        var armor = CreateArmor(value: 100);
        armor.Curse();
        armor.Inventory = CreateInventory(gold: 10); // Price will be 50
        Assert.ThrowsException<ItemPurificationException>(armor.Purify);
    }

    [TestMethod]
    public void Purify_RemovesCurseAndReducesGold()
    {
        var armor = CreateArmor(value: 100);
        armor.Curse();
        var inventory = CreateInventory(gold: 1000);
        armor.Inventory = inventory;

        var oldGold = inventory.Gold;
        armor.Purify();

        Assert.IsFalse(armor.IsCursed());
        Assert.AreEqual(oldGold - 50, inventory.Gold);
    }

    [TestMethod]
    public void CalculateValue_SetsValueBasedOnStats()
    {
        var armor = CreateArmor(requiredLevel: 2, defensePower: 10, resistancePower: 10, durability: 5);
        armor.CalculateValue();
        Assert.IsTrue(armor.Value > 0);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void CalculateStatsByLevel_SetsDurabilityAndDefensiveStats(int level)
    {
        var armor = CreateArmor(requiredLevel: level);

        armor.CalculateStatsByLevel();

        var totalPower = armor.DefensePower + armor.Resistance;

        Assert.AreEqual(50, armor.Durability);
        Assert.IsTrue(totalPower >= level * 5);
        Assert.IsTrue(totalPower < level * 8);
        Assert.IsTrue(armor.DefensePower >= 0);
        Assert.IsTrue(armor.Resistance >= 0);
    }
    
    [DataTestMethod]
    [DataRow(0, 18.00)]
    [DataRow(25, 22.67)]
    [DataRow(50, 27.35)]
    public void CalculateValue_NormalizesDurability(int durability, double expectedValue)
    {
        var randomMock = CreateRandomMock();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);

        var armor = new Armor(randomMock.Object)
        {
            RequiredLevel = 1,
            DefensePower = 10,
            Resistance = 10,
            Durability = durability
        };

        armor.CalculateValue();

        Assert.AreEqual((decimal)expectedValue, armor.Value);
    }

    [TestMethod]
    public void CalculateLevelByStats_SetsRequiredLevel()
    {
        var armor = CreateArmor(defensePower: 50, resistancePower: 50);
        armor.CalculateLevelByStats();
        Assert.AreEqual(15, armor.RequiredLevel);
    }

    [TestMethod]
    public void GetReforgePrice_ReturnsThirtyThreePercentOfValue()
    {
        var armor = CreateArmor(value: 300);
        Assert.AreEqual(99.00M, armor.GetReforgePrice());
    }

    [TestMethod]
    public void Reforge_ThrowsIfNotInInventory()
    {
        var armor = CreateArmor();
        Assert.ThrowsException<ItemReforgeException>(armor.Reforge);
    }

    [TestMethod]
    public void Reforge_ThrowsIfNotEnoughGold()
    {
        var armor = CreateArmor(value: 300);
        armor.Inventory = CreateInventory(gold: 10); // Price will be 99
        Assert.ThrowsException<ItemReforgeException>(armor.Reforge);
    }

    [TestMethod]
    public void Reforge_Success_RedistributesStatsAndDeductsGold()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        randomMock
            .Setup(r => r.Next(0, 21))
            .Returns(7);

        var armor = new Armor(randomMock.Object)
        {
            Name = "Test Armor",
            Value = 300M,
            RequiredLevel = 1,
            DefensePower = 10,
            Resistance = 10
        };

        var inventory = CreateInventory(gold: 1000);
        armor.Inventory = inventory;

        // Act
        armor.Reforge();

        // Assert
        Assert.AreEqual(7, armor.DefensePower);
        Assert.AreEqual(13, armor.Resistance);
        Assert.AreEqual(20, armor.DefensePower + armor.Resistance);
        Assert.AreEqual(300M, armor.Value);
        Assert.AreEqual(901M, inventory.Gold);

        randomMock.Verify(
            r => r.Next(0, 21),
            Times.Once);
    }
    
    [TestMethod]
    public void Enchant_RandomFailure_DeductsGoldWithoutChangingArmor()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        var armor = new Armor(randomMock.Object)
        {
            Value = 100M,
            RequiredLevel = 2,
            Durability = 10,
            DefensePower = 10,
            Resistance = 10
        };

        var inventory = CreateInventory(gold: 1000);
        armor.Inventory = inventory;

        // Act
        var exception = Assert.ThrowsException<ItemEnchantmentException>(
            armor.Enchant);

        // Assert
        StringAssert.Contains(exception.Message, "Enchantment attempt failed");

        Assert.AreEqual(2, armor.RequiredLevel);
        Assert.AreEqual(10, armor.DefensePower);
        Assert.AreEqual(10, armor.Resistance);
        Assert.AreEqual(100M, armor.Value);
        Assert.AreEqual(10, armor.Durability);
        Assert.AreEqual(900, inventory.Gold);
    }
    
    
    private static EquippedRune CreateArmorRune()
    {
        var rune = new ArmorRune
        {
            Name = "Test Armor Rune"
        };

        var inventoryRune = new InventoryRune
        {
            InventoryId = 1,
            Rune = rune,
            Tier = 2,
            Quantity = 1
        };

        return new EquippedRune
        {
            InventoryRune = inventoryRune,
            Tier = 2
        };
    }

    private static EquippedRune CreateWeaponRune()
    {
        var rune = new WeaponRune
        {
            Name = "Test Weapon Rune"
        };

        var inventoryRune = new InventoryRune
        {
            InventoryId = 1,
            Rune = rune,
            Tier = 2,
            Quantity = 1
        };

        return new EquippedRune
        {
            InventoryRune = inventoryRune,
            Tier = 2
        };
    }

    
[TestMethod]
public void EquipRune_ValidArmorRune_EquipsRune()
{
    var armor = CreateArmor();
    var rune = CreateArmorRune();

    armor.EquipRune(rune);

    Assert.AreSame(rune, armor.EquippedRune);
}

[TestMethod]
public void EquipRune_NullRune_ThrowsArgumentNullException()
{
    var armor = CreateArmor();

    Assert.ThrowsException<ArgumentNullException>(
        () => armor.EquipRune(null!));

    Assert.IsNull(armor.EquippedRune);
}

[TestMethod]
public void EquipRune_WeaponRune_ThrowsEquippedRuneException()
{
    var armor = CreateArmor();
    var rune = CreateWeaponRune();

    Assert.ThrowsException<EquippedRuneException>(
        () => armor.EquipRune(rune));

    Assert.IsNull(armor.EquippedRune);
}

[TestMethod]
public void EquipRune_AlreadyHasRune_ThrowsEquippedRuneException()
{
    var armor = CreateArmor();
    var originalRune = CreateArmorRune();
    var newRune = CreateArmorRune();

    armor.EquipRune(originalRune);

    Assert.ThrowsException<EquippedRuneException>(
        () => armor.EquipRune(newRune));

    Assert.AreSame(originalRune, armor.EquippedRune);
}

[TestMethod]
public void ReplaceRune_ValidArmorRune_ReplacesExistingRune()
{
    var armor = CreateArmor();
    var originalRune = CreateArmorRune();
    var newRune = CreateArmorRune();

    armor.EquipRune(originalRune);

    var replacedRune = armor.ReplaceRune(newRune);

    Assert.AreSame(originalRune, replacedRune);
    Assert.AreSame(newRune, armor.EquippedRune);
}

[TestMethod]
public void ReplaceRune_NoRuneEquipped_ThrowsEquippedRuneException()
{
    var armor = CreateArmor();
    var rune = CreateArmorRune();

    Assert.ThrowsException<EquippedRuneException>(
        () => armor.ReplaceRune(rune));

    Assert.IsNull(armor.EquippedRune);
}

[TestMethod]
public void ReplaceRune_WeaponRune_PreservesExistingRune()
{
    var armor = CreateArmor();
    var originalRune = CreateArmorRune();
    var incompatibleRune = CreateWeaponRune();

    armor.EquipRune(originalRune);

    Assert.ThrowsException<EquippedRuneException>(
        () => armor.ReplaceRune(incompatibleRune));

    Assert.AreSame(originalRune, armor.EquippedRune);
}

[TestMethod]
public void ReplaceRune_NullRune_PreservesExistingRune()
{
    var armor = CreateArmor();
    var originalRune = CreateArmorRune();

    armor.EquipRune(originalRune);

    Assert.ThrowsException<ArgumentNullException>(
        () => armor.ReplaceRune(null!));

    Assert.AreSame(originalRune, armor.EquippedRune);
}

[TestMethod]
public void RemoveRune_WithRune_ReturnsRuneAndClearsSocket()
{
    var armor = CreateArmor();
    var originalRune = CreateArmorRune();

    armor.EquipRune(originalRune);

    var removedRune = armor.RemoveRune();

    Assert.AreSame(originalRune, removedRune);
    Assert.IsNull(armor.EquippedRune);
}

[TestMethod]
public void RemoveRune_NoRuneEquipped_ReturnsNull()
{
    var armor = CreateArmor();

    var removedRune = armor.RemoveRune();

    Assert.IsNull(removedRune);
    Assert.IsNull(armor.EquippedRune);
}

[DataTestMethod]
[DataRow(0, 20)]
[DataRow(20, 0)]
public void Reforge_ExtremeStatDistribution_Succeeds(
    int expectedDefense,
    int expectedResistance)
{
    // Arrange
    var randomMock = CreateRandomMock();

    randomMock
        .Setup(r => r.Next(0, 21))
        .Returns(expectedDefense);

    var armor = new Armor(randomMock.Object)
    {
        Name = "Test Armor",
        Value = 300M,
        RequiredLevel = 1,
        DefensePower = 10,
        Resistance = 10,
        Durability = 8
    };

    var inventory = CreateInventory(gold: 1000);
    armor.Inventory = inventory;

    // Act
    armor.Reforge();

    // Assert
    Assert.AreEqual(expectedDefense, armor.DefensePower);
    Assert.AreEqual(expectedResistance, armor.Resistance);

    Assert.AreEqual(
        20,
        armor.DefensePower + armor.Resistance);

    Assert.AreEqual(300M, armor.Value);
    Assert.AreEqual(1, armor.RequiredLevel);
    Assert.AreEqual(8, armor.Durability);
    Assert.AreEqual(901M, inventory.Gold);

    randomMock.Verify(
        r => r.Next(0, 21),
        Times.Once);
}

[DataTestMethod]
[DataRow(-1, 35.00)]
[DataRow(0, 35.00)]
[DataRow(1, 35.80)]
[DataRow(5, 39.00)]
[DataRow(10, 43.00)]
[DataRow(20, 51.00)]
[DataRow(25, 55.00)]
[DataRow(30, 59.00)]
[DataRow(40, 67.00)]
[DataRow(49, 74.20)]
[DataRow(50, 75.00)]
[DataRow(51, 75.00)]
[DataRow(100, 75.00)]
[DataRow(int.MaxValue, 75.00)]
public void GetSellPrice_DurabilityDeterminesResaleValue(int durability, double expectedPrice)
{
    var armor = CreateArmor(value: 100M, durability: durability);

    Assert.AreEqual((decimal)expectedPrice, armor.GetSellPrice());
}

[TestMethod]
public void GetSellPrice_FractionalValue_RoundsToTwoDecimalPlaces()
{
    var armor = CreateArmor(value: 123.45M, durability: 25);

    Assert.AreEqual(67.90M, armor.GetSellPrice());
}

[DataTestMethod]
[DataRow(0)]
[DataRow(4)]
[DataRow(8)]
[DataRow(100)]
public void GetSellPrice_ZeroValue_ReturnsZero(
    int durability)
{
    // Arrange
    var armor = CreateArmor(
        value: 0M,
        durability: durability);

    // Act
    var result = armor.GetSellPrice();

    // Assert
    Assert.AreEqual(0M, result);
}

[DataTestMethod]
[DataRow(0, 35.00)]
[DataRow(1, 35.80)]
[DataRow(10, 43.00)]
[DataRow(25, 55.00)]
[DataRow(50, 75.00)]
[DataRow(100, 75.00)]
public void GetSellPrice_WithEquippedRune_IncludesRuneValue(int durability, double expectedArmorPrice)
{
    var armor = CreateArmor(value: 100M, durability: durability);

    var rune = CreateArmorRune();
    rune.InventoryRune.Rune.Power = 10;

    armor.EquipRune(rune);

    var expectedRuneValue = rune.GetSaleValue() * 0.75M;

    Assert.IsTrue(expectedRuneValue > 0M);

    var expectedPrice = GoldCalculator.Round((decimal)expectedArmorPrice + expectedRuneValue);

    Assert.AreEqual(expectedPrice, armor.GetSellPrice());
    Assert.AreSame(rune, armor.EquippedRune);
}
}