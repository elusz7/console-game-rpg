using ConsoleGame.Exceptions;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.DungeonTests;

[TestClass]
public class ConfigurationTests
{
    private readonly Mock<IRandomProvider> _random = new();

    private static readonly MythosType ValidMythos =
        Enum.GetValues<MythosType>().First();

    private static readonly CreatureFamily ValidFamily =
        Enum.GetValues<CreatureFamily>().First();

    private Dungeon CreateConfiguredDungeon()
    {
        var dungeon = new Dungeon(_random.Object);

        dungeon.SetParameters(
            10, DungeonSize.Medium, DungeonBalance.Balanced, ValidMythos, ValidFamily);

        return dungeon;
    }

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun)]
    public void SetParameters_ValidConfiguration_StoresValues(DungeonSize size, DungeonBalance balance)
    {
        var dungeon = new Dungeon(_random.Object);

        dungeon.SetParameters(10, size, balance, ValidMythos, ValidFamily);

        Assert.AreEqual(10, dungeon.Level);
        Assert.AreEqual(size, dungeon.Size);
        Assert.AreEqual(balance, dungeon.Balance);
        Assert.AreEqual(ValidMythos, dungeon.Mythos);
        Assert.AreEqual(ValidFamily, dungeon.Family);

        _random.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(30)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void SetParameters_ValidLevel_StoresLevel(int level)
    {
        var dungeon = new Dungeon(_random.Object);

        dungeon.SetParameters(level, DungeonSize.Small, DungeonBalance.Balanced, ValidMythos);

        Assert.AreEqual(level, dungeon.Level);
    }

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-10)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void SetParameters_LevelBelowMinimum_ThrowsArgumentOutOfRangeException(int level)
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(level, DungeonSize.Small, DungeonBalance.Balanced, ValidMythos));

        Assert.AreEqual("level", exception.ParamName);

        _random.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(15)]
    [DataRow(40)]
    [DataRow(int.MaxValue)]
    public void SetParameters_InvalidSize_ThrowsArgumentOutOfRangeException(int size)
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(10, (DungeonSize)size, DungeonBalance.Balanced, ValidMythos));

        Assert.AreEqual("size", exception.ParamName);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void SetParameters_InvalidBalance_ThrowsArgumentOutOfRangeException(int balance)
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(10, DungeonSize.Small, (DungeonBalance)balance, ValidMythos));

        Assert.AreEqual("balance", exception.ParamName);
    }

    [TestMethod]
    public void SetParameters_InvalidMythos_ThrowsArgumentOutOfRangeException()
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(
                10, DungeonSize.Small, DungeonBalance.Balanced, (MythosType)int.MaxValue));

        Assert.AreEqual("mythos", exception.ParamName);
    }

    [TestMethod]
    public void SetParameters_InvalidFamily_ThrowsArgumentOutOfRangeException()
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(
                10, DungeonSize.Small, DungeonBalance.Balanced, null, (CreatureFamily)int.MaxValue));

        Assert.AreEqual("family", exception.ParamName);
    }

    [TestMethod]
    public void SetParameters_MythosOnly_StoresMythos()
    {
        var dungeon = new Dungeon(_random.Object);

        dungeon.SetParameters(10, DungeonSize.Small, DungeonBalance.Balanced, ValidMythos);

        Assert.AreEqual(ValidMythos, dungeon.Mythos);
        Assert.IsNull(dungeon.Family);
    }

    [TestMethod]
    public void SetParameters_FamilyOnly_StoresFamily()
    {
        var dungeon = new Dungeon(_random.Object);

        dungeon.SetParameters(10, DungeonSize.Small, DungeonBalance.Balanced, family: ValidFamily);

        Assert.IsNull(dungeon.Mythos);
        Assert.AreEqual(ValidFamily, dungeon.Family);
    }

    [TestMethod]
    public void SetParameters_BothThemesProvided_PreservesBothValues()
    {
        var dungeon = new Dungeon(_random.Object);

        dungeon.SetParameters(
            10, DungeonSize.Small, DungeonBalance.Balanced, ValidMythos, ValidFamily);

        Assert.AreEqual(ValidMythos, dungeon.Mythos);
        Assert.AreEqual(ValidFamily, dungeon.Family);
    }

    [TestMethod]
    public void SetParameters_NoThemeProvided_ThrowsInvalidDungeonConfiguration()
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<InvalidDungeonConfigurationException>(() =>
            dungeon.SetParameters(10, DungeonSize.Small, DungeonBalance.Balanced));

        Assert.AreEqual(
            "Either mythos or creature family must be provided!",
            exception.Message);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetParameters_ValidMythosAndInvalidFamily_RejectsConfiguration()
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(
                10, DungeonSize.Small, DungeonBalance.Balanced,
                ValidMythos, (CreatureFamily)int.MaxValue));

        Assert.AreEqual("family", exception.ParamName);
    }

    [TestMethod]
    public void SetParameters_InvalidMythosAndValidFamily_RejectsConfiguration()
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            dungeon.SetParameters(
                10, DungeonSize.Small, DungeonBalance.Balanced,
                (MythosType)int.MaxValue, ValidFamily));

        Assert.AreEqual("mythos", exception.ParamName);
    }

    [TestMethod]
    public void SetParameters_CalledAgain_ReplacesConfiguration()
    {
        var dungeon = CreateConfiguredDungeon();

        dungeon.SetParameters(
            20, DungeonSize.Large, DungeonBalance.Overrun, family: ValidFamily);

        Assert.AreEqual(20, dungeon.Level);
        Assert.AreEqual(DungeonSize.Large, dungeon.Size);
        Assert.AreEqual(DungeonBalance.Overrun, dungeon.Balance);
        Assert.IsNull(dungeon.Mythos);
        Assert.AreEqual(ValidFamily, dungeon.Family);
    }

    [TestMethod]
    public void SetParameters_DoesNotReplaceExistingCollections()
    {
        var dungeon = CreateConfiguredDungeon();

        var room = new Room { Name = "Entrance" };
        var monster = new Monster(_random.Object) { Name = "Test Monster" };

        dungeon.Rooms.Add(room);
        dungeon.Monsters.Add(monster);

        var originalRooms = dungeon.Rooms;
        var originalMonsters = dungeon.Monsters;

        dungeon.SetParameters(
            20, DungeonSize.Large, DungeonBalance.Overrun, ValidMythos);

        Assert.AreSame(originalRooms, dungeon.Rooms);
        Assert.AreSame(originalMonsters, dungeon.Monsters);

        Assert.AreSame(room, dungeon.Rooms.Single());
        Assert.AreSame(monster, dungeon.Monsters.Single());
    }

    [DataTestMethod]
    [DataRow("level")]
    [DataRow("size")]
    [DataRow("balance")]
    [DataRow("mythos")]
    [DataRow("family")]
    [DataRow("theme")]
    public void SetParameters_InvalidConfiguration_PreservesPreviousState(string invalidParameter)
    {
        var dungeon = CreateConfiguredDungeon();

        var originalRooms = dungeon.Rooms;
        var originalMonsters = dungeon.Monsters;

        var level = invalidParameter == "level" ? 4 : 20;

        var size = invalidParameter == "size"
            ? (DungeonSize)int.MaxValue
            : DungeonSize.Large;

        var balance = invalidParameter == "balance"
            ? (DungeonBalance)int.MaxValue
            : DungeonBalance.Overrun;

        MythosType? mythos = invalidParameter switch
        {
            "mythos" => (MythosType)int.MaxValue,
            "theme" => null,
            _ => ValidMythos
        };

        CreatureFamily? family = invalidParameter switch
        {
            "family" => (CreatureFamily)int.MaxValue,
            "theme" => null,
            _ => ValidFamily
        };

        if (invalidParameter == "theme")
        {
            Assert.ThrowsException<InvalidDungeonConfigurationException>(() =>
                dungeon.SetParameters(level, size, balance, mythos, family));
        }
        else
        {
            var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
                dungeon.SetParameters(level, size, balance, mythos, family));

            Assert.AreEqual(invalidParameter, exception.ParamName);
        }

        Assert.AreEqual(10, dungeon.Level);
        Assert.AreEqual(DungeonSize.Medium, dungeon.Size);
        Assert.AreEqual(DungeonBalance.Balanced, dungeon.Balance);
        Assert.AreEqual(ValidMythos, dungeon.Mythos);
        Assert.AreEqual(ValidFamily, dungeon.Family);

        Assert.AreSame(originalRooms, dungeon.Rooms);
        Assert.AreSame(originalMonsters, dungeon.Monsters);

        _random.VerifyNoOtherCalls();
    }
}