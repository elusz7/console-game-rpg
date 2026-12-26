using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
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
        _connection = new SqliteConnection("Data Source=:memory:");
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
        RequiredLevel = 1, Durability = 10, DefensePower = 6, Resistance = 4, ArmorType = ArmorType.Head, Value = 20m, Weight = 1m
    };

    private Player CreateCampaign(int archetypeId, string name)
    {
        _context.ChangeTracker.Clear();
        _inputManager.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns(name);
        _inputManager.Setup(x => x.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> options, Func<Archetype, string> _, string _, Func<Archetype, ConsoleColor>? _) => options.Single(a => a.Id == archetypeId));

        return _playerHelper.InitializePlayer(true) ?? throw new AssertFailedException("Campaign initialization returned null.");
    }

    private Player LoadAdventure(int id)
    {
        _context.ChangeTracker.Clear();
        _inputManager.Setup(x => x.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> options, Func<Player, string> _, string _, Func<Player, ConsoleColor>? _) => options.Single(p => p.Id == id));

        return _playerHelper.InitializePlayer(false) ?? throw new AssertFailedException("Adventure initialization returned null.");
    }

    [TestMethod]
    public void InitializePlayer_Campaign_PersistsPlayerUsingExistingArchetypeDefinition()
    {
        var definition = SeedArchetype();

        var player = CreateCampaign(definition.Id, "Campaign Hero");

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(player.Inventory.Id > 0);
        Assert.AreEqual(definition.Id, player.ArchetypeId);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(25, player.MaxHealth);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreSame(player, player.Inventory.Player);
        CollectionAssert.AreEquivalent(new[] { "Strike", "Final Strike", "Future Strike" }, player.Archetype.Skills.Select(s => s.Name).ToArray());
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
        Assert.AreNotSame(first.Archetype.Skills.Single(s => s.Name == "Strike"), second.Archetype.Skills.Single(s => s.Name == "Strike"));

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

        var rune = new WeaponRune { Name = "Fire Rune", RuneType = "WeaponRune", Power = 2, Duration = 3, Rarity = RarityLevel.Common, Element = ElementType.Fire };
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
        SeedArchetype();
        _inputManager.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Cancelled Hero");
        _inputManager.Setup(x => x.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns((Archetype?)null);

        Assert.IsNull(_playerHelper.InitializePlayer(true));

        Assert.AreEqual(0, _context.Players.Count());
        Assert.AreEqual(0, _context.Inventories.Count());
        Assert.AreEqual(1, _context.Archetypes.Count());
        Assert.AreEqual(3, _context.Skills.Count());
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectionCancelled_LeavesPersistedPlayerUnchanged()
    {
        var definition = SeedArchetype();
        var player = CreateCampaign(definition.Id, "Existing Hero");
        var gold = player.Inventory.Gold;
        var capacity = player.Inventory.Capacity;
        _context.ChangeTracker.Clear();
        _inputManager.Setup(x => x.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns((Player?)null);

        Assert.IsNull(_playerHelper.InitializePlayer(false));

        var persisted = _context.Players.AsNoTracking().Include(p => p.Inventory).Single();
        Assert.AreEqual(player.Id, persisted.Id);
        Assert.AreEqual(player.Level, persisted.Level);
        Assert.AreEqual(player.MaxHealth, persisted.MaxHealth);
        Assert.AreEqual(gold, persisted.Inventory.Gold);
        Assert.AreEqual(capacity, persisted.Inventory.Capacity);
        Assert.AreEqual(1, _context.Players.Count());
        Assert.AreEqual(1, _context.Inventories.Count());
    }
}