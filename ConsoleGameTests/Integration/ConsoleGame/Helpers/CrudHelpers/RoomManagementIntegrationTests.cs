using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class RoomManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;

    private MapHelper _mapHelper = null!;
    private RoomDao _dao = null!;
    private RoomManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        _options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = NewContext();
        _context.Database.EnsureCreated();

        _input = new(MockBehavior.Strict);
        _output = new();

        _mapHelper = new MapHelper(new Mock<IRandomProvider>(MockBehavior.Strict).Object);

        _dao = new RoomDao(_context, _mapHelper);

        _management = new RoomManagement(
            _input.Object, _output.Object, _dao, _mapHelper);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Room Creation

    [TestMethod]
    public void Menu_CreateRoom_Confirmed_PersistsRoomAndReciprocalConnection()
    {
        SeedEntrance();

        SetupChoices(1, 0);
        SetupCreation(1, "North", "Library");

        Confirm("creation of room [Library]", true);

        _management.Menu();

        var rooms = LoadRooms();

        Assert.AreEqual(2, rooms.Count);

        var entrance = rooms.Single(r => r.Id == 1);
        var library = rooms.Single(r => r.Name == "Library");

        Assert.IsTrue(library.Id > 0);
        Assert.AreEqual("A quiet library.", library.Description);
        Assert.IsFalse(library.IsCore);

        Assert.AreEqual(library.Id, entrance.NorthId);
        Assert.AreEqual(entrance.Id, library.SouthId);

        Assert.AreSame(library, entrance.North);
        Assert.AreSame(entrance, library.South);

        Assert.IsNull(library.NorthId);
        Assert.IsNull(library.EastId);
        Assert.IsNull(library.WestId);

        Assert.IsTrue(entrance.IsCore);
        Assert.AreEqual(OriginalDescription, entrance.Description);

        VerifyMessage("Room [Library] created successfully.");
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_CreateRoom_ExistingConnections_PreservesOriginalMap()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(1, 0);
        SetupCreation(1, "East", "Library");

        Confirm("creation of room [Library]", true);

        _management.Menu();

        var rooms = LoadRooms().ToDictionary(r => r.Id);
        var library = rooms.Values.Single(r => r.Name == "Library");

        Assert.AreEqual(before.Length + 1, rooms.Count);

        Assert.AreEqual(library.Id, rooms[1].EastId);
        Assert.AreEqual(1, library.WestId);

        Assert.AreEqual(2, rooms[1].NorthId);
        Assert.AreEqual(1, rooms[2].SouthId);

        Assert.AreEqual(3, rooms[2].NorthId);
        Assert.AreEqual(2, rooms[3].SouthId);

        Assert.AreEqual(4, rooms[3].NorthId);
        Assert.AreEqual(3, rooms[4].SouthId);

        Assert.AreEqual(OriginalDescription, rooms[2].Description);
        Assert.AreEqual(OriginalDescription, rooms[3].Description);
        Assert.AreEqual(OriginalDescription, rooms[4].Description);
    }

    [TestMethod]
    public void Menu_CreateRoom_DuplicateName_RetriesAndPersistsUniqueName()
    {
        SeedChain();

        SetupChoices(1, 0);
        SetupCreation(1, "East", "Library");

        _input.SetupSequence(i => i.ReadOptionalString(NamePrompt, null))
            .Returns(" bridge ")
            .Returns("   ")
            .Returns("  Library  ");

        SetupText(DescriptionPrompt, "  A quiet library.  ");

        Confirm("creation of room [Library]", true);

        _management.Menu();

        var rooms = LoadRooms();

        Assert.AreEqual(5, rooms.Count);
        Assert.AreEqual(1, rooms.Count(r => r.Name == "Bridge"));

        var library = rooms.Single(r => r.Name == "Library");

        Assert.AreEqual("A quiet library.", library.Description);

        VerifyMessage("A room with that name already exists.");
        VerifyMessage($"Room name must contain 1 to {Room.MaxNameLength} characters.");

        _input.Verify(i => i.ReadOptionalString(NamePrompt, null), Times.Exactly(3));
    }

    [TestMethod]
    public void Menu_CreateRoom_UnreachableRoomsAreNotOfferedAsParents()
    {
        SeedEntrance();

        SeedRoom(2, "Orphan");

        var before = Snapshot();

        SetupChoices(1, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                ParentPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> _,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                Assert.IsTrue(rooms.Any(r => r.Id == 1));
                Assert.IsFalse(rooms.Any(r => r.Id == 2));

                return null;
            });

        _management.Menu();

        AssertSnapshot(before);
        VerifyNoConfirmation();
    }

    [TestMethod]
    [DataRow("parent")]
    [DataRow("direction")]
    [DataRow("name")]
    [DataRow("description")]
    [DataRow("confirmation")]
    public void Menu_CreateRoom_Cancelled_DoesNotPersistRoomOrConnection(string stage)
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(1, 0);
        SetupCreation(1, "East", "Library");

        switch (stage)
        {
            case "parent":
                SelectRoom(ParentPrompt, null);
                break;

            case "direction":
                SelectDirection(null);
                break;

            case "name":
                SetupText(NamePrompt, null);
                break;

            case "description":
                SetupText(DescriptionPrompt, null);
                break;

            case "confirmation":
                Confirm("creation of room [Library]", false);
                break;
        }

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        // An unrelated write must not persist abandoned changes.
        FlushUnrelatedWrite();

        AssertSnapshot(before);
        Assert.IsFalse(LoadRooms().Any(r => r.Name == "Library"));

        VerifyMessage("Room creation cancelled.");

        if (stage != "confirmation")
            VerifyNoConfirmation();
    }

    [TestMethod]
    public void Menu_CreateRoom_SecondCreation_RefreshesAvailablePlacements()
    {
        SeedEntrance();

        SetupChoices(1, 1, 0);

        SelectRoom(ParentPrompt, 1);

        var directions = new Queue<string>(["North", "East"]);

        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                DirectionPrompt,
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> available, Func<string, string> _,
                string _, Func<string, ConsoleColor>? _) =>
            {
                var direction = directions.Dequeue();

                if (direction == "East")
                {
                    Assert.IsFalse(available.Contains("North"),
                        "The first room occupied the north placement.");
                }

                Assert.IsTrue(available.Contains(direction));

                return direction;
            });

        _input.SetupSequence(i => i.ReadOptionalString(NamePrompt, null))
            .Returns("Library")
            .Returns("Armory");

        _input.SetupSequence(i => i.ReadOptionalString(DescriptionPrompt, null))
            .Returns("A quiet library.")
            .Returns("A fortified armory.");

        Confirm("creation of room [Library]", true);
        Confirm("creation of room [Armory]", true);

        _management.Menu();

        var rooms = LoadRooms();

        Assert.AreEqual(3, rooms.Count);
        Assert.AreEqual(0, directions.Count);

        var entrance = rooms.Single(r => r.Id == 1);
        var library = rooms.Single(r => r.Name == "Library");
        var armory = rooms.Single(r => r.Name == "Armory");

        Assert.AreEqual(library.Id, entrance.NorthId);
        Assert.AreEqual(entrance.Id, library.SouthId);

        Assert.AreEqual(armory.Id, entrance.EastId);
        Assert.AreEqual(entrance.Id, armory.WestId);
    }

    #endregion

    #region Room Description Editing

    [TestMethod]
    public void Menu_EditRoom_Confirmed_PersistsDescriptionWithoutChangingConnections()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(2, 0);
        SetupEdit(2, UpdatedDescription);

        Confirm(SavePrompt("Bridge", 2), true);

        _management.Menu();

        var expected = before.Select(r =>
            r.Id == 2
                ? r with { Description = UpdatedDescription }
                : r).ToArray();

        AssertSnapshot(expected);

        VerifyMessage("Room [Bridge] updated successfully.");
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_EditRoom_CoreRoom_PersistsDescriptionAndRetainsCoreFlag()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(2, 0);
        SetupEdit(3, UpdatedDescription);

        Confirm(SavePrompt("Hall", 3), true);

        _management.Menu();

        var expected = before.Select(r =>
            r.Id == 3
                ? r with { Description = UpdatedDescription }
                : r).ToArray();

        AssertSnapshot(expected);

        var hall = LoadRooms().Single(r => r.Id == 3);

        Assert.IsTrue(hall.IsCore);
        Assert.AreEqual("Hall", hall.Name);
        Assert.AreEqual(UpdatedDescription, hall.Description);
    }

    [TestMethod]
    public void Menu_EditRoom_EntranceExcludedFromSelection()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(2, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                EditPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> _,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                Assert.IsFalse(rooms.Any(r => r.Id == 1));

                CollectionAssert.AreEquivalent(
                    new[] { 2, 3, 4 },
                    rooms.Select(r => r.Id).ToArray());

                return null;
            });

        _management.Menu();

        AssertSnapshot(before);

        VerifyMessage("The Entrance (ID: 1) cannot be edited.");
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void Menu_EditRoom_UnchangedDescription_DoesNotPersistChanges()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(2, 0);
        SetupEdit(2, $"  {OriginalDescription}  ");

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        VerifyMessage("No changes to save.");
        VerifyNoConfirmation();
    }

    [TestMethod]
    [DataRow("selection")]
    [DataRow("description")]
    [DataRow("confirmation")]
    public void Menu_EditRoom_Cancelled_SubsequentSavePreservesOriginalMap(string stage)
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(2, 0);
        SetupEdit(2, UpdatedDescription);

        switch (stage)
        {
            case "selection":
                SelectRoom(EditPrompt, null);
                break;

            case "description":
                SetupText(EditDescriptionPrompt, null);
                break;

            case "confirmation":
                Confirm(SavePrompt("Bridge", 2), false);
                break;
        }

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        FlushUnrelatedWrite();

        AssertSnapshot(before);
        VerifyMessage("Room editing cancelled.");

        if (stage != "confirmation")
            VerifyNoConfirmation();
    }

    [TestMethod]
    public void Menu_EditRoom_SecondEdit_UsesPersistedDescription()
    {
        SeedChain();

        SetupChoices(2, 2, 0);

        SelectRoom(EditPrompt, 2);

        _input.SetupSequence(i => i.ReadOptionalString(EditDescriptionPrompt, null))
            .Returns(UpdatedDescription)
            .Returns("Final description.");

        Confirm(SavePrompt("Bridge", 2), true);

        _management.Menu();

        var bridge = LoadRooms().Single(r => r.Id == 2);

        Assert.AreEqual("Final description.", bridge.Description);

        _output.Verify(o => o.WriteLine(
            $"Current description: {UpdatedDescription}",
            It.IsAny<ConsoleColor>()), Times.Once);

        _input.Verify(i => i.ConfirmAction(SavePrompt("Bridge", 2)), Times.Exactly(2));
    }

    #endregion

    #region Room Deletion

    [TestMethod]
    public void Menu_DeleteRoom_LeafRoom_RemovesRoomAndReciprocalConnection()
    {
        SeedChain();

        SetupChoices(3, 0);
        SelectRoom(DeletePrompt, 4);

        Confirm(RemovePrompt("Vault", 4), true);

        _management.Menu();

        var rooms = LoadRooms().ToDictionary(r => r.Id);

        Assert.AreEqual(3, rooms.Count);
        Assert.IsFalse(rooms.ContainsKey(4));

        Assert.IsNull(rooms[3].NorthId);
        Assert.IsNull(rooms[3].North);

        Assert.AreEqual(2, rooms[1].NorthId);
        Assert.AreEqual(1, rooms[2].SouthId);
        Assert.AreEqual(3, rooms[2].NorthId);
        Assert.AreEqual(2, rooms[3].SouthId);

        VerifyMessage("Room [Vault] deleted successfully.");
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_DeleteRoom_Bridge_PreservesDisconnectedRoomsAndTheirConnections()
    {
        SeedChain();

        SetupChoices(3, 0);
        SelectRoom(DeletePrompt, 2);

        Confirm(RemovePrompt("Bridge", 2), true);

        _management.Menu();

        var rooms = LoadRooms().ToDictionary(r => r.Id);

        Assert.AreEqual(3, rooms.Count);
        Assert.IsFalse(rooms.ContainsKey(2));

        Assert.IsNull(rooms[1].NorthId);
        Assert.IsNull(rooms[3].SouthId);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[3].South);

        Assert.AreEqual(4, rooms[3].NorthId);
        Assert.AreEqual(3, rooms[4].SouthId);

        Assert.AreSame(rooms[4], rooms[3].North);
        Assert.AreSame(rooms[3], rooms[4].South);

        var unreachable = _mapHelper.FindUnconnectedRooms(
            rooms[1], rooms.Values.ToList());

        CollectionAssert.AreEquivalent(
            new[] { 3, 4 },
            unreachable.Select(r => r.Id).ToArray());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(s =>
                s.Contains("Rooms that will lose their path to the entrance:") &&
                s.Contains("Hall") &&
                s.Contains("Vault") &&
                s.Contains("Their surviving connections will be preserved.")),
            ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void Menu_DeleteRoom_AssociatedPlayerAndMonster_ArePreserved()
    {
        SeedChain();

        var occupants = SeedOccupants(2);

        SetupChoices(3, 0);
        SelectRoom(DeletePrompt, 2);

        Confirm(RemovePrompt("Bridge", 2), true);

        _management.Menu();

        using var db = NewContext();

        Assert.IsFalse(db.Rooms.Any(r => r.Id == 2));

        var player = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .Include(p => p.CurrentRoom)
            .Single(p => p.Id == occupants.PlayerId);

        var monster = db.Monsters.AsNoTracking()
            .Include(m => m.Room)
            .Single(m => m.Id == occupants.MonsterId);

        Assert.AreEqual("Integration Hero", player.Name);
        Assert.IsNull(player.RoomId);
        Assert.IsNull(player.CurrentRoom);

        Assert.AreEqual(occupants.InventoryId, player.Inventory.Id);
        Assert.AreEqual(100M, player.Inventory.Gold);

        Assert.AreEqual("Integration Goblin", monster.Name);
        Assert.IsNull(monster.RoomId);
        Assert.IsNull(monster.Room);

        Assert.IsTrue(db.Inventories.Any(i => i.Id == occupants.InventoryId));

        VerifyMessage("Players and monsters are not deleted.");
    }

    [TestMethod]
    public void Menu_DeleteRoom_ProtectedRoomsExcludedFromSelection()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(3, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                DeletePrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> _,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEquivalent(
                    new[] { 2, 4 },
                    rooms.Select(r => r.Id).ToArray());

                Assert.IsFalse(rooms.Any(r => r.Id == 1));
                Assert.IsFalse(rooms.Any(r => r.IsCore));

                return null;
            });

        _management.Menu();

        AssertSnapshot(before);
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void Menu_DeleteRoom_EntranceWithoutCoreFlag_RemainsProtected()
    {
        SeedEntrance(isCore: false);
        SeedRoom(2, "Library");

        var before = Snapshot();

        SetupChoices(3, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                DeletePrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> _,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                Assert.AreEqual(1, rooms.Count);
                Assert.AreEqual(2, rooms[0].Id);

                return null;
            });

        _management.Menu();

        AssertSnapshot(before);
        VerifyNoConfirmation();

        Assert.IsTrue(LoadRooms().Any(r => r.Id == 1));
    }

    [TestMethod]
    [DataRow("selection")]
    [DataRow("confirmation")]
    public void Menu_DeleteRoom_Cancelled_PreservesRoomConnectionsAndOccupants(string stage)
    {
        SeedChain();

        var occupants = SeedOccupants(2);
        var before = Snapshot();

        SetupChoices(3, 0);

        if (stage == "selection")
        {
            SelectRoom(DeletePrompt, null);
        }
        else
        {
            SelectRoom(DeletePrompt, 2);
            Confirm(RemovePrompt("Bridge", 2), false);
        }

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        FlushUnrelatedWrite();

        AssertSnapshot(before);

        using var db = NewContext();

        var player = db.Players.AsNoTracking()
            .Single(p => p.Id == occupants.PlayerId);

        var monster = db.Monsters.AsNoTracking()
            .Single(m => m.Id == occupants.MonsterId);

        Assert.AreEqual(2, player.RoomId);
        Assert.AreEqual(2, monster.RoomId);

        VerifyMessage("Room deletion cancelled.");

        if (stage == "selection")
            VerifyNoConfirmation();
    }

    #endregion

    #region Stale State Protection

    [TestMethod]
    public void Menu_CreateRoom_MapChangedDuringConfirmation_RejectsStaleCreation()
    {
        SeedChain();

        SetupChoices(1, 0);
        SetupCreation(1, "East", "Library");

        _input.Setup(i => i.ConfirmAction("creation of room [Library]"))
            .Returns(() =>
            {
                UpdateDescriptionExternally(2, "External description.");
                return true;
            });

        _management.Menu();

        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);
        Assert.IsFalse(rooms.Any(r => r.Name == "Library"));
        Assert.IsNull(rooms.Single(r => r.Id == 1).EastId);

        Assert.AreEqual("External description.",
            rooms.Single(r => r.Id == 2).Description);

        VerifyMessage("Room creation failed:");
        VerifyMessage("The room map has changed.");

        VerifyNoSuccessMessage();
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_EditRoom_DescriptionChangedDuringConfirmation_PreservesNewerDescription()
    {
        SeedChain();

        SetupChoices(2, 0);
        SetupEdit(2, UpdatedDescription);

        _input.Setup(i => i.ConfirmAction(SavePrompt("Bridge", 2)))
            .Returns(() =>
            {
                UpdateDescriptionExternally(2, "External description.");
                return true;
            });

        _management.Menu();

        Assert.AreEqual("External description.",
            LoadRooms().Single(r => r.Id == 2).Description);

        VerifyMessage("Room update failed:");
        VerifyMessage("The room description has changed.");

        VerifyNoSuccessMessage();
        AssertNoPendingChanges();

        FlushUnrelatedWrite();

        Assert.AreEqual("External description.",
            LoadRooms().Single(r => r.Id == 2).Description);
    }

    [TestMethod]
    public void Menu_DeleteRoom_MapChangedDuringConfirmation_PreservesNewerMap()
    {
        SeedChain();

        var before = Snapshot();

        SetupChoices(3, 0);
        SelectRoom(DeletePrompt, 2);

        _input.Setup(i => i.ConfirmAction(RemovePrompt("Bridge", 2)))
            .Returns(() =>
            {
                UpdateDescriptionExternally(3, "External description.");
                return true;
            });

        _management.Menu();

        var expected = before.Select(r =>
            r.Id == 3
                ? r with { Description = "External description." }
                : r).ToArray();

        AssertSnapshot(expected);

        VerifyMessage("Room deletion failed:");
        VerifyMessage("The room map has changed.");

        VerifyNoSuccessMessage();
        AssertNoPendingChanges();
    }

    #endregion

    #region Database Failure and Recovery

    [TestMethod]
    public void Menu_CreateRoom_ParentUpdateFails_RollsBackRoomInsertion()
    {
        SeedEntrance();

        var before = Snapshot();

        // Creation requires both an INSERT and a connection UPDATE.
        _context.Database.ExecuteSqlRaw(
            """
            CREATE TRIGGER RejectRoomConnection
            BEFORE UPDATE ON Rooms
            BEGIN
                SELECT RAISE(ABORT, 'Injected connection failure');
            END;
            """);

        SetupChoices(1, 0);
        SetupCreation(1, "North", "Library");

        Confirm("creation of room [Library]", true);

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        VerifyMessage("Room creation failed:");
        VerifyNoSuccessMessage();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomConnection");

        FlushUnrelatedWrite();

        AssertSnapshot(before);
        Assert.IsFalse(LoadRooms().Any(r => r.Name == "Library"));
    }

    [TestMethod]
    public void Menu_EditRoom_DatabaseFailure_DoesNotLeakChangesOnLaterSave()
    {
        SeedChain();

        var before = Snapshot();

        _context.Database.ExecuteSqlRaw(
            """
            CREATE TRIGGER RejectRoomUpdate
            BEFORE UPDATE ON Rooms
            BEGIN
                SELECT RAISE(ABORT, 'Injected room update failure');
            END;
            """);

        SetupChoices(2, 0);
        SetupEdit(2, UpdatedDescription);

        Confirm(SavePrompt("Bridge", 2), true);

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        VerifyMessage("Room update failed:");
        VerifyNoSuccessMessage();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");

        FlushUnrelatedWrite();

        AssertSnapshot(before);

        Assert.AreEqual(OriginalDescription,
            LoadRooms().Single(r => r.Id == 2).Description);
    }

    [TestMethod]
    public void Menu_DeleteRoom_DatabaseFailure_RollsBackConnectionsAndDeletion()
    {
        SeedChain();

        var occupants = SeedOccupants(2);
        var before = Snapshot();

        _context.Database.ExecuteSqlRaw(
            """
            CREATE TRIGGER RejectRoomDeletion
            BEFORE DELETE ON Rooms
            BEGIN
                SELECT RAISE(ABORT, 'Injected room deletion failure');
            END;
            """);

        SetupChoices(3, 0);
        SelectRoom(DeletePrompt, 2);

        Confirm(RemovePrompt("Bridge", 2), true);

        _management.Menu();

        AssertSnapshot(before);
        AssertNoPendingChanges();

        VerifyMessage("Room deletion failed:");
        VerifyNoSuccessMessage();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomDeletion");

        FlushUnrelatedWrite();

        AssertSnapshot(before);

        using var db = NewContext();

        var player = db.Players.AsNoTracking()
            .Single(p => p.Id == occupants.PlayerId);

        var monster = db.Monsters.AsNoTracking()
            .Single(m => m.Id == occupants.MonsterId);

        Assert.AreEqual(2, player.RoomId);
        Assert.AreEqual(2, monster.RoomId);
    }

    [TestMethod]
    public void Menu_EditRoom_DatabaseFailure_SecondAttemptSucceedsUsingSameContext()
    {
        SeedChain();

        var before = Snapshot();

        _context.Database.ExecuteSqlRaw(
            """
            CREATE TRIGGER RejectRoomUpdate
            BEFORE UPDATE ON Rooms
            BEGIN
                SELECT RAISE(ABORT, 'Injected room update failure');
            END;
            """);

        SetupChoices(2, 2, 0);

        SetupEdit(2, UpdatedDescription);

        int attempt = 0;

        _input.Setup(i => i.ConfirmAction(SavePrompt("Bridge", 2)))
            .Returns(() =>
            {
                attempt++;

                if (attempt == 2)
                {
                    AssertSnapshot(before);
                    AssertNoPendingChanges();

                    _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");
                }

                return true;
            });

        _management.Menu();

        Assert.AreEqual(2, attempt);

        var expected = before.Select(r =>
            r.Id == 2
                ? r with { Description = UpdatedDescription }
                : r).ToArray();

        AssertSnapshot(expected);

        VerifyMessage("Room update failed:");

        _output.Verify(o => o.WriteLine(
            "Room [Bridge] updated successfully.",
            ConsoleColor.Green), Times.Once);

        AssertNoPendingChanges();
    }

    #endregion

    #region Helpers

    private const string OriginalDescription = "Original description.";
    private const string UpdatedDescription = "Updated description.";

    private const string ParentPrompt = "Select the room to add onto";
    private const string DirectionPrompt = "Select the direction for the new room";
    private const string NamePrompt = "Enter room name";
    private const string DescriptionPrompt = "Enter room description";
    private const string EditPrompt = "Select room to edit";
    private const string EditDescriptionPrompt = "Enter new room description";
    private const string DeletePrompt = "Select room to delete";

    private static string SavePrompt(string name, int id) =>
        $"saving changes to room [{name}] (ID: {id})";

    private static string RemovePrompt(string name, int id) =>
        $"deletion of room [{name}] (ID: {id})";

    private GameContext NewContext() => new(_options);

    private void SeedEntrance(bool isCore = true) =>
        SeedRoom(1, "Entrance", isCore);

    private void SeedRoom(int id, string name, bool isCore = false)
    {
        _context.Rooms.Add(new Room(name, OriginalDescription)
        {
            Id = id,
            IsCore = isCore
        });

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private void SeedChain()
    {
        SeedEntrance();

        SeedRoom(2, "Bridge");
        SeedRoom(3, "Hall", isCore: true);
        SeedRoom(4, "Vault");

        var rooms = _context.Rooms.ToDictionary(r => r.Id);

        _mapHelper.LinkRooms(rooms[1], rooms[2], "North");
        _mapHelper.LinkRooms(rooms[2], rooms[3], "North");
        _mapHelper.LinkRooms(rooms[3], rooms[4], "North");

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private sealed record Occupants(int PlayerId, int MonsterId, int InventoryId);

    private Occupants SeedOccupants(int roomId)
    {
        var room = _context.Rooms.Single(r => r.Id == roomId);

        var player = CreatePlayer(
            "Integration Hero",
            CreateArchetype("Integration Warrior", ArchetypeType.Martial),
            CreateInventory(100));

        player.MaxHealth = 100;
        player.Level = 1;
        player.CurrentRoom = room;
        player.RoomId = roomId;

        var monster = CreateMonster(
            "Integration Goblin",
            ThreatLevel.Low,
            DamageType.Martial,
            TestMonsterType.Common);

        monster.Room = room;
        monster.RoomId = roomId;

        _context.Players.Add(player);
        _context.Monsters.Add(monster);

        _context.SaveChanges();

        var occupants = new Occupants(
            player.Id, monster.Id, player.Inventory.Id);

        _context.ChangeTracker.Clear();

        return occupants;
    }

    private List<Room> LoadRooms()
    {
        // Always verify using a new context rather than relying on tracked entities.
        using var db = NewContext();

        return new RoomDao(db, _mapHelper).GetRoomsForAdministration();
    }

    private RoomMapState[] Snapshot() =>
        RoomMapState.Capture(LoadRooms());

    private void AssertSnapshot(RoomMapState[] expected) =>
        CollectionAssert.AreEqual(expected, Snapshot());

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(3, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new ApplicationException("Unexpected additional room menu input."));
    }

    private void SetupText(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void Confirm(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private void SelectRoom(string prompt, int? roomId)
    {
        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                prompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> _,
                string _, Func<Room, ConsoleColor>? _) =>
                roomId.HasValue
                    ? rooms.Single(r => r.Id == roomId.Value)
                    : null);
    }

    private void SelectDirection(string? direction)
    {
        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                DirectionPrompt,
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> directions, Func<string, string> _,
                string _, Func<string, ConsoleColor>? _) =>
                direction == null
                    ? null
                    : directions.Single(d => d == direction));
    }

    private void SetupCreation(int parentId, string direction, string name)
    {
        SelectRoom(ParentPrompt, parentId);
        SelectDirection(direction);

        SetupText(NamePrompt, name);
        SetupText(DescriptionPrompt, "A quiet library.");
    }

    private void SetupEdit(int roomId, string? description)
    {
        SelectRoom(EditPrompt, roomId);
        SetupText(EditDescriptionPrompt, description);
    }

    private void UpdateDescriptionExternally(int roomId, string description)
    {
        // Simulate a separate operation modifying the persisted room
        // after selection but before the original operation writes.
        using var db = NewContext();

        var room = db.Rooms.Single(r => r.Id == roomId);

        room.Description = description;

        db.SaveChanges();
    }

    private void FlushUnrelatedWrite()
    {
        // Do not clear the original context before SaveChanges.
        // Any abandoned tracked changes would be persisted here.
        var archetype = CreateArchetype(
            "Unrelated Integration Archetype", ArchetypeType.Hybrid);

        new ArchetypeDao(_context).AddArchetype(archetype);

        using var db = NewContext();

        Assert.IsTrue(db.Archetypes.Any(a => a.Id == archetype.Id),
            "The unrelated database write must succeed.");
    }

    private void AssertNoPendingChanges()
    {
        _context.ChangeTracker.DetectChanges();

        Assert.IsFalse(_context.ChangeTracker.Entries().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted));
    }

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(s => s.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    private void VerifyNoConfirmation() =>
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

    private void VerifyNoSuccessMessage() =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(s => s.Contains("successfully")),
            ConsoleColor.Green), Times.Never);

    #endregion
}