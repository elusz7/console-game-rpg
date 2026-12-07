using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Items.Weapons;

[TestClass]
public class WeaponTests
{
    private static Mock<IRandomProvider> CreateRandomMock()
    {
        var randomMock = new Mock<IRandomProvider>();

        // Prevent random enchantment failure by default.
        randomMock
            .Setup(r => r.NextDouble())
            .Returns(1.0);

        return randomMock;
    }
    
    private static Weapon CreateWeapon(decimal value = 100, int requiredLevel = 1, int attackPower = 10,
        int durability = 10)
    {
        return new Weapon
        {
            Name = "Test Weapon",
            Value = value,
            RequiredLevel = requiredLevel,
            AttackPower = attackPower,
            Durability = durability
        };
    }

    private Inventory CreateInventory(int gold = 1000)
    {
        return new Inventory { Gold = gold };
    }

    [TestMethod]
    public void GetPurificationPrice_ReturnsHalfValue()
    {
        var weapon = CreateWeapon(value: 200);
        Assert.AreEqual(100, weapon.GetPurificationPrice());
    }

    [TestMethod]
    public void GetEnchantmentPrice_ReturnsValue()
    {
        var weapon = CreateWeapon(value: 200);
        Assert.AreEqual(200, weapon.GetEnchantmentPrice());
    }

    [TestMethod]
    public void Curse_SetsCursedTrue()
    {
        var weapon = CreateWeapon();
        weapon.Curse();
        Assert.IsTrue(weapon.IsCursed());
    }

    [TestMethod]
    public void TargetCursed_SetsCursedFalse()
    {
        var weapon = CreateWeapon();
        weapon.Curse();
        weapon.TargetCursed();
        Assert.IsFalse(weapon.IsCursed());
    }

    [TestMethod]
    public void Equip_SetsEquippedTrue()
    {
        var weapon = CreateWeapon();
        weapon.Equip();
        Assert.IsTrue(weapon.IsEquipped());
    }

    [TestMethod]
    public void Unequip_SetsEquippedFalse()
    {
        var weapon = CreateWeapon();
        weapon.Equip();
        weapon.Unequip();
        Assert.IsFalse(weapon.IsEquipped());
    }

    [TestMethod]
    public void Enchant_ThrowsIfNotInInventory()
    {
        var weapon = CreateWeapon();
        Assert.ThrowsException<ItemEnchantmentException>(weapon.Enchant);
    }

    [TestMethod]
    public void Enchant_ThrowsIfNotEnoughGold()
    {
        var weapon = CreateWeapon(value: 100);
        weapon.Inventory = CreateInventory(gold: 10); // Price will be 150
        Assert.ThrowsException<ItemEnchantmentException>(weapon.Enchant);
    }

    [TestMethod]
    public void Enchant_Success_UpdatesStatsValueAndGold()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        // New level = 3.
        // newStatMax is generated from Next(9, 19).
        randomMock
            .Setup(r => r.Next(9, 19))
            .Returns(15);

        // newStatMin = floor(15 * 0.33) = 4.
        randomMock
            .Setup(r => r.Next(4, 15))
            .Returns(6);

        var weapon = new Weapon(randomMock.Object)
        {
            Name = "Test Weapon",
            Value = 100M,
            RequiredLevel = 2,
            AttackPower = 10,
            Durability = 10
        };

        var inventory = CreateInventory(gold: 1000);
        weapon.Inventory = inventory;

        // Act
        weapon.Enchant();

        // Assert
        Assert.AreEqual(3, weapon.RequiredLevel);
        Assert.AreEqual(16, weapon.AttackPower);
        Assert.AreNotEqual(100M, weapon.Value);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(900, inventory.Gold);

