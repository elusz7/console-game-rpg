using ConsoleGameEntities.Helpers;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class GoldCalculatorTests
{
    [DataTestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(4, 0)]
    [DataRow(5, 1)]
    [DataRow(10, 1)]
    [DataRow(1234, 123)]
    [DataRow(1235, 124)]
    [DataRow(1236, 124)]
    [DataRow(9995, 1000)]
    public void Round_PositiveAmounts_UsesTwoDecimalPlacesAndAwayFromZero(int valueThousandths, int expectedCents)
    {
        Assert.AreEqual(expectedCents / 100M, GoldCalculator.Round(valueThousandths / 1000M));
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(-5)]
    [DataRow(-1000)]
    public void Round_NegativeAmounts_Throw(int valueThousandths)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => GoldCalculator.Round(valueThousandths / 1000M));
    }

    [TestMethod]
    public void Round_MaximumDecimal_PreservesValue()
    {
        Assert.AreEqual(decimal.MaxValue, GoldCalculator.Round(decimal.MaxValue));
    }

    [TestMethod]
    public void Round_AlreadyRoundedAmount_IsIdempotent()
    {
        var rounded = GoldCalculator.Round(1.235M);
        Assert.AreEqual(1.24M, rounded);
        Assert.AreEqual(rounded, GoldCalculator.Round(rounded));
    }
}
