using ConsoleGameEntities.Helpers;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class HealingCalculatorTests
{
    [TestMethod]
    public void CalculateHealing_ReportsRequestedPreventedOverhealingAndRestoration()
    {
        var result = HealingCalculator.CalculateHealing(20M, 3M, 90, 100);

        Assert.AreEqual(20M, result.Requested);
        Assert.AreEqual(3M, result.PreventedByEffects);
        Assert.AreEqual(17M, result.EffectivePower);
        Assert.AreEqual(7M, result.Overhealing);
        Assert.AreEqual(10, result.Restored);
        Assert.AreEqual(10M, result.WastedPower);
        Assert.AreEqual(0M, result.RoundingAdjustment);
    }

    [DataTestMethod]
    [DataRow(124, 0, 1, -24)]
    [DataRow(150, 0, 2, 50)]
    [DataRow(200, 51, 1, -49)]
    [DataRow(200, 50, 2, 50)]
    [DataRow(49, 0, 0, -49)]
    public void CalculateHealing_FractionalHealing_RoundsAfterReduction(int healingHundredths, int reductionHundredths, int expected, int adjustmentHundredths)
    {
        var result = HealingCalculator.CalculateHealing(healingHundredths / 100M, reductionHundredths / 100M, 50, 100);
        Assert.AreEqual(expected, result.Restored);
        Assert.AreEqual(adjustmentHundredths / 100M, result.RoundingAdjustment);
        Assert.AreEqual(0M, result.Overhealing);
    }

    [TestMethod]
    public void CalculateHealing_ReductionGreaterThanRequested_PreventsOnlyRequested()
    {
        var result = HealingCalculator.CalculateHealing(5M, 20M, 50, 100);
        Assert.AreEqual(5M, result.PreventedByEffects);
        Assert.AreEqual(0M, result.EffectivePower);
        Assert.AreEqual(0, result.Restored);
        Assert.AreEqual(0M, result.Overhealing);
        Assert.AreEqual(5M, result.WastedPower);
    }

    [DataTestMethod]
    [DataRow(100)]
    [DataRow(101)]
    public void CalculateHealing_AtOrAboveMaximum_ReportsOverhealingWithoutRestoration(int currentHealth)
    {
        var result = HealingCalculator.CalculateHealing(10M, 2M, currentHealth, 100);
        Assert.AreEqual(8M, result.Overhealing);
        Assert.AreEqual(0, result.Restored);
        Assert.AreEqual(10M, result.WastedPower);
    }

    [TestMethod]
    public void CalculateHealing_WithZeroRequest_ReturnsZeroAccounting()
    {
        var result = HealingCalculator.CalculateHealing(0M, 10M, 10, 100);
        Assert.AreEqual(0M, result.Requested);
        Assert.AreEqual(0M, result.PreventedByEffects);
        Assert.AreEqual(0M, result.Overhealing);
        Assert.AreEqual(0, result.Restored);
        Assert.AreEqual(0M, result.RoundingAdjustment);
    }

    [TestMethod]
    public void CalculateHealing_MaximumRequest_ClampsToDeficit()
    {
        var result = HealingCalculator.CalculateHealing(decimal.MaxValue, 0M, 90, 100);
        Assert.AreEqual(10, result.Restored);
        Assert.AreEqual(decimal.MaxValue - 10M, result.Overhealing);
    }

    [TestMethod]
    public void CalculateHealing_ExtremeDeficit_ClampsRestorationToIntMaxValue()
    {
        var result = HealingCalculator.CalculateHealing(4294967295M, 0M, int.MinValue, int.MaxValue);
        Assert.AreEqual(int.MaxValue, result.Restored);
        Assert.AreEqual(0M, result.Overhealing);
        Assert.AreEqual(-2147483648M, result.RoundingAdjustment);
    }

    [TestMethod]
    public void CalculateHealing_AccountingIdentity_IncludesRoundingAdjustment()
    {
        var result = HealingCalculator.CalculateHealing(6.75M, 1.25M, 50, 100);
        Assert.AreEqual(6, result.Restored);
        Assert.AreEqual(result.Requested, result.Restored + result.WastedPower - result.RoundingAdjustment);
    }

    [TestMethod]
    public void CalculateHealing_InvalidArguments_Throw()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealingCalculator.CalculateHealing(-0.01M, 0M, 10, 100));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealingCalculator.CalculateHealing(1M, -0.01M, 10, 100));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealingCalculator.CalculateHealing(1M, 0M, 10, 0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealingCalculator.CalculateHealing(1M, 0M, 10, -1));
    }
}
