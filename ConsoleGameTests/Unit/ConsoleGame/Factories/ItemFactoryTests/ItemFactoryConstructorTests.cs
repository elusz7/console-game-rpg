using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using Microsoft.Extensions.Logging;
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
                    Mock.Of<IRandomProvider>(),
                    Mock.Of<ILogger<ItemFactory>>()));

        Assert.AreEqual("itemDao", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(
                () => new ItemFactory(
                    Mock.Of<IItemDao>(),
                    null!,
                    Mock.Of<ILogger<ItemFactory>>()));

        Assert.AreEqual("randomProvider", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(
                () => new ItemFactory(
                    Mock.Of<IItemDao>(),
                    Mock.Of<IRandomProvider>(),
                    null!));

        Assert.AreEqual("logger", exception.ParamName);
    }
}