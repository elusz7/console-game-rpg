using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Items;

[TestClass]
public class ValuableTests
{
    private static Valuable CreateValuable(decimal value = 100, int requiredLevel = 1, int durability = 2)
    {
        return new Valuable
        {
            Name = "Test Valuable",
            Value = value,
            RequiredLevel = requiredLevel,
            Durability = durability
        };
    }

    [TestMethod]
    public void Use_ThrowsInvalidOperationException()
    {
        var valuable = CreateValuable();
        Assert.ThrowsException<InvalidOperationException>(() => valuable.Use());
    }
    
    [TestMethod]
    public void GetSellPrice_ReturnsValue()
    {
        var valuable = CreateValuable(value: 123.45M);
        Assert.AreEqual(123.45M, valuable.GetSellPrice());
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(10)]
    [DataRow(100)]
    public void CalculateLevelByStats_DifferentDurability_DoesNotAffectLevel(int durability)
    {
        var valuable = CreateValuable(value: 32.59M, requiredLevel: 1, durability: durability);

        valuable.CalculateLevelByStats();

        Assert.AreEqual(5, valuable.RequiredLevel);
    }
        
    [TestMethod]
    public void RecoverDurability_ThrowsWithoutChangingDurability()
    {
        var valuable = CreateValuable(durability: 2);

        Assert.ThrowsException<InvalidOperationException>(
            () => valuable.RecoverDurability(10));

        Assert.AreEqual(2, valuable.Durability);
    }
    
    [DataTestMethod]
    [DataRow(1, 2)]
    [DataRow(2, 1)]
    [DataRow(5, 2)]
    [DataRow(6, 1)]
    public void CalculateStatsByLevel_EvenAndOddLevels_SetExpectedDurability(
        int level,
        int expectedDurability)
    {
        var valuable = CreateValuable(requiredLevel: level);

        valuable.CalculateStatsByLevel();

        Assert.AreEqual(expectedDurability, valuable.Durability);
    }
    
