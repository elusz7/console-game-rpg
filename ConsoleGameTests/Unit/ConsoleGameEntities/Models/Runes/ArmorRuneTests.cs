using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Runes;

[TestClass]
public class ArmorRuneTests
{
    private static ArmorRune CreateRune(int power = 5)
    {
        return new ArmorRune
        {
            Name = "Test Armor Rune",
            RuneType = "ArmorRune",
            Power = power,
            Rarity = RarityLevel.Common,
            Element = ElementType.Ice
        };
    }

    [DataTestMethod]
    [DataRow(1, 5)]
    [DataRow(2, 10)]
    [DataRow(3, 15)]
    public void Use_ValidTier_ReturnsScaledPower(
        int tier,
        int expectedPower)
    {
        // Arrange
        var rune = CreateRune(power: 5);

        // Act
        var result = rune.Use(tier);

        // Assert
        Assert.AreEqual(expectedPower, result);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void Use_InvalidTier_ThrowsArgumentOutOfRangeException(
        int tier)
    {
        // Arrange
        var rune = CreateRune();

        var originalPower = rune.Power;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => rune.Use(tier));

        // Assert
        Assert.AreEqual(originalPower, rune.Power);
    }

    [TestMethod]
    public void Use_NegativePower_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var rune = CreateRune(power: -10);

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => rune.Use(2));

        // Assert
        Assert.AreEqual(-10, rune.Power);
    }

    [TestMethod]
    public void Use_PowerOverflow_ThrowsOverflowException()
    {
        // Arrange
        var rune = CreateRune(power: int.MaxValue);

        // Act
        Assert.ThrowsException<OverflowException>(
            () => rune.Use(2));

        // Assert
        Assert.AreEqual(int.MaxValue, rune.Power);
    }
}