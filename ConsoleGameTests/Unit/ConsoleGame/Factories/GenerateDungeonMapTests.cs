using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class GenerateDungeonMapTests
{
    private Mock<IRoomDao> _roomDao = null!;
    private Mock<IMapHelper> _mapHelper = null!;

    private MapFactory _factory = null!;
    private List<Room> _roomTemplates = null!;

    [TestInitialize]
    public void Setup()
    {
        _roomDao = new Mock<IRoomDao>();
        _mapHelper = new Mock<IMapHelper>();

        _roomTemplates = CreateRoomTemplates(30);

        _roomDao.Setup(d => d.GetAllRooms())
            .Returns(() => _roomTemplates);

        _mapHelper.Setup(h => h.CreateDungeonMap(
                It.IsAny<int>(), It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
                new List<Room>
                {
                    entrance
                }.Concat(rooms
                    .Where(room => !ReferenceEquals(room, entrance))
                    .Take(count - 1))
                    .ToList());

        _factory = new MapFactory(
            _roomDao.Object,
            _mapHelper.Object,
            NullLogger<MapFactory>.Instance);
    }

    private static List<Room> CreateRoomTemplates(int combatRoomCount)
    {
        var rooms = new List<Room>
        {
            new Room
            {
                Id = 1,
                Name = "Entrance",
                Description = "Dungeon entrance."
            }
        };

        for (var i = 0; i < combatRoomCount; i++)
        {
            rooms.Add(new Room
            {
                Id = i + 2,
                Name = $"Room {i + 1}",
                Description = $"Description for room {i + 1}."
            });
        }

        return rooms;
    }

    #region Dungeon size and dependency delegation

    [DataTestMethod]
    [DataRow(DungeonSize.Small, 11)]
    [DataRow(DungeonSize.Medium, 21)]
    [DataRow(DungeonSize.Large, 31)]
    public void GenerateDungeonMap_ValidSize_RequestsCorrectRoomCount(
        DungeonSize size, int expectedRoomCount)
    {
        // Act
        var rooms = _factory.GenerateDungeonMap(size);

        // Assert
        Assert.AreEqual(expectedRoomCount, rooms.Count);

        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                expectedRoomCount,
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Once);

        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(DungeonSize.Small, 10)]
    [DataRow(DungeonSize.Medium, 20)]
    [DataRow(DungeonSize.Large, 30)]
    public void GenerateDungeonMap_RequestedSize_ExcludesEntrance(
        DungeonSize size, int expectedCombatRoomCount)
    {
        var rooms = _factory.GenerateDungeonMap(size);

        var entrances = rooms.Count(r =>
            string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase));

        Assert.AreEqual(1, entrances);
        Assert.AreEqual(expectedCombatRoomCount, rooms.Count - entrances);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(15)]
    [DataRow(25)]
    [DataRow(40)]
    [DataRow(int.MaxValue)]
    public void GenerateDungeonMap_InvalidSize_ThrowsBeforeAccessingDependencies(int size)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GenerateDungeonMap((DungeonSize)size));

        Assert.AreEqual("size", exception.ParamName);

        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_UsesDungeonMapHelperExclusively()
    {
        _factory.GenerateDungeonMap(DungeonSize.Small);

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Once);

        _mapHelper.Verify(
            h => h.CreateCampaignMap(
                It.IsAny<int>(),
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Never);

        _mapHelper.Verify(
            h => h.FindUnconnectedRooms(
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Never);

        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_PassesAllAvailableRoomTemplatesToHelper()
    {
        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, entrance, rooms) =>
            {
                Assert.AreEqual(31, rooms.Count);

                Assert.IsTrue(rooms.Any(r => ReferenceEquals(r, entrance)));
            })
            .Returns((int count, Room _, List<Room> rooms) =>
                rooms.Take(count).ToList());

        _factory.GenerateDungeonMap(DungeonSize.Small);

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_ReturnsMapHelperResult()
    {
        var expectedRooms = CreateRoomTemplates(10);

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns(expectedRooms);

        var result = _factory.GenerateDungeonMap(DungeonSize.Small);

        Assert.AreSame(expectedRooms, result);
    }

    #endregion

    #region Entrance resolution

    [TestMethod]
    public void GenerateDungeonMap_ValidEntrance_PassesClonedEntranceToHelper()
    {
        var originalEntrance = _roomTemplates.Single(r => r.Name == "Entrance");

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, entrance, rooms) =>
            {
                Assert.AreNotSame(originalEntrance, entrance);

                Assert.AreEqual(originalEntrance.Id, entrance.Id);
                Assert.AreEqual(originalEntrance.Name, entrance.Name);
                Assert.AreEqual(originalEntrance.Description, entrance.Description);

                Assert.IsTrue(rooms.Any(r => ReferenceEquals(r, entrance)));
            })
            .Returns((int count, Room _, List<Room> rooms) =>
                rooms.Take(count).ToList());

        _factory.GenerateDungeonMap(DungeonSize.Small);
    }

    [DataTestMethod]
    [DataRow("Entrance")]
    [DataRow("entrance")]
    [DataRow("ENTRANCE")]
    [DataRow("EnTrAnCe")]
    public void GenerateDungeonMap_EntranceNameIsCaseInsensitive(string entranceName)
    {
        _roomTemplates[0].Name = entranceName;

        var rooms = _factory.GenerateDungeonMap(DungeonSize.Small);

        Assert.AreEqual(11, rooms.Count);

        Assert.IsTrue(rooms.Any(r =>
            string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase)));

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.Is<Room>(r => r.Name == entranceName),
                It.IsAny<List<Room>>()),
            Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_EntranceIsNotFirstTemplate_StillIdentifiesEntrance()
    {
        var entrance = _roomTemplates[0];

        _roomTemplates.RemoveAt(0);
        _roomTemplates.Add(entrance);

        var rooms = _factory.GenerateDungeonMap(DungeonSize.Small);

        Assert.AreEqual(11, rooms.Count);
        Assert.AreEqual("Entrance", rooms[0].Name);

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.Is<Room>(r => r.Name == "Entrance"),
                It.IsAny<List<Room>>()),
            Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_NoEntrance_ThrowsInvalidOperationException()
    {
        _roomTemplates.RemoveAll(r => r.Name == "Entrance");

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        Assert.AreEqual(
            "Cannot generate a dungeon map without an entrance.",
            exception.Message);

        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);
        _roomDao.VerifyNoOtherCalls();

        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_EmptyRoomTemplates_ThrowsInvalidOperationException()
    {
        _roomTemplates.Clear();

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        Assert.AreEqual(
            "Cannot generate a dungeon map without an entrance.",
            exception.Message);

        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);
        _roomDao.VerifyNoOtherCalls();

        _mapHelper.VerifyNoOtherCalls();
    }

    #endregion

    #region Room cloning and template integrity

    [TestMethod]
    public void GenerateDungeonMap_ClonesEveryRoomTemplate()
    {
        _mapHelper.Setup(h => h.CreateDungeonMap(
                31, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, _, rooms) =>
            {
                Assert.AreEqual(_roomTemplates.Count, rooms.Count);

                for (var i = 0; i < rooms.Count; i++)
                {
                    Assert.AreNotSame(_roomTemplates[i], rooms[i]);
                    Assert.AreEqual(_roomTemplates[i].Id, rooms[i].Id);
                    Assert.AreEqual(_roomTemplates[i].Name, rooms[i].Name);
                    Assert.AreEqual(_roomTemplates[i].Description, rooms[i].Description);
                }
            })
            .Returns((int count, Room _, List<Room> rooms) =>
                rooms.Take(count).ToList());

        _factory.GenerateDungeonMap(DungeonSize.Large);
    }

    [TestMethod]
    public void GenerateDungeonMap_DoesNotPassOriginalTemplateCollectionToHelper()
    {
        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, _, rooms) =>
            {
                Assert.AreNotSame(_roomTemplates, rooms);
            })
            .Returns((int count, Room _, List<Room> rooms) =>
                rooms.Take(count).ToList());

        _factory.GenerateDungeonMap(DungeonSize.Small);
    }

    [TestMethod]
    public void GenerateDungeonMap_ConfiguredRoomConnections_AreNotCopiedToRuntimeRooms()
    {
        var entrance = _roomTemplates[0];
        var firstRoom = _roomTemplates[1];

        entrance.North = firstRoom;
        entrance.NorthId = firstRoom.Id;

        firstRoom.South = entrance;
        firstRoom.SouthId = entrance.Id;

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, _, rooms) =>
            {
                foreach (var room in rooms)
                {
                    Assert.IsNull(room.North);
                    Assert.IsNull(room.South);
                    Assert.IsNull(room.East);
                    Assert.IsNull(room.West);
                }
            })
            .Returns((int count, Room _, List<Room> rooms) =>
                rooms.Take(count).ToList());

        _factory.GenerateDungeonMap(DungeonSize.Small);

        // Original configured map remains intact.
        Assert.AreSame(firstRoom, entrance.North);
        Assert.AreSame(entrance, firstRoom.South);

        Assert.AreEqual(firstRoom.Id, entrance.NorthId);
        Assert.AreEqual(entrance.Id, firstRoom.SouthId);
    }

    [TestMethod]
    public void GenerateDungeonMap_ExistingTemplateMonsters_AreNotCopiedToRuntimeRooms()
    {
        var templateRoom = _roomTemplates[1];

        var templateMonster = new Monster
        {
            Name = "Template Monster",
            Room = templateRoom
        };

        templateRoom.Monsters.Add(templateMonster);

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, _, rooms) =>
            {
                Assert.IsTrue(rooms.All(r => r.Monsters.Count == 0));
            })
            .Returns((int count, Room _, List<Room> rooms) =>
                rooms.Take(count).ToList());

        _factory.GenerateDungeonMap(DungeonSize.Small);

        Assert.AreEqual(1, templateRoom.Monsters.Count);
        Assert.AreSame(templateMonster, templateRoom.Monsters.Single());
        Assert.AreSame(templateRoom, templateMonster.Room);
    }

    [TestMethod]
    public void GenerateDungeonMap_RuntimeMapConnections_DoNotModifyTemplateConnections()
    {
        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
            {
                var firstRoom = rooms.First(r => !ReferenceEquals(r, entrance));

                entrance.North = firstRoom;
                firstRoom.South = entrance;

                return rooms.Take(count).ToList();
            });

        var generatedRooms = _factory.GenerateDungeonMap(DungeonSize.Small);

        var generatedEntrance = generatedRooms.Single(r => r.Name == "Entrance");

        Assert.IsNotNull(generatedEntrance.North);
        Assert.AreSame(generatedEntrance, generatedEntrance.North.South);

        foreach (var template in _roomTemplates)
        {
            Assert.IsNull(template.North);
            Assert.IsNull(template.South);
            Assert.IsNull(template.East);
            Assert.IsNull(template.West);
        }
    }

    [TestMethod]
    public void GenerateDungeonMap_RuntimeRoomMutation_DoesNotModifyTemplate()
    {
        var rooms = _factory.GenerateDungeonMap(DungeonSize.Small);

        var runtimeRoom = rooms.Single(r => r.Id == 2);
        var template = _roomTemplates.Single(r => r.Id == 2);

        var originalName = template.Name;
        var originalDescription = template.Description;

        runtimeRoom.Name = "Modified Runtime Room";
        runtimeRoom.Description = "Modified description.";

        Assert.AreEqual(originalName, template.Name);
        Assert.AreEqual(originalDescription, template.Description);
    }

    [TestMethod]
    public void GenerateDungeonMap_MultipleDungeons_HaveIndependentRoomCollections()
    {
        var first = _factory.GenerateDungeonMap(DungeonSize.Small);
        var second = _factory.GenerateDungeonMap(DungeonSize.Small);

        Assert.AreNotSame(first, second);

        Assert.AreEqual(11, first.Count);
        Assert.AreEqual(11, second.Count);

        first.RemoveAt(1);

        Assert.AreEqual(10, first.Count);
        Assert.AreEqual(11, second.Count);
        Assert.AreEqual(31, _roomTemplates.Count);
    }

    [TestMethod]
    public void GenerateDungeonMap_MultipleDungeons_DoNotShareRoomInstances()
    {
        var first = _factory.GenerateDungeonMap(DungeonSize.Small);
        var second = _factory.GenerateDungeonMap(DungeonSize.Small);

        foreach (var firstRoom in first)
        {
            var secondRoom = second.Single(r => r.Id == firstRoom.Id);

            Assert.AreNotSame(firstRoom, secondRoom);
            Assert.AreNotSame(firstRoom.Monsters, secondRoom.Monsters);
        }
    }

    [TestMethod]
    public void GenerateDungeonMap_MultipleDungeons_RuntimeChangesRemainIndependent()
    {
        var first = _factory.GenerateDungeonMap(DungeonSize.Small);
        var second = _factory.GenerateDungeonMap(DungeonSize.Small);

        var firstEntrance = first.Single(r => r.Name == "Entrance");
        var secondEntrance = second.Single(r => r.Name == "Entrance");

        firstEntrance.North = first.Single(r => r.Id == 2);

        firstEntrance.North.South = firstEntrance;

        Assert.IsNotNull(firstEntrance.North);
        Assert.IsNull(secondEntrance.North);

        Assert.IsNull(second.Single(r => r.Id == 2).South);
    }

    [TestMethod]
    public void GenerateDungeonMap_DoesNotModifyOriginalTemplateOrder()
    {
        var originalOrder = _roomTemplates.ToList();

        _factory.GenerateDungeonMap(DungeonSize.Small);
        _factory.GenerateDungeonMap(DungeonSize.Large);

        CollectionAssert.AreEqual(originalOrder, _roomTemplates);
    }

    #endregion

    #region Exception safety

    [TestMethod]
    public void GenerateDungeonMap_RoomDaoThrows_PropagatesOriginalException()
    {
        var expectedException = new InvalidOperationException(
            "Room template lookup failed.");

        _roomDao.Setup(d => d.GetAllRooms())
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        Assert.AreSame(expectedException, exception);

        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);
        _roomDao.VerifyNoOtherCalls();

        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_MapHelperThrows_PropagatesOriginalException()
    {
        var expectedException = new InvalidOperationException(
            "Dungeon map generation failed.");

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        Assert.AreSame(expectedException, exception);

        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Once);

        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_InsufficientRoomTemplates_PropagatesMapHelperRejection()
    {
        _roomTemplates = CreateRoomTemplates(5);

        var expectedException = new InvalidOperationException(
            "Insufficient rooms for dungeon generation.");

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, _, rooms) =>
            {
                Assert.AreEqual(6, rooms.Count);
            })
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        Assert.AreSame(expectedException, exception);

        Assert.AreEqual(6, _roomTemplates.Count);

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_MapHelperThrowsAfterModifyingClones_PreservesTemplates()
    {
        var expectedException = new InvalidOperationException(
            "Map generation failed after establishing a connection.");

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int _, Room entrance, List<Room> rooms) =>
            {
                var firstRoom = rooms.First(r => !ReferenceEquals(r, entrance));

                entrance.North = firstRoom;
                firstRoom.South = entrance;

                entrance.Name = "Modified Entrance";

                throw expectedException;
            });

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        Assert.AreSame(expectedException, exception);

        Assert.AreEqual("Entrance", _roomTemplates[0].Name);

        foreach (var room in _roomTemplates)
        {
            Assert.IsNull(room.North);
            Assert.IsNull(room.South);
            Assert.IsNull(room.East);
            Assert.IsNull(room.West);
        }
    }

    [TestMethod]
    public void GenerateDungeonMap_MapHelperFailureThenRetry_UsesFreshClones()
    {
        List<Room>? firstAttemptRooms = null;

        var attempts = 0;

        _mapHelper.Setup(h => h.CreateDungeonMap(
                11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
            {
                attempts++;

                if (attempts == 1)
                {
                    firstAttemptRooms = rooms;

                    entrance.Name = "Modified Failed Entrance";

                    throw new InvalidOperationException("First attempt failed.");
                }

                Assert.AreEqual("Entrance", entrance.Name);

                return rooms.Take(count).ToList();
            });

        Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small));

        var result = _factory.GenerateDungeonMap(DungeonSize.Small);

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(11, result.Count);

        Assert.IsNotNull(firstAttemptRooms);

        foreach (var room in result)
        {
            Assert.IsFalse(firstAttemptRooms.Any(
                previous => ReferenceEquals(previous, room)));
        }

        Assert.AreEqual("Entrance", _roomTemplates[0].Name);

        _roomDao.Verify(d => d.GetAllRooms(), Times.Exactly(2));

        _mapHelper.Verify(
            h => h.CreateDungeonMap(
                11,
                It.IsAny<Room>(),
                It.IsAny<List<Room>>()),
            Times.Exactly(2));
    }

    #endregion
}