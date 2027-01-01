using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class CraftingStatePersistenceTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _playerDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;
        _context = new GameContext(options);
        _context.Database.EnsureCreated();
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private int SeedPlayer(params Item[] items)
    {
        var archetype = CreateArchetype("Crafting Persistence Warrior", ArchetypeType.Martial);
        var player = new Player { Name = "Crafting Persistence Player", Archetype = archetype };
        player.Initialize();
        foreach (var item in items)
        {
            item.Inventory = player.Inventory;
            player.Inventory.Items.Add(item);
        }
        _playerDao.SavePlayerState(player);
        var id = player.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    private int SeedRune(ElementType element, RarityLevel rarity = RarityLevel.Common)
    {
        var rune = new WeaponRune
        {
            Name = $"{rarity} {element} Weapon Rune",
            RuneType = "WeaponRune",
            Element = element,
            Rarity = rarity,
            Power = 2,
            Duration = 3
        };
        _context.Runes.Add(rune);
        _context.SaveChanges();
        var id = rune.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    private int SeedIngredient(string name, ComponentType type = ComponentType.MonsterPart,
        RarityLevel? rarity = null)
    {
        var ingredient = CreateIngredient(name, type);
        ingredient.EssenceRarity = rarity;
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        var id = ingredient.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    private Player Reload(int id)
    {
        return _context.Players
            .AsNoTrackingWithIdentityResolution()
            .Include(p => p.Inventory).ThenInclude(i => i.Items)
            .Include(p => p.Inventory).ThenInclude(i => i.Runes)
                .ThenInclude(ir => ir.Rune)
            .Include(p => p.Inventory).ThenInclude(i => i.Runes)
                .ThenInclude(ir => ir.EquippedRunes)
                    .ThenInclude(er => er.Weapon)
            .Include(p => p.Inventory).ThenInclude(i => i.Ingredients)
                .ThenInclude(ii => ii.Ingredient)
            .Single(p => p.Id == id);
    }

    private Player SaveAndReload(Player player)
    {
        _playerDao.SavePlayerState(player);
        _context.ChangeTracker.Clear();
        return Reload(player.Id);
    }

    private InventoryRune AddRuneStack(Player player, int runeId, int tier, int quantity)
    {
        var stack = new InventoryRune
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            RuneId = runeId,
            Rune = _context.Runes.AsNoTracking().Single(r => r.Id == runeId),
            Tier = tier,
            Quantity = quantity
        };
        player.Inventory.Runes.Add(stack);
        return stack;
    }

    private InventoryIngredient AddIngredientStack(Player player, int ingredientId, int quantity)
    {
        var stack = new InventoryIngredient
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            IngredientId = ingredientId,
            Ingredient = _context.Ingredients.AsNoTracking().Single(i => i.Id == ingredientId),
            Quantity = quantity
        };
        player.Inventory.Ingredients.Add(stack);
        return stack;
    }

    [TestMethod]
    public void SavePlayerState_AfterCrafting_PersistsConsumedIngredientsAndAwardedRune()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(ElementType.Fire);
        var shardId = SeedIngredient("Fire Shard");
        var coreId = SeedIngredient("Monster Core", ComponentType.Core);
        var player = Reload(playerId);
        AddIngredientStack(player, shardId, 5);
        AddIngredientStack(player, coreId, 4);
        player = SaveAndReload(player);

        // Post-crafting result: spend 3 shards and 2 cores; award 1 tier-1 rune.
        player.Inventory.Ingredients.Single(i => i.IngredientId == shardId).Quantity -= 3;
        player.Inventory.Ingredients.Single(i => i.IngredientId == coreId).Quantity -= 2;
        AddRuneStack(player, runeId, tier: 1, quantity: 1);

        var saved = SaveAndReload(player);
        Assert.AreEqual(2, saved.Inventory.Ingredients.Single(i => i.IngredientId == shardId).Quantity);
        Assert.AreEqual(2, saved.Inventory.Ingredients.Single(i => i.IngredientId == coreId).Quantity);
        var crafted = saved.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == 1);
        Assert.AreEqual(1, crafted.Quantity);
        Assert.IsInstanceOfType<WeaponRune>(crafted.Rune);
        Assert.AreEqual(1, _context.InventoryRunes.AsNoTracking().Count());
    }

    [TestMethod]
    public void SavePlayerState_AfterFusion_PersistsConsumedAndProducedRuneStacks()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(ElementType.Fire);
        var player = Reload(playerId);
        AddRuneStack(player, runeId, tier: 1, quantity: 5);
        player = SaveAndReload(player);

        // Fuse 3 tier-1 copies into 1 tier-2 copy of the same definition.
        player.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == 1).Quantity = 2;
        AddRuneStack(player, runeId, tier: 2, quantity: 1);

        var saved = SaveAndReload(player);
        Assert.AreEqual(2, saved.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == 1).Quantity);
        Assert.AreEqual(1, saved.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == 2).Quantity);
        Assert.AreEqual(2, _context.InventoryRunes.AsNoTracking()
            .Count(r => r.InventoryId == saved.Inventory.Id && r.RuneId == runeId));
    }

    [TestMethod]
    public void SavePlayerState_AfterDestruction_PersistsRuneConsumptionAndIngredientRefunds()
    {
        var playerId = SeedPlayer();
        var runeId = SeedRune(ElementType.Fire);
        var clawId = SeedIngredient("Monster Claw");
        var scaleId = SeedIngredient("Monster Scale");
        var player = Reload(playerId);
        AddRuneStack(player, runeId, tier: 2, quantity: 1);
        AddIngredientStack(player, clawId, 4);
        player = SaveAndReload(player);

        // Destroy the last tier-2 rune. Example recipe refunds:
        // 4 claws -> floor(4/2)+1 = 3; 3 scales -> floor(3/2)+1 = 2.
        player.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == 2).Quantity = 0;
        player.Inventory.Ingredients.Single(i => i.IngredientId == clawId).Quantity += 3;
        AddIngredientStack(player, scaleId, quantity: 2);

        var saved = SaveAndReload(player);
        Assert.IsFalse(saved.Inventory.Runes.Any(r => r.RuneId == runeId));
        Assert.AreEqual(7, saved.Inventory.Ingredients.Single(i => i.IngredientId == clawId).Quantity);
        Assert.AreEqual(2, saved.Inventory.Ingredients.Single(i => i.IngredientId == scaleId).Quantity);
        Assert.AreEqual(1, _context.Runes.AsNoTracking().Count(r => r.Id == runeId),
            "Destroying the player's copy must not delete the shared rune definition.");
    }

    [TestMethod]
    public void SavePlayerState_AfterTransmutation_PersistsBothEssenceQuantities()
    {
        var playerId = SeedPlayer();
        var commonId = SeedIngredient("Common Essence", ComponentType.Essence, RarityLevel.Common);
        var uncommonId = SeedIngredient("Uncommon Essence", ComponentType.Essence, RarityLevel.Uncommon);
        var player = Reload(playerId);
        AddIngredientStack(player, commonId, quantity: 7);
        player = SaveAndReload(player);

        // Transmute 5 common essence into 1 uncommon essence.
        player.Inventory.Ingredients.Single(i => i.IngredientId == commonId).Quantity = 2;
        AddIngredientStack(player, uncommonId, quantity: 1);

        var saved = SaveAndReload(player);
        Assert.AreEqual(2, saved.Inventory.Ingredients.Single(i => i.IngredientId == commonId).Quantity);
        var uncommon = saved.Inventory.Ingredients.Single(i => i.IngredientId == uncommonId);
        Assert.AreEqual(1, uncommon.Quantity);
        Assert.AreEqual(RarityLevel.Uncommon, uncommon.Ingredient.EssenceRarity);
        Assert.AreEqual(2, _context.InventoryIngredients.AsNoTracking()
            .Count(i => i.InventoryId == saved.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_AfterMultipleInventoryChanges_PersistsEntireState()
    {
        var sword = new Weapon
        {
            Name = "Checkpoint Sword",
            Description = "A sword for full-state persistence testing.",
            AttackPower = 10,
            DamageType = DamageType.Martial,
            Durability = 10,
            RequiredLevel = 1
        };
        var playerId = SeedPlayer(sword);
        var fireId = SeedRune(ElementType.Fire);
        var iceId = SeedRune(ElementType.Ice);
        var shardId = SeedIngredient("Fire Shard");
        var coreId = SeedIngredient("Monster Core", ComponentType.Core);
        var player = Reload(playerId);
        AddRuneStack(player, fireId, tier: 1, quantity: 2);
        AddIngredientStack(player, shardId, quantity: 5);
        player = SaveAndReload(player);

        // One checkpoint contains progression, gold, item changes, rune changes,
        // ingredient consumption/awards, and a newly socketed rune.
        player.Level = 4;
        player.MaxHealth = 80;
        player.Inventory.Gold = 375;
        player.Inventory.Capacity = 35M;
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        weapon.AttackPower = 18;
        weapon.Durability = 7;
        weapon.Equip();
        var fireStack = player.Inventory.Runes.Single(r => r.RuneId == fireId && r.Tier == 1);
        player.EquipRune(weapon, fireStack);
        AddRuneStack(player, iceId, tier: 1, quantity: 2);
        player.Inventory.Ingredients.Single(i => i.IngredientId == shardId).Quantity = 1;
        AddIngredientStack(player, coreId, quantity: 3);

        var saved = SaveAndReload(player);
        Assert.AreEqual(4, saved.Level);
        Assert.AreEqual(80, saved.MaxHealth);
        Assert.AreEqual(375, saved.Inventory.Gold);
        Assert.AreEqual(35M, saved.Inventory.Capacity);
        var savedWeapon = saved.Inventory.Items.OfType<Weapon>().Single();
        Assert.AreEqual(18, savedWeapon.AttackPower);
        Assert.AreEqual(7, savedWeapon.Durability);
        Assert.IsTrue(savedWeapon.IsEquipped());
        Assert.IsNotNull(savedWeapon.EquippedRune);
        Assert.AreEqual(fireId, savedWeapon.EquippedRune.RuneId);
        var savedFire = saved.Inventory.Runes.Single(r => r.RuneId == fireId && r.Tier == 1);
        Assert.AreEqual(2, savedFire.Quantity);
        Assert.AreEqual(1, savedFire.EquippedRunes.Count);
        Assert.AreEqual(1, savedFire.GetNumberOfUnequippedCopies());
        Assert.AreEqual(2, saved.Inventory.Runes.Single(r => r.RuneId == iceId && r.Tier == 1).Quantity);
        Assert.AreEqual(1, saved.Inventory.Ingredients.Single(i => i.IngredientId == shardId).Quantity);
        Assert.AreEqual(3, saved.Inventory.Ingredients.Single(i => i.IngredientId == coreId).Quantity);
        Assert.AreEqual(1, _context.EquippedRunes.AsNoTracking().Count());
    }
}
