using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Runes;

[TestClass]
public class EquippedRuneTests
{
    private static EquippedRune CreateEquippedRune(RarityLevel rarity)
    {
        var rune = new WeaponRune
        {
            Name = "Test Rune",
            Element = ElementType.Fire,
            Power = 2,
            Rarity = rarity,
            Duration = 3
        };

        var inventoryRune = new InventoryRune
        {
            InventoryId = 1,
            Rune = rune,
            Tier = 1,
            Quantity = 1
        };

        return new EquippedRune
        {
            Id = 1,
            Tier = 1,
            InventoryRune = inventoryRune
        };
    }

    [TestMethod]
    public void ApplyStatusEffect_CommonRarity_SucceedsBelowProbabilityThreshold()
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);

        var result = equippedRune.ApplyStatusEffect(0.0099);

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void ApplyStatusEffect_CommonRarity_FailsAtProbabilityThreshold()
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);

        var result = equippedRune.ApplyStatusEffect(0.01);

        Assert.IsFalse(result);
    }

    [TestMethod]
    public void ApplyStatusEffect_MythicRarity_SucceedsBelowProbabilityThreshold()
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Mythic);

        var result = equippedRune.ApplyStatusEffect(0.3499);

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void ApplyStatusEffect_MythicRarity_FailsAtProbabilityThreshold()
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Mythic);

        var result = equippedRune.ApplyStatusEffect(0.35);

        Assert.IsFalse(result);
    }

    [TestMethod]
    [DataRow(RarityLevel.Common, 0.01)]
    [DataRow(RarityLevel.Uncommon, 0.03)]
    [DataRow(RarityLevel.Rare, 0.08)]
    [DataRow(RarityLevel.Epic, 0.12)]
    [DataRow(RarityLevel.Legendary, 0.20)]
    [DataRow(RarityLevel.Mythic, 0.35)]
    public void ApplyStatusEffect_EachRarity_UsesExpectedProbability(
        RarityLevel rarity,
        double threshold)
    {
        var equippedRune = CreateEquippedRune(rarity);

        Assert.IsTrue(equippedRune.ApplyStatusEffect(threshold - 0.0001));
        Assert.IsFalse(equippedRune.ApplyStatusEffect(threshold));
    }

    [TestMethod]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    [DataRow(1.5)]
    public void ApplyStatusEffect_InvalidRoll_ThrowsArgumentOutOfRangeException(
        double roll)
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equippedRune.ApplyStatusEffect(roll));
    }

    [TestMethod]
    [DataRow(RarityLevel.Common, 1, 1)]
    [DataRow(RarityLevel.Common, 3, 3)]
    [DataRow(RarityLevel.Uncommon, 1, 2)]
    [DataRow(RarityLevel.Rare, 2, 4)]
    [DataRow(RarityLevel.Epic, 3, 6)]
    [DataRow(RarityLevel.Legendary, 2, 6)]
    [DataRow(RarityLevel.Mythic, 3, 8)]
    public void GetStatusEffectPower_UsesRarityAndTier(
        RarityLevel rarity,
        int tier,
        int expectedPower)
    {
        var equippedRune = CreateEquippedRune(rarity);
        equippedRune.Tier = tier;

        Assert.AreEqual(expectedPower, equippedRune.GetStatusEffectPower());
    }

    [TestMethod]
    [DataRow(2, 1, 1)]
    [DataRow(2, 2, 2)]
    [DataRow(2, 3, 3)]
    [DataRow(3, 1, 2)]
    [DataRow(3, 2, 3)]
    [DataRow(3, 3, 5)]
    [DataRow(10, 3, 15)]
    public void GetDoTDamage_UsesHalfElementalPowerRoundedUp(
        int runePower,
        int tier,
        int expectedDamage)
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = runePower;
        equippedRune.Tier = tier;

        var result = equippedRune.GetDoTDamage();

        Assert.AreEqual(expectedDamage, result.dotDamage);
    }

    [TestMethod]
    public void GetDoTDamage_NeverReturnsLessThanOne()
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = 0;

        var result = equippedRune.GetDoTDamage();

        Assert.AreEqual(1, result.dotDamage);
    }

    [TestMethod]
    [DataRow(ElementType.Fire, ElementDamageType.Burning)]
    [DataRow(ElementType.Lightning, ElementDamageType.Static)]
    [DataRow(ElementType.Ice, ElementDamageType.Frostbite)]
    [DataRow(ElementType.Nature, ElementDamageType.Poisoned)]
    [DataRow(ElementType.Radiance, ElementDamageType.Weakened)]
    [DataRow(ElementType.Abyssal, ElementDamageType.Despair)]
    public void GetDoTDamage_UsesExpectedDamageType(
        ElementType element,
        ElementDamageType expectedType)
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        ((WeaponRune)equippedRune.InventoryRune.Rune).Element = element;

        var result = equippedRune.GetDoTDamage();

        Assert.AreEqual(expectedType, result.dotDamageType);
    }

    [TestMethod]
    [DataRow(ElementType.Fire, ElementalStatusEffectType.Charred)]
    [DataRow(ElementType.Lightning, ElementalStatusEffectType.Shocked)]
    [DataRow(ElementType.Ice, ElementalStatusEffectType.Frozen)]
    [DataRow(ElementType.Nature, ElementalStatusEffectType.Snared)]
    [DataRow(ElementType.Radiance, ElementalStatusEffectType.Blinded)]
    [DataRow(ElementType.Abyssal, ElementalStatusEffectType.Corrupted)]
    public void GetElementalStatusEffect_ReturnsExpectedStatus(
        ElementType element,
        ElementalStatusEffectType expectedStatus)
    {
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        ((WeaponRune)equippedRune.InventoryRune.Rune).Element = element;

        Assert.AreEqual(expectedStatus, equippedRune.GetElementalStatusEffect());
    }


    [DataTestMethod]
    [DataRow(5, 1, 5)]
    [DataRow(5, 2, 10)]
    [DataRow(5, 3, 15)]
    [DataRow(10, 3, 30)]
    public void GetElementalAttack_ValidTier_ReturnsScaledDamage(
        int power,
        int tier,
        int expectedDamage)
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = power;
        equippedRune.Tier = tier;

        // Act
        var result = equippedRune.GetElementalPower();

        // Assert
        Assert.AreEqual(expectedDamage, result);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void GetElementalAttack_InvalidTier_ThrowsArgumentOutOfRangeException(
        int tier)
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.Tier = tier;

        var originalPower = equippedRune.InventoryRune.Rune.Power;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equippedRune.GetElementalPower());

        // Assert
        Assert.AreEqual(tier, equippedRune.Tier);
        Assert.AreEqual(originalPower, equippedRune.InventoryRune.Rune.Power);
    }

    [TestMethod]
    public void GetElementalAttack_NegativePower_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = -10;
        equippedRune.Tier = 2;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equippedRune.GetElementalPower());

        // Assert
        Assert.AreEqual(-10, equippedRune.InventoryRune.Rune.Power);
        Assert.AreEqual(2, equippedRune.Tier);
    }

    [TestMethod]
    public void GetElementalAttack_Overflow_ThrowsOverflowException()
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = int.MaxValue;
        equippedRune.Tier = 2;

        // Act
        Assert.ThrowsException<OverflowException>(() => equippedRune.GetElementalPower());

        // Assert
        Assert.AreEqual(int.MaxValue, equippedRune.InventoryRune.Rune.Power);
        Assert.AreEqual(2, equippedRune.Tier);
    }


    [TestMethod]
    public void GetDoTDamage_MaxIntPower_DoesNotOverflowRounding()
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = int.MaxValue;
        equippedRune.Tier = 1;

        // Act
        var result = equippedRune.GetDoTDamage();

        // Assert
        Assert.AreEqual(1_073_741_824, result.dotDamage);
        Assert.AreEqual(ElementDamageType.Burning, result.dotDamageType);
    }

    [TestMethod]
    public void GetDoTDamage_DamageOverflow_ThrowsOverflowException()
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.InventoryRune.Rune.Power = int.MaxValue;
        equippedRune.Tier = 2;

        // Act
        Assert.ThrowsException<OverflowException>(() => equippedRune.GetDoTDamage());

        // Assert
        Assert.AreEqual(int.MaxValue, equippedRune.InventoryRune.Rune.Power);
        Assert.AreEqual(2, equippedRune.Tier);
    }


    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void GetStatusEffectPower_InvalidTier_ThrowsArgumentOutOfRangeException(
        int tier)
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);
        equippedRune.Tier = tier;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equippedRune.GetStatusEffectPower());

        // Assert
        Assert.AreEqual(tier, equippedRune.Tier);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(6)]
    [DataRow(int.MaxValue)]
    public void GetStatusEffectPower_InvalidRarity_ThrowsRuneException(
        int rarityValue)
    {
        // Arrange
        var rarity = (RarityLevel)rarityValue;
        var equippedRune = CreateEquippedRune(rarity);

        // Act
        Assert.ThrowsException<RuneException>(() => equippedRune.GetStatusEffectPower());

        // Assert
        Assert.AreEqual(rarity, equippedRune.InventoryRune.Rune.Rarity);
    }

    [TestMethod]
    public void GetStatusEffectPower_Overflow_ThrowsOverflowException()
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Mythic);
        equippedRune.Tier = int.MaxValue;

        // Act
        Assert.ThrowsException<OverflowException>(() => equippedRune.GetStatusEffectPower());

        // Assert
        Assert.AreEqual(int.MaxValue, equippedRune.Tier);
        Assert.AreEqual(RarityLevel.Mythic, equippedRune.InventoryRune.Rune.Rarity);
    }


    [TestMethod]
    public void ApplyStatusEffect_NaN_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var equippedRune = CreateEquippedRune(RarityLevel.Common);

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equippedRune.ApplyStatusEffect(double.NaN));

        // Assert
        Assert.AreEqual(RarityLevel.Common, equippedRune.InventoryRune.Rune.Rarity);
    }

    [DataTestMethod]
    [DataRow(RarityLevel.Common, 1, 8)]
    [DataRow(RarityLevel.Common, 2, 16)]
    [DataRow(RarityLevel.Common, 3, 24)]
    [DataRow(RarityLevel.Uncommon, 1, 16)]
    [DataRow(RarityLevel.Uncommon, 2, 32)]
    [DataRow(RarityLevel.Uncommon, 3, 48)]
    [DataRow(RarityLevel.Rare, 1, 24)]
    [DataRow(RarityLevel.Rare, 2, 48)]
    [DataRow(RarityLevel.Rare, 3, 72)]
    [DataRow(RarityLevel.Epic, 1, 32)]
    [DataRow(RarityLevel.Epic, 2, 64)]
    [DataRow(RarityLevel.Epic, 3, 96)]
    [DataRow(RarityLevel.Legendary, 1, 40)]
    [DataRow(RarityLevel.Legendary, 2, 80)]
    [DataRow(RarityLevel.Legendary, 3, 120)]
    [DataRow(RarityLevel.Mythic, 1, 48)]
    [DataRow(RarityLevel.Mythic, 2, 96)]
    [DataRow(RarityLevel.Mythic, 3, 144)]
    public void GetSaleValue_EveryRarityAndTier_ReturnsExpectedValue(RarityLevel rarity, int tier, int expected)
    {
        var equipped = CreateEquippedRune(rarity);
        equipped.Tier = tier;
        equipped.InventoryRune.Rune.Power = 4;

        Assert.AreEqual((decimal)expected, equipped.GetSaleValue());
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GetSaleValue_InvalidTier_Throws(int tier)
    {
        var equipped = CreateEquippedRune(RarityLevel.Common);
        equipped.Tier = tier;
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equipped.GetSaleValue());
    }

    [TestMethod]
    public void GetSaleValue_NegativePower_Throws()
    {
        var equipped = CreateEquippedRune(RarityLevel.Common);
        equipped.InventoryRune.Rune.Power = -1;
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => equipped.GetSaleValue());
    }

    [TestMethod]
    public void GetSaleValue_InvalidRarity_Throws()
    {
        var equipped = CreateEquippedRune((RarityLevel)999);
        Assert.ThrowsException<RuneException>(() => equipped.GetSaleValue());
    }

    [TestMethod]
    public void GetSaleValue_ZeroPower_ReturnsZero()
    {
        var equipped = CreateEquippedRune(RarityLevel.Mythic);
        equipped.InventoryRune.Rune.Power = 0;
        Assert.AreEqual(0M, equipped.GetSaleValue());
    }

    [TestMethod]
    public void GetSaleValue_NullInventoryRuneOrDefinition_Throws()
    {
        var missingOwner = new EquippedRune { Tier = 1 };
        var missingDefinition = new EquippedRune { Tier = 1, InventoryRune = new InventoryRune() };

        Assert.ThrowsException<ArgumentNullException>(() => missingOwner.GetSaleValue());
        Assert.ThrowsException<ArgumentNullException>(() => missingDefinition.GetSaleValue());
    }
}
