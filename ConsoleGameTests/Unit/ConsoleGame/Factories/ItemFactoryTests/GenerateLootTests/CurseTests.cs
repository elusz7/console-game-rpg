using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class CurseTests : GenerateLootTestBase
{
    [TestMethod]
    public void NonCursableItems_AreNeverCursed()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Test Consumable", 5),
            CreateValuable("Test Valuable"));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        // Act
        var loot = _factory.GenerateLoot(5, 10, false);

        // Assert
        Assert.AreEqual(
            1,
            loot.OfType<Consumable>().Count());

        Assert.IsTrue(
            loot.OfType<Valuable>().Any());

        Assert.AreEqual(
            0,
            loot.OfType<ICursable>().Count());

        Assert.IsTrue(
            loot.All(item => item is Consumable or Valuable));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CursesAtMostTwoItems(
        bool campaign)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        // Act
        var loot = _factory.GenerateLoot(
            10,
            30,
            campaign);

        // Assert
        var eligibleItems = loot
            .OfType<ICursable>()
            .ToList();

        Assert.AreEqual(5, loot.Count);
        Assert.AreEqual(5, eligibleItems.Count);

        Assert.AreEqual(
            2,
            eligibleItems.Count(item => item.IsCursed()));

        Assert.AreEqual(
            3,
            eligibleItems.Count(item => !item.IsCursed()));
    }

    [TestMethod]
    public void NormalMode_UsesNormalCurseChance()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.03);

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        var eligibleItems = loot
            .OfType<ICursable>()
            .ToList();

        Assert.AreEqual(2, loot.Count);
        Assert.AreEqual(2, eligibleItems.Count);

        Assert.AreEqual(
            0,
            eligibleItems.Count(item => item.IsCursed()));
    }

    [TestMethod]
    public void CampaignMode_UsesCampaignCurseChance()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.03);

        // Act
        var loot = _factory.GenerateLoot(10, 10, true);

        // Assert
        var eligibleItems = loot
            .OfType<ICursable>()
            .ToList();

        Assert.AreEqual(2, loot.Count);
        Assert.AreEqual(2, eligibleItems.Count);

        Assert.AreEqual(
            2,
            eligibleItems.Count(item => item.IsCursed()));
    }

    [DataTestMethod]
    [DataRow(0.0)]
    [DataRow(0.001)]
    [DataRow(0.01)]
    [DataRow(0.019)]
    [DataRow(0.019999)]
    public void NormalMode_RollBelowThreshold_CursesEquipment(
        double randomValue)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(randomValue);

        // Act
        var loot = _factory.GenerateLoot(1, 2, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var equipment = loot
            .OfType<ICursable>()
            .Single();

        Assert.IsTrue(equipment.IsCursed());
    }

    [DataTestMethod]
    [DataRow(0.02)]
    [DataRow(0.020001)]
    [DataRow(0.03)]
    [DataRow(0.05)]
    [DataRow(0.5)]
    [DataRow(0.999999)]
    public void NormalMode_RollAtOrAboveThreshold_DoesNotCurseEquipment(
        double randomValue)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(randomValue);

        // Act
        var loot = _factory.GenerateLoot(1, 2, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var equipment = loot
            .OfType<ICursable>()
            .Single();

        Assert.IsFalse(equipment.IsCursed());
    }

    [DataTestMethod]
    [DataRow(0.0, true)]
    [DataRow(0.019999, true)]
    [DataRow(0.02, true)]
    [DataRow(0.03, true)]
    [DataRow(0.049, true)]
    [DataRow(0.049999, true)]
    [DataRow(0.05, false)]
    [DataRow(0.050001, false)]
    [DataRow(0.1, false)]
    [DataRow(0.5, false)]
    [DataRow(0.999999, false)]
    public void CampaignMode_CurseRoll_ProducesExpectedResult(
        double randomValue,
        bool expectedCursed)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(randomValue);

        // Act
        var loot = _factory.GenerateLoot(1, 2, true);

        // Assert
        Assert.AreEqual(1, loot.Count);

        var equipment = loot
            .OfType<ICursable>()
            .Single();

        Assert.AreEqual(
            expectedCursed,
            equipment.IsCursed());
    }

    [TestMethod]
    public void CurseApplication_DoesNotModifyCoreTemplates()
    {
        // Arrange
        var weaponTemplate = CreateWeapon(
            "Test Weapon", 10);

        var armorTemplate = CreateArmor(
            "Test Armor", 10);

        var originalWeaponValue = weaponTemplate.Value;
        var originalArmorValue = armorTemplate.Value;

        var originalWeaponAttack = weaponTemplate.AttackPower;
        var originalArmorDefense = armorTemplate.DefensePower;
        var originalArmorResistance = armorTemplate.Resistance;

        SetupAvailableItems(
            weaponTemplate,
            armorTemplate);

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        SetupWeaponAndArmorSelection();

        Assert.IsFalse(weaponTemplate.IsCursed());
        Assert.IsFalse(armorTemplate.IsCursed());

        // Act
        var loot = _factory.GenerateLoot(10, 10, true);

        // Assert
        Assert.AreEqual(2, loot.Count);

        var weapon = loot.OfType<Weapon>().Single();
        var armor = loot.OfType<Armor>().Single();

        // Generated items are cursed.
        Assert.IsTrue(weapon.IsCursed());
        Assert.IsTrue(armor.IsCursed());

        // Templates remain uncursed.
        Assert.IsFalse(weaponTemplate.IsCursed());
        Assert.IsFalse(armorTemplate.IsCursed());

        Assert.AreNotSame(weaponTemplate, weapon);
        Assert.AreNotSame(armorTemplate, armor);

        Assert.IsTrue(weaponTemplate.IsCore);
        Assert.IsTrue(armorTemplate.IsCore);

        // Template values and stats remain unchanged.
        Assert.AreEqual(
            originalWeaponValue,
            weaponTemplate.Value);

        Assert.AreEqual(
            originalArmorValue,
            armorTemplate.Value);

        Assert.AreEqual(
            originalWeaponAttack,
            weaponTemplate.AttackPower);

        Assert.AreEqual(
            originalArmorDefense,
            armorTemplate.DefensePower);

        Assert.AreEqual(
            originalArmorResistance,
            armorTemplate.Resistance);
    }

    [TestMethod]
    public void CurseApplication_ShufflesEligibleEquipment()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns(0);

        // Act
        var loot = _factory.GenerateLoot(10, 30, false);

        // Assert
        var weapons = loot
            .OfType<Weapon>()
            .ToList();

        Assert.AreEqual(5, weapons.Count);

        // Original loot order is preserved.
        // The shuffled curse order is:
        // 1, 2, 3, 4, 0 (zero-based indices).

        Assert.IsFalse(weapons[0].IsCursed());
        Assert.IsTrue(weapons[1].IsCursed());
        Assert.IsTrue(weapons[2].IsCursed());
        Assert.IsFalse(weapons[3].IsCursed());
        Assert.IsFalse(weapons[4].IsCursed());

        // Verify shuffle calls.
        _randomProviderMock.Verify(
            r => r.Next(5),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(4),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Once);
    }

    [TestMethod]
    public void CurseApplication_StopsRollingAfterMaximumCurses()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        // Act — no curses.
        var uncursedLoot = _factory.GenerateLoot(
            10, 30, false);

        var uncursedRunCalls = _randomProviderMock
            .Invocations
            .Count(invocation =>
                invocation.Method.Name ==
                nameof(IRandomProvider.NextDouble));

        _randomProviderMock.Invocations.Clear();

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        // Act — successful curse rolls.
        var cursedLoot = _factory.GenerateLoot(
            10, 30, false);

        var cursedRunCalls = _randomProviderMock
            .Invocations
            .Count(invocation =>
                invocation.Method.Name ==
                nameof(IRandomProvider.NextDouble));

        // Assert
        Assert.AreEqual(5, uncursedLoot.Count);
        Assert.AreEqual(5, cursedLoot.Count);

        Assert.AreEqual(
            0,
            uncursedLoot.OfType<ICursable>()
                .Count(item => item.IsCursed()));

        Assert.AreEqual(
            2,
            cursedLoot.OfType<ICursable>()
                .Count(item => item.IsCursed()));

        Assert.AreEqual(
            3,
            uncursedRunCalls - cursedRunCalls,
            "Curse application should stop rolling " +
            "after two successful curses.");
    }

    [TestMethod]
    public void CurseApplication_DoesNotChangeLootCount()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon", 10),
            CreateConsumable("Test Consumable", 10));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        // Act — uncursed loot.
        var uncursedLoot = _factory.GenerateLoot(
            10, 30, false);

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        // Act — cursed loot.
        var cursedLoot = _factory.GenerateLoot(
            10, 30, false);

        // Assert
        Assert.AreEqual(7, uncursedLoot.Count);
        Assert.AreEqual(7, cursedLoot.Count);

        Assert.AreEqual(
            5,
            uncursedLoot.OfType<Weapon>().Count());

        Assert.AreEqual(
            5,
            cursedLoot.OfType<Weapon>().Count());

        Assert.AreEqual(
            2,
            uncursedLoot.OfType<Consumable>().Count());

        Assert.AreEqual(
            2,
            cursedLoot.OfType<Consumable>().Count());

        Assert.AreEqual(
            0,
            uncursedLoot.OfType<ICursable>()
                .Count(item => item.IsCursed()));

        Assert.AreEqual(
            2,
            cursedLoot.OfType<ICursable>()
                .Count(item => item.IsCursed()));

        CollectionAssert.AreEqual(
            uncursedLoot.Select(item => item.Name).ToArray(),
            cursedLoot.Select(item => item.Name).ToArray());
    }
}