using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests;

[TestClass]
public class ItemFactoryConstructorTests
{
    [TestMethod]
    public void Constructor_NullItemDao_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(
                () => new ItemFactory(
                    null!,
                    Mock.Of<IRandomProvider>()));

        Assert.AreEqual("itemDao", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(
                () => new ItemFactory(
                    Mock.Of<IItemDao>(),
                    null!));

        Assert.AreEqual("randomProvider", exception.ParamName);
    }
}