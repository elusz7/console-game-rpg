using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class PlayerHelperTestsWithDao
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private Mock<IInputManager> _inputManager = null!;
    private Mock<IOutputManager> _outputManager = null!;
    private ArchetypeDao _archetypeDao = null!;

    private PlayerDao _playerDao = null!;
    private PlayerHelper _playerHelper = null!;

    [TestInitialize]
    public void Initialize()
    {
        // Create and open an isolated in-memory SQLite database.
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        // Configure the real GameContext to use SQLite.
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);

        // Create the database schema.
        _context.Database.EnsureCreated();

        // Mock dependencies unrelated to persistence.
        _inputManager = new Mock<IInputManager>();
        _outputManager = new Mock<IOutputManager>();
        _archetypeDao = new ArchetypeDao(_context);

        // Use the real DAO and helper.
        _playerDao = new PlayerDao(_context);

        _playerHelper = new PlayerHelper(
            _inputManager.Object,
            _outputManager.Object,
            _playerDao,
            _archetypeDao, NullLogger<PlayerHelper>.Instance);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Dispose the context before closing its database connection.
        _context.Dispose();
        _connection.Dispose();
    }

    private static DungeonSession NewCompletionSession(
        IPlayer player, ExplorationStatus status = ExplorationStatus.Running)
    {
        var entrance = new Room("Entrance", "Dungeon entrance.");

        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());

        dungeon.SetParameters(
            player.Level, DungeonSize.Small, DungeonBalance.Balanced,
            MythosType.Olympian, null);

        dungeon.Rooms = [entrance];
        dungeon.Monsters = [];
        dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());

        entrance.Visit();
        player.CurrentRoom = entrance;

        var session = new DungeonSession(player, dungeon);
        session.Initialize();

        if (status != ExplorationStatus.Running)
            session.End(status);

        return session;
    }

    [TestMethod]
    public void SavePlayer_WhenNewPlayerIsSaved_PersistsPlayerInventoryAndItems()
    {
        // Arrange: create a valid archetype.
        var archetype = new Archetype(20, 5)
        {
            Name = "Warrior",
            Description = "A strong melee fighter.",
            HealthBase = 10,
            ArchetypeType = ArchetypeType.Martial,
            ResourceName = "Stamina",
            RecoveryGrowth = 1,
            AttackMultiplier = 1.0M,
            MagicMultiplier = 0.5M,
            DefenseMultiplier = 1.0M,
            ResistanceMultiplier = 0.5M,
            SpeedMultiplier = 0.5M,
            ResourceMultiplier = 1.0M
        };

        var player = new Player
        {
            Name = "Integration Test Player",
            Archetype = archetype,
            ArchetypeId = archetype.Id
        };

        // Initialize creates the player's inventory and starting stats.
        player.Initialize();

        // Add a weapon through the inventory ownership API.
        var weapon = new Weapon
        {
            Name = "Iron Sword",
            Description = "A basic iron sword.",
            Value = 25M,
            Durability = 10,
            Weight = 3M,
            RequiredLevel = 1,
            AttackPower = 8,
            DamageType = DamageType.Martial,
            ItemType = "Weapon"
        };

        player.Inventory.AddItem(weapon);

        // Act: save using the real PlayerHelper and PlayerDao.
        _playerHelper.SavePlayer(player);

        // Clear tracked entities so the following query reads from SQLite.
        _context.ChangeTracker.Clear();

        // Assert: reload the complete player graph from the database.
        var savedPlayer = _context.Players
            .Include(p => p.Archetype)
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .SingleOrDefault(p => p.Name == "Integration Test Player");

        Assert.IsNotNull(savedPlayer, "Player should be inserted.");

        Assert.IsTrue(savedPlayer.Id > 0, "Player should have a generated ID.");
        Assert.IsNotNull(savedPlayer.Archetype);
        Assert.AreEqual("Warrior", savedPlayer.Archetype.Name);

        Assert.IsNotNull(savedPlayer.Inventory);
        Assert.IsTrue(savedPlayer.Inventory.Id > 0);
        Assert.AreEqual(savedPlayer.Id, savedPlayer.Inventory.PlayerId);

        Assert.AreEqual(1, savedPlayer.Inventory.Items.Count);

        var savedWeapon = savedPlayer.Inventory.Items.Single();

        Assert.IsTrue(savedWeapon.Id > 0, "Weapon should have a generated ID.");
        Assert.AreEqual("Iron Sword", savedWeapon.Name);
        Assert.AreEqual(savedPlayer.Inventory.Id, savedWeapon.InventoryId);
        Assert.AreEqual(player.Id, savedPlayer.Id);
        Assert.AreEqual(player.Inventory.Id, savedPlayer.Inventory.Id);
        Assert.AreEqual(player.ArchetypeId, savedPlayer.ArchetypeId);
        Assert.AreEqual(25, savedPlayer.MaxHealth);
        Assert.AreEqual(8, ((Weapon)savedWeapon).AttackPower);
        Assert.AreEqual(1, _context.Archetypes.Count());
        Assert.AreEqual(1, _context.Players.Count());
        Assert.AreEqual(1, _context.Inventories.Count());
    }

    [TestMethod]
    public void SavePlayer_WhenPlayerAlreadyExists_UpdatesProgressionAndPreservesInventory()
    {
        // Arrange: create and save a new player with a weapon.
        var archetype = new Archetype(20, 5)
        {
            Name = "Warrior",
            Description = "A strong melee fighter.",
            HealthBase = 10,
            ArchetypeType = ArchetypeType.Martial,
            ResourceName = "Stamina",
            RecoveryGrowth = 1,
            AttackMultiplier = 1.0M,
            MagicMultiplier = 0.5M,
            DefenseMultiplier = 1.0M,
            ResistanceMultiplier = 0.5M,
            SpeedMultiplier = 0.5M,
            ResourceMultiplier = 1.0M
        };

        var player = new Player
        {
            Name = "Existing Player",
            Archetype = archetype,
            ArchetypeId = archetype.Id
        };

        player.Initialize();

        var weapon = new Weapon
        {
            Name = "Iron Sword",
            Description = "A basic iron sword.",
            Value = 25M,
            Durability = 10,
            Weight = 3M,
            RequiredLevel = 1,
            AttackPower = 8,
            DamageType = DamageType.Martial,
            ItemType = "Weapon"
        };

        player.Inventory.AddItem(weapon);

        _playerHelper.SavePlayer(player);

        // Detach the saved graph to simulate gameplay using an in-memory player.
        _context.ChangeTracker.Clear();

        // Act: change the player's current gameplay state.
        player.Level = 3;
        player.MaxHealth = 35;
        player.Inventory.Gold = 100;
        player.Inventory.Capacity = 40M;
        weapon.Durability = 6;

        _playerHelper.SavePlayer(player);

        // Clear tracking so assertions read the persisted database state.
        _context.ChangeTracker.Clear();

        var savedPlayer = _context.Players
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .Single(p => p.Name == "Existing Player");

        // Assert: progression and inventory properties were updated.
        Assert.AreEqual(3, savedPlayer.Level);
        Assert.AreEqual(35, savedPlayer.MaxHealth);
        Assert.AreEqual(100m, savedPlayer.AvailableGold());
        Assert.AreEqual(40M, savedPlayer.Inventory.Capacity);

        // Assert: the existing weapon was preserved and updated.
        Assert.AreEqual(1, savedPlayer.Inventory.Items.Count);

        var savedWeapon = savedPlayer.Inventory.Items.Single();

        Assert.AreEqual(weapon.Id, savedWeapon.Id);
        Assert.AreEqual("Iron Sword", savedWeapon.Name);
        Assert.AreEqual(6, savedWeapon.Durability);

        // Assert: saving did not create duplicate players or inventories.
        Assert.AreEqual(1, _context.Players.Count());
        Assert.AreEqual(1, _context.Inventories.Count());
    }

    private Archetype SeedArchetype()
    {
        var definition = CreateArchetype("Campaign Warrior", ArchetypeType.Martial, 20);

        definition.IsCore = true;
        definition.AttackBonus = 10M;
        definition.DefenseBonus = 5M;
        definition.ResistanceBonus = 4M;
        definition.Speed = 3M;

        var basic = CreateSkill("Strike", TestSkillType.Martial);
        var ultimate = CreateSkill("Final Strike", TestSkillType.Ultimate);
        var locked = CreateSkill("Future Strike", TestSkillType.Martial);

        ultimate.RequiredLevel = 3;
        locked.RequiredLevel = 8;

        definition.Skills.Add(basic);
        definition.Skills.Add(ultimate);
        definition.Skills.Add(locked);

        // Seed trusted core content directly, bypassing administrative creation restrictions.
        _context.Archetypes.Add(definition);
        _context.SaveChanges();

        _context.ChangeTracker.Clear();

        return definition;
    }

    private static Weapon NewWeapon(string name) => new()
    {
        Name = name, Description = $"Test weapon: {name}", ItemType = "Weapon",
        RequiredLevel = 1, Durability = 10, AttackPower = 12, DamageType = DamageType.Martial, Value = 25m, Weight = 2m
    };

    private static Armor NewArmor(string name) => new()
    {
        Name = name, Description = $"Test armor: {name}", ItemType = "Armor",
        RequiredLevel = 1, Durability = 10, DefensePower = 6, Resistance = 4, ArmorType = ArmorType.Head, Value = 20m,
        Weight = 1m
    };

    private IPlayer CreateCampaign(int archetypeId, string name)
    {
        _context.ChangeTracker.Clear();

        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns(name);

        SelectArchetype(archetypeId);

        return _playerHelper.InitializePlayer(true)
               ?? throw new AssertFailedException("Campaign initialization returned null.");
    }

    private IPlayer LoadAdventure(int id)
    {
        _context.ChangeTracker.Clear();

        SelectAdventurePlayer(id);

        return _playerHelper.InitializePlayer(false)
               ?? throw new AssertFailedException("Adventure initialization returned null.");
    }

    private IPlayer CreateDungeonCharacter(int archetypeId, string name)
    {
        _context.ChangeTracker.Clear();

        _inputManager.Setup(x => x.ReadMenuChoice(2, true))
            .Returns(1);

        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns(name);

        SelectArchetype(archetypeId);

        return _playerHelper.InitializeDungeonPlayer()
               ?? throw new AssertFailedException("Dungeon character creation returned null.");
    }

    private IPlayer LoadDungeonCharacter(int playerId)
    {
        _context.ChangeTracker.Clear();

        _inputManager.Setup(x => x.ReadMenuChoice(2, true))
            .Returns(2);

        SelectAdventurePlayer(playerId);

        return _playerHelper.InitializeDungeonPlayer()
               ?? throw new AssertFailedException("Dungeon character selection returned null.");
    }

    [TestMethod]
    public void InitializePlayer_Campaign_PersistsPlayerUsingExistingArchetypeDefinition()
    {
        var definition = SeedArchetype();

        var player = CreateCampaign(definition.Id, "Campaign Hero");

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(player.Inventory.Id > 0);
        Assert.AreEqual(definition.Id, player.Archetype.Id);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(25, player.MaxHealth);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreSame(player, player.Inventory.Player);
        CollectionAssert.AreEquivalent(new[] { "Strike", "Final Strike", "Future Strike" },
            player.Archetype.Skills.Select(s => s.Name).ToArray());
        Assert.IsFalse(player.Archetype.Skills.Single(s => s.Name == "Strike").IsOnCooldown);
        var ultimate = player.Archetype.Skills.OfType<UltimateSkill>().Single();
        Assert.AreEqual(0, ultimate.ElapsedTime);
        Assert.IsFalse(ultimate.IsReady);

        _context.ChangeTracker.Clear();
        var persisted = _context.Players.AsNoTracking().Include(p => p.Inventory).Single();
        Assert.AreEqual(player.Id, persisted.Id);
        Assert.AreEqual(player.Inventory.Id, persisted.Inventory.Id);
        Assert.AreEqual(persisted.Id, persisted.Inventory.PlayerId);
        Assert.AreEqual(definition.Id, persisted.ArchetypeId);
        Assert.AreEqual(25, persisted.MaxHealth);
        Assert.AreEqual(1, _context.Archetypes.Count());
        Assert.AreEqual(3, _context.Skills.Count());
        Assert.AreEqual(1, _context.Inventories.Count());
    }

    [TestMethod]
    public void InitializePlayer_Campaign_SharedArchetypeProgressionDoesNotChangeDefinitionOrOtherCharacter()
    {
        var definition = SeedArchetype();
        var first = CreateCampaign(definition.Id, "First Hero");
        var second = CreateCampaign(definition.Id, "Second Hero");
        var secondGold = second.Inventory.Gold;

        Assert.AreNotSame(first.Archetype, second.Archetype);
        Assert.AreNotSame(first.Inventory, second.Inventory);
        Assert.AreNotSame(first.Archetype.Skills.Single(s => s.Name == "Strike"),
            second.Archetype.Skills.Single(s => s.Name == "Strike"));

        first.LevelUp();
        first.LevelUp();
        first.Archetype.Skills.Single(s => s.Name == "Strike").Reset();
        first.UseResource(2);
        _playerHelper.SavePlayer(first);

        Assert.AreEqual(1, second.Level);
        Assert.AreEqual(10m, second.Archetype.AttackBonus);
        Assert.AreEqual(secondGold, second.Inventory.Gold);
        Assert.IsFalse(second.Archetype.Skills.Single(s => s.Name == "Strike").IsOnCooldown);

        _context.ChangeTracker.Clear();
        var persistedDefinition = _context.Archetypes.AsNoTracking().Include(a => a.Skills).Single();
        Assert.AreEqual(10m, persistedDefinition.AttackBonus);
        Assert.AreEqual(20, persistedDefinition.MaxResource);
        Assert.AreEqual(3, persistedDefinition.Skills.Count);
        Assert.AreEqual(2, _context.Players.Count());
        Assert.AreEqual(2, _context.Inventories.Count());
        Assert.AreEqual(3, _context.Skills.Count());
        var reloadedFirst = LoadAdventure(first.Id);
        var reloadedSecond = LoadAdventure(second.Id);
        Assert.AreEqual(3, reloadedFirst.Level);
        Assert.AreEqual(12m, reloadedFirst.Archetype.AttackBonus);
        Assert.AreEqual(1, reloadedSecond.Level);
        Assert.AreEqual(10m, reloadedSecond.Archetype.AttackBonus);
        Assert.AreEqual(secondGold, reloadedSecond.Inventory.Gold);

        Assert.IsTrue(persistedDefinition.IsCore);
        Assert.AreEqual(definition.Id, persistedDefinition.Id);
        Assert.AreEqual(definition.DefenseBonus, persistedDefinition.DefenseBonus);
        Assert.AreEqual(definition.ResistanceBonus, persistedDefinition.ResistanceBonus);
        Assert.AreEqual(definition.Speed, persistedDefinition.Speed);
        Assert.AreEqual(definition.RecoveryRate, persistedDefinition.RecoveryRate);
        Assert.AreEqual(definition.RecoveryGrowth, persistedDefinition.RecoveryGrowth);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_ReconstructsProgressionAndRestoresRuntimeState()
    {
        var definition = SeedArchetype();
        var player = CreateCampaign(definition.Id, "Returning Hero");
        player.LevelUp();
        player.LevelUp();
        player.MaxHealth = 37; // Persisted health must not be recalculated on load.
        player.CurrentHealth = 4;
        player.UseResource(5);
        player.Archetype.Skills.Single(s => s.Name == "Strike").Reset();
        var ultimate = player.Archetype.Skills.OfType<UltimateSkill>().Single();
        ultimate.ElapsedTime = ultimate.Cooldown + 1;
        player.Inventory.Gold = 123.45m;
        player.Inventory.Capacity = 75m;
        var weapon = NewWeapon("Persisted Sword");
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        var attack = player.Archetype.AttackBonus;
        var defense = player.Archetype.DefenseBonus;
        var resource = player.Archetype.MaxResource;
        var recovery = player.Archetype.RecoveryRate;

        _playerHelper.SavePlayer(player);
        var loaded = LoadAdventure(player.Id);

        Assert.AreNotSame(player, loaded);
        Assert.AreNotSame(player.Archetype, loaded.Archetype);
        Assert.AreNotSame(player.Inventory, loaded.Inventory);
        Assert.IsFalse(_context.ChangeTracker.Entries<Player>().Any(e => ReferenceEquals(e.Entity, loaded)));
        Assert.AreEqual(3, loaded.Level);
        Assert.AreEqual(37, loaded.MaxHealth);
        Assert.AreEqual(37, loaded.CurrentHealth);
        Assert.AreEqual(attack, loaded.Archetype.AttackBonus);
        Assert.AreEqual(defense, loaded.Archetype.DefenseBonus);
        Assert.AreEqual(resource, loaded.Archetype.MaxResource);
        Assert.AreEqual(resource, loaded.Archetype.CurrentResource);
        Assert.AreEqual(recovery, loaded.Archetype.RecoveryRate);
        Assert.AreEqual(123.45m, loaded.Inventory.Gold);
        Assert.AreEqual(75m, loaded.Inventory.Capacity);
        Assert.AreSame(loaded, loaded.Inventory.Player);

        var loadedWeapon = (Weapon)loaded.Inventory.Items.Single();
        Assert.AreEqual(weapon.Id, loadedWeapon.Id);
        Assert.AreSame(loadedWeapon, loaded.Equipment.Single());
        Assert.AreSame(loaded.Inventory, loadedWeapon.Inventory);
        Assert.IsTrue(loadedWeapon.IsEquipped());

        var loadedBasic = loaded.Archetype.Skills.Single(s => s.Name == "Strike");
        Assert.AreEqual(loadedBasic.Cooldown + 1, loadedBasic.ElapsedTime);
        var loadedUltimate = loaded.Archetype.Skills.OfType<UltimateSkill>().Single();
        Assert.AreEqual(0, loadedUltimate.ElapsedTime);
        Assert.IsFalse(loadedUltimate.IsReady);
        var locked = loaded.Archetype.Skills.Single(s => s.Name == "Future Strike");
        Assert.IsTrue(locked.RequiredLevel > loaded.Level);
        Assert.AreEqual(locked.Cooldown + 1, locked.ElapsedTime);
        Assert.AreEqual(4, player.CurrentHealth);
        Assert.AreEqual(ultimate.Cooldown + 1, ultimate.ElapsedTime);
    }

    [TestMethod]
    public void SavePlayer_AdventureSession_PersistsNewAndSoldItemsWithoutDuplicates()
    {
        var definition = SeedArchetype();
        var player = CreateCampaign(definition.Id, "Equipment Trader");
        player.Inventory.AddItem(NewWeapon("Old Sword"));
        _playerHelper.SavePlayer(player);

        var loaded = LoadAdventure(player.Id);
        var oldSword = loaded.Inventory.Items.OfType<Weapon>().Single();
        loaded.Sell(oldSword);
        var armor = NewArmor("New Helmet");
        loaded.Inventory.AddItem(armor);
        loaded.Equip(armor);
        var expectedGold = loaded.Inventory.Gold;

        _playerHelper.SavePlayer(loaded);
        Assert.IsTrue(armor.Id > 0);
        var savedArmorId = armor.Id;
        var reloaded = LoadAdventure(player.Id);
        _playerHelper.SavePlayer(reloaded);
        reloaded = LoadAdventure(player.Id);

        Assert.AreEqual(expectedGold, reloaded.Inventory.Gold);
        Assert.AreEqual(1, reloaded.Inventory.Items.Count);
        Assert.AreEqual(savedArmorId, reloaded.Inventory.Items.Single().Id);
        Assert.AreSame(reloaded.Inventory.Items.Single(), (Item)reloaded.Equipment.Single());
        Assert.IsFalse(_context.Items.AsNoTracking().Any(i => i.Name == "Old Sword"));
        Assert.AreEqual(1, _context.Items.Count());
        Assert.AreEqual(1, _context.Inventories.Count());
        Assert.AreEqual(1, _context.Players.Count());
    }

    [TestMethod]
    public void SavePlayer_AdventureRunedWeapon_PreservesRuneOwnershipAcrossReloads()
    {
        var definition = SeedArchetype();
        var player = CreateCampaign(definition.Id, "Runed Hero");
        var sword = NewWeapon("Runed Sword");
        player.Inventory.AddItem(sword);
        player.Equip(sword);
        _playerHelper.SavePlayer(player);

        var rune = new WeaponRune
        {
            Name = "Fire Rune", RuneType = "WeaponRune", Power = 2, Duration = 3, Rarity = RarityLevel.Common,
            Element = ElementType.Fire
        };
        _context.Runes.Add(rune);
        _context.SaveChanges();

        var loaded = LoadAdventure(player.Id);
        var loadedSword = loaded.Inventory.Items.OfType<Weapon>().Single();
        var runeDefinition = _context.Runes.AsNoTracking().Single(r => r.Id == rune.Id);
        for (var i = 0; i < 3; i++)
            loaded.Inventory.AddRune(runeDefinition, tier: 2);
        loaded.EquipRune(loadedSword, loaded.Inventory.Runes.Single());

        _playerHelper.SavePlayer(loaded);
        var reloaded = LoadAdventure(player.Id);
        var persistedSword = reloaded.Inventory.Items.OfType<Weapon>().Single();
        var stack = reloaded.Inventory.Runes.Single();

        Assert.AreEqual(rune.Id, stack.RuneId);
        Assert.AreEqual(2, stack.Tier);
        Assert.AreEqual(3, stack.Quantity);
        Assert.AreEqual(2, stack.GetNumberOfUnequippedCopies());
        Assert.AreSame(stack, persistedSword.EquippedRune!.InventoryRune);
        Assert.AreSame(persistedSword.EquippedRune, stack.EquippedRunes.Single());
        Assert.AreEqual(persistedSword.Id, persistedSword.EquippedRune.WeaponId);
        Assert.AreSame(persistedSword, reloaded.Equipment.Single());

        // Unequipping the item does not destroy its attached rune.
        reloaded.Unequip(persistedSword);
        _playerHelper.SavePlayer(reloaded);
        var final = LoadAdventure(player.Id);
        var finalSword = final.Inventory.Items.OfType<Weapon>().Single();
        var finalStack = final.Inventory.Runes.Single();
        Assert.AreEqual(0, final.Equipment.Count);
        Assert.IsFalse(finalSword.IsEquipped());
        Assert.AreSame(finalStack, finalSword.EquippedRune!.InventoryRune);
        Assert.AreEqual(3, finalStack.Quantity);
        Assert.AreEqual(2, finalStack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(1, _context.EquippedRunes.Count());
    }

    [TestMethod]
    public void InitializePlayer_Campaign_ArchetypeSelectionCancelled_DoesNotInsertPlayer()
    {
        // Arrange
        var definition = SeedArchetype();

        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("Cancelled Hero");

        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);

        // Act
        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);
        AssertNoPendingChanges();

        // Do not clear the tracker before saving.
        _context.SaveChanges();

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage("Character creation cancelled. Returning to the main menu.");
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectionCancelled_LeavesPersistedPlayerUnchanged()
    {
        // Arrange
        var definition = SeedArchetype();
        var player = CreateCampaign(definition.Id, "Existing Hero");

        player.LevelUp();
        player.Inventory.AddItem(NewWeapon("Existing Sword"));

        _playerHelper.SavePlayer(player);

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalItemId = player.Inventory.Items.Single().Id;

        _context.ChangeTracker.Clear();

        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);

        // Act
        var result = _playerHelper.InitializePlayer(false);

        // Assert
        Assert.IsNull(result);
        AssertNoPendingChanges();

        _context.SaveChanges();

        using var db = NewContext();

        var persisted = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .Single(p => p.Id == player.Id);

        Assert.AreEqual("Existing Hero", persisted.Name);
        Assert.AreEqual(definition.Id, persisted.ArchetypeId);
        Assert.AreEqual(originalLevel, persisted.Level);
        Assert.AreEqual(originalMaxHealth, persisted.MaxHealth);
        Assert.AreEqual(originalGold, persisted.Inventory.Gold);
        Assert.AreEqual(originalCapacity, persisted.Inventory.Capacity);

        Assert.AreEqual(1, persisted.Inventory.Items.Count);
        Assert.AreEqual(originalItemId, persisted.Inventory.Items.Single().Id);

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage("Character selection cancelled. Returning to the main menu.");
    }

    #region Character Creation Validation

    [TestMethod]
    public void InitializePlayer_Campaign_NoArchetypes_DoesNotCreatePlayerOrInventory()
    {
        // Arrange
        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 0, skills: 0);

        // Act
        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        _inputManager.VerifyNoOtherCalls();

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 0, skills: 0);
        AssertNoPendingChanges();

        VerifyMessage(
            "No archetypes are available. Character creation is currently unavailable.");
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NameCancelled_DoesNotPersistAnyCharacterEntities()
    {
        // Arrange
        var definition = SeedArchetype();

        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns((string?)null);

        // Act
        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        _inputManager.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Once);

        _inputManager.Verify(x => x.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);

        AssertNoPendingChanges();

        _context.SaveChanges();

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage("Character creation cancelled. Returning to the main menu.");
    }

    [TestMethod]
    public void InitializePlayer_Campaign_InvalidNameThenCancelled_DoesNotPersistAnyCharacterEntities()
    {
        // Arrange
        var definition = SeedArchetype();

        _inputManager.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("   ")
            .Returns((string?)null)
            .Throws(new ApplicationException("Unexpected additional character name input."));

        // Act
        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        _inputManager.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(2));

        _inputManager.Verify(x => x.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);

        AssertNoPendingChanges();

        _context.SaveChanges();

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage("Character name cannot be empty.");
        VerifyMessage("Character creation cancelled. Returning to the main menu.");
    }

    [TestMethod]
    public void InitializePlayer_Campaign_WhitespaceName_RetriesAndPersistsTrimmedName()
    {
        // Arrange
        var definition = SeedArchetype();

        _inputManager.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("")
            .Returns("   ")
            .Returns("  Valid Hero  ")
            .Throws(new ApplicationException("Unexpected additional character name input."));

        SelectArchetype(definition.Id);

        // Act
        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("Valid Hero", result.Name);

        using var db = NewContext();

        var persisted = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .Single();

        Assert.AreEqual("Valid Hero", persisted.Name);
        Assert.AreEqual(result.Id, persisted.Id);
        Assert.AreEqual(definition.Id, persisted.ArchetypeId);
        Assert.AreEqual(result.Inventory.Id, persisted.Inventory.Id);

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        _inputManager.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(3));

        _outputManager.Verify(o => o.WriteLine(
            "Character name cannot be empty.",
            ConsoleColor.Yellow), Times.Exactly(2));
    }

    [TestMethod]
    public void InitializePlayer_Campaign_ArchetypeSelectionCancelledThenRetried_PersistsOnlySuccessfulCharacter()
    {
        // Arrange
        var definition = SeedArchetype();

        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("Cancelled Hero");

        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);

        // Act - cancelled creation
        Assert.IsNull(_playerHelper.InitializePlayer(true));

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);
        AssertNoPendingChanges();

        // Act - retry using the same context and helper.
        // Do not use CreateCampaign(), because it clears the tracker.
        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("Successful Hero");

        SelectArchetype(definition.Id);

        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);

        using var db = NewContext();

        var persisted = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .Single();

        Assert.AreEqual("Successful Hero", persisted.Name);
        Assert.AreEqual(result.Id, persisted.Id);
        Assert.AreEqual(definition.Id, persisted.ArchetypeId);

        Assert.IsFalse(db.Players.Any(p => p.Name == "Cancelled Hero"));

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage("Character creation cancelled. Returning to the main menu.");
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NameCancelled_DoesNotModifyExistingCharacter()
    {
        // Arrange
        var definition = SeedArchetype();

        var existingPlayer = CreateCampaign(definition.Id, "Existing Hero");

        existingPlayer.LevelUp();
        existingPlayer.Inventory.Gold = 123M;

        _playerHelper.SavePlayer(existingPlayer);

        var originalHealth = existingPlayer.MaxHealth;
        var originalCapacity = existingPlayer.Inventory.Capacity;

        _inputManager.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns((string?)null);

        // Act
        var result = _playerHelper.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        AssertNoPendingChanges();

        _context.SaveChanges();

        using var db = NewContext();

        var persisted = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .Single();

        Assert.AreEqual(existingPlayer.Id, persisted.Id);
        Assert.AreEqual("Existing Hero", persisted.Name);
        Assert.AreEqual(2, persisted.Level);
        Assert.AreEqual(originalHealth, persisted.MaxHealth);
        Assert.AreEqual(123M, persisted.Inventory.Gold);
        Assert.AreEqual(originalCapacity, persisted.Inventory.Capacity);

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);
    }

    #endregion

    #region Adventure Initialization and Recovery

    [TestMethod]
    public void InitializePlayer_Adventure_NoSavedCharacters_DoesNotRequestInput()
    {
        // Arrange
        var definition = SeedArchetype();

        // Act
        var result = _playerHelper.InitializePlayer(false);

        // Assert
        Assert.IsNull(result);

        _inputManager.VerifyNoOtherCalls();

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);
        AssertNoPendingChanges();
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage(
            "No saved characters are available. Start a Campaign to create your first character.");
    }

    [TestMethod]
    public void InitializePlayer_Adventure_NoSavedCharactersThenCampaignCreated_CanLoadNewCharacter()
    {
        // Arrange
        var definition = SeedArchetype();

        // Act - Adventure is unavailable.
        var unavailable = _playerHelper.InitializePlayer(false);

        Assert.IsNull(unavailable);

        _inputManager.VerifyNoOtherCalls();

        AssertDatabaseCounts(players: 0, inventories: 0, archetypes: 1, skills: 3);

        // Create a Campaign character.
        var created = CreateCampaign(definition.Id, "First Hero");

        // Act - Adventure is now available.
        var loaded = LoadAdventure(created.Id);

        // Assert
        Assert.AreEqual(created.Id, loaded.Id);
        Assert.AreEqual("First Hero", loaded.Name);
        Assert.AreEqual(created.Archetype.Id, loaded.Archetype.Id);
        Assert.AreEqual(created.Inventory.Id, loaded.Inventory.Id);

        Assert.AreNotSame(created, loaded);
        Assert.AreNotSame(created.Archetype, loaded.Archetype);
        Assert.AreNotSame(created.Inventory, loaded.Inventory);

        Assert.AreEqual(1, loaded.Level);
        Assert.AreEqual(loaded.MaxHealth, loaded.CurrentHealth);

        Assert.AreEqual(
            loaded.Archetype.MaxResource,
            loaded.Archetype.CurrentResource);

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage(
            "No saved characters are available. Start a Campaign to create your first character.");
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectionCancelledThenRetried_LoadsExistingCharacterWithoutDuplication()
    {
        // Arrange
        var definition = SeedArchetype();
        var player = CreateCampaign(definition.Id, "Returning Hero");

        player.LevelUp();
        player.Inventory.Gold = 120M;

        _playerHelper.SavePlayer(player);

        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);

        // Act - cancelled Adventure selection
        Assert.IsNull(_playerHelper.InitializePlayer(false));

        AssertNoPendingChanges();

        // Retry without clearing the original context.
        SelectAdventurePlayer(player.Id);

        var loaded = _playerHelper.InitializePlayer(false);

        // Assert
        Assert.IsNotNull(loaded);

        Assert.AreEqual(player.Id, loaded.Id);
        Assert.AreEqual(player.Inventory.Id, loaded.Inventory.Id);
        Assert.AreEqual(2, loaded.Level);
        Assert.AreEqual(120M, loaded.Inventory.Gold);

        Assert.AreNotSame(player, loaded);

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage("Character selection cancelled. Returning to the main menu.");
    }

    [TestMethod]
    public void InitializePlayer_Adventure_MultipleSavedCharacters_LoadsOnlySelectedCharacter()
    {
        // Arrange
        var definition = SeedArchetype();

        var first = CreateCampaign(definition.Id, "First Hero");
        var second = CreateCampaign(definition.Id, "Second Hero");

        first.LevelUp();
        first.Inventory.Gold = 75M;

        second.LevelUp();
        second.LevelUp();
        second.Inventory.Gold = 150M;

        _playerHelper.SavePlayer(first);
        _playerHelper.SavePlayer(second);

        SelectAdventurePlayer(second.Id);

        // Act
        var result = _playerHelper.InitializePlayer(false);

        // Assert
        Assert.IsNotNull(result);

        Assert.AreEqual(second.Id, result.Id);
        Assert.AreEqual("Second Hero", result.Name);
        Assert.AreEqual(3, result.Level);
        Assert.AreEqual(150M, result.Inventory.Gold);

        using var db = NewContext();

        var persistedFirst = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .Single(p => p.Id == first.Id);

        Assert.AreEqual(2, persistedFirst.Level);
        Assert.AreEqual(75M, persistedFirst.Inventory.Gold);

        AssertDatabaseCounts(players: 2, inventories: 2, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectedCharacterDeletedDuringSelection_ReturnsNull()
    {
        // Arrange
        var definition = SeedArchetype();

        var removedPlayer = CreateCampaign(definition.Id, "Removed Hero");
        var remainingPlayer = CreateCampaign(definition.Id, "Remaining Hero");

        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> options, Func<Player, string> formatter,
                string prompt, Func<Player, ConsoleColor>? color) =>
            {
                var selection = options.Single(p => p.Id == removedPlayer.Id);

                // Simulate the selected player being removed by another operation
                // after the list was retrieved, but before the player is loaded.
                using var db = NewContext();

                new PlayerDao(db).DeletePlayer(selection);

                return selection;
            });

        // Act
        var result = _playerHelper.InitializePlayer(false);

        // Assert
        Assert.IsNull(result);

        AssertNoPendingChanges();

        _context.SaveChanges();

        using var verification = NewContext();

        Assert.IsFalse(verification.Players.Any(p => p.Id == removedPlayer.Id));
        Assert.IsFalse(verification.Inventories.Any(i => i.Id == removedPlayer.Inventory.Id));

        Assert.IsTrue(verification.Players.Any(p => p.Id == remainingPlayer.Id));
        Assert.IsTrue(verification.Inventories.Any(i => i.Id == remainingPlayer.Inventory.Id));

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);

        VerifyMessage(
            "Character [Removed Hero] is no longer available. Select Adventure again to choose another character.");
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectedCharacterDeletedThenRetried_LoadsRemainingCharacter()
    {
        // Arrange
        var definition = SeedArchetype();

        var removedPlayer = CreateCampaign(definition.Id, "Removed Hero");
        var remainingPlayer = CreateCampaign(definition.Id, "Remaining Hero");

        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> options, Func<Player, string> formatter,
                string prompt, Func<Player, ConsoleColor>? color) =>
            {
                var selection = options.Single(p => p.Id == removedPlayer.Id);

                using var db = NewContext();

                new PlayerDao(db).DeletePlayer(selection);

                return selection;
            });

        // Act - the initial selection no longer exists.
        Assert.IsNull(_playerHelper.InitializePlayer(false));

        AssertNoPendingChanges();

        // Retry using the current persisted character collection.
        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> options, Func<Player, string> formatter,
                string prompt, Func<Player, ConsoleColor>? color) =>
            {
                Assert.AreEqual(1, options.Count);
                Assert.IsFalse(options.Any(p => p.Id == removedPlayer.Id));

                return options.Single(p => p.Id == remainingPlayer.Id);
            });

        var loaded = _playerHelper.InitializePlayer(false);

        // Assert
        Assert.IsNotNull(loaded);

        Assert.AreEqual(remainingPlayer.Id, loaded.Id);
        Assert.AreEqual("Remaining Hero", loaded.Name);
        Assert.AreEqual(remainingPlayer.Inventory.Id, loaded.Inventory.Id);

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);
    }

    #endregion

    private const string CharacterNamePrompt = "\nWhat is the name of your character?";

    private GameContext NewContext()
    {
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        return new GameContext(options);
    }

    private void SelectArchetype(int archetypeId)
    {
        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> options, Func<Archetype, string> formatter,
                    string prompt, Func<Archetype, ConsoleColor>? color) =>
                options.Single(a => a.Id == archetypeId));
    }

    private void SelectAdventurePlayer(int playerId)
    {
        _inputManager.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> options, Func<Player, string> formatter,
                    string prompt, Func<Player, ConsoleColor>? color) =>
                options.Single(p => p.Id == playerId));
    }

    private void AssertDatabaseCounts(int players, int inventories, int archetypes, int skills)
    {
        using var db = NewContext();

        Assert.AreEqual(players, db.Players.Count());
        Assert.AreEqual(inventories, db.Inventories.Count());
        Assert.AreEqual(archetypes, db.Archetypes.Count());
        Assert.AreEqual(skills, db.Skills.Count());
    }

    private void AssertNoPendingChanges()
    {
        _context.ChangeTracker.DetectChanges();

        Assert.IsFalse(
            _context.ChangeTracker.Entries().Any(e =>
                e.State is EntityState.Added
                    or EntityState.Modified
                    or EntityState.Deleted),
            "Character initialization must not leave unintended pending database changes.");
    }

    private void AssertArchetypeDefinitionUnchanged(Archetype original)
    {
        using var db = NewContext();

        var persisted = db.Archetypes.AsNoTracking()
            .Include(a => a.Skills)
            .Single(a => a.Id == original.Id);

        Assert.AreEqual(original.Id, persisted.Id);
        Assert.AreEqual(original.Name, persisted.Name);
        Assert.AreEqual(original.Description, persisted.Description);
        Assert.AreEqual(original.IsCore, persisted.IsCore);

        Assert.AreEqual(original.ArchetypeType, persisted.ArchetypeType);
        Assert.AreEqual(original.HealthBase, persisted.HealthBase);

        Assert.AreEqual(original.AttackBonus, persisted.AttackBonus);
        Assert.AreEqual(original.MagicBonus, persisted.MagicBonus);
        Assert.AreEqual(original.DefenseBonus, persisted.DefenseBonus);
        Assert.AreEqual(original.ResistanceBonus, persisted.ResistanceBonus);

        Assert.AreEqual(original.Speed, persisted.Speed);
        Assert.AreEqual(original.MaxResource, persisted.MaxResource);
        Assert.AreEqual(original.RecoveryRate, persisted.RecoveryRate);
        Assert.AreEqual(original.RecoveryGrowth, persisted.RecoveryGrowth);

        Assert.AreEqual(original.ResourceName, persisted.ResourceName);

        Assert.AreEqual(original.AttackMultiplier, persisted.AttackMultiplier);
        Assert.AreEqual(original.MagicMultiplier, persisted.MagicMultiplier);
        Assert.AreEqual(original.DefenseMultiplier, persisted.DefenseMultiplier);
        Assert.AreEqual(original.ResistanceMultiplier, persisted.ResistanceMultiplier);
        Assert.AreEqual(original.SpeedMultiplier, persisted.SpeedMultiplier);
        Assert.AreEqual(original.ResourceMultiplier, persisted.ResourceMultiplier);

        Assert.AreEqual(original.Skills.Count, persisted.Skills.Count);

        foreach (var originalSkill in original.Skills)
        {
            var persistedSkill = persisted.Skills.Single(s => s.Id == originalSkill.Id);

            Assert.AreEqual(originalSkill.GetType(), persistedSkill.GetType());
            Assert.AreEqual(originalSkill.Name, persistedSkill.Name);
            Assert.AreEqual(originalSkill.Description, persistedSkill.Description);
            Assert.AreEqual(originalSkill.RequiredLevel, persistedSkill.RequiredLevel);
            Assert.AreEqual(originalSkill.Power, persistedSkill.Power);
            Assert.AreEqual(originalSkill.Cost, persistedSkill.Cost);
            Assert.AreEqual(originalSkill.Cooldown, persistedSkill.Cooldown);
            Assert.AreEqual(originalSkill.TargetType, persistedSkill.TargetType);
            Assert.AreEqual(originalSkill.SkillCategory, persistedSkill.SkillCategory);
        }
    }

    private void VerifyMessage(string message)
    {
        _outputManager.Verify(o => o.WriteLine(
            message, ConsoleColor.Yellow), Times.Once);
    }

    #region Dungeon Initialization and Persistence

    [TestMethod]
    public void InitializeDungeonPlayer_NewCharacter_PersistsCompleteTenProgression()
    {
        // Arrange
        var definition = SeedArchetype();

        var expectedArchetype = definition.CreateRuntimeArchetype(10);

        // Act
        var player = CreateDungeonCharacter(definition.Id, "Dungeon Hero");

        // Assert runtime state.
        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(player.Inventory.Id > 0);

        Assert.AreEqual(10, player.Level);
        Assert.AreEqual(definition.Id, player.Archetype.Id);

        Assert.IsTrue(player.MaxHealth > 25);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);

        Assert.AreEqual(
            player.Archetype.MaxResource,
            player.Archetype.CurrentResource);

        Assert.AreSame(player, player.Inventory.Player);

        Assert.AreEqual(expectedArchetype.AttackBonus, player.Archetype.AttackBonus);
        Assert.AreEqual(expectedArchetype.MagicBonus, player.Archetype.MagicBonus);
        Assert.AreEqual(expectedArchetype.DefenseBonus, player.Archetype.DefenseBonus);
        Assert.AreEqual(expectedArchetype.ResistanceBonus, player.Archetype.ResistanceBonus);
        Assert.AreEqual(expectedArchetype.Speed, player.Archetype.Speed);
        Assert.AreEqual(expectedArchetype.MaxResource, player.Archetype.MaxResource);
        Assert.AreEqual(expectedArchetype.RecoveryRate, player.Archetype.RecoveryRate);

        // Verify that initialization itself persisted the complete
        // level-ten state without requiring SavePlayer().
        using var db = NewContext();

        var persisted = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .Single(p => p.Id == player.Id);

        Assert.AreEqual("Dungeon Hero", persisted.Name);
        Assert.AreEqual(10, persisted.Level);
        Assert.AreEqual(definition.Id, persisted.ArchetypeId);

        Assert.AreEqual(player.MaxHealth, persisted.MaxHealth);
        Assert.AreEqual(player.Inventory.Gold, persisted.Inventory.Gold);
        Assert.AreEqual(player.Inventory.Capacity, persisted.Inventory.Capacity);

        Assert.AreEqual(player.Inventory.Id, persisted.Inventory.Id);
        Assert.AreEqual(player.Id, persisted.Inventory.PlayerId);

        // No duplicated archetype definitions or skills.
        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_NewCharacter_ReloadReconstructsLevelTenProgression()
    {
        // Arrange
        var definition = SeedArchetype();
        var created = CreateDungeonCharacter(definition.Id, "Returning Dungeon Hero");

        var expectedHealth = created.MaxHealth;
        var expectedGold = created.Inventory.Gold;
        var expectedCapacity = created.Inventory.Capacity;

        var expectedAttack = created.Archetype.AttackBonus;
        var expectedMagic = created.Archetype.MagicBonus;
        var expectedDefense = created.Archetype.DefenseBonus;
        var expectedResistance = created.Archetype.ResistanceBonus;
        var expectedSpeed = created.Archetype.Speed;
        var expectedResource = created.Archetype.MaxResource;
        var expectedRecovery = created.Archetype.RecoveryRate;

        // Act
        var loaded = LoadDungeonCharacter(created.Id);

        // Assert
        Assert.AreNotSame(created, loaded);
        Assert.AreNotSame(created.Archetype, loaded.Archetype);
        Assert.AreNotSame(created.Inventory, loaded.Inventory);
        Assert.AreNotSame(created.Archetype.Skills, loaded.Archetype.Skills);

        Assert.AreEqual(created.Id, loaded.Id);
        Assert.AreEqual(created.Name, loaded.Name);
        Assert.AreEqual(created.Archetype.Id, loaded.Archetype.Id);
        Assert.AreEqual(created.Inventory.Id, loaded.Inventory.Id);

        Assert.AreEqual(10, loaded.Level);

        // Player progression must be preserved, not reapplied.
        Assert.AreEqual(expectedHealth, loaded.MaxHealth);
        Assert.AreEqual(expectedHealth, loaded.CurrentHealth);

        Assert.AreEqual(expectedGold, loaded.Inventory.Gold);
        Assert.AreEqual(expectedCapacity, loaded.Inventory.Capacity);

        Assert.AreEqual(expectedAttack, loaded.Archetype.AttackBonus);
        Assert.AreEqual(expectedMagic, loaded.Archetype.MagicBonus);
        Assert.AreEqual(expectedDefense, loaded.Archetype.DefenseBonus);
        Assert.AreEqual(expectedResistance, loaded.Archetype.ResistanceBonus);
        Assert.AreEqual(expectedSpeed, loaded.Archetype.Speed);
        Assert.AreEqual(expectedResource, loaded.Archetype.MaxResource);
        Assert.AreEqual(expectedRecovery, loaded.Archetype.RecoveryRate);

        Assert.AreEqual(expectedResource, loaded.Archetype.CurrentResource);
        Assert.AreSame(loaded, loaded.Inventory.Player);

        // All archetype skill definitions should be reconstructed.
        CollectionAssert.AreEquivalent(
            new[] { "Strike", "Final Strike", "Future Strike" },
            loaded.Archetype.Skills.Select(s => s.Name).ToArray());

        var basic = loaded.Archetype.Skills.Single(s => s.Name == "Strike");
        var ultimate = loaded.Archetype.Skills.OfType<UltimateSkill>().Single();
        var future = loaded.Archetype.Skills.Single(s => s.Name == "Future Strike");

        Assert.AreEqual(basic.Cooldown + 1, basic.ElapsedTime);
        Assert.IsFalse(basic.IsOnCooldown);

        Assert.AreEqual(0, ultimate.ElapsedTime);
        Assert.IsFalse(ultimate.IsReady);
        Assert.IsTrue(ultimate.RequiredLevel <= loaded.Level);

        Assert.AreEqual(8, future.RequiredLevel);
        Assert.IsTrue(future.RequiredLevel <= loaded.Level);
        Assert.AreEqual(future.Cooldown + 1, future.ElapsedTime);
        Assert.IsFalse(future.IsOnCooldown);

        foreach (var skill in loaded.Archetype.Skills)
        {
            var originalSkill = created.Archetype.Skills.Single(s => s.Name == skill.Name);

            Assert.AreNotSame(originalSkill, skill);
        }

        // Dungeon character loading must return detached runtime state.
        Assert.IsFalse(_context.ChangeTracker.Entries<Player>()
            .Any(e => ReferenceEquals(e.Entity, loaded)));

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SavePlayer_DungeonCharacter_PersistsProgressionAcrossReloads()
    {
        // Arrange
        var definition = SeedArchetype();
        var created = CreateDungeonCharacter(definition.Id, "Dungeon Veteran");

        var loaded = LoadDungeonCharacter(created.Id);

        Assert.AreEqual(10, loaded.Level);

        // Simulate progression during a dungeon.
        loaded.LevelUp();
        loaded.LevelUp();

        loaded.Inventory.Gold += 50M;

        var weapon = NewWeapon("Dungeon Reward Sword");

        loaded.Inventory.AddItem(weapon);
        loaded.Equip(weapon);

        var expectedLevel = loaded.Level;
        var expectedHealth = loaded.MaxHealth;
        var expectedGold = loaded.Inventory.Gold;
        var expectedCapacity = loaded.Inventory.Capacity;

        var expectedAttack = loaded.Archetype.AttackBonus;
        var expectedDefense = loaded.Archetype.DefenseBonus;
        var expectedResistance = loaded.Archetype.ResistanceBonus;
        var expectedSpeed = loaded.Archetype.Speed;
        var expectedResource = loaded.Archetype.MaxResource;
        var expectedRecovery = loaded.Archetype.RecoveryRate;

        // Before an explicit save, the database must still contain level ten.
        using (var db = NewContext())
        {
            var persistedBeforeSave = db.Players.AsNoTracking()
                .Include(p => p.Inventory)
                .Single(p => p.Id == created.Id);

            Assert.AreEqual(10, persistedBeforeSave.Level);
            Assert.AreEqual(created.Inventory.Gold, persistedBeforeSave.Inventory.Gold);

            Assert.IsFalse(db.Items.Any(i => i.Name == "Dungeon Reward Sword"));
        }

        // Act
        _playerHelper.SavePlayer(loaded);

        var reloaded = LoadDungeonCharacter(created.Id);

        // Assert
        Assert.AreEqual(created.Id, reloaded.Id);
        Assert.AreEqual(created.Inventory.Id, reloaded.Inventory.Id);

        Assert.AreEqual(12, expectedLevel);
        Assert.AreEqual(expectedLevel, reloaded.Level);

        Assert.AreEqual(expectedHealth, reloaded.MaxHealth);
        Assert.AreEqual(expectedHealth, reloaded.CurrentHealth);
        Assert.AreEqual(expectedGold, reloaded.Inventory.Gold);
        Assert.AreEqual(expectedCapacity, reloaded.Inventory.Capacity);

        Assert.AreEqual(expectedAttack, reloaded.Archetype.AttackBonus);
        Assert.AreEqual(expectedDefense, reloaded.Archetype.DefenseBonus);
        Assert.AreEqual(expectedResistance, reloaded.Archetype.ResistanceBonus);
        Assert.AreEqual(expectedSpeed, reloaded.Archetype.Speed);
        Assert.AreEqual(expectedResource, reloaded.Archetype.MaxResource);
        Assert.AreEqual(expectedRecovery, reloaded.Archetype.RecoveryRate);

        Assert.AreEqual(1, reloaded.Inventory.Items.Count);

        var persistedWeapon = reloaded.Inventory.Items.OfType<Weapon>().Single();

        Assert.IsTrue(weapon.Id > 0);
        Assert.AreEqual(weapon.Id, persistedWeapon.Id);
        Assert.AreEqual("Dungeon Reward Sword", persistedWeapon.Name);

        Assert.AreSame(reloaded.Inventory, persistedWeapon.Inventory);
        Assert.AreSame(persistedWeapon, reloaded.Equipment.Single());
        Assert.IsTrue(persistedWeapon.IsEquipped());

        AssertDatabaseCounts(players: 1, inventories: 1, archetypes: 1, skills: 3);

        Assert.AreEqual(1, _context.Items.Count());

        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_SharedArchetype_DoesNotModifyCampaignCharactersOrDefinitions()
    {
        // Arrange
        var definition = SeedArchetype();

        var firstCampaign = CreateCampaign(definition.Id, "Original Campaign Hero");

        var originalCampaignHealth = firstCampaign.MaxHealth;
        var originalCampaignGold = firstCampaign.Inventory.Gold;
        var originalCampaignCapacity = firstCampaign.Inventory.Capacity;

        // Act
        var dungeon = CreateDungeonCharacter(definition.Id, "Dungeon Hero");

        // Create another campaign character after dungeon initialization.
        var secondCampaign = CreateCampaign(definition.Id, "New Campaign Hero");

        // Assert
        Assert.AreEqual(1, firstCampaign.Level);
        Assert.AreEqual(10, dungeon.Level);
        Assert.AreEqual(1, secondCampaign.Level);

        Assert.AreEqual(definition.Id, firstCampaign.Archetype.Id);
        Assert.AreEqual(definition.Id, dungeon.Archetype.Id);
        Assert.AreEqual(definition.Id, secondCampaign.Archetype.Id);

        Assert.AreNotSame(firstCampaign.Archetype, dungeon.Archetype);
        Assert.AreNotSame(firstCampaign.Archetype, secondCampaign.Archetype);
        Assert.AreNotSame(dungeon.Archetype, secondCampaign.Archetype);

        Assert.AreEqual(definition.AttackBonus, firstCampaign.Archetype.AttackBonus);
        Assert.AreEqual(definition.AttackBonus, secondCampaign.Archetype.AttackBonus);

        Assert.IsTrue(dungeon.Archetype.AttackBonus > definition.AttackBonus);

        // The original campaign character must remain unchanged in the database.
        var reloadedCampaign = LoadAdventure(firstCampaign.Id);

        Assert.AreEqual(1, reloadedCampaign.Level);
        Assert.AreEqual(originalCampaignHealth, reloadedCampaign.MaxHealth);
        Assert.AreEqual(originalCampaignGold, reloadedCampaign.Inventory.Gold);
        Assert.AreEqual(originalCampaignCapacity, reloadedCampaign.Inventory.Capacity);

        Assert.AreEqual(definition.AttackBonus, reloadedCampaign.Archetype.AttackBonus);
        Assert.AreEqual(definition.DefenseBonus, reloadedCampaign.Archetype.DefenseBonus);
        Assert.AreEqual(definition.MaxResource, reloadedCampaign.Archetype.MaxResource);

        AssertDatabaseCounts(players: 3, inventories: 3, archetypes: 1, skills: 3);
        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    #endregion

    #region Dungeon Completion Integration

    [TestMethod]
    [DataRow(ExplorationStatus.Running)]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    public void SaveDungeonCompletion_NonCompletedSession_LeavesDatabaseUnchanged(
        ExplorationStatus status)
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Unfinished Dungeon Hero");

        var originalLevel = created.Level;
        var originalHealth = created.MaxHealth;
        var originalGold = created.Inventory.Gold;
        var originalCapacity = created.Inventory.Capacity;

        var loaded = LoadDungeonCharacter(created.Id);

        // Introduce runtime-only rewards.
        loaded.Inventory.Gold += 250m;

        var weapon = NewWeapon("Unsaved Dungeon Sword");

        loaded.Inventory.AddItem(weapon);
        loaded.Equip(weapon);

        var session = NewCompletionSession(loaded, status);

        if (status == ExplorationStatus.PlayerDead)
            loaded.CurrentHealth = 0;

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        // Assert runtime state.
        Assert.AreEqual(originalLevel, loaded.Level);
        Assert.AreEqual(originalHealth, loaded.MaxHealth);
        Assert.AreEqual(originalGold + 250m, loaded.Inventory.Gold);
        Assert.AreEqual(1, loaded.Inventory.Items.Count);

        Assert.AreEqual(0, weapon.Id);

        Assert.AreEqual(
            EntityState.Detached,
            _context.Entry(loaded).State);

        AssertNoPendingChanges();

        // A later legitimate save must not flush discarded dungeon rewards.
        _context.SaveChanges();

        using var db = NewContext();

        var persisted = db.Players.AsNoTracking()
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .Single(p => p.Id == created.Id);

        Assert.AreEqual(originalLevel, persisted.Level);
        Assert.AreEqual(originalHealth, persisted.MaxHealth);
        Assert.AreEqual(originalGold, persisted.Inventory.Gold);
        Assert.AreEqual(originalCapacity, persisted.Inventory.Capacity);

        Assert.AreEqual(0, persisted.Inventory.Items.Count);
        Assert.IsFalse(db.Items.Any(i => i.Name == weapon.Name));

        AssertDatabaseCounts(
            players: 1, inventories: 1, archetypes: 1, skills: 3);

        AssertArchetypeDefinitionUnchanged(definition);
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_PersistsLevelAndProgression()
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Successful Dungeon Hero");

        var loaded = LoadDungeonCharacter(created.Id);

        var originalLevel = loaded.Level;
        var originalHealth = loaded.MaxHealth;
        var originalGold = loaded.Inventory.Gold;
        var originalCapacity = loaded.Inventory.Capacity;

        var session = NewCompletionSession(
            loaded, ExplorationStatus.Completed);

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        // Assert runtime progression.
        Assert.AreEqual(originalLevel + 1, loaded.Level);

        Assert.IsTrue(loaded.MaxHealth > originalHealth);
        Assert.IsTrue(loaded.Inventory.Gold > originalGold);
        Assert.IsTrue(loaded.Inventory.Capacity > originalCapacity);

        using (var db = NewContext())
        {
            var persisted = db.Players.AsNoTracking()
                .Include(p => p.Inventory)
                .Single(p => p.Id == created.Id);

            Assert.AreEqual(11, persisted.Level);
            Assert.AreEqual(loaded.MaxHealth, persisted.MaxHealth);
            Assert.AreEqual(loaded.Inventory.Gold, persisted.Inventory.Gold);
            Assert.AreEqual(loaded.Inventory.Capacity, persisted.Inventory.Capacity);

            Assert.AreEqual(created.Id, persisted.Id);
            Assert.AreEqual(created.Inventory.Id, persisted.Inventory.Id);
        }

        // Verify that runtime progression is reconstructed correctly.
        var reloaded = LoadDungeonCharacter(created.Id);

        Assert.AreNotSame(loaded, reloaded);
        Assert.AreEqual(11, reloaded.Level);
        Assert.AreEqual(loaded.MaxHealth, reloaded.MaxHealth);
        Assert.AreEqual(reloaded.MaxHealth, reloaded.CurrentHealth);

        Assert.AreEqual(loaded.Archetype.AttackBonus, reloaded.Archetype.AttackBonus);
        Assert.AreEqual(loaded.Archetype.MagicBonus, reloaded.Archetype.MagicBonus);
        Assert.AreEqual(loaded.Archetype.DefenseBonus, reloaded.Archetype.DefenseBonus);
        Assert.AreEqual(loaded.Archetype.ResistanceBonus, reloaded.Archetype.ResistanceBonus);
        Assert.AreEqual(loaded.Archetype.Speed, reloaded.Archetype.Speed);
        Assert.AreEqual(loaded.Archetype.MaxResource, reloaded.Archetype.MaxResource);
        Assert.AreEqual(loaded.Archetype.RecoveryRate, reloaded.Archetype.RecoveryRate);

        AssertDatabaseCounts(
            players: 1, inventories: 1, archetypes: 1, skills: 3);

        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_PersistsRuntimeGoldAndEquipment()
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Dungeon Treasure Hunter");

        var loaded = LoadDungeonCharacter(created.Id);

        loaded.Inventory.Gold += 250m;

        var weapon = NewWeapon("Dungeon Reward Sword");
        var armor = NewArmor("Dungeon Reward Helmet");

        loaded.Inventory.AddItem(weapon);
        loaded.Inventory.AddItem(armor);

        loaded.Equip(weapon);
        loaded.Equip(armor);

        Assert.AreEqual(0, weapon.Id);
        Assert.AreEqual(0, armor.Id);

        var session = NewCompletionSession(
            loaded, ExplorationStatus.Completed);

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        var expectedGold = loaded.Inventory.Gold;

        var reloaded = LoadDungeonCharacter(created.Id);

        // Assert
        Assert.AreEqual(11, reloaded.Level);
        Assert.AreEqual(expectedGold, reloaded.Inventory.Gold);
        Assert.AreEqual(2, reloaded.Inventory.Items.Count);
        Assert.AreEqual(2, reloaded.Equipment.Count);

        var savedWeapon = reloaded.Inventory.Items.OfType<Weapon>().Single();
        var savedArmor = reloaded.Inventory.Items.OfType<Armor>().Single();

        Assert.IsTrue(weapon.Id > 0);
        Assert.IsTrue(armor.Id > 0);

        Assert.AreEqual(weapon.Id, savedWeapon.Id);
        Assert.AreEqual(armor.Id, savedArmor.Id);

        Assert.AreEqual(weapon.Name, savedWeapon.Name);
        Assert.AreEqual(armor.Name, savedArmor.Name);

        Assert.AreEqual(weapon.AttackPower, savedWeapon.AttackPower);
        Assert.AreEqual(armor.DefensePower, savedArmor.DefensePower);
        Assert.AreEqual(armor.Resistance, savedArmor.Resistance);

        Assert.IsTrue(savedWeapon.IsEquipped());
        Assert.IsTrue(savedArmor.IsEquipped());

        Assert.AreSame(reloaded.Inventory, savedWeapon.Inventory);
        Assert.AreSame(reloaded.Inventory, savedArmor.Inventory);

        Assert.AreSame(savedWeapon, reloaded.Equipment.OfType<Weapon>().Single());
        Assert.AreSame(savedArmor, reloaded.Equipment.OfType<Armor>().Single());

        Assert.AreEqual(2, _context.Items.Count());

        AssertDatabaseCounts(
            players: 1, inventories: 1, archetypes: 1, skills: 3);

        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_PersistsNewAndSoldEquipment()
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Dungeon Equipment Trader");

        var oldWeapon = NewWeapon("Original Sword");

        created.Inventory.AddItem(oldWeapon);

        _playerHelper.SavePlayer(created);

        var oldWeaponId = oldWeapon.Id;

        var loaded = LoadDungeonCharacter(created.Id);

        var weaponToSell = loaded.Inventory.Items
            .OfType<Weapon>().Single();

        loaded.Sell(weaponToSell);

        var replacement = NewWeapon("Replacement Sword");

        loaded.Inventory.AddItem(replacement);
        loaded.Equip(replacement);

        var session = NewCompletionSession(
            loaded, ExplorationStatus.Completed);

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        var reloaded = LoadDungeonCharacter(created.Id);

        // Assert
        Assert.AreEqual(11, reloaded.Level);
        Assert.AreEqual(loaded.Inventory.Gold, reloaded.Inventory.Gold);

        var persistedWeapon = reloaded.Inventory.Items
            .OfType<Weapon>().Single();

        Assert.IsTrue(replacement.Id > 0);
        Assert.AreEqual(replacement.Id, persistedWeapon.Id);
        Assert.AreEqual("Replacement Sword", persistedWeapon.Name);
        Assert.IsTrue(persistedWeapon.IsEquipped());

        Assert.AreSame(persistedWeapon, reloaded.Equipment.Single());

        using var db = NewContext();

        Assert.IsFalse(db.Items.Any(i => i.Id == oldWeaponId));
        Assert.AreEqual(1, db.Items.Count());

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_PersistsRunedEquipmentAndOwnership()
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Dungeon Rune Master");

        var rune = new WeaponRune
        {
            Name = "Dungeon Fire Rune",
            RuneType = "WeaponRune",
            Power = 2,
            Duration = 3,
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common
        };

        _context.Runes.Add(rune);
        _context.SaveChanges();

        var loaded = LoadDungeonCharacter(created.Id);

        var weapon = NewWeapon("Runed Dungeon Sword");

        loaded.Inventory.AddItem(weapon);
        loaded.Equip(weapon);

        var runeDefinition = _context.Runes.AsNoTracking()
            .Single(r => r.Id == rune.Id);

        for (var i = 0; i < 3; i++)
            loaded.AddRune(runeDefinition, 2);

        var runtimeStack = loaded.Inventory.Runes.Single();

        loaded.EquipRune(weapon, runtimeStack);

        var session = NewCompletionSession(
            loaded, ExplorationStatus.Completed);

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        var reloaded = LoadDungeonCharacter(created.Id);

        // Assert
        Assert.AreEqual(11, reloaded.Level);

        var persistedWeapon = reloaded.Inventory.Items
            .OfType<Weapon>().Single();

        var persistedStack = reloaded.Inventory.Runes.Single();

        Assert.IsTrue(weapon.Id > 0);
        Assert.AreEqual(weapon.Id, persistedWeapon.Id);

        Assert.AreEqual(rune.Id, persistedStack.RuneId);
        Assert.AreEqual(2, persistedStack.Tier);
        Assert.AreEqual(3, persistedStack.Quantity);
        Assert.AreEqual(2, persistedStack.GetNumberOfUnequippedCopies());

        Assert.IsNotNull(persistedWeapon.EquippedRune);

        Assert.AreSame(
            persistedStack,
            persistedWeapon.EquippedRune.InventoryRune);

        Assert.AreSame(
            persistedWeapon.EquippedRune,
            persistedStack.EquippedRunes.Single());

        Assert.AreEqual(
            persistedWeapon.Id,
            persistedWeapon.EquippedRune.WeaponId);

        Assert.AreSame(persistedWeapon, reloaded.Equipment.Single());

        using var db = NewContext();

        Assert.AreEqual(1, db.EquippedRunes.Count());
        Assert.AreEqual(1, db.InventoryRunes.Count());
        Assert.AreEqual(1, db.Runes.Count());
        Assert.AreEqual(1, db.Items.Count());

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_PersistsIngredientAndRuneChanges()
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Dungeon Crafter");

        var ingredient = new Ingredient
        {
            Name = "Common Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Common
        };

        var rune = new WeaponRune
        {
            Name = "Crafted Fire Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };

        _context.Ingredients.Add(ingredient);
        _context.Runes.Add(rune);

        _context.SaveChanges();

        var loaded = LoadDungeonCharacter(created.Id);

        var ingredientDefinition = _context.Ingredients.AsNoTracking()
            .Single(i => i.Id == ingredient.Id);

        var runeDefinition = _context.Runes.AsNoTracking()
            .Single(r => r.Id == rune.Id);

        loaded.AddIngredient(ingredientDefinition, 8);

        _playerHelper.SavePlayer(loaded);

        // Reload the persisted ingredient stack.
        loaded = LoadDungeonCharacter(created.Id);

        // Simulate the resulting inventory state after crafting.
        // CraftingService behavior is covered separately.
        loaded.Inventory.Ingredients.Single().Quantity -= 3;

        loaded.AddRune(runeDefinition, 1);

        var session = NewCompletionSession(
            loaded, ExplorationStatus.Completed);

        // Verify that runtime crafting changes have not yet been persisted.
        using (var db = NewContext())
        {
            Assert.AreEqual(8, db.InventoryIngredients.Single().Quantity);
            Assert.AreEqual(0, db.InventoryRunes.Count());
        }

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        var reloaded = LoadDungeonCharacter(created.Id);

        // Assert
        Assert.AreEqual(11, reloaded.Level);

        var savedIngredient = reloaded.Inventory.Ingredients.Single();
        var savedRune = reloaded.Inventory.Runes.Single();

        Assert.AreEqual(ingredient.Id, savedIngredient.IngredientId);
        Assert.AreEqual(5, savedIngredient.Quantity);

        Assert.AreEqual(rune.Id, savedRune.RuneId);
        Assert.AreEqual(1, savedRune.Tier);
        Assert.AreEqual(1, savedRune.Quantity);

        using var verification = NewContext();

        Assert.AreEqual(1, verification.InventoryIngredients.Count());
        Assert.AreEqual(1, verification.InventoryRunes.Count());

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SaveDungeonCompletion_SharedArchetype_DoesNotModifyOtherCharacters()
    {
        // Arrange
        var definition = SeedArchetype();

        var first = CreateDungeonCharacter(
            definition.Id, "Completing Hero");

        var second = CreateDungeonCharacter(
            definition.Id, "Unaffected Hero");

        var originalSecondHealth = second.MaxHealth;
        var originalSecondGold = second.Inventory.Gold;
        var originalSecondCapacity = second.Inventory.Capacity;
        var originalSecondAttack = second.Archetype.AttackBonus;

        var loaded = LoadDungeonCharacter(first.Id);

        var session = NewCompletionSession(
            loaded, ExplorationStatus.Completed);

        // Act
        _playerHelper.SaveDungeonCompletion(session);

        // Assert
        var completedPlayer = LoadDungeonCharacter(first.Id);
        var unaffectedPlayer = LoadDungeonCharacter(second.Id);

        Assert.AreEqual(11, completedPlayer.Level);
        Assert.AreEqual(10, unaffectedPlayer.Level);

        Assert.AreEqual(originalSecondHealth, unaffectedPlayer.MaxHealth);
        Assert.AreEqual(originalSecondGold, unaffectedPlayer.Inventory.Gold);
        Assert.AreEqual(originalSecondCapacity, unaffectedPlayer.Inventory.Capacity);
        Assert.AreEqual(originalSecondAttack, unaffectedPlayer.Archetype.AttackBonus);

        Assert.AreNotSame(
            completedPlayer.Archetype,
            unaffectedPlayer.Archetype);

        AssertDatabaseCounts(
            players: 2, inventories: 2, archetypes: 1, skills: 3);

        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void SaveDungeonCompletion_MultipleDistinctExpeditions_PersistProgressionWithoutDuplication()
    {
        // Arrange
        var definition = SeedArchetype();

        var created = CreateDungeonCharacter(
            definition.Id, "Dungeon Veteran");

        var playerId = created.Id;
        var inventoryId = created.Inventory.Id;

        // First completed dungeon.
        var firstPlayer = LoadDungeonCharacter(playerId);

        var firstReward = NewWeapon("First Dungeon Reward");

        firstPlayer.Inventory.AddItem(firstReward);

        var firstSession = NewCompletionSession(
            firstPlayer, ExplorationStatus.Completed);

        _playerHelper.SaveDungeonCompletion(firstSession);

        Assert.AreEqual(11, firstPlayer.Level);
        Assert.IsTrue(firstReward.Id > 0);

        var firstRewardId = firstReward.Id;

        // Reload the character for a separate expedition.
        var secondPlayer = LoadDungeonCharacter(playerId);

        Assert.AreNotSame(firstPlayer, secondPlayer);
        Assert.AreEqual(11, secondPlayer.Level);

        var secondReward = NewArmor("Second Dungeon Reward");

        secondPlayer.Inventory.AddItem(secondReward);

        var secondSession = NewCompletionSession(
            secondPlayer, ExplorationStatus.Completed);

        // Act
        _playerHelper.SaveDungeonCompletion(secondSession);

        var reloaded = LoadDungeonCharacter(playerId);

        // Assert
        Assert.AreEqual(12, reloaded.Level);
        Assert.AreEqual(11, firstPlayer.Level);

        Assert.AreEqual(playerId, reloaded.Id);
        Assert.AreEqual(inventoryId, reloaded.Inventory.Id);

        Assert.AreEqual(secondPlayer.MaxHealth, reloaded.MaxHealth);
        Assert.AreEqual(secondPlayer.Inventory.Gold, reloaded.Inventory.Gold);
        Assert.AreEqual(secondPlayer.Inventory.Capacity, reloaded.Inventory.Capacity);

        Assert.AreEqual(2, reloaded.Inventory.Items.Count);

        CollectionAssert.AreEquivalent(
            new[] { firstRewardId, secondReward.Id },
            reloaded.Inventory.Items.Select(i => i.Id).ToArray());

        Assert.AreEqual(2, _context.Items.Count());

        AssertDatabaseCounts(
            players: 1, inventories: 1, archetypes: 1, skills: 3);

        AssertArchetypeDefinitionUnchanged(definition);
        AssertNoPendingChanges();
    }

    #endregion
}