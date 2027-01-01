using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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
            .Returns(0.99);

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

    private static Inventory CreateInventory(decimal gold = 1000M)
    {
        return new Inventory { Gold = gold };
    }

    [TestMethod]
    public void GetPurificationPrice_ReturnsHalfValue()
    {
        var weapon = CreateWeapon(value: 200);
        Assert.AreEqual(100M, weapon.GetPurificationPrice());
    }

    [TestMethod]
    public void GetEnchantmentPrice_ReturnsValue()
    {
        var weapon = CreateWeapon(value: 200);
        Assert.AreEqual(200M, weapon.GetEnchantmentPrice());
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
        weapon.Inventory = CreateInventory(gold: 10); // Price is the weapon's current value.
        Assert.ThrowsException<ItemEnchantmentException>(weapon.Enchant);
        Assert.AreEqual(10M, weapon.Inventory.Gold);
        Assert.AreEqual(1, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(100M, weapon.Value);
        Assert.AreEqual(10, weapon.Durability);
    }

    [TestMethod]
    public void Enchant_Success_UpdatesStatsValueAndGold()
    {
        // Arrange
        var randomMock = CreateRandomMock();
        randomMock.SetupSequence(r => r.NextDouble()).Returns(0.99).Returns(0.5);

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
        Assert.AreEqual(35.88M, weapon.Value);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(900M, inventory.Gold);

        randomMock.Verify(r => r.Next(9, 19), Times.Once);
        randomMock.Verify(r => r.Next(4, 15), Times.Once);
        randomMock.Verify(r => r.NextDouble(), Times.Exactly(2));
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
        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(10M, weapon.Inventory.Gold);
        Assert.AreEqual(100M, weapon.Value);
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
        Assert.AreEqual(oldGold - 50M, inventory.Gold);
    }

    [TestMethod]
    public void CalculateValue_SetsValueBasedOnStats()
    {
        var randomMock = CreateRandomMock();
        randomMock.Setup(r => r.NextDouble()).Returns(0.5);
        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = 2,
            AttackPower = 10,
            Durability = 5
        };
        weapon.CalculateValue();
        Assert.AreEqual(22.26M, weapon.Value);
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
        Assert.AreEqual(900M, inventory.Gold);
        randomMock.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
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
        Assert.AreEqual(1000M, inventory.Gold);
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
        Assert.AreEqual(1000M, inventory.Gold);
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

    [TestMethod]
    public void GetPurificationPrice_FractionalHalfValue_RoundsAwayFromZero()
    {
        var weapon = CreateWeapon(value: 100.01M);

        Assert.AreEqual(50.01M, weapon.GetPurificationPrice());
    }

    [TestMethod]
    public void GetEnchantmentPrice_FractionalValue_RoundsAwayFromZero()
    {
        var weapon = CreateWeapon(value: 100.005M);

        Assert.AreEqual(100.01M, weapon.GetEnchantmentPrice());
    }

    [TestMethod]
    public void Purify_ExactFractionalPrice_RemovesCurseAndConsumesAllGold()
    {
        var weapon = CreateWeapon(value: 100.01M);
        weapon.Curse();
        var inventory = CreateInventory(gold: 50.01M);
        weapon.Inventory = inventory;

        weapon.Purify();

        Assert.IsFalse(weapon.IsCursed());
        Assert.AreEqual(0M, inventory.Gold);
        Assert.AreEqual(100.01M, weapon.Value);
        Assert.AreEqual(1, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(10, weapon.Durability);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 1, false)]
    [DataRow(DamageType.Martial, 20, true)]
    [DataRow(DamageType.Magical, 1, false)]
    [DataRow(DamageType.Magical, 20, true)]
    [DataRow(DamageType.Hybrid, 1, false)]
    [DataRow(DamageType.Hybrid, 20, true)]
    public void CalculateStatsByLevel_UsesExpectedRangeForEveryDamageType(DamageType damageType, int level, bool useUpperBoundary)
    {
        var randomMock = CreateRandomMock();
        var minimum = level * 6;
        var exclusiveMaximum = level * 9;
        var expectedAttack = useUpperBoundary ? exclusiveMaximum - 1 : minimum;
        randomMock.Setup(r => r.Next(minimum, exclusiveMaximum)).Returns(expectedAttack);

        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = level,
            DamageType = damageType,
            Value = 50M,
            AttackPower = 1,
            Durability = 5
        };

        weapon.CalculateStatsByLevel();

        Assert.AreEqual(expectedAttack, weapon.AttackPower);
        Assert.AreEqual(Item.MAX_DURABILITY, weapon.Durability);
        Assert.AreEqual(damageType, weapon.DamageType);
        Assert.AreEqual(level, weapon.RequiredLevel);
        Assert.AreEqual(50M, weapon.Value);
        randomMock.Verify(r => r.Next(minimum, exclusiveMaximum), Times.Once);
    }

    [DataTestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 1)]
    [DataRow(7, 1)]
    [DataRow(11, 1)]
    [DataRow(12, 2)]
    [DataRow(15, 2)]
    [DataRow(26, 3)]
    [DataRow(27, 4)]
    [DataRow(95, 13)]
    public void CalculateLevelByStats_RoundsAttackPowerAndEnforcesMinimumLevel(int attackPower, int expectedLevel)
    {
        var weapon = CreateWeapon(requiredLevel: 20, attackPower: attackPower);

        weapon.CalculateLevelByStats();

        Assert.AreEqual(expectedLevel, weapon.RequiredLevel);
        Assert.AreEqual(attackPower, weapon.AttackPower);
    }

    [DataTestMethod]
    [DataRow(0.0, 26.18)]
    [DataRow(0.5, 28.35)]
    [DataRow(0.75, 29.44)]
    public void CalculateValue_AppliesExpectedRandomVariance(double roll, double expectedValue)
    {
        var randomMock = CreateRandomMock();
        randomMock.Setup(r => r.NextDouble()).Returns(roll);
        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = 1,
            AttackPower = 10,
            Durability = Item.MAX_DURABILITY
        };

        weapon.CalculateValue();

        Assert.AreEqual((decimal)expectedValue, weapon.Value);
        randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

    [DataTestMethod]
    [DataRow(2, 0.039, true)]
    [DataRow(2, 0.04, false)]
    [DataRow(30, 0.599, true)]
    [DataRow(30, 0.60, false)]
    [DataRow(50, 0.599, true)]
    [DataRow(50, 0.60, false)]
    public void Enchant_FailureChance_UsesLevelAndSixtyPercentCap(int level, double roll, bool shouldFail)
    {
        var randomMock = CreateRandomMock();
        randomMock.SetupSequence(r => r.NextDouble()).Returns(roll).Returns(0.5);
        var newLevel = level + 1;
        var statMax = newLevel * 3;
        var statMin = Math.Max(1, (int)Math.Floor(statMax * 0.33));
        randomMock.Setup(r => r.Next(newLevel * 3, newLevel * 6 + 1)).Returns(statMax);
        randomMock.Setup(r => r.Next(statMin, statMax)).Returns(statMin);

        var inventory = CreateInventory(gold: 100M);
        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = level,
            AttackPower = 10,
            Value = 100M,
            Durability = 10,
            DamageType = DamageType.Hybrid,
            Inventory = inventory
        };

        if (shouldFail)
        {
            var exception = Assert.ThrowsException<ItemEnchantmentException>(weapon.Enchant);
            StringAssert.Contains(exception.Message, "Enchantment attempt failed");
            Assert.AreEqual(level, weapon.RequiredLevel);
            Assert.AreEqual(10, weapon.AttackPower);
            Assert.AreEqual(100M, weapon.Value);
            randomMock.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
            randomMock.Verify(r => r.NextDouble(), Times.Once);
        }
        else
        {
            weapon.Enchant();

            Assert.AreEqual(newLevel, weapon.RequiredLevel);
            Assert.AreEqual(10 + statMin, weapon.AttackPower);
            Assert.IsTrue(weapon.Value > 0M);
            randomMock.Verify(r => r.Next(newLevel * 3, newLevel * 6 + 1), Times.Once);
            randomMock.Verify(r => r.Next(statMin, statMax), Times.Once);
            randomMock.Verify(r => r.NextDouble(), Times.Exactly(2));
        }

        Assert.AreEqual(0M, inventory.Gold);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(DamageType.Hybrid, weapon.DamageType);
    }

    [TestMethod]
    public void Enchant_ValuationRandomFailure_DoesNotModifyWeaponOrGold()
    {
        var randomMock = CreateRandomMock();
        randomMock.SetupSequence(r => r.NextDouble())
            .Returns(0.99)
            .Throws(new InvalidOperationException("Valuation failed."));
        randomMock.Setup(r => r.Next(9, 19)).Returns(15);
        randomMock.Setup(r => r.Next(4, 15)).Returns(6);

        var inventory = CreateInventory(gold: 1000M);
        var weapon = new Weapon(randomMock.Object)
        {
            RequiredLevel = 2,
            AttackPower = 10,
            Value = 100M,
            Durability = 10,
            DamageType = DamageType.Hybrid,
            Inventory = inventory
        };
        weapon.Equip();

        Assert.ThrowsException<InvalidOperationException>(weapon.Enchant);

        Assert.AreEqual(2, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(100M, weapon.Value);
        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(1000M, inventory.Gold);
        Assert.AreEqual(DamageType.Hybrid, weapon.DamageType);
        Assert.IsTrue(weapon.IsEquipped());
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void Clone_PreservesWeaponDefinitionWithoutSharingEquipmentState(DamageType damageType)
    {
        var source = CreateWeapon(value: 125.5M, requiredLevel: 5, attackPower: 36, durability: 25);
        source.Id = 7;
        source.Description = "Test weapon description";
        source.IsCore = true;
        source.ItemType = "Weapon";
        source.Weight = 2.25M;
        source.DamageType = damageType;
        source.InventoryId = 1;
        source.Inventory = CreateInventory();
        source.Curse();
        source.Equip();

        var clone = source.Clone();

        Assert.AreNotSame(source, clone);
        Assert.AreEqual(0, clone.Id);
        Assert.AreEqual(source.Name, clone.Name);
        Assert.AreEqual(source.Description, clone.Description);
        Assert.AreEqual(source.IsCore, clone.IsCore);
        Assert.AreEqual(source.ItemType, clone.ItemType);
        Assert.AreEqual(source.Value, clone.Value);
        Assert.AreEqual(source.Weight, clone.Weight);
        Assert.AreEqual(source.RequiredLevel, clone.RequiredLevel);
        Assert.AreEqual(source.AttackPower, clone.AttackPower);
        Assert.AreEqual(source.Durability, clone.Durability);
        Assert.AreEqual(damageType, clone.DamageType);
        Assert.IsTrue(clone.IsCursed());
        Assert.IsFalse(clone.IsEquipped());
        Assert.IsNull(clone.InventoryId);
        Assert.IsNull(clone.Inventory);

        clone.TargetCursed();
        clone.AttackPower = 99;

        Assert.IsTrue(source.IsCursed());
        Assert.IsTrue(source.IsEquipped());
        Assert.AreEqual(36, source.AttackPower);
    }
}
