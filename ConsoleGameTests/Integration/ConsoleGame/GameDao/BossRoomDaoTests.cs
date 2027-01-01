using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class BossRoomDaoTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private RoomDao _dao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        _context = NewContext();
        _context.Database.EnsureCreated();
        _dao = new RoomDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private GameContext NewContext()
        => new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    private BossRoom AddBossRoom(string name, MythosType? mythos, CreatureFamily? family, bool isCore = false)
    {
        var room = new BossRoom(name, $"Description for {name}.")
        {
            Mythos = mythos,
            Family = family,
            IsCore = isCore
        };

        _dao.AddRoom(room);
        Assert.IsTrue(room.Id > 0);
        return room;
    }

    private Room AddRoom(string name, bool isCore = false)
    {
        var room = new Room(name, $"Description for {name}.") { IsCore = isCore };
        _dao.AddRoom(room);
        return room;
    }

    private BossRoom Reload(int id)
    {
        using var verification = NewContext();
        var persisted = verification.Rooms.AsNoTracking().Single(r => r.Id == id);
        Assert.IsInstanceOfType<BossRoom>(persisted);
        return (BossRoom)persisted;
    }

    private static void AssertBossRoom(BossRoom expected, Room? actual)
    {
        Assert.IsNotNull(actual);
        Assert.IsInstanceOfType<BossRoom>(actual);

        var bossRoom = (BossRoom)actual;
        Assert.AreEqual(expected.Id, bossRoom.Id);
        Assert.AreEqual(expected.Name, bossRoom.Name);
        Assert.AreEqual(expected.Description, bossRoom.Description);
        Assert.AreEqual(expected.IsCore, bossRoom.IsCore);
        Assert.AreEqual(nameof(BossRoom), bossRoom.RoomType);
        Assert.AreEqual(expected.Mythos, bossRoom.Mythos);
        Assert.AreEqual(expected.Family, bossRoom.Family);
    }

    private static void AssertDisconnected(Room room)
    {
        Assert.AreEqual(0, room.GetConnections().Count);
        Assert.IsNull(room.NorthId);
        Assert.IsNull(room.SouthId);
        Assert.IsNull(room.EastId);
        Assert.IsNull(room.WestId);
    }

    #region Room inheritance and persistence

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AddRoom_BossRoom_PersistsDiscriminatorAndTheme(bool useMythos, bool useFamily)
    {
        MythosType? mythos = useMythos ? MythosType.Olympian : null;
        CreatureFamily? family = useFamily ? CreatureFamily.Dragon : null;
        var room = AddBossRoom("Themed Chamber", mythos, family, isCore: true);

        _context.ChangeTracker.Clear();

        var persisted = Reload(room.Id);

        AssertBossRoom(room, persisted);
        AssertDisconnected(persisted);
        Assert.IsFalse(persisted.Visited());

        // Verify the stored discriminator independently of CLR construction.
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT [RoomType] FROM [Rooms] WHERE [Id] = $id";
        command.Parameters.AddWithValue("$id", room.Id);
        Assert.AreEqual(nameof(BossRoom), (string?)command.ExecuteScalar());
    }

    [TestMethod]
    public void GetAllRooms_MixedRoomTypes_PreservesDiscriminatorsAndMetadata()
    {
        var regular = AddRoom("Regular Hall");
        var boss = AddBossRoom("Olympian Chamber", MythosType.Olympian, null);

        _context.ChangeTracker.Clear();

        var rooms = _dao.GetAllRooms();

        Assert.AreEqual(2, rooms.Count);
        var regularRoom = rooms.Single(r => r.Id == regular.Id);
        Assert.AreEqual(typeof(Room), regularRoom.GetType());
        Assert.AreEqual(nameof(Room), regularRoom.RoomType);
        AssertBossRoom(boss, rooms.Single(r => r.Id == boss.Id));
    }

    [TestMethod]
    public void FindRoomByName_BossRoom_PreservesSubtype()
    {
        var boss = AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);

        _context.ChangeTracker.Clear();

        AssertBossRoom(boss, _dao.FindRoomByName("Dragon Chamber"));
    }

    [TestMethod]
    public void UpdateRoom_BossRoom_PersistsDefinitionChangesWithoutDuplicateRow()
    {
        var boss = AddBossRoom("Original Chamber", MythosType.Olympian, null);
        var id = boss.Id;

        _context.ChangeTracker.Clear();
        var detached = _dao.FindBossRoom(MythosType.Olympian, null)!;

        detached.Name = "Runeborn Dragon Chamber";
        detached.Description = "A new chamber description.";
        detached.Mythos = MythosType.Runeborn;
        detached.Family = CreatureFamily.Dragon;
        detached.IsCore = true;

        _dao.UpdateRoom(detached);
        _context.ChangeTracker.Clear();

        Assert.AreEqual(id, detached.Id);
        AssertBossRoom(detached, Reload(id));
        Assert.IsNull(_dao.FindBossRoom(MythosType.Olympian, null));
        AssertBossRoom(detached, _dao.FindBossRoom(MythosType.Runeborn, CreatureFamily.Dragon));

        using var verification = NewContext();
        Assert.AreEqual(1, verification.Rooms.Count());
        Assert.AreEqual(1, verification.Rooms.OfType<BossRoom>().Count());
    }

    #endregion

    #region FindBossRoom

    [TestMethod]
    public void FindBossRoom_MythosOnly_ReturnsExactMatch()
    {
        var expected = AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        AddBossRoom("Olympian Beast Chamber", MythosType.Olympian, CreatureFamily.Beast);
        AddBossRoom("Runeborn Chamber", MythosType.Runeborn, null);
        AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);
        _context.ChangeTracker.Clear();

        var result = _dao.FindBossRoom(MythosType.Olympian, null);

        AssertBossRoom(expected, result);
    }

    [TestMethod]
    public void FindBossRoom_FamilyOnly_ReturnsExactMatch()
    {
        var expected = AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);
        AddBossRoom("Olympian Dragon Chamber", MythosType.Olympian, CreatureFamily.Dragon);
        AddBossRoom("Beast Chamber", null, CreatureFamily.Beast);
        AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        _context.ChangeTracker.Clear();

        var result = _dao.FindBossRoom(null, CreatureFamily.Dragon);

        AssertBossRoom(expected, result);
    }

    [TestMethod]
    public void FindBossRoom_MythosAndFamily_ReturnsExactMatch()
    {
        var expected = AddBossRoom("Olympian Dragon Chamber", MythosType.Olympian, CreatureFamily.Dragon);
        AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);
        AddBossRoom("Runeborn Dragon Chamber", MythosType.Runeborn, CreatureFamily.Dragon);
        AddBossRoom("Olympian Beast Chamber", MythosType.Olympian, CreatureFamily.Beast);
        _context.ChangeTracker.Clear();

        var result = _dao.FindBossRoom(MythosType.Olympian, CreatureFamily.Dragon);

        AssertBossRoom(expected, result);
    }

    [TestMethod]
    public void FindBossRoom_MissingTheme_ReturnsNullWithoutCreatingRoom()
    {
        AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);
        _context.ChangeTracker.Clear();

        var result = _dao.FindBossRoom(MythosType.Olympian, CreatureFamily.Dragon);

        Assert.IsNull(result);
        Assert.IsFalse(_context.ChangeTracker.HasChanges());

        using var verification = NewContext();
        Assert.AreEqual(2, verification.Rooms.Count());
    }

    [TestMethod]
    public void FindBossRoom_EmptyDatabase_ReturnsNull()
    {
        Assert.IsNull(_dao.FindBossRoom(MythosType.Olympian, null));
        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
    }

    [TestMethod]
    public void FindBossRoom_RegularRoomWithThemedName_DoesNotMatch()
    {
        AddRoom("Olympian Chamber");
        _context.ChangeTracker.Clear();

        var result = _dao.FindBossRoom(MythosType.Olympian, null);

        Assert.IsNull(result);
    }

    [TestMethod]
    public void FindBossRoom_NullTheme_ThrowsArgumentException()
    {
        Assert.ThrowsException<ArgumentException>(() => _dao.FindBossRoom(null, null));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void FindBossRoom_InvalidMythos_ThrowsArgumentOutOfRangeException(int value)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _dao.FindBossRoom((MythosType)value, CreatureFamily.Dragon));

        Assert.AreEqual("mythos", exception.ParamName);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void FindBossRoom_InvalidFamily_ThrowsArgumentOutOfRangeException(int value)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => _dao.FindBossRoom(MythosType.Olympian, (CreatureFamily)value));

        Assert.AreEqual("family", exception.ParamName);
    }

    [TestMethod]
    public void FindBossRoom_ReturnsDetachedRoomWithoutTrackingChanges()
    {
        var boss = AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        _context.ChangeTracker.Clear();

        var found = _dao.FindBossRoom(MythosType.Olympian, null)!;

        AssertBossRoom(boss, found);
        Assert.AreEqual(EntityState.Detached, _context.Entry(found).State);
        Assert.IsFalse(_context.ChangeTracker.Entries().Any());

        found.Description = "Runtime-only description.";
        found.Family = CreatureFamily.Dragon;
        found.Visit();

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        _context.SaveChanges();

        AssertBossRoom(boss, Reload(boss.Id));
        Assert.IsFalse(Reload(boss.Id).Visited());
    }

    [TestMethod]
    public void FindBossRoom_RepeatedReads_ReturnIndependentInstances()
    {
        var boss = AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        _context.ChangeTracker.Clear();

        var first = _dao.FindBossRoom(MythosType.Olympian, null)!;
        first.Description = "Runtime-only description.";
        first.Visit();

        var second = _dao.FindBossRoom(MythosType.Olympian, null)!;

        Assert.AreNotSame(first, second);
        AssertBossRoom(boss, second);
        Assert.IsFalse(second.Visited());
    }

    [TestMethod]
    public void FindBossRoom_IgnoresUnsavedTrackedChanges()
    {
        var tracked = AddBossRoom("Olympian Chamber", MythosType.Olympian, null);
        var originalDescription = tracked.Description;

        tracked.Description = "Unsaved description.";
        tracked.Mythos = MythosType.Runeborn;

        var found = _dao.FindBossRoom(MythosType.Olympian, null)!;

        Assert.IsNotNull(found);
        Assert.AreNotSame(tracked, found);
        Assert.AreEqual(originalDescription, found.Description);
        Assert.AreEqual((MythosType?)MythosType.Olympian, found.Mythos);
        Assert.AreEqual((MythosType?)MythosType.Runeborn, tracked.Mythos);
        Assert.IsNull(_dao.FindBossRoom(MythosType.Runeborn, null));
        Assert.AreEqual(EntityState.Detached, _context.Entry(found).State);
    }

    #endregion

    #region Administration reads

    [TestMethod]
    public void GetRoomsForAdministration_MixedRoomTypes_PreservesSubtypeAndTheme()
    {
        var entrance = AddRoom("Entrance", isCore: true);
        var hall = AddRoom("Hall");
        var boss = AddBossRoom("Olympian Dragon Chamber", MythosType.Olympian, CreatureFamily.Dragon, isCore: true);

        entrance.North = hall;
        hall.South = entrance;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var rooms = _dao.GetRoomsForAdministration();

        Assert.AreEqual(3, rooms.Count);
        var loadedEntrance = rooms.Single(r => r.Id == entrance.Id);
        var loadedHall = rooms.Single(r => r.Id == hall.Id);
        var loadedBoss = rooms.Single(r => r.Id == boss.Id);
        Assert.AreSame(loadedHall, loadedEntrance.North);
        Assert.AreSame(loadedEntrance, loadedHall.South);
        Assert.AreEqual(hall.Id, loadedEntrance.NorthId);
        Assert.AreEqual(entrance.Id, loadedHall.SouthId);

        AssertBossRoom(boss, loadedBoss);
        AssertDisconnected(loadedBoss);

        foreach (var room in rooms)
            Assert.AreEqual(EntityState.Detached, _context.Entry(room).State);

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
    }

    [TestMethod]
    public void GetRoomsForAdministration_ChangingBossSnapshot_DoesNotPersistChanges()
    {
        var boss = AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);
        _context.ChangeTracker.Clear();

        var snapshot = _dao.GetRoomsForAdministration().OfType<BossRoom>().Single();
        snapshot.Name = "Changed name";
        snapshot.Description = "Changed description";
        snapshot.Mythos = MythosType.Olympian;
        snapshot.Family = CreatureFamily.Beast;
        snapshot.IsCore = true;

        _context.SaveChanges();

        AssertBossRoom(boss, Reload(boss.Id));
    }

    [TestMethod]
    public void GetRoomsForAdministration_BossSnapshotIgnoresUnsavedTrackedThemeChanges()
    {
        var tracked = AddBossRoom("Dragon Chamber", null, CreatureFamily.Dragon);
        tracked.Family = CreatureFamily.Beast;
        tracked.Description = "Unsaved description.";

        var snapshot = _dao.GetRoomsForAdministration().OfType<BossRoom>().Single();

        Assert.AreNotSame(tracked, snapshot);
        Assert.AreEqual((CreatureFamily?)CreatureFamily.Dragon, snapshot.Family);
        Assert.AreEqual("Description for Dragon Chamber.", snapshot.Description);
        Assert.AreEqual((CreatureFamily?)CreatureFamily.Beast, tracked.Family);
        Assert.AreEqual(EntityState.Detached, _context.Entry(snapshot).State);
    }

    #endregion

    #region Deletion

    [TestMethod]
    public void DeleteRoom_CoreBossRoom_ThrowsInvalidOperationException()
    {
        var boss = AddBossRoom("Protected Chamber", MythosType.Olympian, null, isCore: true);
        _context.ChangeTracker.Clear();

        Assert.ThrowsException<InvalidOperationException>(() => _dao.DeleteRoom(boss));

        AssertBossRoom(boss, Reload(boss.Id));
    }

    [TestMethod]
    public void DeleteRoom_NonCoreBossRoom_RemovesOnlySelectedTemplate()
    {
        var boss = AddBossRoom("Removable Chamber", MythosType.Olympian, null);
        var other = AddBossRoom("Protected Chamber", null, CreatureFamily.Dragon, isCore: true);
        _context.ChangeTracker.Clear();

        _dao.DeleteRoom(boss);

        using var verification = NewContext();
        Assert.IsFalse(verification.Rooms.Any(r => r.Id == boss.Id));
        Assert.AreEqual(1, verification.Rooms.Count());
        AssertBossRoom(other, verification.Rooms.AsNoTracking().Single(r => r.Id == other.Id));
    }

    #endregion
}