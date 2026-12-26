using ConsoleGameEntities.Helpers;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class HealthProgressionCalculatorTests
{
    [DataTestMethod]
    [DataRow(2, 13)]
    [DataRow(3, 14)]
    [DataRow(5, 18)]
    [DataRow(7, 20)]
    [DataRow(9, 24)]
    [DataRow(10, 25)]
    [DataRow(20, 40)]
    public void CalculateInitialHealth_UsesMidpointToEvenRounding(int healthBase, int expected)
    {
        Assert.AreEqual(expected, HealthProgressionCalculator.CalculateInitialHealth(healthBase));
    }

    [DataTestMethod]
    [DataRow(2, 4)]
    [DataRow(3, 5)]
    [DataRow(9, 11)]
    [DataRow(10, 12)]
    [DataRow(20, 22)]
    public void CalculateExpectedHealthIncrease_UsesMeanOfInclusiveGrowthRange(int healthBase, int expectedHalfUnits)
    {
        Assert.AreEqual(expectedHalfUnits / 2M, HealthProgressionCalculator.CalculateExpectedHealthIncrease(healthBase));
    }

    [DataTestMethod]
    [DataRow(7, 1, 20)]
    [DataRow(7, 2, 24)]
    [DataRow(7, 3, 29)]
    [DataRow(7, 4, 34)]
    [DataRow(10, 20, 139)]
    [DataRow(10, 30, 199)]
    public void CalculateExpectedMaxHealth_AccumulatesGrowthBeforeRounding(int healthBase, int level, int expected)
    {
        Assert.AreEqual(expected, HealthProgressionCalculator.CalculateExpectedMaxHealth(healthBase, level));
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(int.MaxValue)]
    public void HealthCalculation_InvalidHealthBase_Throws(int healthBase)
    {
        Assert.ThrowsException<InvalidOperationException>(() => HealthProgressionCalculator.ValidateHealthBase(healthBase));
        Assert.ThrowsException<InvalidOperationException>(() => HealthProgressionCalculator.CalculateInitialHealth(healthBase));
        Assert.ThrowsException<InvalidOperationException>(() => HealthProgressionCalculator.CalculateExpectedHealthIncrease(healthBase));
        Assert.ThrowsException<InvalidOperationException>(() => HealthProgressionCalculator.CalculateExpectedMaxHealth(healthBase, 1));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void CalculateExpectedMaxHealth_NonPositiveLevel_Throws(int level)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealthProgressionCalculator.CalculateExpectedMaxHealth(10, level));
    }

    [TestMethod]
    public void CalculateInitialHealth_Overflow_Throws()
    {
        Assert.ThrowsException<OverflowException>(() => HealthProgressionCalculator.CalculateInitialHealth(int.MaxValue - 1));
    }

    [TestMethod]
    public void CalculateExpectedMaxHealth_Overflow_Throws()
    {
        Assert.ThrowsException<OverflowException>(() => HealthProgressionCalculator.CalculateExpectedMaxHealth(10, int.MaxValue));
    }
}
