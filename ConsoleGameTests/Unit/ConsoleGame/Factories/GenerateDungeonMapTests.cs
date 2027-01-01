using ConsoleGame.Exceptions;
using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class GenerateDungeonMapTests
{
    private Mock<IRoomDao> _roomDao = null!;
    private Mock<IMapHelper> _mapHelper = null!;
    private MapHelper _graph = null!;
    private MapFactory _factory = null!;
    private List<Room> _roomTemplates = null!;
    private BossRoom _bossTemplate = null!;
    private List<Room>? _generatedRooms;
    private Room? _selectedRoom;

    [TestInitialize]
    public void Setup()
    {
        _roomDao = new Mock<IRoomDao>(MockBehavior.Strict);
        _mapHelper = new Mock<IMapHelper>(MockBehavior.Strict);
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _graph = new MapHelper(random.Object);
        _roomTemplates = CreateRoomTemplates(30);
        _bossTemplate = new BossRoom("Olympian Chamber", "A chamber containing a powerful Olympian creature.")
        {
            Id = 1000, Mythos = MythosType.Olympian
        };

        _roomDao.Setup(d => d.GetAllRooms()).Returns(() => _roomTemplates);
        _roomDao.Setup(d => d.FindBossRoom(MythosType.Olympian, null)).Returns(() => _bossTemplate);

        _mapHelper.Setup(h => h.CreateDungeonMap(It.IsAny<int>(), It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) => BuildMap(count, entrance, rooms));

        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>()))
            .Returns((List<Room> rooms) => _selectedRoom = rooms[^1]);

        _mapHelper.Setup(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()))
            .Returns((List<Room> rooms) => _selectedRoom = rooms[^1]);

        // Use real graph operations rather than mocks that silently do nothing.
        _mapHelper.Setup(h => h.GetReverseDirection(It.IsAny<string>()))
            .Returns((string direction) => _graph.GetReverseDirection(direction));
        _mapHelper.Setup(h => h.GetNeighbor(It.IsAny<Room>(), It.IsAny<string>()))
            .Returns((Room room, string direction) => _graph.GetNeighbor(room, direction));
        _mapHelper.Setup(h => h.UnlinkDirection(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()))
            .Callback((Room from, Room to, string direction) => _graph.UnlinkDirection(from, to, direction));
        _mapHelper.Setup(h => h.LinkRooms(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()))
            .Callback((Room from, Room to, string direction) => _graph.LinkRooms(from, to, direction));

        _factory = new MapFactory(_roomDao.Object, _mapHelper.Object, NullLogger<MapFactory>.Instance);
    }

    private static List<Room> CreateRoomTemplates(int combatRoomCount)
    {
        List<Room> rooms = [new Room("Entrance", "Dungeon entrance.") { Id = 1 }];

        for (var i = 0; i < combatRoomCount; i++)
            rooms.Add(new Room($"Room {i + 1}", $"Description for room {i + 1}.") { Id = i + 2 });

        return rooms;
    }

    private List<Room> Generate(DungeonSize size = DungeonSize.Small)
        => _factory.GenerateDungeonMap(size, MythosType.Olympian);

    private List<Room> BuildMap(int count, Room entrance, List<Room> candidates)
    {
        List<Room> result = [entrance, .. candidates.Where(r => !ReferenceEquals(r, entrance)).Take(count - 1)];

        for (var i = 1; i < result.Count; i++)
            _graph.LinkRooms(result[i - 1], result[i], "East");

        _generatedRooms = result;
        return result;
    }

    private static BossRoom GetOnlyBossRoom(List<Room> rooms)
        => rooms.OfType<BossRoom>().Single();

    private void VerifyNoBossSelection()
    {
        _mapHelper.Verify(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>()), Times.Never);
        _mapHelper.Verify(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()), Times.Never);
        _roomDao.Verify(d => d.FindBossRoom(It.IsAny<MythosType?>(), It.IsAny<CreatureFamily?>()), Times.Never);
        _roomDao.Verify(d => d.AddRoom(It.IsAny<Room>()), Times.Never);
    }

    #region Configuration and dependency delegation

    [TestMethod]
    [DataRow(DungeonSize.Small, 11)]
    [DataRow(DungeonSize.Medium, 21)]
    [DataRow(DungeonSize.Large, 31)]
    public void GenerateDungeonMap_ValidSize_PreservesRequestedRoomCountIncludingBoss(DungeonSize size, int expectedRoomCount)
    {
        var rooms = Generate(size);

        Assert.AreEqual(expectedRoomCount, rooms.Count);
        Assert.AreEqual(1, rooms.Count(r => r.Name == "Entrance"));
        Assert.AreEqual(1, rooms.OfType<BossRoom>().Count());
        Assert.AreEqual((int)size - 1, rooms.Count(r => r is not BossRoom && r.Name != "Entrance"));

        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);
        _mapHelper.Verify(h => h.CreateDungeonMap(expectedRoomCount, It.IsAny<Room>(), It.IsAny<List<Room>>()), Times.Once);
        _mapHelper.Verify(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.Is<List<Room>>(r => ReferenceEquals(r, rooms))), Times.Once);
        _mapHelper.Verify(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()), Times.Never);
        _roomDao.Verify(d => d.FindBossRoom(MythosType.Olympian, null), Times.Once);
        _roomDao.Verify(d => d.AddRoom(It.IsAny<Room>()), Times.Never);
        _roomDao.VerifyNoOtherCalls();
    }

    [TestMethod]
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
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => Generate((DungeonSize)size));

        Assert.AreEqual("size", exception.ParamName);
        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_NoTheme_ThrowsBeforeAccessingDependencies()
    {
        Assert.ThrowsException<InvalidDungeonConfigurationException>(() => _factory.GenerateDungeonMap(DungeonSize.Small));

        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_InvalidMythos_ThrowsEvenWithValidFamily()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small, (MythosType)int.MaxValue, CreatureFamily.Dragon));

        Assert.AreEqual("mythos", exception.ParamName);
        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_InvalidFamily_ThrowsEvenWithValidMythos()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GenerateDungeonMap(DungeonSize.Small, MythosType.Olympian, (CreatureFamily)int.MaxValue));

        Assert.AreEqual("family", exception.ParamName);
        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_UsesDungeonGenerationRatherThanCampaignOrConfiguredMap()
    {
        Generate();

        _mapHelper.Verify(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>()), Times.Once);
        _mapHelper.Verify(h => h.CreateCampaignMap(It.IsAny<int>(), It.IsAny<Room>(), It.IsAny<List<Room>>()), Times.Never);
        _mapHelper.Verify(h => h.FindUnconnectedRooms(It.IsAny<Room>(), It.IsAny<List<Room>>()), Times.Never);
    }

    [TestMethod]
    public void GenerateDungeonMap_ValidOrdinaryTemplates_PassesAllClonesToHelper()
    {
        _mapHelper.Setup(h => h.CreateDungeonMap(31, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
            {
                Assert.AreEqual(31, rooms.Count);
                Assert.AreNotSame(_roomTemplates, rooms);
                Assert.IsTrue(rooms.Any(r => ReferenceEquals(r, entrance)));

                for (var i = 0; i < rooms.Count; i++)
                {
                    Assert.AreNotSame(_roomTemplates[i], rooms[i]);
                    Assert.AreEqual(_roomTemplates[i].Id, rooms[i].Id);
                    Assert.AreEqual(_roomTemplates[i].Name, rooms[i].Name);
                    Assert.AreEqual(_roomTemplates[i].Description, rooms[i].Description);
                    Assert.AreEqual(_roomTemplates[i].IsCore, rooms[i].IsCore);
                }

                return BuildMap(count, entrance, rooms);
            });

        _roomTemplates[1].IsCore = true;
        Generate(DungeonSize.Large);
    }

    [TestMethod]
    public void GenerateDungeonMap_ExistingBossTemplates_ExcludedFromProceduralCandidates()
    {
        _roomTemplates.Insert(1, _bossTemplate);
        _roomTemplates.Add(new BossRoom("Dragon Chamber", "Other boss.") { Id = 1001, Family = CreatureFamily.Dragon });

        _mapHelper.Setup(h => h.CreateDungeonMap(31, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
            {
                Assert.AreEqual(31, rooms.Count);
                Assert.IsFalse(rooms.Any(r => r is BossRoom));
                return BuildMap(count, entrance, rooms);
            });

        var result = Generate(DungeonSize.Large);

        Assert.AreEqual(31, result.Count);
        Assert.AreEqual(1, result.OfType<BossRoom>().Count());
        Assert.AreEqual(33, _roomTemplates.Count);
    }

    [TestMethod]
    public void GenerateDungeonMap_ReturnsOriginalGeneratedListWithReplacement()
    {
        var result = Generate();

        Assert.AreSame(_generatedRooms, result);
        Assert.IsFalse(result.Any(r => ReferenceEquals(r, _selectedRoom)));
        Assert.IsInstanceOfType(result[^1], typeof(BossRoom));
    }

    #endregion

    #region Entrance resolution

    [TestMethod]
    [DataRow("Entrance")]
    [DataRow("entrance")]
    [DataRow("ENTRANCE")]
    [DataRow("EnTrAnCe")]
    public void GenerateDungeonMap_EntranceNameIsCaseInsensitive_PassesClonedEntranceToGenerator(string name)
    {
        var original = _roomTemplates[0];
        original.Name = name;

        var rooms = Generate();

        Assert.AreEqual(name, rooms[0].Name);
        Assert.AreNotSame(original, rooms[0]);
        Assert.AreEqual(original.Id, rooms[0].Id);
        _mapHelper.Verify(h => h.CreateDungeonMap(11, It.Is<Room>(r => r.Name == name), It.IsAny<List<Room>>()), Times.Once);
    }

    // Regression: exercise the actual selection helper, not a mock that hides
    // a case-sensitive entrance lookup. Non-canonical casing currently fails
    // until SelectRandomFurthestRoom uses OrdinalIgnoreCase.
    [TestMethod]
    [DataRow("Entrance")]
    [DataRow("entrance")]
    [DataRow("ENTRANCE")]
    [DataRow("EnTrAnCe")]
    public void GenerateDungeonMap_EntranceNameIsCaseInsensitive_ThroughRealBossSelection(string name)
    {
        _roomTemplates[0].Name = name;
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>()))
            .Returns((List<Room> rooms) => _graph.GetRandomFurthestSingleLinkedRoomFromEntrance(rooms));
        _mapHelper.Setup(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()))
            .Returns((List<Room> rooms) => _graph.SelectRandomRoomFurthestFromEntrance(rooms));

        var rooms = Generate();

        Assert.AreEqual(name, rooms[0].Name);
        Assert.AreEqual(1, rooms.OfType<BossRoom>().Count());
        Assert.AreEqual(11, rooms.Count);
    }

    [TestMethod]
    public void GenerateDungeonMap_EntranceIsNotFirstTemplate_StillIdentifiesEntrance()
    {
        var entrance = _roomTemplates[0];
        _roomTemplates.RemoveAt(0);
        _roomTemplates.Add(entrance);

        var rooms = Generate();

        Assert.AreEqual("Entrance", rooms[0].Name);
        Assert.AreEqual(11, rooms.Count);
        _mapHelper.Verify(h => h.CreateDungeonMap(11, It.Is<Room>(r => r.Name == "Entrance"), It.IsAny<List<Room>>()), Times.Once);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateDungeonMap_MissingOrEmptyEntrance_ThrowsBeforeGeneration(bool empty)
    {
        if (empty)
            _roomTemplates.Clear();
        else
            _roomTemplates.RemoveAt(0);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Generate());

        Assert.AreEqual("Cannot generate a dungeon map without an entrance.", exception.Message);
        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);
        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    #endregion

    #region Boss room lookup and creation

    [TestMethod]
    [DataRow(MythosType.Olympian, null, "Olympian Chamber")]
    [DataRow(null, CreatureFamily.Dragon, "Dragon Chamber")]
    [DataRow(MythosType.Olympian, CreatureFamily.Dragon, "Olympian Dragon Chamber")]
    public void GenerateDungeonMap_NoMatchingBossTemplate_CreatesPersistsAndClonesThemedRoom(MythosType? mythos, CreatureFamily? family, string expectedName)
    {
        BossRoom? saved = null;
        _roomDao.Setup(d => d.FindBossRoom(mythos, family)).Returns((BossRoom?)null);
        _roomDao.Setup(d => d.AddRoom(It.IsAny<Room>())).Callback<Room>(room =>
        {
            saved = (BossRoom)room;
            saved.Id = 1002;
            Assert.AreEqual(0, saved.GetConnections().Count);
        });

        var rooms = _factory.GenerateDungeonMap(DungeonSize.Small, mythos, family);
        var boss = GetOnlyBossRoom(rooms);

        Assert.IsNotNull(saved);
        Assert.AreNotSame(saved, boss);
        Assert.AreEqual(1002, boss.Id);
        Assert.AreEqual(mythos, saved.Mythos);
        Assert.AreEqual(family, saved.Family);
        Assert.AreEqual(mythos, boss.Mythos);
        Assert.AreEqual(family, boss.Family);
        Assert.AreEqual(expectedName, boss.Name);
        var theme = expectedName[..^" Chamber".Length];
        Assert.AreEqual($"A chamber containing a powerful {theme} creature.", boss.Description);
        Assert.AreEqual(0, saved.GetConnections().Count);
        Assert.AreEqual(1, boss.GetConnections().Count);
        _roomDao.Verify(d => d.FindBossRoom(mythos, family), Times.Once);
        _roomDao.Verify(d => d.AddRoom(It.Is<Room>(r => ReferenceEquals(r, saved))), Times.Once);
    }

    [TestMethod]
    [DataRow(MythosType.Olympian, null)]
    [DataRow(null, CreatureFamily.Dragon)]
    [DataRow(MythosType.Olympian, CreatureFamily.Dragon)]
    public void GenerateDungeonMap_MatchingBossTemplate_ReusesDefinitionWithoutSavingAgain(MythosType? mythos, CreatureFamily? family)
    {
        _bossTemplate.Mythos = mythos;
        _bossTemplate.Family = family;
        _roomDao.Setup(d => d.FindBossRoom(mythos, family)).Returns(_bossTemplate);

        var boss = GetOnlyBossRoom(_factory.GenerateDungeonMap(DungeonSize.Small, mythos, family));

        Assert.AreNotSame(_bossTemplate, boss);
        Assert.AreEqual(_bossTemplate.Id, boss.Id);
        Assert.AreEqual(_bossTemplate.Name, boss.Name);
        Assert.AreEqual(_bossTemplate.Description, boss.Description);
        Assert.AreEqual(mythos, boss.Mythos);
        Assert.AreEqual(family, boss.Family);
        Assert.AreEqual(0, _bossTemplate.GetConnections().Count);
        _roomDao.Verify(d => d.FindBossRoom(mythos, family), Times.Once);
        _roomDao.Verify(d => d.AddRoom(It.IsAny<Room>()), Times.Never);
    }

    [TestMethod]
    public void GenerateDungeonMap_ExistingBossTemplate_RuntimeMonstersAndLinksAreNotCopied()
    {
        var oldNeighbor = new Room("Configured Neighbor", "Configured room.");
        _graph.LinkRooms(_bossTemplate, oldNeighbor, "North");
        _bossTemplate.Monsters.Add(new Monster { Name = "Template Monster", Room = _bossTemplate });

        var boss = GetOnlyBossRoom(Generate());

        Assert.AreEqual(0, boss.Monsters.Count);
        Assert.IsNull(boss.North);
        Assert.AreEqual(1, boss.GetConnections().Count);
        Assert.AreSame(oldNeighbor, _bossTemplate.North);
        Assert.AreSame(_bossTemplate, oldNeighbor.South);
        Assert.AreEqual(1, _bossTemplate.Monsters.Count);
    }

    #endregion

    #region Boss location selection and graph replacement

    [TestMethod]
    public void GenerateDungeonMap_PreferredSelection_UsesGeneratedRoomsAndSkipsFallback()
    {
        var result = Generate();

        Assert.IsNotNull(_selectedRoom);
        Assert.AreSame(_generatedRooms, result);
        Assert.IsInstanceOfType(result[^1], typeof(BossRoom));
        _mapHelper.Verify(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.Is<List<Room>>(r => ReferenceEquals(r, result))), Times.Once);
        _mapHelper.Verify(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()), Times.Never);
    }

    [TestMethod]
    public void GenerateDungeonMap_NoSingleLinkedRoom_UsesFallbackOnGeneratedRooms()
    {
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>())).Returns((Room?)null);
        _mapHelper.Setup(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()))
            .Returns((List<Room> rooms) => _selectedRoom = rooms[5]);

        var result = Generate();

        Assert.IsInstanceOfType(result[5], typeof(BossRoom));
        Assert.AreEqual(2, result[5].GetConnections().Count);
        _mapHelper.Verify(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.Is<List<Room>>(r => ReferenceEquals(r, result))), Times.Once);
        _mapHelper.Verify(h => h.SelectRandomRoomFurthestFromEntrance(It.Is<List<Room>>(r => ReferenceEquals(r, result))), Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_PreferredSelection_ReplacesRoomInPlaceAndPreservesReciprocalLinks()
    {
        var result = Generate();
        var boss = GetOnlyBossRoom(result);
        var neighbor = result[^2];

        Assert.AreSame(boss, result[^1]);
        Assert.AreSame(neighbor, boss.West);
        Assert.AreSame(boss, neighbor.East);
        Assert.IsNotNull(_selectedRoom);
        Assert.AreEqual(0, _selectedRoom.GetConnections().Count);
        Assert.IsFalse(result.Any(r => ReferenceEquals(r, _selectedRoom)));
        Assert.AreEqual(result.Count, _graph.GetRoomGrid(result[0]).Count);

        _mapHelper.Verify(h => h.UnlinkDirection(_selectedRoom, neighbor, "West"), Times.Once);
        _mapHelper.Verify(h => h.LinkRooms(boss, neighbor, "West"), Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_FallbackWithFourLinks_PreservesEveryNeighborAndOriginalIndex()
    {
        Room? selected = null;
        Room[] neighbors = [];
        Room[] before = [];
        _mapHelper.Setup(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
            {
                List<Room> result =
                [
                    entrance,
                    .. rooms.Where(r => !ReferenceEquals(r, entrance)).Take(count - 1)
                ];
                selected = result[1];
                neighbors = [result[2], entrance, result[3], result[4]];
                _graph.LinkRooms(selected, neighbors[0], "North");
                _graph.LinkRooms(selected, neighbors[1], "South");
                _graph.LinkRooms(selected, neighbors[2], "East");
                _graph.LinkRooms(selected, neighbors[3], "West");
                // Extend the north arm to use every generated room.
                var previous = neighbors[0];
                foreach (var room in result.Skip(5))
                {
                    _graph.LinkRooms(previous, room, "North");
                    previous = room;
                }

                before = result.ToArray();
                return result;
            });

        // Force the fallback to exercise replacement of a four-way junction.
        // Distance selection itself is covered in RoomDistancesTests.
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>())).Returns((Room?)null);
        _mapHelper.Setup(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()))
            .Returns(() => selected!);

        var result = Generate();
        var boss = GetOnlyBossRoom(result);

        Assert.AreSame(boss, result[1]);
        Assert.AreEqual(4, boss.GetConnections().Count);
        Assert.AreSame(neighbors[0], boss.North);
        Assert.AreSame(neighbors[1], boss.South);
        Assert.AreSame(neighbors[2], boss.East);
        Assert.AreSame(neighbors[3], boss.West);
        Assert.AreSame(boss, neighbors[0].South);
        Assert.AreSame(boss, neighbors[1].North);
        Assert.AreSame(boss, neighbors[2].West);
        Assert.AreSame(boss, neighbors[3].East);
        Assert.IsNotNull(selected);
        Assert.AreEqual(0, selected.GetConnections().Count);
        Assert.AreEqual(before.Length, result.Count);

        for (var i = 0; i < before.Length; i++)
        {
            if (i != 1)
                Assert.AreSame(before[i], result[i]);
        }

        Assert.AreEqual(result.Count, _graph.GetRoomGrid(result[0]).Count);
        _mapHelper.Verify(h => h.UnlinkDirection(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Exactly(4));
        _mapHelper.Verify(h => h.LinkRooms(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Exactly(4));
    }

    [TestMethod]
    public void GenerateDungeonMap_SelectedRoomOutsideGeneratedMap_ThrowsWithoutRelocating()
    {
        var outside = new Room("Outside", "Not in map.") { Id = 31 };
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>())).Returns(outside);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Generate());

        Assert.AreEqual("The selected boss room location does not belong to the dungeon.", exception.Message);
        Assert.IsNotNull(_generatedRooms);
        Assert.IsFalse(_generatedRooms.Any(r => r is BossRoom));
        _mapHelper.Verify(h => h.UnlinkDirection(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Never);
        _mapHelper.Verify(h => h.LinkRooms(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void GenerateDungeonMap_NonReciprocalConnection_RejectsBeforeChangingAnyConnection()
    {
        Room? original = null;
        Room? west = null;
        Room? east = null;
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>()))
            .Returns((List<Room> rooms) =>
            {
                original = rooms[5];
                west = original.West;
                east = original.East;
                west!.East = null; // Break the reciprocal link after a valid east link.
                return original;
            });

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Generate());

        Assert.AreEqual("Cannot relocate a non-reciprocal room connection.", exception.Message);
        Assert.IsNotNull(original);
        Assert.IsNotNull(east);
        Assert.IsNotNull(west);
        Assert.AreSame(east, original.East);
        Assert.AreSame(original, east.West);
        Assert.AreSame(west, original.West);
        Assert.IsNull(west.East);
        Assert.IsNotNull(_generatedRooms);
        Assert.AreSame(original, _generatedRooms[5]);
        _mapHelper.Verify(h => h.UnlinkDirection(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Never);
        _mapHelper.Verify(h => h.LinkRooms(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Template integrity and isolation

    [TestMethod]
    public void GenerateDungeonMap_ConfiguredConnectionsAndMonsters_AreNotCopiedToRuntimeRooms()
    {
        var entrance = _roomTemplates[0];
        var firstRoom = _roomTemplates[1];
        _graph.LinkRooms(entrance, firstRoom, "North");
        entrance.NorthId = firstRoom.Id;
        firstRoom.SouthId = entrance.Id;
        var monster = new Monster { Name = "Template Monster", Room = firstRoom };
        firstRoom.Monsters.Add(monster);

        _mapHelper.Setup(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room root, List<Room> rooms) =>
            {
                Assert.IsTrue(rooms.All(r => r.GetConnections().Count == 0 && r.Monsters.Count == 0));
                Assert.IsTrue(rooms.All(r => r.NorthId == null && r.SouthId == null && r.EastId == null && r.WestId == null));
                return BuildMap(count, root, rooms);
            });

        Generate();

        Assert.AreSame(firstRoom, entrance.North);
        Assert.AreSame(entrance, firstRoom.South);
        Assert.AreEqual(firstRoom.Id, entrance.NorthId);
        Assert.AreEqual(entrance.Id, firstRoom.SouthId);
        Assert.AreSame(monster, firstRoom.Monsters.Single());
        Assert.AreSame(firstRoom, monster.Room);
    }

    [TestMethod]
    public void GenerateDungeonMap_RuntimeConnectionsAndMutations_DoNotModifyTemplate()
    {
        var rooms = Generate();
        var runtime = rooms.Single(r => r.Id == 2);
        var template = _roomTemplates.Single(r => r.Id == 2);
        var originalName = template.Name;
        var originalDescription = template.Description;

        runtime.Name = "Modified Runtime Room";
        runtime.Description = "Modified description.";

        Assert.AreEqual(originalName, template.Name);
        Assert.AreEqual(originalDescription, template.Description);
        Assert.IsTrue(_roomTemplates.All(r => r.GetConnections().Count == 0));
        Assert.AreEqual(0, _bossTemplate.GetConnections().Count);
        Assert.AreEqual(11, _graph.GetRoomGrid(rooms[0]).Count);
    }

    [TestMethod]
    public void GenerateDungeonMap_MultipleDungeons_HaveIndependentCollectionsRoomsAndBossInstances()
    {
        var first = Generate();
        var second = Generate();

        Assert.AreNotSame(first, second);
        Assert.AreEqual(11, first.Count);
        Assert.AreEqual(11, second.Count);

        foreach (var firstRoom in first)
        {
            var secondRoom = second.Single(r => r.Id == firstRoom.Id);
            Assert.AreNotSame(firstRoom, secondRoom);
            Assert.AreNotSame(firstRoom.Monsters, secondRoom.Monsters);
        }

        var firstBoss = GetOnlyBossRoom(first);
        var secondBoss = GetOnlyBossRoom(second);
        Assert.AreNotSame(firstBoss, secondBoss);
        var secondWest = secondBoss.West;
        _graph.UnlinkDirection(firstBoss, firstBoss.West!, "West");
        firstBoss.Name = "Modified";
        first.RemoveAt(1);

        Assert.AreEqual(10, first.Count);
        Assert.AreEqual(11, second.Count);
        Assert.AreSame(secondWest, secondBoss.West);
        Assert.AreEqual(_bossTemplate.Name, secondBoss.Name);
        Assert.AreEqual(31, _roomTemplates.Count);
    }

    [TestMethod]
    public void GenerateDungeonMap_DoesNotModifyOriginalTemplateOrder()
    {
        var originalOrder = _roomTemplates.ToList();

        Generate();
        Generate(DungeonSize.Large);

        CollectionAssert.AreEqual(originalOrder, _roomTemplates);
    }

    #endregion

    #region Exception safety

    [TestMethod]
    public void GenerateDungeonMap_RoomDaoThrows_PropagatesOriginalException()
    {
        var expected = new InvalidOperationException("Room template lookup failed.");
        _roomDao.Setup(d => d.GetAllRooms()).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        _roomDao.Verify(d => d.GetAllRooms(), Times.Once);
        _roomDao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonMap_MapHelperThrows_PropagatesOriginalExceptionWithoutSelectingBoss()
    {
        var expected = new InvalidOperationException("Dungeon map generation failed.");
        _mapHelper.Setup(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>())).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        VerifyNoBossSelection();
        _mapHelper.Verify(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>()), Times.Once);
    }

    [TestMethod]
    public void GenerateDungeonMap_InsufficientOrdinaryTemplates_PropagatesMapHelperRejection()
    {
        _roomTemplates = CreateRoomTemplates(5);
        _roomTemplates.Add(_bossTemplate);
        var expected = new InvalidOperationException("Insufficient rooms for dungeon generation.");

        _mapHelper.Setup(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Callback<int, Room, List<Room>>((_, _, rooms) => Assert.AreEqual(6, rooms.Count))
            .Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        Assert.AreEqual(7, _roomTemplates.Count);
        VerifyNoBossSelection();
    }

    [TestMethod]
    public void GenerateDungeonMap_MapHelperFailureThenRetry_UsesFreshClonesAndPreservesTemplates()
    {
        List<Room>? firstAttempt = null;
        var attempts = 0;
        _mapHelper.Setup(h => h.CreateDungeonMap(11, It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int count, Room entrance, List<Room> rooms) =>
            {
                attempts++;
                if (attempts == 1)
                {
                    firstAttempt = rooms;
                    _graph.LinkRooms(entrance, rooms[1], "North");
                    entrance.Name = "Modified Failed Entrance";
                    throw new InvalidOperationException("First attempt failed.");
                }

                Assert.AreEqual("Entrance", entrance.Name);
                return BuildMap(count, entrance, rooms);
            });

        Assert.ThrowsException<InvalidOperationException>(() => Generate());
        VerifyNoBossSelection();
        Assert.AreEqual("Entrance", _roomTemplates[0].Name);
        Assert.IsTrue(_roomTemplates.All(r => r.GetConnections().Count == 0));

        var result = Generate();

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(11, result.Count);
        Assert.IsNotNull(firstAttempt);
        Assert.IsFalse(result.Any(r => firstAttempt.Any(previous => ReferenceEquals(r, previous))));
        _roomDao.Verify(d => d.GetAllRooms(), Times.Exactly(2));
    }

    [TestMethod]
    public void GenerateDungeonMap_PreferredSelectorThrows_DoesNotTryFallbackOrLookupBoss()
    {
        var expected = new InvalidOperationException("Preferred selection failed.");
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>())).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        _mapHelper.Verify(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>()), Times.Never);
        _roomDao.Verify(d => d.FindBossRoom(It.IsAny<MythosType?>(), It.IsAny<CreatureFamily?>()), Times.Never);
    }

    [TestMethod]
    public void GenerateDungeonMap_FallbackThrows_PropagatesWithoutLookingUpBoss()
    {
        var expected = new InvalidOperationException("No reachable non-entrance rooms are available.");
        _mapHelper.Setup(h => h.GetRandomFurthestSingleLinkedRoomFromEntrance(It.IsAny<List<Room>>())).Returns((Room?)null);
        _mapHelper.Setup(h => h.SelectRandomRoomFurthestFromEntrance(It.IsAny<List<Room>>())).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        _roomDao.Verify(d => d.FindBossRoom(It.IsAny<MythosType?>(), It.IsAny<CreatureFamily?>()), Times.Never);
        _roomDao.Verify(d => d.AddRoom(It.IsAny<Room>()), Times.Never);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateDungeonMap_BossLookupOrSaveThrows_PropagatesBeforeRelocating(bool saveFails)
    {
        var expected = new InvalidOperationException("Boss room persistence failed.");

        if (saveFails)
        {
            _roomDao.Setup(d => d.FindBossRoom(MythosType.Olympian, null)).Returns((BossRoom?)null);
            _roomDao.Setup(d => d.AddRoom(It.IsAny<Room>())).Throws(expected);
        }
        else
        {
            _roomDao.Setup(d => d.FindBossRoom(MythosType.Olympian, null)).Throws(expected);
        }

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        Assert.IsNotNull(_generatedRooms);
        Assert.IsNotNull(_selectedRoom);
        Assert.AreSame(_selectedRoom, _generatedRooms[^1]);
        Assert.AreSame(_generatedRooms[^2], _selectedRoom.West);
        Assert.AreSame(_selectedRoom, _generatedRooms[^2].East);
        _mapHelper.Verify(h => h.UnlinkDirection(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Never);
        _mapHelper.Verify(h => h.LinkRooms(It.IsAny<Room>(), It.IsAny<Room>(), It.IsAny<string>()), Times.Never);
        _roomDao.Verify(d => d.AddRoom(It.IsAny<Room>()), saveFails ? Times.Once() : Times.Never());
    }

    #endregion
}