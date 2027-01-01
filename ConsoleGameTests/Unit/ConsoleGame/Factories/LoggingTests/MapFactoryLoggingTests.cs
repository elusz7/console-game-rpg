using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.LoggingTests;

[TestClass]
public class MapFactoryLoggingTests
{
    private readonly Mock<IRoomDao> _roomDao = new();
    private readonly Mock<IMapHelper> _mapHelper = new();
    private readonly Mock<ILogger<MapFactory>> _logger = new();
    private MapFactory _factory = null!;

    private const string Start = "Generating map for floor {FloorLevel}. Campaign: {Campaign}, Random map: {RandomMap}, Procedural: {ProceduralMap}";
    private const string Templates = "Retrieved {RoomTemplateCount} room templates for floor {FloorLevel}.";
    private const string Entrance = "Identified entrance {RoomName} for floor {FloorLevel}.";
    private const string Limit = "Generating procedural map for floor {FloorLevel} with a room limit of {RoomLimit}.";
    private const string Removed = "Removed {RemovedRoomCount} unconnected rooms from configured map for floor {FloorLevel}.";
    private const string Completed = "Completed {MapType} map generation for floor {FloorLevel} with {RoomCount} rooms.";

    [TestInitialize]
    public void Setup()
    {
        _factory = new MapFactory(_roomDao.Object, _mapHelper.Object, _logger.Object);
        var entrance = new Room { Id = 1, Name = "Entrance", EastId = 2 };
        var hall = new Room { Id = 2, Name = "Hall", WestId = 1 };
        _roomDao.Setup(d => d.GetAllRooms()).Returns([entrance, hall]);

        _mapHelper.Setup(h => h.CreateCampaignMap(It.IsAny<int>(), It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((int limit, Room root, List<Room> rooms) => rooms.Take(limit).ToList());
        _mapHelper.Setup(h => h.FindUnconnectedRooms(It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns(new List<Room>());
    }

    private sealed record Entry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<Entry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new Entry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value), (Exception?)i.Arguments[3])).ToList();

    private void Check(string template, params (string Key, object? Value)[] properties)
    {
        var matches = Logs().Where(e => e.Template == template).ToList();
        Assert.AreEqual(1, matches.Count, template);
        var entry = matches.Single();
        Assert.AreEqual(LogLevel.Debug, entry.Level, template);
        Assert.IsNull(entry.Exception, template);

        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
    }

    // Check the complete event sequence, including the absence of events from the other branch.
    private void Sequence(params string[] templates)
    {
        CollectionAssert.AreEqual(templates, Logs().Select(e => e.Template).ToArray());
    }

    private void StockRooms(int count)
    {
        var rooms = new List<Room> { new Room { Id = 1, Name = "Entrance" } };
        rooms.AddRange(Enumerable.Range(2, count - 1).Select(id => new Room { Id = id, Name = $"Room {id}" }));
        _roomDao.Setup(d => d.GetAllRooms()).Returns(rooms);
    }

    [TestMethod]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, true, true)]
    [DataRow(false, false, false)]
    public void GenerateMap_LogsStructuredGenerationParameters(bool campaign, bool randomMap, bool procedural)
    {
        _factory.GenerateMap(2, campaign, randomMap);

        Check(Start, ("FloorLevel", 2), ("Campaign", campaign), ("RandomMap", randomMap), ("ProceduralMap", procedural));
    }

    [TestMethod]
    public void GenerateMap_LogsRetrievedTemplateCountAndEntranceName()
    {
        _roomDao.Setup(d => d.GetAllRooms()).Returns([new Room { Id = 1, Name = "eNtRaNcE" }]);

        _factory.GenerateMap(3, false, false);

        Check(Templates, ("RoomTemplateCount", 1), ("FloorLevel", 3));
        Check(Entrance, ("RoomName", "eNtRaNcE"), ("FloorLevel", 3));
    }

    [TestMethod]
    [DataRow(1, 7, 5)]
    [DataRow(2, 7, 8)]
    [DataRow(10, 7, 9)]
    [DataRow(int.MaxValue, 7, 9)]
    public void GenerateMap_ProceduralMode_LogsCalculatedRoomLimit(int level, int roomCount, int expectedLimit)
    {
        StockRooms(roomCount);

        var result = _factory.GenerateMap(level, true, false);

        Check(Limit, ("FloorLevel", level), ("RoomLimit", expectedLimit));
        Check(Completed, ("MapType", "procedural"), ("FloorLevel", level), ("RoomCount", Math.Min(roomCount, expectedLimit)));
        Assert.AreEqual(Math.Min(roomCount, expectedLimit), result.Count);
        Sequence(Start, Templates, Entrance, Limit, Completed);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void GenerateMap_ConfiguredMode_LogsActualRemovedRoomCount(int removed)
    {
        StockRooms(4);
        _mapHelper.Setup(h => h.FindUnconnectedRooms(It.IsAny<Room>(), It.IsAny<List<Room>>()))
            .Returns((Room root, List<Room> rooms) => rooms.Where(r => r.Id != root.Id).Take(removed).ToList());

        var result = _factory.GenerateMap(2, false, false);

        Check(Removed, ("RemovedRoomCount", removed), ("FloorLevel", 2));
        Check(Completed, ("MapType", "configured"), ("FloorLevel", 2), ("RoomCount", 4 - removed));
        Assert.AreEqual(4 - removed, result.Count);
        Sequence(Start, Templates, Entrance, Removed, Completed);
    }

    [TestMethod]
    [DataRow(true, false, "procedural")]
    [DataRow(false, true, "procedural")]
    [DataRow(true, true, "procedural")]
    [DataRow(false, false, "configured")]
    public void GenerateMap_Success_LogsAllEventsInExecutionOrder(bool campaign, bool randomMap, string mapType)
    {
        var result = _factory.GenerateMap(2, campaign, randomMap);
        var procedural = campaign || randomMap;

        Check(Start, ("FloorLevel", 2), ("Campaign", campaign), ("RandomMap", randomMap), ("ProceduralMap", procedural));
        Check(Templates, ("RoomTemplateCount", 2), ("FloorLevel", 2));
        Check(Entrance, ("RoomName", "Entrance"), ("FloorLevel", 2));
        if (procedural)
            Check(Limit, ("FloorLevel", 2), ("RoomLimit", 4));
        else
            Check(Removed, ("RemovedRoomCount", 0), ("FloorLevel", 2));
        Check(Completed, ("MapType", mapType), ("FloorLevel", 2), ("RoomCount", result.Count));
        Sequence(Start, Templates, Entrance, procedural ? Limit : Removed, Completed);
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void GenerateMap_MissingEntrance_DoesNotLogIdentificationOrCompletion(bool campaign, bool randomMap)
    {
        _roomDao.Setup(d => d.GetAllRooms()).Returns([new Room { Id = 2, Name = "Hall" }]);

        var error = Assert.ThrowsException<InvalidOperationException>(() => _factory.GenerateMap(2, campaign, randomMap));

        Assert.AreEqual("Cannot generate a map without an entrance", error.Message);
        Check(Templates, ("RoomTemplateCount", 1), ("FloorLevel", 2));
        Sequence(Start, Templates);
    }

    [TestMethod]
    public void GenerateMap_EmptyTemplates_LogsZeroRetrievedWithoutCompletion()
    {
        _roomDao.Setup(d => d.GetAllRooms()).Returns(new List<Room>());

        Assert.ThrowsException<InvalidOperationException>(() => _factory.GenerateMap(2, false, false));

        Check(Templates, ("RoomTemplateCount", 0), ("FloorLevel", 2));
        Sequence(Start, Templates);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GenerateMap_InvalidLevel_DoesNotLogGeneration(int level)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateMap(level, true, false));

        Assert.AreEqual(0, Logs().Count);
        _roomDao.Verify(d => d.GetAllRooms(), Times.Never);
    }

    [TestMethod]
    public void GenerateMap_DaoFailure_LogsStartWithoutRetrievalOrCompletion()
    {
        var error = new InvalidOperationException("Room retrieval failed.");
        _roomDao.Setup(d => d.GetAllRooms()).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.GenerateMap(2, true, false)));

        Check(Start, ("FloorLevel", 2), ("Campaign", true), ("RandomMap", false), ("ProceduralMap", true));
        Sequence(Start);
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void GenerateMap_ProceduralHelperFailure_LogsLimitWithoutCompletion(bool campaign, bool randomMap)
    {
        var error = new InvalidOperationException("Procedural map generation failed.");
        _mapHelper.Setup(h => h.CreateCampaignMap(It.IsAny<int>(), It.IsAny<Room>(), It.IsAny<List<Room>>())).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.GenerateMap(2, campaign, randomMap)));

        Check(Limit, ("FloorLevel", 2), ("RoomLimit", 4));
        Sequence(Start, Templates, Entrance, Limit);
    }

    [TestMethod]
    public void GenerateMap_ConfiguredHelperFailure_DoesNotLogRemovalOrCompletion()
    {
        var error = new InvalidOperationException("Connectivity check failed.");
        _mapHelper.Setup(h => h.FindUnconnectedRooms(It.IsAny<Room>(), It.IsAny<List<Room>>())).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.GenerateMap(2, false, false)));

        Sequence(Start, Templates, Entrance);
    }
}