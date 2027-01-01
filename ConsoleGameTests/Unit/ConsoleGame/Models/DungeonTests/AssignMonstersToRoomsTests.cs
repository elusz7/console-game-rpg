using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.DungeonTests;

[TestClass]
public class AssignMonstersToRoomsTests
{
    private Mock<IRandomProvider> _random = null!;

    [TestInitialize]
    public void Setup()
    {
        _random = new Mock<IRandomProvider>();

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);
    }

    // combatRoomCount includes the designated boss room.
    private Dungeon CreateDungeon(int combatRoomCount = 5)
    {
        var dungeon = new Dungeon(_random.Object)
        {
            Rooms = [new Room { Id = 1, Name = "Entrance" }]
        };

        for (var i = 0; i < combatRoomCount - 1; i++)
        {
            dungeon.Rooms.Add(new Room
            {
                Id = i + 2,
                Name = $"Combat Room {i + 1}"
            });
        }

        if (combatRoomCount > 0)
        {
            dungeon.Rooms.Add(new BossRoom
            {
                Id = combatRoomCount + 1,
                Name = "Boss Chamber",
                Mythos = MythosType.Primordial
            });
        }

        return dungeon;
    }

    private BossMonster CreateBoss(string name = "Boss")
        => new BossMonster(_random.Object) { Name = name, ThreatLevel = ThreatLevel.Boss };

    private EliteMonster CreateElite(string name = "Elite")
        => new EliteMonster(_random.Object) { Name = name, ThreatLevel = ThreatLevel.Elite };

    private Monster CreateRegular(string name = "Regular", ThreatLevel threat = ThreatLevel.Low)
        => new Monster(_random.Object) { Name = name, ThreatLevel = threat };

    private void AddMonsters(Dungeon dungeon, int bossCount = 1, int eliteCount = 1, int regularCount = 1)
    {
        for (var i = 0; i < bossCount; i++)
            dungeon.Monsters.Add(CreateBoss($"Boss {i + 1}"));

        for (var i = 0; i < eliteCount; i++)
            dungeon.Monsters.Add(CreateElite($"Elite {i + 1}"));

        for (var i = 0; i < regularCount; i++)
            dungeon.Monsters.Add(CreateRegular($"Regular {i + 1}"));
    }

    private static BossRoom GetBossRoom(Dungeon dungeon)
        => dungeon.Rooms.OfType<BossRoom>().Single();

    private static void AssertUnassigned(Dungeon dungeon)
    {
        Assert.IsTrue(dungeon.Monsters.All(m => m.Room == null), "No monster should have been assigned to a room.");
        Assert.IsTrue(dungeon.Rooms.All(r => r.Monsters.Count == 0), "No room should contain monsters.");
    }

    private static void AssertValidAssignments(Dungeon dungeon)
    {
        var entrance = dungeon.GetEntrance();
        var bossRoom = GetBossRoom(dungeon);
        var boss = dungeon.Monsters.OfType<BossMonster>().Single();

        Assert.AreEqual(0, entrance.Monsters.Count);
        Assert.AreSame(bossRoom, boss.Room);
        Assert.AreEqual(1, bossRoom.Monsters.Count);
        Assert.AreSame(boss, bossRoom.Monsters.Single());

        var assignedMonsters = dungeon.Rooms.SelectMany(r => r.Monsters).ToList();

        Assert.AreEqual(dungeon.Monsters.Count, assignedMonsters.Count);
        Assert.IsTrue(dungeon.Monsters.ToHashSet<Monster>(ReferenceEqualityComparer.Instance).SetEquals(assignedMonsters));
        Assert.AreEqual(assignedMonsters.Count, assignedMonsters.Distinct<Monster>(ReferenceEqualityComparer.Instance).Count());

        foreach (var monster in dungeon.Monsters)
        {
            Assert.IsNotNull(monster.Room);
            Assert.IsTrue(dungeon.Rooms.Contains(monster.Room, ReferenceEqualityComparer.Instance));
            Assert.AreNotSame(entrance, monster.Room);
            Assert.AreEqual(1, monster.Room.Monsters.Count(m => ReferenceEquals(m, monster)));

            if (monster is not BossMonster)
                Assert.AreNotSame(bossRoom, monster.Room);
        }

        foreach (var room in dungeon.Rooms)
        {
            Assert.IsTrue(room.Monsters.Count <= 3, $"Room {room.Name} exceeded its monster capacity.");
            Assert.IsTrue(room.Monsters.OfType<EliteMonster>().Count() <= 1, $"Room {room.Name} contains multiple elites.");

            foreach (var monster in room.Monsters)
                Assert.AreSame(room, monster.Room);
        }
    }

    private void AssertAssignmentRejectedWithoutMutation(Dungeon dungeon, string expectedMessage)
    {
        var roomOrder = dungeon.Rooms.ToArray();
        var monsterOrder = dungeon.Monsters.ToArray();

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);

        Assert.AreEqual(expectedMessage, exception.Message);
        AssertUnassigned(dungeon);
        CollectionAssert.AreEqual(roomOrder, dungeon.Rooms);
        CollectionAssert.AreEqual(monsterOrder, dungeon.Monsters);
        _random.VerifyNoOtherCalls();
    }

    #region Successful assignment

    [TestMethod]
    public void AssignMonstersToRooms_ValidMonsters_AssignsEveryMonster()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 6);

        dungeon.AssignMonstersToRooms();

        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_BossOccupiesExclusiveDesignatedRoom()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 6);

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        var bossRoom = GetBossRoom(dungeon);

        dungeon.AssignMonstersToRooms();

        Assert.AreSame(bossRoom, boss.Room);
        Assert.AreEqual(1, bossRoom.Monsters.Count);
        Assert.AreSame(boss, bossRoom.Monsters.Single());
        Assert.IsTrue(dungeon.Monsters.Where(m => !ReferenceEquals(m, boss)).All(m => !ReferenceEquals(m.Room, bossRoom)));
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(0, true)]
    [DataRow(2, false)]
    [DataRow(2, true)]
    [DataRow(5, false)]
    [DataRow(5, true)]
    public void AssignMonstersToRooms_BossRoomAtDifferentIndices_RespectsDesignatedRoom(int bossRoomIndex, bool selectLast)
    {
        var dungeon = CreateDungeon(combatRoomCount: 5);
        var bossRoom = GetBossRoom(dungeon);

        dungeon.Rooms.Remove(bossRoom);
        dungeon.Rooms.Insert(bossRoomIndex, bossRoom);
        AddMonsters(dungeon, eliteCount: 2, regularCount: 6);

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => selectLast ? max - 1 : min);

        dungeon.AssignMonstersToRooms();

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        Assert.AreSame(bossRoom, boss.Room);
        Assert.AreSame(bossRoom, dungeon.Rooms[bossRoomIndex]);
        AssertValidAssignments(dungeon);
        _random.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Exactly(8));
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignMonstersToRooms_ElitesOccupySeparateNonBossRooms()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 3, regularCount: 3);

        dungeon.AssignMonstersToRooms();

        var elites = dungeon.Monsters.OfType<EliteMonster>().ToList();
        Assert.AreEqual(elites.Count, elites.Select(e => e.Room!).Distinct<Room>(ReferenceEqualityComparer.Instance).Count());
        Assert.IsTrue(elites.All(e => !ReferenceEquals(e.Room, GetBossRoom(dungeon))));
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_RegularMonstersCanShareEliteRoom()
    {
        var dungeon = CreateDungeon(combatRoomCount: 2);
        var boss = CreateBoss();
        var elite = CreateElite();
        var firstRegular = CreateRegular("First Regular");
        var secondRegular = CreateRegular("Second Regular");

        dungeon.Monsters = [boss, elite, firstRegular, secondRegular];

        dungeon.AssignMonstersToRooms();

        Assert.IsNotNull(elite.Room);
        Assert.AreSame(elite.Room, firstRegular.Room);
        Assert.AreSame(elite.Room, secondRegular.Room);
        Assert.AreEqual(3, elite.Room.Monsters.Count);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_MixedRegularThreatLevels_AssignsAllThreats()
    {
        var dungeon = CreateDungeon();
        var low = CreateRegular("Low Monster");
        var medium = CreateRegular("Medium Monster", ThreatLevel.Medium);
        var high = CreateRegular("High Monster", ThreatLevel.High);

        dungeon.Monsters = [CreateBoss(), CreateElite(), low, medium, high];

        dungeon.AssignMonstersToRooms();

        Assert.IsNotNull(low.Room);
        Assert.IsNotNull(medium.Room);
        Assert.IsNotNull(high.Room);
        Assert.AreEqual(ThreatLevel.Low, low.ThreatLevel);
        Assert.AreEqual(ThreatLevel.Medium, medium.ThreatLevel);
        Assert.AreEqual(ThreatLevel.High, high.ThreatLevel);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_FullCapacity_AssignsAllMonstersWithoutUsingBossRoomCapacity()
    {
        var dungeon = CreateDungeon(combatRoomCount: 4);
        // Three ordinary rooms have nine slots; two elites leave seven regular slots.
        AddMonsters(dungeon, eliteCount: 2, regularCount: 7);

        dungeon.AssignMonstersToRooms();

        var ordinaryRooms = dungeon.Rooms.Where(r => !ReferenceEquals(r, dungeon.GetEntrance()) && r is not BossRoom).ToList();

        Assert.AreEqual(3, ordinaryRooms.Count);
        Assert.IsTrue(ordinaryRooms.All(r => r.Monsters.Count == 3));
        Assert.AreEqual(1, GetBossRoom(dungeon).Monsters.Count);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_EmptyCombatRoomsAreAllowed()
    {
        var dungeon = CreateDungeon(combatRoomCount: 10);
        AddMonsters(dungeon);

        dungeon.AssignMonstersToRooms();

        Assert.IsTrue(dungeon.Rooms.Where(r => !ReferenceEquals(r, dungeon.GetEntrance()) && r is not BossRoom).Any(r => r.Monsters.Count == 0));
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_EntranceIsNotFirstRoom_StillExcludesEntrance()
    {
        var dungeon = CreateDungeon();
        var entrance = dungeon.GetEntrance();
        dungeon.Rooms.Remove(entrance);
        dungeon.Rooms.Add(entrance);
        AddMonsters(dungeon);

        dungeon.AssignMonstersToRooms();

        Assert.AreEqual(0, entrance.Monsters.Count);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    [DataRow("entrance")]
    [DataRow("ENTRANCE")]
    [DataRow("EnTrAnCe")]
    public void AssignMonstersToRooms_EntranceCapitalization_StillExcludesEntrance(string entranceName)
    {
        var dungeon = CreateDungeon();
        dungeon.GetEntrance().Name = entranceName;
        AddMonsters(dungeon);

        dungeon.AssignMonstersToRooms();

        Assert.AreEqual(0, dungeon.GetEntrance().Monsters.Count);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AssignMonstersToRooms_DifferentRandomSelections_PreservesEncounterRules(bool selectLast)
    {
        var dungeon = CreateDungeon(combatRoomCount: 5);
        AddMonsters(dungeon, eliteCount: 2, regularCount: 8);

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => selectLast ? max - 1 : min);

        dungeon.AssignMonstersToRooms();

        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 4)]
    [DataRow(3, 6)]
    public void AssignMonstersToRooms_UsesInjectedRandomProvider_OnlyForElitesAndRegularMonsters(int eliteCount, int regularCount)
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: eliteCount, regularCount: regularCount);

        dungeon.AssignMonstersToRooms();

        _random.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Exactly(eliteCount + regularCount));
        _random.VerifyNoOtherCalls();
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_EliteAndRegularSelections_UsePoolWithoutBossOrEntrance()
    {
        var dungeon = CreateDungeon(combatRoomCount: 5);
        var ordinaryRooms = dungeon.Rooms.Where(r => r is not BossRoom && !ReferenceEquals(r, dungeon.GetEntrance())).ToList();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 1);
        var elites = dungeon.Monsters.OfType<EliteMonster>().ToList();
        var regular = dungeon.Monsters.Single(m => m is not BossMonster && m is not EliteMonster);

        var calls = new List<(int Min, int Max)>();
        var selectedIndices = new Queue<int>([3, 2, 0]);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) =>
            {
                calls.Add((min, max));
                return selectedIndices.Dequeue();
            });

        dungeon.AssignMonstersToRooms();

        // Four ordinary rooms initially; after one elite reservation, three.
        // Elite rooms are restored to the eligible pool before regular placement.
        CollectionAssert.AreEqual(new[] { (0, 4), (0, 3), (0, 4) }, calls.ToArray());
        Assert.AreSame(ordinaryRooms[3], elites[0].Room);
        Assert.AreSame(ordinaryRooms[2], elites[1].Room);
        Assert.AreSame(ordinaryRooms[0], regular.Room);
        Assert.AreEqual(0, selectedIndices.Count);
        _random.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Exactly(3));
        _random.VerifyNoOtherCalls();
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_FullOrdinaryRoom_RemovedFromRandomSelectionPool()
    {
        var dungeon = CreateDungeon(combatRoomCount: 3);
        AddMonsters(dungeon, eliteCount: 1, regularCount: 5);
        var calls = new List<int>();
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) =>
            {
                calls.Add(max);
                return min;
            });

        dungeon.AssignMonstersToRooms();

        // Elite reservation: two rooms. Regulars fill the empty room first,
        // then the two remaining slots in the elite's room.
        CollectionAssert.AreEqual(new[] { 2, 2, 2, 2, 1, 1 }, calls);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(10, 2, 13)]
    [DataRow(10, 3, 19)]
    [DataRow(20, 4, 26)]
    [DataRow(20, 6, 39)]
    [DataRow(30, 6, 39)]
    [DataRow(30, 9, 58)]
    public void AssignMonstersToRooms_SupportedDungeonPopulations_AllMonstersFit(int combatRoomCount, int eliteCount, int regularCount)
    {
        var dungeon = CreateDungeon(combatRoomCount);
        AddMonsters(dungeon, eliteCount: eliteCount, regularCount: regularCount);

        dungeon.AssignMonstersToRooms();

        Assert.AreEqual(combatRoomCount + 1, dungeon.Rooms.Count);
        Assert.AreEqual(1 + eliteCount + regularCount, dungeon.Monsters.Count);
        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void AssignMonstersToRooms_DoesNotReplaceDungeonCollectionsOrReorderRoomsOrMonsters()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon);

        var originalRooms = dungeon.Rooms;
        var originalMonsters = dungeon.Monsters;
        var roomOrder = dungeon.Rooms.ToArray();
        var monsterOrder = dungeon.Monsters.ToArray();

        dungeon.AssignMonstersToRooms();

        Assert.AreSame(originalRooms, dungeon.Rooms);
        Assert.AreSame(originalMonsters, dungeon.Monsters);
        CollectionAssert.AreEqual(roomOrder, dungeon.Rooms);
        CollectionAssert.AreEqual(monsterOrder, dungeon.Monsters);
    }

    #endregion

    #region Dungeon and population validation

    [TestMethod]
    public void AssignMonstersToRooms_NoRooms_ThrowsWithoutMutation()
    {
        var dungeon = new Dungeon(_random.Object);
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain rooms.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_MissingEntrance_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        dungeon.Rooms.Remove(dungeon.GetEntrance());
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain exactly one Entrance room.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_MultipleEntrances_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        dungeon.Rooms.Add(new Room { Name = "ENTRANCE" });
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain exactly one Entrance room.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    public void AssignMonstersToRooms_MissingBossRoom_ThrowsWithoutMutation(int ordinaryRoomCount)
    {
        var dungeon = CreateDungeon(combatRoomCount: ordinaryRoomCount + 1);
        var bossRoom = GetBossRoom(dungeon);
        dungeon.Rooms.Remove(bossRoom);
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain exactly one Boss room.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_MultipleBossRooms_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        dungeon.Rooms.Add(new BossRoom { Name = "Another Boss Chamber" });
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain exactly one Boss room.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_DuplicateBossRoomReference_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        dungeon.Rooms.Add(GetBossRoom(dungeon));
        AddMonsters(dungeon);

        // Boss-room count validation precedes duplicate-reference validation.
        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain exactly one Boss room.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_BossRoomIsEntrance_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon(combatRoomCount: 5);
        dungeon.Rooms.Remove(dungeon.GetEntrance());
        GetBossRoom(dungeon).Name = "ENTRANCE";
        AddMonsters(dungeon);

        // Works with the current Single() rejection or an explicit defensive guard.
        Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);
        AssertUnassigned(dungeon);
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignMonstersToRooms_DuplicateOrdinaryRoomInstance_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        dungeon.Rooms.Add(dungeon.Rooms[1]);
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon contains duplicate room instances.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_NoMonsters_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain monsters.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_DuplicateMonsterInstance_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon);
        dungeon.Monsters.Add(dungeon.Monsters[2]);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon contains duplicate monster instances.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(3)]
    public void AssignMonstersToRooms_InvalidBossCount_ThrowsWithoutMutation(int bossCount)
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, bossCount: bossCount);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain exactly one boss monster.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_NoElites_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 0);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain at least one elite monster.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_NoRegularMonsters_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, regularCount: 0);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon must contain at least one regular monster.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_OnlyBossCombatRoom_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon(combatRoomCount: 1);
        AddMonsters(dungeon);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Dungeon requires at least two combat rooms.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_InsufficientEliteRooms_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon(combatRoomCount: 3);
        AddMonsters(dungeon, eliteCount: 3, regularCount: 1);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Not enough rooms for exclusive elite monster placement.");
    }

    [TestMethod]
    public void AssignMonstersToRooms_InsufficientRegularMonsterCapacity_ThrowsWithoutMutation()
    {
        var dungeon = CreateDungeon(combatRoomCount: 3);
        // Two ordinary rooms supply six slots; two elites leave four regular slots.
        AddMonsters(dungeon, eliteCount: 2, regularCount: 5);

        AssertAssignmentRejectedWithoutMutation(dungeon, "Not enough room capacity for regular monsters. Monsters: 5, Capacity: 4.");
    }

    #endregion

    #region Existing state and failure safety

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AssignMonstersToRooms_ExistingRoomMonsters_ThrowsAndPreservesExistingState(bool occupyBossRoom)
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon);
        var occupiedRoom = occupyBossRoom ? GetBossRoom(dungeon) : dungeon.Rooms[1];
        var existingMonster = CreateRegular("Existing Monster");
        existingMonster.Room = occupiedRoom;
        occupiedRoom.Monsters.Add(existingMonster);

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);

        Assert.AreEqual("Dungeon rooms must be empty before monster assignment.", exception.Message);
        Assert.AreSame(existingMonster, occupiedRoom.Monsters.Single());
        Assert.AreSame(occupiedRoom, existingMonster.Room);
        Assert.IsTrue(dungeon.Monsters.All(m => m.Room == null));
        Assert.AreEqual(1, dungeon.Rooms.Sum(r => r.Monsters.Count));
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignMonstersToRooms_MonsterAlreadyAssigned_ThrowsAndPreservesAssignment()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon);
        var existingRoom = new Room { Name = "External Room" };
        var monster = dungeon.Monsters[^1];
        monster.Room = existingRoom;

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);

        Assert.AreEqual("Dungeon monsters must be unassigned before room assignment.", exception.Message);
        Assert.AreSame(existingRoom, monster.Room);
        Assert.IsTrue(dungeon.Monsters.Where(m => !ReferenceEquals(m, monster)).All(m => m.Room == null));
        Assert.IsTrue(dungeon.Rooms.All(r => r.Monsters.Count == 0));
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignMonstersToRooms_CalledTwice_RejectsDuplicateAssignment()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 3);
        dungeon.AssignMonstersToRooms();

        var roomAssignments = dungeon.Rooms.ToDictionary<Room, Room, List<Monster>>(
            room => room, room => room.Monsters.ToList(), ReferenceEqualityComparer.Instance);

        _random.Invocations.Clear();

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);

        Assert.AreEqual("Dungeon rooms must be empty before monster assignment.", exception.Message);
        foreach (var room in dungeon.Rooms)
            CollectionAssert.AreEqual(roomAssignments[room], room.Monsters);

        AssertValidAssignments(dungeon);
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(6)]
    public void AssignMonstersToRooms_RandomProviderThrowsDuringPlanning_DoesNotCommitAssignments(int failingCall)
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 4);
        var expected = new InvalidOperationException("Random selection failed.");
        var randomCalls = 0;

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) =>
            {
                randomCalls++;
                AssertUnassigned(dungeon);
                if (randomCalls == failingCall)
                    throw expected;

                return min;
            });

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);

        Assert.AreSame(expected, exception);
        Assert.AreEqual(failingCall, randomCalls);
        AssertUnassigned(dungeon);
        _random.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Exactly(failingCall));
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignMonstersToRooms_PlanningFailureThenRetry_AssignsAllMonsters()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 4);

        _random.SetupSequence(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns(0)
            .Throws(new InvalidOperationException("Random selection failed."));

        Assert.ThrowsException<InvalidOperationException>(dungeon.AssignMonstersToRooms);
        AssertUnassigned(dungeon);

        _random.Invocations.Clear();
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        dungeon.AssignMonstersToRooms();

        AssertValidAssignments(dungeon);
        _random.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Exactly(6));
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignMonstersToRooms_DoesNotModifyRoomsDuringPlanning()
    {
        var dungeon = CreateDungeon();
        AddMonsters(dungeon, eliteCount: 2, regularCount: 3);

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) =>
            {
                AssertUnassigned(dungeon);
                return min;
            });

        dungeon.AssignMonstersToRooms();

        AssertValidAssignments(dungeon);
        _random.Verify(r => r.Next(It.IsAny<int>(), It.IsAny<int>()), Times.Exactly(5));
        _random.VerifyNoOtherCalls();
    }

    #endregion
}