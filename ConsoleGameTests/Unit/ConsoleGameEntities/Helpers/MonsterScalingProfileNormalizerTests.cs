using ConsoleGameEntities.Helpers;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class MonsterScalingProfileNormalizerTests
{
    [DataTestMethod]
    [DataRow(0, 100, 100)]
    [DataRow(25, 125, 125)]
    [DataRow(50, 150, 150)]
    [DataRow(75, 175, 175)]
    [DataRow(100, 200, 200)]
    public void Normalize_Weights_BlendExpectedDamageAndHealth(int weightPercent, int expectedDamageTenths, int expectedHealth)
    {
        var individual = new MonsterScalingProfile(20M, 200);
        var shared = new MonsterScalingProfile(10M, 100);

        var result = MonsterScalingProfileNormalizer.Normalize(individual, shared, weightPercent / 100M);

        Assert.AreEqual(expectedDamageTenths / 10M, result.BaseDamage);
        Assert.AreEqual(expectedHealth, result.MaxHealth);
    }

    [TestMethod]
    public void Normalize_MidpointHealth_RoundsAwayFromZero()
    {
        var result = MonsterScalingProfileNormalizer.Normalize(new(12M, 101), new(8M, 100), 0.5M);
        Assert.AreEqual(10M, result.BaseDamage);
        Assert.AreEqual(101, result.MaxHealth);
    }

    [TestMethod]
    public void Normalize_IndividualBelowShared_BlendsInCorrectDirection()
    {
        var result = MonsterScalingProfileNormalizer.Normalize(new(4M, 40), new(12M, 120), 0.25M);
        Assert.AreEqual(new MonsterScalingProfile(10M, 100), result);
    }

    [TestMethod]
    public void Normalize_MinimumValidProfiles_RemainAtOne()
    {
        Assert.AreEqual(new MonsterScalingProfile(1M, 1), MonsterScalingProfileNormalizer.Normalize(new(1M, 1), new(1M, 1), 0.5M));
    }

    [TestMethod]
    public void Normalize_FractionalDamage_IsNotRoundedToInteger()
    {
        Assert.AreEqual(1.375M, MonsterScalingProfileNormalizer.Normalize(new(1.25M, 10), new(1.5M, 10), 0.5M).BaseDamage);
    }

    [TestMethod]
    public void Normalize_DoesNotModifyInputProfiles()
    {
        var individual = new MonsterScalingProfile(20M, 200);
        var shared = new MonsterScalingProfile(10M, 100);
        MonsterScalingProfileNormalizer.Normalize(individual, shared, 0.5M);
        Assert.AreEqual(new MonsterScalingProfile(20M, 200), individual);
        Assert.AreEqual(new MonsterScalingProfile(10M, 100), shared);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(101)]
    public void Normalize_InvalidWeight_Throws(int weightPercent)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileNormalizer.Normalize(new(2M, 2), new(3M, 3), weightPercent / 100M));
    }

    [TestMethod]
    public void Normalize_NullProfiles_Throw()
    {
        Assert.ThrowsException<ArgumentNullException>(() => MonsterScalingProfileNormalizer.Normalize(null!, new(1M, 1), 0M));
        Assert.ThrowsException<ArgumentNullException>(() => MonsterScalingProfileNormalizer.Normalize(new(1M, 1), null!, 1M));
    }

    [DataTestMethod]
    [DataRow(0, 1)]
    [DataRow(-1, 1)]
    [DataRow(1, 0)]
    [DataRow(1, -1)]
    public void Normalize_InvalidProfiles_RejectsEvenUnusedEndpoint(int damage, int health)
    {
        var invalid = new MonsterScalingProfile(damage, health);
        var valid = new MonsterScalingProfile(1M, 1);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileNormalizer.Normalize(invalid, valid, 0M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MonsterScalingProfileNormalizer.Normalize(valid, invalid, 1M));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(50)]
    [DataRow(100)]
    public void ScalingOptions_ValidWeight_DoesNotThrow(int weightPercent)
    {
        new MonsterScalingOptions(weightPercent / 100M).Validate();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(101)]
    public void ScalingOptions_InvalidWeight_Throws(int weightPercent)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new MonsterScalingOptions(weightPercent / 100M).Validate());
    }

    [TestMethod]
    public void ScalingProfile_ValidMinimum_DoesNotThrow()
    {
        new MonsterScalingProfile(1M, 1).Validate();
    }
}
