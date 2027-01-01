using ConsoleGameEntities.Helpers;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class IngredientDropCalculatorTests
{
    [DataTestMethod]
    [DataRow(0.0, 1, 0.3333333333333333)]
    [DataRow(10.0, 3, 11.0)]
    [DataRow(10.5, 6, 12.5)]
    [DataRow(99.0, 3, 100.0)]
    [DataRow(99.0, 30, 100.0)]
    [DataRow(100.0, 1, 100.0)]
    public void CalculateDropChance_AddsLevelBonusAndCapsAtOneHundred(double baseRate, int level, double expected)
    {
        var result = IngredientDropCalculator.CalculateDropChance(baseRate, level);
        Assert.AreEqual(expected, result, 0.0000001);
    }

    [DataTestMethod]
    [DataRow(0.0, true)]
    [DataRow(0.24999, true)]
    [DataRow(0.25, false)]
    [DataRow(0.25001, false)]
    [DataRow(0.99999, false)]
    public void EvaluateDrop_ExactThresholdIsExclusive(double roll, bool successful)
    {
        var result = IngredientDropCalculator.EvaluateDrop(24, 3, roll);
        Assert.AreEqual(25.0, result.EffectiveChance, 0.0000001);
        Assert.AreEqual(roll, result.Roll);
        Assert.AreEqual(roll * 100, result.RollPercentage, 0.0000001);
        Assert.AreEqual(successful, result.Successful);
        Assert.AreEqual(successful, IngredientDropCalculator.IsSuccessfulDrop(24, 3, roll));
    }

    [TestMethod]
    public void EvaluateDrop_ChanceCappedAtMaximum_AllValidRollsSucceed()
    {
        var result = IngredientDropCalculator.EvaluateDrop(99, 30, 0.999999);
        Assert.AreEqual(100.0, result.EffectiveChance);
        Assert.IsTrue(result.Successful);
    }

    [DataTestMethod]
    [DataRow(-0.01)]
    [DataRow(100.01)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void CalculateDropChance_InvalidRate_Throws(double rate)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => IngredientDropCalculator.CalculateDropChance(rate, 1));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void CalculateDropChance_InvalidLevel_Throws(int level)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => IngredientDropCalculator.CalculateDropChance(10, level));
    }

    [DataTestMethod]
    [DataRow(-0.1)]
    [DataRow(1.0)]
    [DataRow(1.1)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void EvaluateDrop_InvalidRoll_Throws(double roll)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => IngredientDropCalculator.EvaluateDrop(10, 3, roll));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => IngredientDropCalculator.IsSuccessfulDrop(10, 3, roll));
    }
}
