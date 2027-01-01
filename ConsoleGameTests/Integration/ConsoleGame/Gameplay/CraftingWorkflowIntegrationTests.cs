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
public class CraftingWorkflowIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _seedContext = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _seedContext = NewContext();
        _seedContext.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _seedContext.Dispose();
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
            Name = "Crafting Workflow Player",
            Archetype = CreateArchetype("Crafting Workflow Warrior", ArchetypeType.Martial)
        };
        player.Initialize();
        new PlayerDao(_seedContext).SavePlayerState(player);
        _seedContext.ChangeTracker.Clear();
        return player.Id;
    }

    private (int RuneId, int IngredientId, int RecipeId) SeedRuneRecipe()
    {
        var rune = new WeaponRune
        {
            Name = "Workflow Fire Weapon Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };
        var ingredient = CreateIngredient("Workflow Crafting Shard", ComponentType.MonsterPart);
        _seedContext.Runes.Add(rune);
        _seedContext.Ingredients.Add(ingredient);
        _seedContext.SaveChanges();

        var recipe = new Recipe
        {
            Name = "Workflow Fire Recipe",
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
        _seedContext.Recipes.Add(recipe);
        _seedContext.SaveChanges();
        _seedContext.ChangeTracker.Clear();
        return (rune.Id, ingredient.Id, recipe.Id);
    }

    private (int CommonId, int UncommonId, int RareId) SeedEssences()
    {
        var common = new Ingredient
        {
            Name = "Workflow Common Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Common
        };
        var uncommon = new Ingredient
        {
            Name = "Workflow Uncommon Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Uncommon
        };
        var rare = new Ingredient
        {
            Name = "Workflow Rare Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Rare
        };

        _seedContext.Ingredients.AddRange(common, uncommon, rare);
        _seedContext.SaveChanges();
        _seedContext.ChangeTracker.Clear();
        return (common.Id, uncommon.Id, rare.Id);
    }

    private static CraftingService Crafting(GameContext context) => new(
        new RuneDao(context),
        new IngredientDao(context),
        new RecipeDao(context), NullLogger<CraftingService>.Instance);

    private static GameSession CampaignSession(Player player) => new(
        player,
        new Floor(Mock.Of<IRandomProvider>(), new Merchant(Mock.Of<IItemFactory>())) { Level = 1 },
        true);

    private static void Checkpoint(GameContext context, Player player)
    {
        var dao = new PlayerDao(context);
        var campaign = new CampaignService(new PlayerHelper(
            Mock.Of<IInputManager>(),
            Mock.Of<IOutputManager>(),
            dao,
            Mock.Of<IArchetypeDao>(), NullLogger<PlayerHelper>.Instance), NullLogger<CampaignService>.Instance);
        campaign.Checkpoint(CampaignSession(player));
    }

    private static int RuneQuantity(Player player, int runeId, int tier) =>
        player.Inventory.Runes
            .SingleOrDefault(r => r.RuneId == runeId && r.Tier == tier)?.Quantity ?? 0;

    private static int IngredientQuantity(Player player, int ingredientId) =>
        player.Inventory.Ingredients
            .SingleOrDefault(i => i.IngredientId == ingredientId)?.Quantity ?? 0;

    [TestMethod]
    public void CraftFuseDestroy_CheckpointReloadContinue_PreservesExactQuantities()
    {
        int playerId = SeedPlayer();
        var (runeId, ingredientId, recipeId) = SeedRuneRecipe();

        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var rune = gameplay.Runes.AsNoTracking().Single(r => r.Id == runeId);
            var ingredient = gameplay.Ingredients.AsNoTracking().Single(i => i.Id == ingredientId);
            player.AddIngredient(ingredient, 12);
            for (int i = 0; i < 7; i++) player.AddRune(rune, 1);
            Checkpoint(gameplay, player); // Baseline: 12 ingredients and 7 tier-1 runes.

            var crafting = Crafting(gameplay);
            crafting.CraftRune(player, recipeId);
            crafting.CraftRune(player, recipeId);
            Assert.AreEqual(6, IngredientQuantity(player, ingredientId));
            Assert.AreEqual(9, RuneQuantity(player, runeId, 1));

            crafting.FuseRune(player, runeId, 1);
            crafting.FuseRune(player, runeId, 1);
            Assert.AreEqual(3, RuneQuantity(player, runeId, 1));
            Assert.AreEqual(2, RuneQuantity(player, runeId, 2));

            // Destroy a tier-2 rune. For a recipe requiring 3 shards:
            // refund = Max(1, 3/2) + (2-1) = 2 shards.
            crafting.DestroyRune(player, runeId, 2);
            Assert.AreEqual(8, IngredientQuantity(player, ingredientId));
            Assert.AreEqual(3, RuneQuantity(player, runeId, 1));
            Assert.AreEqual(1, RuneQuantity(player, runeId, 2));

            // Mutations must not leak to SQL before the explicit checkpoint.
            using (var before = NewContext())
            {
                Assert.AreEqual(12, before.InventoryIngredients.AsNoTracking()
                    .Single(i => i.InventoryId == player.Inventory.Id &&
                                 i.IngredientId == ingredientId).Quantity);
                Assert.AreEqual(7, before.InventoryRunes.AsNoTracking()
                    .Single(r => r.InventoryId == player.Inventory.Id &&
                                 r.RuneId == runeId && r.Tier == 1).Quantity);
                Assert.IsFalse(before.InventoryRunes.AsNoTracking()
                    .Any(r => r.InventoryId == player.Inventory.Id &&
                              r.RuneId == runeId && r.Tier == 2));
            }

            Checkpoint(gameplay, player);
        }

        // Independently loaded player must remain usable for further crafting.
        using (var restarted = NewContext())
        {
            var player = new PlayerDao(restarted).GetPlayerByIdNoTracking(playerId)!;
            Assert.AreEqual(8, IngredientQuantity(player, ingredientId));
            Assert.AreEqual(3, RuneQuantity(player, runeId, 1));
            Assert.AreEqual(1, RuneQuantity(player, runeId, 2));

            Crafting(restarted).CraftRune(player, recipeId);
            Assert.AreEqual(5, IngredientQuantity(player, ingredientId));
            Assert.AreEqual(4, RuneQuantity(player, runeId, 1));
            Checkpoint(restarted, player);
        }

        using var verify = NewContext();
        var saved = new PlayerDao(verify).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(5, IngredientQuantity(saved, ingredientId));
        Assert.AreEqual(4, RuneQuantity(saved, runeId, 1));
        Assert.AreEqual(1, RuneQuantity(saved, runeId, 2));
    }

    [TestMethod]
    public void TransmuteEssence_CheckpointReloadContinue_AdvancesRarityWithoutDuplication()
    {
        int playerId = SeedPlayer();
        var (commonId, uncommonId, rareId) = SeedEssences();

        using (var gameplay = NewContext())
        {
            var player = new PlayerDao(gameplay).GetPlayerByIdNoTracking(playerId)!;
            var common = gameplay.Ingredients.AsNoTracking().Single(i => i.Id == commonId);
            var uncommon = gameplay.Ingredients.AsNoTracking().Single(i => i.Id == uncommonId);
            player.AddIngredient(common, 11);
            player.AddIngredient(uncommon, 4);
            Checkpoint(gameplay, player);

            var crafting = Crafting(gameplay);
            crafting.TransmuteEssence(player, commonId);
            crafting.TransmuteEssence(player, commonId);
            Assert.AreEqual(1, IngredientQuantity(player, commonId));
            Assert.AreEqual(6, IngredientQuantity(player, uncommonId));
            Assert.AreEqual(0, IngredientQuantity(player, rareId));

            using (var before = NewContext())
            {
                Assert.AreEqual(11, before.InventoryIngredients.AsNoTracking()
                    .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == commonId).Quantity);
                Assert.AreEqual(4, before.InventoryIngredients.AsNoTracking()
                    .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == uncommonId).Quantity);
            }
            Checkpoint(gameplay, player);
        }

        using (var restarted = NewContext())
        {
            var player = new PlayerDao(restarted).GetPlayerByIdNoTracking(playerId)!;
            Assert.AreEqual(1, IngredientQuantity(player, commonId));
            Assert.AreEqual(6, IngredientQuantity(player, uncommonId));
            Assert.AreEqual(0, IngredientQuantity(player, rareId));

            Crafting(restarted).TransmuteEssence(player, uncommonId);
            Assert.AreEqual(1, IngredientQuantity(player, uncommonId));
            Assert.AreEqual(1, IngredientQuantity(player, rareId));
            Checkpoint(restarted, player);
        }

        using var verify = NewContext();
        var saved = new PlayerDao(verify).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(1, IngredientQuantity(saved, commonId));
        Assert.AreEqual(1, IngredientQuantity(saved, uncommonId));
        Assert.AreEqual(1, IngredientQuantity(saved, rareId));
    }

    [TestMethod]
    public void CraftRune_ResultOverflow_DoesNotConsumeOrPersistIngredients()
    {
        int playerId = SeedPlayer();
        var (runeId, ingredientId, recipeId) = SeedRuneRecipe();

        using (var gameplay = NewContext())
        {
            var player = new PlayerDao(gameplay).GetPlayerByIdNoTracking(playerId)!;
            var rune = gameplay.Runes.AsNoTracking().Single(r => r.Id == runeId);
            var ingredient = gameplay.Ingredients.AsNoTracking().Single(i => i.Id == ingredientId);
            player.AddIngredient(ingredient, 10);
            player.AddRune(rune, 1);
            player.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == 1).Quantity = int.MaxValue;
            Checkpoint(gameplay, player);

            Assert.ThrowsException<OverflowException>(
                () => Crafting(gameplay).CraftRune(player, recipeId));

            Assert.AreEqual(10, IngredientQuantity(player, ingredientId));
            Assert.AreEqual(int.MaxValue, RuneQuantity(player, runeId, 1));
            Checkpoint(gameplay, player);
        }

        using var verify = NewContext();
        var saved = new PlayerDao(verify).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(10, IngredientQuantity(saved, ingredientId));
        Assert.AreEqual(int.MaxValue, RuneQuantity(saved, runeId, 1));
    }
}
