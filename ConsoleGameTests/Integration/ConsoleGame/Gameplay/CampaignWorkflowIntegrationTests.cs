using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Gameplay;

[TestClass]
public class CampaignWorkflowIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _setupContext = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _setupContext = NewContext();
        _setupContext.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _setupContext.Dispose();
        _connection.Dispose();
    }

    private GameContext NewContext() => new(
        new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options);

    private int SeedPlayer()
    {
        var player = new Player
        {
            Name = "Campaign Workflow Player",
            Archetype = CreateArchetype("Campaign Workflow Warrior", ArchetypeType.Martial)
        };
        player.Initialize();
        new PlayerDao(_setupContext).SavePlayerState(player);
        _setupContext.ChangeTracker.Clear();
        return player.Id;
    }

    private (int RuneId, int IngredientId, int RecipeId) SeedCraftingDefinitions()
    {
        var rune = new WeaponRune
        {
            Name = "Campaign Workflow Fire Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };
        var ingredient = CreateIngredient("Campaign Workflow Shard", ComponentType.MonsterPart);
        _setupContext.Runes.Add(rune);
        _setupContext.Ingredients.Add(ingredient);
        _setupContext.SaveChanges();

        var recipe = new Recipe
        {
            Name = "Campaign Workflow Rune Recipe",
            RuneId = rune.Id,
            Ingredients =
            [
                new RecipeIngredient
                {
                    IngredientId = ingredient.Id,
                    Quantity = 3
                }
            ]
        };
        _setupContext.Recipes.Add(recipe);
        _setupContext.SaveChanges();
        _setupContext.ChangeTracker.Clear();
        return (rune.Id, ingredient.Id, recipe.Id);
    }

    private static GameSession CampaignSession(Player player) => new(
        player,
        new Floor(Mock.Of<IRandomProvider>(),
            new Merchant(Mock.Of<IItemFactory>()))
        {
            Level = 1
        },
        true);

    private static CampaignService Campaign(PlayerDao dao) => new(
        new PlayerHelper(
            Mock.Of<IInputManager>(),
            Mock.Of<IOutputManager>(),
            dao,
            Mock.Of<IArchetypeDao>(), NullLogger<PlayerHelper>.Instance), NullLogger<CampaignService>.Instance);

    [TestMethod]
    public void Campaign_CraftCheckpointReloadContinue_PreservesAuthoritativeInventory()
    {
        var playerId = SeedPlayer();
        var (runeId, ingredientId, recipeId) = SeedCraftingDefinitions();

        // Each gameplay/save phase uses a separately constructed context.
        using (var gameplayContext = NewContext())
        {
            var dao = new PlayerDao(gameplayContext);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var ingredient = gameplayContext.Ingredients.AsNoTracking()
                .Single(i => i.Id == ingredientId);
            player.AddIngredient(ingredient, 5);
            player.Inventory.Gold = 173;
            var session = CampaignSession(player);
            Campaign(dao).Checkpoint(session);

            var crafting = new CraftingService(
                new RuneDao(gameplayContext),
                new IngredientDao(gameplayContext),
                new RecipeDao(gameplayContext), NullLogger<CraftingService>.Instance);
            crafting.CraftRune(session.Player, recipeId);

            Assert.AreEqual(2, session.Player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);
            Assert.AreEqual(1, session.Player.Inventory.Runes
                .Single(r => r.RuneId == runeId && r.Tier == 1).Quantity);
            Assert.AreSame(player, session.Player);

            // Before checkpoint the SQL database still reflects the previous save.
            using (var independent = NewContext())
            {
                Assert.AreEqual(5, independent.InventoryIngredients.AsNoTracking()
                    .Single(i => i.InventoryId == player.Inventory.Id &&
                                 i.IngredientId == ingredientId).Quantity);
                Assert.IsFalse(independent.InventoryRunes.AsNoTracking()
                    .Any(r => r.InventoryId == player.Inventory.Id && r.RuneId == runeId));
            }

            Campaign(dao).Checkpoint(session);
        }

        // Restart: load into a wholly independent context, then keep playing.
        using (var restartedContext = NewContext())
        {
            var dao = new PlayerDao(restartedContext);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            Assert.AreEqual(173, player.AvailableGold());
            Assert.AreEqual(2, player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);
            Assert.AreEqual(1, player.Inventory.Runes
                .Single(r => r.RuneId == runeId && r.Tier == 1).Quantity);

            var rune = restartedContext.Runes.AsNoTracking().Single(r => r.Id == runeId);
            player.AddRune(rune, 1); // Gameplay must work with the reloaded graph.
            var session = CampaignSession(player);
            Campaign(dao).Checkpoint(session);
        }

        using var verified = NewContext();
        var finalPlayer = new PlayerDao(verified).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(173, finalPlayer.AvailableGold());
        Assert.AreEqual(2, finalPlayer.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId).Quantity);
        Assert.AreEqual(2, finalPlayer.Inventory.Runes
            .Single(r => r.RuneId == runeId && r.Tier == 1).Quantity);
    }

    [TestMethod]
    public void Campaign_EquipRuneQuitReload_PreservesEquippedRuneOwnership()
    {
        var playerId = SeedPlayer();
        var (runeId, _, _) = SeedCraftingDefinitions();

        using (var gameplayContext = NewContext())
        {
            var dao = new PlayerDao(gameplayContext);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var rune = (WeaponRune)gameplayContext.Runes.AsNoTracking()
                .Single(r => r.Id == runeId);
            var weapon = new Weapon
            {
                Name = "Campaign Workflow Sword",
                Description = "Sword for an integration test",
                AttackPower = 10,
                DamageType = DamageType.Martial,
                Durability = 10,
                RequiredLevel = 1,
                Inventory = player.Inventory
            };
            player.Inventory.Items.Add(weapon);
            player.AddRune(rune, 1);

            var stack = player.Inventory.Runes.Single(r => r.RuneId == runeId);

            // Equip the weapon itself.
            weapon.Equip();
            player.RebuildEquipment();

            // Attach the rune to the equipped weapon.
            player.EquipRune(weapon, stack);

            // Verify the runtime state before saving.
            Assert.IsTrue(weapon.IsEquipped());
            Assert.IsNotNull(weapon.EquippedRune);
            Assert.AreEqual(1, stack.EquippedRunes.Count);

            var session = CampaignSession(player);
            session.End(ExplorationStatus.Quit);
            Campaign(dao).SaveIfCampaign(session);
        }

        using var verifyContext = NewContext();
        var reloaded = new PlayerDao(verifyContext).GetPlayerByIdNoTracking(playerId)!;
        var reloadedWeapon = reloaded.Inventory.Items.OfType<Weapon>()
            .Single(i => i.Name == "Campaign Workflow Sword");
        var reloadedStack = reloaded.Inventory.Runes.Single(r => r.RuneId == runeId);
        Assert.IsTrue(reloadedWeapon.IsEquipped());
        Assert.IsNotNull(reloadedWeapon.EquippedRune);
        Assert.AreEqual(runeId, reloadedWeapon.EquippedRune.RuneId);
        Assert.AreEqual(1, reloadedStack.Quantity);
        Assert.AreEqual(1, reloadedStack.EquippedRunes.Count);
        Assert.AreSame(reloadedStack, reloadedWeapon.EquippedRune.InventoryRune);
        Assert.AreEqual(0, reloadedStack.GetNumberOfUnequippedCopies());
    }
}
