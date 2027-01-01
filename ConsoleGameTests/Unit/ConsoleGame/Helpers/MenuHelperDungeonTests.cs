using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class MenuHelperDungeonTests
{
    private DungeonSession _session = null!;
    private Dungeon _dungeon = null!;
    private Player _player = null!;

    private Room _entrance = null!;
    private Room _combatRoom = null!;

    private static readonly (string Label, MenuOptions Action) FightOption =
        ("Fight Monsters", MenuOptions.Attack);

    private static readonly (string Label, MenuOptions Action) ExamineOption =
        ("Examine Monsters", MenuOptions.Examine);

    private static readonly (string Label, MenuOptions Action) RestOption =
        ("Rest", MenuOptions.Rest);

    private (string Label, MenuOptions Action) MerchantOption =>
        (_dungeon.Merchant.HasMetMerchant
            ? "Speak to Senmothis [Merchant]"
            : "Speak to A Mysterious Stranger", MenuOptions.Merchant);

    private static readonly (string Label, MenuOptions Action) EquipmentOption =
        ("Manage Equipment", MenuOptions.Equipment);

    private static readonly (string Label, MenuOptions Action) CraftOption =
        ("Craft Runes", MenuOptions.Craft);

    private static readonly (string Label, MenuOptions Action) MapOption =
        ("View Map", MenuOptions.ViewMap);

    private static readonly (string Label, MenuOptions Action) MoveOption =
        ("Move to Another Room", MenuOptions.Move);

    private static readonly (string Label, MenuOptions Action) CompleteOption =
        ("Exit Dungeon", MenuOptions.CompleteDungeon);

    [TestInitialize]
    public void Setup()
    {
        var random = Mock.Of<IRandomProvider>();
        var itemFactory = Mock.Of<IItemFactory>();

        _player = new Player
        {
            Id = 42,
            Name = "Dungeon Explorer",
            Archetype = new Archetype
            {
                Name = "Warrior",
                HealthBase = 20,
                ArchetypeType = ArchetypeType.Martial
            }
        };

        _player.Initialize();
        _player.Level = 15;

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _combatRoom = new Room("Combat Room", "A dangerous chamber.");

        _entrance.North = _combatRoom;
        _combatRoom.South = _entrance;

        _entrance.Visit();

        _dungeon = new Dungeon(random);

        _dungeon.SetParameters(
            15, DungeonSize.Small,
            DungeonBalance.Balanced, MythosType.Olympian);

        _dungeon.Rooms = [_entrance, _combatRoom];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(itemFactory);

        _session = new DungeonSession(_player, _dungeon);
        _session.Initialize();

        _player.CurrentRoom = _entrance;
        _player.CurrentHealth = _player.MaxHealth - 1;
    }

    #region Fixture and assertion helpers

    private Monster AddMonster(Room room, int health = 10, string name = "Goblin")
    {
        var monster = new Monster
        {
            Name = name,
            Level = 15,
            CurrentHealth = health,
            Room = room
        };

        room.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);

        return monster;
    }

    private List<(string Label, MenuOptions Action)> GetOptions() =>
        MenuHelper.GetMenuOptions(_session);

    private void AssertOptions(params (string Label, MenuOptions Action)[] expected)
    {
        var actual = GetOptions();

        CollectionAssert.AreEqual(expected, actual.ToArray(),
            "Unexpected menu options or menu ordering.");
    }

    private void AssertAvailable(params MenuOptions[] actions)
    {
        var actual = GetOptions().Select(option => option.Action).ToArray();

        foreach (var action in actions)
        {
            CollectionAssert.Contains(actual, action,
                $"Expected menu action to be available: {action}");
        }
    }

    private void AssertUnavailable(params MenuOptions[] actions)
    {
        var actual = GetOptions().Select(option => option.Action).ToArray();

        foreach (var action in actions)
        {
            CollectionAssert.DoesNotContain(actual, action,
                $"Unexpected available menu action: {action}");
        }
    }

    #endregion

    #region Argument and room validation

    [TestMethod]
    public void GetMenuOptions_NullSession_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() =>
            MenuHelper.GetMenuOptions(null!));

        Assert.AreEqual("session", error.ParamName);
    }

    [TestMethod]
    public void GetMenuOptions_NullCurrentRoom_ThrowsInvalidOperationException()
    {
        _player.CurrentRoom = null;

        var error = Assert.ThrowsException<InvalidOperationException>(() =>
            GetOptions());

        Assert.AreEqual("Current room is null.", error.Message);
        Assert.IsNull(_player.CurrentRoom);
    }

    #endregion

    #region Combat restrictions

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetMenuOptions_LivingMonsterInCurrentRoom_OffersOnlyAttack(bool atEntrance)
    {
        var room = atEntrance ? _entrance : _combatRoom;

        _player.CurrentRoom = room;
        AddMonster(room);

        AssertOptions(FightOption);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(5)]
    public void GetMenuOptions_MultipleLivingMonsters_OffersSingleAttackOption(int monsterCount)
    {
        _player.CurrentRoom = _combatRoom;

        for (var index = 0; index < monsterCount; index++)
            AddMonster(_combatRoom, name: $"Monster {index + 1}");

        AssertOptions(FightOption);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetMenuOptions_LivingAndDefeatedMonsters_OffersOnlyAttack(bool atEntrance)
    {
        var room = atEntrance ? _entrance : _combatRoom;

        _player.CurrentRoom = room;

        AddMonster(room, 0, "Defeated Goblin");
        AddMonster(room, 10, "Living Goblin");
        AddMonster(room, 0, "Defeated Orc");

        AssertOptions(FightOption);

        AssertUnavailable(
            MenuOptions.Examine,
            MenuOptions.Rest,
            MenuOptions.Merchant,
            MenuOptions.Equipment,
            MenuOptions.Craft,
            MenuOptions.ViewMap,
            MenuOptions.Move,
            MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_LivingMonstersInOtherRooms_DoesNotRestrictEntranceActions()
    {
        AddMonster(_combatRoom);

        Assert.IsFalse(_session.IsDungeonCleared);
        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_LivingMonstersInOtherRooms_DoesNotRestrictCurrentCombatRoom()
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_entrance);

        AssertOptions(MapOption, MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_LastLivingMonsterDefeated_RestoresExplorationActions()
    {
        _player.CurrentRoom = _combatRoom;

        var monster = AddMonster(_combatRoom);

        AssertOptions(FightOption);

        monster.CurrentHealth = 0;

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_OneLivingMonsterRemains_ContinuesRestrictingActions()
    {
        _player.CurrentRoom = _combatRoom;

        var first = AddMonster(_combatRoom, 10, "First Monster");
        var second = AddMonster(_combatRoom, 10, "Second Monster");

        AssertOptions(FightOption);

        first.CurrentHealth = 0;

        AssertOptions(FightOption);

        second.CurrentHealth = 0;

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_DefeatedMonsterRevived_RestrictsExplorationAgain()
    {
        _player.CurrentRoom = _combatRoom;

        var monster = AddMonster(_combatRoom, 0);

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);

        monster.CurrentHealth = 1;

        AssertOptions(FightOption);
    }

    #endregion

    #region Monster examination

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void GetMenuOptions_DefeatedMonsterInCurrentRoom_OffersExamination(int health)
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_combatRoom, health);

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(5)]
    public void GetMenuOptions_MultipleDefeatedMonsters_OffersSingleExaminationOption(int count)
    {
        _player.CurrentRoom = _combatRoom;

        for (var index = 0; index < count; index++)
            AddMonster(_combatRoom, 0, $"Defeated Monster {index + 1}");

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_NoMonstersInCurrentRoom_DoesNotOfferExamination()
    {
        _player.CurrentRoom = _combatRoom;

        AssertOptions(MapOption, MoveOption);

        AssertUnavailable(MenuOptions.Attack, MenuOptions.Examine);
    }

    [TestMethod]
    public void GetMenuOptions_DefeatedMonstersInOtherRooms_DoesNotOfferExamination()
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_entrance, 0);

        AssertOptions(MapOption, MoveOption);

        AssertUnavailable(MenuOptions.Examine);
    }

    [TestMethod]
    public void GetMenuOptions_DefeatedMonsterAtEntrance_OffersExaminationBeforeEntranceActions()
    {
        AddMonster(_entrance, 0);
        AddMonster(_combatRoom);

        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            ExamineOption,
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_RemovedDefeatedMonster_NoLongerOffersExamination()
    {
        _player.CurrentRoom = _combatRoom;

        var monster = AddMonster(_combatRoom, 0);

        AssertAvailable(MenuOptions.Examine);

        _combatRoom.Monsters.Remove(monster);
        _dungeon.Monsters.Remove(monster);

        AssertOptions(MapOption, MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_DefeatedMonsterWithoutPhysicalTreasure_StillOffersExamination()
    {
        _player.CurrentRoom = _combatRoom;

        var monster = AddMonster(_combatRoom, 0);
        monster.Treasure = null;

        Assert.IsFalse(monster.IngredientsLooted);

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    #endregion

    #region Entrance-only actions

    [TestMethod]
    public void GetMenuOptions_AtEntrance_OffersMerchantEquipmentAndCrafting()
    {
        AddMonster(_combatRoom);

        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_AwayFromEntrance_DoesNotOfferEntranceActions()
    {
        _player.CurrentRoom = _combatRoom;

        AssertOptions(MapOption, MoveOption);

        AssertUnavailable(
            MenuOptions.Rest,
            MenuOptions.Merchant,
            MenuOptions.Equipment,
            MenuOptions.Craft,
            MenuOptions.CompleteDungeon);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GetMenuOptions_MerchantMeetingStatus_DoesNotChangeAvailability(bool hasMetMerchant)
    {
        _dungeon.Merchant.HasMetMerchant = hasMetMerchant;

        AddMonster(_combatRoom);

        AssertAvailable(MenuOptions.Merchant);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GetMenuOptions_StarterPackStatus_DoesNotChangeAvailability(bool hasReceivedStarterPack)
    {
        _dungeon.Merchant.HasReceivedStarterPack = hasReceivedStarterPack;

        AddMonster(_combatRoom);

        AssertAvailable(
            MenuOptions.Merchant,
            MenuOptions.Equipment,
            MenuOptions.Craft);
    }

    [TestMethod]
    public void GetMenuOptions_RoomWithSameIdAsEntrance_DoesNotOfferEntranceActions()
    {
        // Arrange
        _entrance.Id = 42;
        _combatRoom.Id = _entrance.Id;

        _player.CurrentRoom = _combatRoom;

        Assert.AreNotSame(_entrance, _combatRoom);
        Assert.AreEqual(_entrance.Id, _combatRoom.Id);
        Assert.AreSame(_entrance, _dungeon.GetEntrance());
        Assert.IsTrue(_session.IsDungeonCleared);

        // Act and Assert
        AssertOptions(MapOption, MoveOption);

        AssertUnavailable(
            MenuOptions.Rest,
            MenuOptions.Merchant,
            MenuOptions.Equipment,
            MenuOptions.Craft,
            MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_ReturningToEntrance_RestoresEntranceActions()
    {
        AddMonster(_combatRoom, 0);

        _player.CurrentRoom = _combatRoom;

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);

        _player.CurrentRoom = _entrance;

        AssertAvailable(
            MenuOptions.Merchant,
            MenuOptions.Equipment,
            MenuOptions.Craft,
            MenuOptions.ViewMap,
            MenuOptions.Move,
            MenuOptions.CompleteDungeon);

        AssertUnavailable(MenuOptions.Examine);
    }

    #endregion

    #region Rest availability

    [TestMethod]
    public void GetMenuOptions_RestAvailableAtEntrance_OffersRest()
    {
        Assert.IsTrue(_session.CanRest());

        AssertAvailable(MenuOptions.Rest);
    }

    [TestMethod]
    public void GetMenuOptions_RestUnavailableAtEntrance_DoesNotOfferRest()
    {
        AddMonster(_combatRoom);

        Assert.IsTrue(_session.CanRest());

        // Consume available rests until the session rejects further resting.
        // The loop is bounded by the session's maximum rest allowance.
        for (var index = 0; index < _session.MaxRestCount && _session.CanRest(); index++)
            _session.Rest();

        Assert.IsFalse(_session.CanRest());

        AssertOptions(
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_LivingMonstersPresent_HidesRestEvenWhenRestIsAvailable()
    {
        Assert.IsTrue(_session.CanRest());

        AddMonster(_entrance);

        AssertOptions(FightOption);

        AssertUnavailable(MenuOptions.Rest);
    }

    [TestMethod]
    public void GetMenuOptions_GeneratingMenu_DoesNotConsumeRests()
    {
        var originalRestCount = _session.RestCount;
        var originalHealth = _player.CurrentHealth;
        var originalAvailability = _session.CanRest();

        GetOptions();
        GetOptions();
        GetOptions();

        Assert.AreEqual(originalRestCount, _session.RestCount);
        Assert.AreEqual(originalHealth, _player.CurrentHealth);
        Assert.AreEqual(originalAvailability, _session.CanRest());
    }

    #endregion

    #region Map and movement availability

    [TestMethod]
    public void GetMenuOptions_EmptyNonEntranceRoom_OffersMapBrowsing()
    {
        _player.CurrentRoom = _combatRoom;

        AssertOptions(MapOption, MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_DefeatedMonstersPresent_StillOffersMapBrowsing()
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_combatRoom, 0);

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_LivingMonstersPresent_DoesNotOfferMapBrowsing()
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_combatRoom);

        AssertOptions(FightOption);

        AssertUnavailable(MenuOptions.ViewMap);
    }

    [DataTestMethod]
    [DataRow("North")]
    [DataRow("South")]
    [DataRow("East")]
    [DataRow("West")]
    public void GetMenuOptions_ConnectedRoom_OffersMovement(string direction)
    {
        _player.CurrentRoom = _combatRoom;

        _entrance.North = null;
        _combatRoom.South = null;

        switch (direction)
        {
            case "North":
                _combatRoom.North = _entrance;
                _entrance.South = _combatRoom;
                break;

            case "South":
                _combatRoom.South = _entrance;
                _entrance.North = _combatRoom;
                break;

            case "East":
                _combatRoom.East = _entrance;
                _entrance.West = _combatRoom;
                break;

            case "West":
                _combatRoom.West = _entrance;
                _entrance.East = _combatRoom;
                break;
        }

        AssertOptions(MapOption, MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_RoomWithoutConnections_HidesMovement()
    {
        _player.CurrentRoom = _combatRoom;

        _combatRoom.South = null;
        _entrance.North = null;

        AssertOptions(MapOption);
    }

    [TestMethod]
    public void GetMenuOptions_LastConnectionRemoved_MovementNoLongerAvailable()
    {
        _player.CurrentRoom = _combatRoom;

        AssertOptions(MapOption, MoveOption);

        _combatRoom.South = null;
        _entrance.North = null;

        AssertOptions(MapOption);
    }

    [TestMethod]
    public void GetMenuOptions_ConnectionAdded_MovementBecomesAvailable()
    {
        _player.CurrentRoom = _combatRoom;

        _combatRoom.South = null;
        _entrance.North = null;

        AssertOptions(MapOption);

        _combatRoom.South = _entrance;
        _entrance.North = _combatRoom;

        AssertOptions(MapOption, MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_LivingMonstersPresent_DoesNotOfferMovement()
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_combatRoom);

        Assert.IsTrue(_combatRoom.GetConnections().Count > 0);

        AssertOptions(FightOption);

        AssertUnavailable(MenuOptions.Move);
    }

    #endregion

    #region Dungeon completion availability

    [TestMethod]
    public void GetMenuOptions_EmptyDungeonAtEntrance_OffersCompletion()
    {
        Assert.IsTrue(_session.IsDungeonCleared);
        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption,
            CompleteOption);
    }

    [TestMethod]
    public void GetMenuOptions_AllMonstersDefeatedAtEntrance_OffersCompletion()
    {
        AddMonster(_combatRoom, 0);

        Assert.IsTrue(_session.IsDungeonCleared);
        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption,
            CompleteOption);
    }

    [TestMethod]
    public void GetMenuOptions_UnclearedDungeonAtEntrance_DoesNotOfferCompletion()
    {
        AddMonster(_combatRoom);

        Assert.IsFalse(_session.IsDungeonCleared);

        AssertUnavailable(MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_ClearedDungeonAwayFromEntrance_DoesNotOfferCompletion()
    {
        _player.CurrentRoom = _combatRoom;

        Assert.IsTrue(_session.IsDungeonCleared);

        AssertOptions(MapOption, MoveOption);

        AssertUnavailable(MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_ClearedDungeonWithDefeatedMonsterAwayFromEntrance_DoesNotOfferCompletion()
    {
        _player.CurrentRoom = _combatRoom;

        AddMonster(_combatRoom, 0);

        Assert.IsTrue(_session.IsDungeonCleared);

        AssertOptions(
            ExamineOption,
            MapOption,
            MoveOption);
    }

    [TestMethod]
    public void GetMenuOptions_ReturningToEntranceAfterClearingDungeon_OffersCompletion()
    {
        _player.CurrentRoom = _combatRoom;

        var monster = AddMonster(_combatRoom);

        AssertOptions(FightOption);

        monster.CurrentHealth = 0;

        Assert.IsTrue(_session.IsDungeonCleared);

        AssertUnavailable(MenuOptions.CompleteDungeon);

        _player.CurrentRoom = _entrance;

        AssertAvailable(MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_LastRemoteMonsterDefeated_CompletionBecomesAvailable()
    {
        var monster = AddMonster(_combatRoom);

        AssertUnavailable(MenuOptions.CompleteDungeon);

        monster.CurrentHealth = 0;

        AssertAvailable(MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_MonsterRevivedElsewhere_CompletionBecomesUnavailable()
    {
        var monster = AddMonster(_combatRoom, 0);

        AssertAvailable(MenuOptions.CompleteDungeon);

        monster.CurrentHealth = 10;

        AssertUnavailable(MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_UncollectedTreasureDoesNotPreventCompletion()
    {
        var monster = AddMonster(_combatRoom, 0);

        monster.SetLoot(new global::ConsoleGameEntities.Models.Items.Valuable
        {
            Name = "Uncollected Ruby",
            Value = 50M
        });

        Assert.IsTrue(_session.IsDungeonCleared);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        AssertAvailable(MenuOptions.CompleteDungeon);
    }

    [TestMethod]
    public void GetMenuOptions_DefeatedMonsterAtEntrance_OffersExaminationAndCompletion()
    {
        AddMonster(_entrance, 0);

        Assert.IsTrue(_session.IsDungeonCleared);
        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            ExamineOption,
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            MoveOption,
            CompleteOption);
    }

    [TestMethod]
    public void GetMenuOptions_IsolatedClearedEntrance_OffersCompletionWithoutMovement()
    {
        _entrance.North = null;
        _combatRoom.South = null;

        Assert.IsTrue(_session.IsDungeonCleared);
        Assert.IsTrue(_session.CanRest());

        AssertOptions(
            RestOption,
            MerchantOption,
            EquipmentOption,
            CraftOption,
            MapOption,
            CompleteOption);
    }

    #endregion

    #region Menu integrity and state isolation

    [TestMethod]
    public void GetMenuOptions_DoesNotIncludeQuitOption()
    {
        // DungeonService displays Return to Main Menu separately.
        AssertUnavailable(MenuOptions.Quit);

        var monster = AddMonster(_entrance);

        AssertOptions(FightOption);

        AssertUnavailable(MenuOptions.Quit);

        monster.CurrentHealth = 0;

        AssertUnavailable(MenuOptions.Quit);
    }

    [TestMethod]
    public void GetMenuOptions_DoesNotProduceDuplicateActionsOrLabels()
    {
        AddMonster(_entrance, 0);
        AddMonster(_entrance, 0);
        AddMonster(_combatRoom, 0);

        var options = GetOptions();

        Assert.AreEqual(
            options.Count,
            options.Select(option => option.Action).Distinct().Count());

        Assert.AreEqual(
            options.Count,
            options.Select(option => option.Label).Distinct().Count());

        Assert.IsTrue(options.All(option =>
            !string.IsNullOrWhiteSpace(option.Label)));
    }

    [TestMethod]
    public void GetMenuOptions_RepeatedCallsWithUnchangedState_ReturnIdenticalOptions()
    {
        AddMonster(_entrance, 0);

        var first = GetOptions();
        var second = GetOptions();
        var third = GetOptions();

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
        CollectionAssert.AreEqual(second.ToArray(), third.ToArray());
    }

    [TestMethod]
    public void GetMenuOptions_ReturnedListModification_DoesNotAffectSubsequentMenus()
    {
        var original = GetOptions().ToArray();

        var modified = GetOptions();

        modified.Clear();
        modified.Add(("Unexpected Action", MenuOptions.Quit));

        var subsequent = GetOptions();

        CollectionAssert.AreEqual(original, subsequent.ToArray());

        Assert.AreNotSame(modified, subsequent);
    }

    [TestMethod]
    public void GetMenuOptions_PreviousMenuDoesNotChangeWhenMonsterStateChanges()
    {
        _player.CurrentRoom = _combatRoom;

        var monster = AddMonster(_combatRoom);

        var combatMenu = GetOptions();

        monster.CurrentHealth = 0;

        var explorationMenu = GetOptions();

        CollectionAssert.AreEqual(
            new[] { FightOption },
            combatMenu.ToArray());

        CollectionAssert.AreEqual(
            new[] { ExamineOption, MapOption, MoveOption },
            explorationMenu.ToArray());

        Assert.AreNotSame(combatMenu, explorationMenu);
    }

    [TestMethod]
    public void GetMenuOptions_GeneratingMenu_DoesNotModifyGameplayState()
    {
        var monster = AddMonster(_entrance, 0);

        var originalRoom = _player.CurrentRoom;
        var originalInventory = _player.Inventory;

        var originalHealth = _player.CurrentHealth;
        var originalMaxHealth = _player.MaxHealth;
        var originalLevel = _player.Level;
        var originalGold = _player.Inventory.Gold;
        var originalRestCount = _session.RestCount;
        var originalStatus = _session.Status;
        var originalCompletionNotice = _session.DungeonCompletionNotice;

        var originalRooms = _dungeon.Rooms.ToArray();
        var originalMonsters = _dungeon.Monsters.ToArray();
        var originalRoomMonsters = _entrance.Monsters.ToArray();

        var originalMonsterHealth = monster.CurrentHealth;
        var originalTreasure = monster.Treasure;
        var originalIngredientsLooted = monster.IngredientsLooted;
        var originalTreasureLooted = monster.TreasureLooted;

        var originalVisitation = _dungeon.Rooms
            .Select(room => room.Visited())
            .ToArray();

        GetOptions();

        Assert.AreSame(originalRoom, _player.CurrentRoom);
        Assert.AreSame(originalInventory, _player.Inventory);

        Assert.AreEqual(originalHealth, _player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, _player.MaxHealth);
        Assert.AreEqual(originalLevel, _player.Level);
        Assert.AreEqual(originalGold, _player.Inventory.Gold);

        Assert.AreEqual(originalRestCount, _session.RestCount);
        Assert.AreEqual(originalStatus, _session.Status);
        Assert.AreEqual(originalCompletionNotice, _session.DungeonCompletionNotice);

        CollectionAssert.AreEqual(originalRooms, _dungeon.Rooms.ToArray());
        CollectionAssert.AreEqual(originalMonsters, _dungeon.Monsters.ToArray());
        CollectionAssert.AreEqual(originalRoomMonsters, _entrance.Monsters.ToArray());

        Assert.AreEqual(originalMonsterHealth, monster.CurrentHealth);
        Assert.AreSame(originalTreasure, monster.Treasure);
        Assert.AreEqual(originalIngredientsLooted, monster.IngredientsLooted);
        Assert.AreEqual(originalTreasureLooted, monster.TreasureLooted);

        CollectionAssert.AreEqual(
            originalVisitation,
            _dungeon.Rooms.Select(room => room.Visited()).ToArray());
    }

    #endregion
    
    [DataTestMethod]
    [DataRow(false, "Speak to A Mysterious Stranger")]
    [DataRow(true, "Speak to Senmothis [Merchant]")]
    public void GetMenuOptions_MerchantMeetingStatus_DisplaysCorrectLabel(
        bool hasMetMerchant, string expectedLabel)
    {
        _dungeon.Merchant.HasMetMerchant = hasMetMerchant;

        var options = GetOptions();

        var merchantOption = options.Single(o => o.Action == MenuOptions.Merchant);

        Assert.AreEqual(expectedLabel, merchantOption.Label);
    }
}