        randomMock.Verify(r => r.Next(9, 19), Times.Once);
        randomMock.Verify(r => r.Next(4, 15), Times.Once);
    }

    [TestMethod]
    public void Purify_ThrowsIfNotCursed()
    {
        var weapon = CreateWeapon();
        Assert.ThrowsException<ItemPurificationException>(weapon.Purify);
    }

    [TestMethod]
    public void Purify_ThrowsIfNotInInventory()
    {
        var weapon = CreateWeapon();
        weapon.Curse();
        Assert.ThrowsException<ItemPurificationException>(weapon.Purify);
    }

    [TestMethod]
    public void Purify_ThrowsIfNotEnoughGold()
    {
        var weapon = CreateWeapon(value: 100);
        weapon.Curse();
        weapon.Inventory = CreateInventory(gold: 10); // Price will be 50
        Assert.ThrowsException<ItemPurificationException>(weapon.Purify);
    }

    [TestMethod]
    public void Purify_RemovesCurseAndReducesGold()
    {
        var weapon = CreateWeapon(value: 100);
        weapon.Curse();
        var inventory = CreateInventory(gold: 1000);
        weapon.Inventory = inventory;

        var oldGold = inventory.Gold;
        weapon.Purify();

        Assert.IsFalse(weapon.IsCursed());
        Assert.AreEqual(oldGold - 50, inventory.Gold);
    }

    [TestMethod]
    public void CalculateValue_SetsValueBasedOnStats()
    {
        var weapon = CreateWeapon(requiredLevel: 2, attackPower: 10, durability: 5);
        weapon.CalculateValue();
        Assert.IsTrue(weapon.Value > 0);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void CalculateStatsByLevel_SetsDurabilityAndAttackPower(int level)
    {
        var weapon = CreateWeapon(requiredLevel: level);

        weapon.CalculateStatsByLevel();

        Assert.AreEqual(50, weapon.Durability);
        Assert.IsTrue(weapon.AttackPower >= level * 6);
        Assert.IsTrue(weapon.AttackPower < level * 9);
    }
    
    [DataTestMethod]
    [DataRow(0, 19.00)]
    [DataRow(25, 23.67)]
    [DataRow(50, 28.35)]
    public void CalculateValue_NormalizesDurability(int durability, double expectedValue)
    {
        var randomMock = CreateRandomMock();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);

        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = 1,
            AttackPower = 10,
            Durability = durability
        };

        weapon.CalculateValue();

        Assert.AreEqual((decimal)expectedValue, weapon.Value);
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
        var weapon = CreateWeapon(value: 100M, durability: durability);

        Assert.AreEqual((decimal)expectedPrice, weapon.GetSellPrice());
    }

    [TestMethod]
    public void GetSellPrice_FractionalValue_RoundsToTwoDecimalPlaces()
    {
        var weapon = CreateWeapon(value: 123.45M, durability: 25);

        Assert.AreEqual(67.90M, weapon.GetSellPrice());
    }

    [TestMethod]
    public void CalculateLevelByStats_SetsRequiredLevel()
    {
        var weapon = CreateWeapon(attackPower: 95);
        weapon.CalculateLevelByStats();
        Assert.AreEqual(13, weapon.RequiredLevel);
    }
    
    [TestMethod]
    public void Enchant_RandomFailure_DeductsGoldWithoutChangingWeapon()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        var weapon = new Weapon(randomMock.Object)
        {
            Value = 100M,
            RequiredLevel = 2,
            AttackPower = 10,
            Durability = 10
        };

        var inventory = CreateInventory(gold: 1000);
        weapon.Inventory = inventory;

        // Act
        var exception = Assert.ThrowsException<ItemEnchantmentException>(
            weapon.Enchant);

        // Assert
        StringAssert.Contains(exception.Message, "Enchantment attempt failed");

        Assert.AreEqual(2, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(100M, weapon.Value);
        Assert.AreEqual(900, inventory.Gold);
    }
    
    [TestMethod]
    public void Enchant_LevelOverflow_DoesNotModifyWeaponOrGold()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        var weapon = new Weapon(randomMock.Object)
        {
            Value = 100M,
            RequiredLevel = int.MaxValue,
            AttackPower = 10,
            Durability = 10
        };

        var inventory = CreateInventory(gold: 1000);
        weapon.Inventory = inventory;

        // Act
        Assert.ThrowsException<OverflowException>(
            weapon.Enchant);

        // Assert
        Assert.AreEqual(int.MaxValue, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(100M, weapon.Value);
        Assert.AreEqual(1000, inventory.Gold);
    }
    
    [TestMethod]
    public void Enchant_StatOverflow_DoesNotModifyWeaponOrGold()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        // New level = 2.
        randomMock
            .Setup(r => r.Next(6, 13))
            .Returns(9);

        // newStatMin = floor(9 * 0.33) = 2.
        randomMock
            .Setup(r => r.Next(2, 9))
            .Returns(3);

        var weapon = new Weapon(randomMock.Object)
        {
            Value = 100M,
            RequiredLevel = 1,
            AttackPower = int.MaxValue,
            Durability = 10
        };

        var inventory = CreateInventory(gold: 1000);
        weapon.Inventory = inventory;

        // Act
        Assert.ThrowsException<OverflowException>(
            weapon.Enchant);

        // Assert
        Assert.AreEqual(1, weapon.RequiredLevel);
        Assert.AreEqual(int.MaxValue, weapon.AttackPower);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(100M, weapon.Value);
        Assert.AreEqual(1000, inventory.Gold);
    }
    
    [TestMethod]
    public void CalculateStatsByLevel_LevelOverflow_DoesNotModifyStats()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = int.MaxValue,
            AttackPower = 20,
            Durability = 10
        };

        // Act
        Assert.ThrowsException<OverflowException>(
            weapon.CalculateStatsByLevel);

        // Assert
        Assert.AreEqual(20, weapon.AttackPower);
        Assert.AreEqual(10, weapon.Durability);

        randomMock.Verify(
            r => r.Next(It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }
    
    [TestMethod]
    public void CalculateValue_HigherAttackPower_IncreasesValue()
    {
        // Arrange
        var randomMock = CreateRandomMock();

        // Use the same variance for both weapons.
        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        var weakerWeapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = 5,
            Durability = 10,
            AttackPower = 10
        };

        var strongerWeapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = 5,
            Durability = 10,
            AttackPower = 20
        };

        // Act
        weakerWeapon.CalculateValue();
        strongerWeapon.CalculateValue();

        // Assert
        Assert.IsTrue(
            strongerWeapon.Value > weakerWeapon.Value,
            $"Stronger weapon ({strongerWeapon.Value}) should be " +
            $"worth more than weaker weapon ({weakerWeapon.Value}).");
    }
    

}