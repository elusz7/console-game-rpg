
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Runes;

[TestClass]
public class WeaponRuneTests
{
    private static WeaponRune CreateRune(
        int power = 5,
        RarityLevel rarity = RarityLevel.Common)
    {
        return new WeaponRune
        {
            Name = "Test Weapon Rune",
            RuneType = "WeaponRune",
            Power = power,
            Rarity = rarity,
            Element = ElementType.Fire,
            Duration = 3
        };
    }

    [DataTestMethod]
    [DataRow(1, 5)]
    [DataRow(2, 10)]
    [DataRow(3, 15)]
    public void Use_ValidTier_ReturnsScaledDamage(
        int tier,
        int expectedDamage)
    {
        // Arrange
        var rune = CreateRune(power: 5);

        // Act
        var result = rune.Use(tier);

        // Assert
        Assert.AreEqual(expectedDamage, result.Damage);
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
        var originalRarity = rune.Rarity;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => rune.Use(tier));

        // Assert
        Assert.AreEqual(originalPower, rune.Power);
        Assert.AreEqual(originalRarity, rune.Rarity);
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
    public void Use_DamageOverflow_ThrowsOverflowException()
    {
        // Arrange
        var rune = CreateRune(power: int.MaxValue);

        // Act
        Assert.ThrowsException<OverflowException>(
            () => rune.Use(2));

        // Assert
        Assert.AreEqual(int.MaxValue, rune.Power);
    }

    [DataTestMethod]
    [DataRow(RarityLevel.Common, 1.0)]
    [DataRow(RarityLevel.Uncommon, 3.0)]
    [DataRow(RarityLevel.Rare, 8.0)]
    [DataRow(RarityLevel.Epic, 12.0)]
    [DataRow(RarityLevel.Legendary, 20.0)]
    [DataRow(RarityLevel.Mythic, 35.0)]
    public void StatusEffectChance_AllRarities_ReturnsExpectedChance(
        RarityLevel rarity,
        double expectedChance)
    {
        // Arrange
        var rune = CreateRune(rarity: rarity);

        // Act
        var chance = rune.StatusEffectChance;

        // Assert
        Assert.AreEqual(expectedChance, chance);
    }

    [DataTestMethod]
    [DataRow((RarityLevel)(-1))]
    [DataRow((RarityLevel)6)]
    [DataRow((RarityLevel)int.MaxValue)]
    public void StatusEffectChance_InvalidRarity_ThrowsRuneException(
        RarityLevel rarity)
    {
        // Arrange
        var rune = CreateRune(rarity: rarity);

        // Act & Assert
        Assert.ThrowsException<RuneException>(
            () => _ = rune.StatusEffectChance);
    }
}