    [DataTestMethod]
    [DataRow(1, 9.00)]
    [DataRow(3, 19.95)]
    [DataRow(5, 32.59)]
    [DataRow(7, 46.32)]
    [DataRow(9, 60.87)]
    [DataRow(11, 76.08)]
    [DataRow(13, 91.85)]
    [DataRow(15, 108.13)]
    [DataRow(17, 124.84)]
    [DataRow(19, 141.95)]
    public void CalculateValue_RequiredLevel_SetsExpectedValue(
        int level,
        double expectedValue)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = level
        };

        valuable.CalculateValue();

        Assert.AreEqual((decimal)expectedValue, valuable.Value);
    }
    
    [DataTestMethod]
    [DataRow(0.0, 6.75)]
    [DataRow(0.25, 7.88)]
    [DataRow(0.5, 9.00)]
    [DataRow(0.75, 10.12)]
    [DataRow(0.999999, 11.25)]
    public void CalculateValue_RandomVariance_SetsExpectedValue(
        double randomValue,
        double expectedValue)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(randomValue);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = 1
        };

        valuable.CalculateValue();

        Assert.AreEqual((decimal)expectedValue, valuable.Value);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(10)]
    [DataRow(100)]
    public void CalculateValue_DifferentDurability_DoesNotAffectValue(
        int durability)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = 5,
            Durability = durability
        };

        valuable.CalculateValue();

        Assert.AreEqual(32.59M, valuable.Value);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    public void CalculateValue_InvalidLevel_UsesMinimumLevel(
        int level)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = level
        };

        valuable.CalculateValue();

        Assert.AreEqual(9M, valuable.Value);
    }
    
    [DataTestMethod]
    [DataRow(9.00, 1)]
    [DataRow(19.95, 3)]
    [DataRow(32.59, 5)]
    [DataRow(46.32, 7)]
    [DataRow(60.87, 9)]
    [DataRow(76.08, 11)]
    [DataRow(91.85, 13)]
    [DataRow(108.13, 15)]
    [DataRow(124.84, 17)]
    [DataRow(141.95, 19)]
    public void CalculateLevelByStats_AverageValue_SetsExpectedLevel(
        double value,
        int expectedLevel)
    {
        var valuable = CreateValuable(value: (decimal)value);

        valuable.CalculateLevelByStats();

        Assert.AreEqual(expectedLevel, valuable.RequiredLevel);
    }
    
    [DataTestMethod]
    [DataRow(-10.0)]
    [DataRow(0.0)]
    [DataRow(2.0)]
    [DataRow(5.0)]
    [DataRow(6.0)]
    public void CalculateLevelByStats_LowValue_SetsLevelOne(
        double value)
    {
        var valuable = CreateValuable(
            value: (decimal)value,
            requiredLevel: 10);

        valuable.CalculateLevelByStats();

        Assert.AreEqual(1, valuable.RequiredLevel);
    }
    
    [DataTestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(5)]
    [DataRow(7)]
    [DataRow(9)]
    [DataRow(15)]
    [DataRow(19)]
    public void CalculateValue_ThenCalculateLevelByStats_WithNeutralVariance_PreservesLevel(int level)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock.Setup(r => r.NextDouble()).Returns(0.5);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = level
        };

        valuable.CalculateValue();

        valuable.RequiredLevel = 0;
        valuable.CalculateLevelByStats();

        Assert.AreEqual(level, valuable.RequiredLevel);
    }
    
    [DataTestMethod]
    [DataRow(1, 6.75)]
    [DataRow(3, 14.96)]
    [DataRow(5, 24.45)]
    [DataRow(7, 34.74)]
    [DataRow(9, 45.65)]
    [DataRow(11, 57.06)]
    [DataRow(13, 68.89)]
    [DataRow(15, 81.09)]
    [DataRow(17, 93.63)]
    [DataRow(19, 106.46)]
    public void CalculateMinimumValue_RequiredLevel_ReturnsExpectedValue(int level, double expectedValue)
    {
        var minimumValue = Valuable.CalculateMinimumValue(level);

        Assert.AreEqual((decimal)expectedValue, minimumValue);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    [DataRow(int.MinValue)]
    public void CalculateMinimumValue_InvalidLevel_UsesMinimumLevel(int level)
    {
        var minimumValue = Valuable.CalculateMinimumValue(level);

        Assert.AreEqual(6.75M, minimumValue);
    }
    
    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(5)]
    [DataRow(7)]
    [DataRow(9)]
    [DataRow(11)]
    [DataRow(13)]
    [DataRow(15)]
    [DataRow(17)]
    [DataRow(19)]
    [DataRow(20)]
    public void CalculateMinimumValue_MatchesGeneratedValueAtMinimumVariance(int level)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock.Setup(r => r.NextDouble()).Returns(0.0);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = level
        };

        valuable.CalculateValue();

        var minimumValue = Valuable.CalculateMinimumValue(level);

        Assert.AreEqual(minimumValue, valuable.Value);
    }
    
    [DataTestMethod]
    [DataRow(1, 0.0)]
    [DataRow(1, 0.25)]
    [DataRow(1, 0.5)]
    [DataRow(1, 0.999999)]
    [DataRow(5, 0.0)]
    [DataRow(5, 0.25)]
    [DataRow(5, 0.5)]
    [DataRow(5, 0.999999)]
    [DataRow(10, 0.0)]
    [DataRow(10, 0.25)]
    [DataRow(10, 0.5)]
    [DataRow(10, 0.999999)]
    [DataRow(20, 0.0)]
    [DataRow(20, 0.25)]
    [DataRow(20, 0.5)]
    [DataRow(20, 0.999999)]
    public void CalculateValue_GeneratedValue_IsNeverBelowMinimumValue(int level, double randomValue)
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock.Setup(r => r.NextDouble()).Returns(randomValue);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = level
        };

        valuable.CalculateValue();

        var minimumValue = Valuable.CalculateMinimumValue(level);

        Assert.IsTrue(valuable.Value >= minimumValue, $"Generated value {valuable.Value} was below the minimum value {minimumValue}.");
    }
    
    [TestMethod]
    public void CalculateMinimumValue_HigherLevel_ReturnsHigherValue()
    {
        for (int level = 1; level < 20; level++)
        {
            var currentMinimum = Valuable.CalculateMinimumValue(level);

            var nextMinimum = Valuable.CalculateMinimumValue(level + 1);

            Assert.IsTrue(nextMinimum > currentMinimum, $"Minimum value did not increase between levels {level} and {level + 1}.");
        }
    }
    
    [TestMethod]
    public void CalculateValue_CallsRandomProviderOnce()
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock.Setup(r => r.NextDouble()).Returns(0.5);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = 5
        };

        valuable.CalculateValue();

        randomMock.Verify(r => r.NextDouble(), Times.Once);
    }
    
    [TestMethod]
    public void CalculateValue_ReplacesExistingValue()
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock
            .SetupSequence(r => r.NextDouble())
            .Returns(0.0)
            .Returns(0.5);

        var valuable = new Valuable(randomMock.Object)
        {
            RequiredLevel = 1,
            Value = 1000M
        };

        valuable.CalculateValue();

        Assert.AreEqual(6.75M, valuable.Value);

        valuable.CalculateValue();

        Assert.AreEqual(9M, valuable.Value);

        randomMock.Verify(r => r.NextDouble(), Times.Exactly(2));
    }
}