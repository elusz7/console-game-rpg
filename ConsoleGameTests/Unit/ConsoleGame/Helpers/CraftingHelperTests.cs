using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Moq;
using static ConsoleGame.Models.Results.Crafting.CraftingResults;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class CraftingHelperTests
{
    private Mock<IInputManager> _inputMock = null!;
    private Mock<IOutputManager> _outputMock = null!;
    private Mock<IRecipeDao> _recipeDaoMock = null!;
    private Mock<ICraftingService> _craftingServiceMock = null!;
    private CraftMenu _helper = null!;
    private Player _player = null!;

    [TestInitialize]
    public void Setup()
    {
        _inputMock = new Mock<IInputManager>(MockBehavior.Strict);
        _outputMock = new Mock<IOutputManager>();
        _recipeDaoMock = new Mock<IRecipeDao>();
        _craftingServiceMock = new Mock<ICraftingService>(MockBehavior.Strict);

        _recipeDaoMock.Setup(x => x.GetAllRecipes()).Returns(new List<Recipe>());

        var ingredientDaoMock = new Mock<IIngredientDao>();
        var recipeMenu = new RecipeMenu(ingredientDaoMock.Object, _recipeDaoMock.Object, _inputMock.Object, _outputMock.Object);
        _helper = new CraftMenu(_outputMock.Object, _inputMock.Object, _recipeDaoMock.Object, _craftingServiceMock.Object, recipeMenu);

        _player = new Player { Id = 1, Name = "Crafting Tester" };
        _player.Inventory = new Inventory { Id = 2, PlayerId = _player.Id, Player = _player };
    }

    // ---------- Menu navigation ----------

    [TestMethod]
    public void CraftingTable_Exit_DisplaysOptionsAndLeavesWithoutCallingService()
    {
        RunMenu(6);

        var options = new[] { "Craft Runes", "Fuse Runes", "Destroy Rune", "Transmute Essence", "View Recipes", "Exit" };
        for (var i = 0; i < options.Length; i++)
            VerifyMessage($"{i + 1}. {options[i]}", ConsoleColor.Yellow);

        VerifyMessage("Leaving the crafting table.", ConsoleColor.Green);
        _recipeDaoMock.Verify(x => x.GetAllRecipes(), Times.Never);
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_ViewRecipes_OpensRecipeMenuAndReturnsToCraftingTable()
    {
        // Open recipe menu, choose View All, exit recipe menu, exit crafting table.
        RunMenu(5, 1, 6, 6);

        _recipeDaoMock.Verify(x => x.GetAllRecipes(), Times.Once);

        _outputMock.Verify(x => x.WriteLine("1. View All Recipes", ConsoleColor.Yellow), Times.Exactly(2));
        _outputMock.Verify(x => x.WriteLine("1. Craft Runes", ConsoleColor.Yellow), Times.Exactly(2));

        VerifyMessage("No recipes found.", ConsoleColor.Red);
        VerifyReturnedToMenu();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    // ---------- Empty selections ----------

    [DataTestMethod]
    [DataRow(1, "You have no recipes available to craft.")]
    [DataRow(2, "You have no runes available to fuse.")]
    [DataRow(3, "You have no runes available to destroy.")]
    [DataRow(4, "You have no essence available to transmute.")]
    public void CraftingTable_NoAvailableOptions_DisplaysMessageWithoutCallingService(int option, string message)
    {
        RunMenu(option, 6);

        VerifyMessage(message, ConsoleColor.Red);
        VerifyReturnedToMenu();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    // ---------- Cancelled selections ----------

    [TestMethod]
    public void CraftingTable_CraftRune_SelectionCancelled_DoesNotCallService()
    {
        AddCraftableRecipe();
        Select<Recipe>(null, "Select a rune to craft:");

        RunMenu(1, 6);

        VerifyMessage("No rune selected.", ConsoleColor.Red);
        VerifyReturnedToMenu();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_SelectionCancelled_DoesNotCallService()
    {
        AddOwnedRune();
        Select<InventoryRune>(null, "Select a rune to fuse:");

        RunMenu(2, 6);

        VerifyMessage("No rune selected for fusion.", ConsoleColor.Red);
        VerifyReturnedToMenu();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_SelectionCancelled_DoesNotRequestConfirmationOrCallService()
    {
        AddOwnedRune();
        Select<InventoryRune>(null, "Select a rune to destroy:");

        RunMenu(3, 6);

        VerifyMessage("No rune selected for destruction.", ConsoleColor.Red);
        _inputMock.Verify(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()), Times.Never);
        VerifyReturnedToMenu();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_ConfirmationDeclined_DoesNotCallService()
    {
        var rune = AddOwnedRune();
        Select(rune, "Select a rune to destroy:");
        ConfirmDestruction("n");

        RunMenu(3, 6);

        VerifyMessage("Rune destruction cancelled.", ConsoleColor.Red);
        _inputMock.Verify(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>()), Times.Once);
        VerifyReturnedToMenu();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_SelectionCancelled_DoesNotCallService()
    {
        AddOwnedEssence();
        Select<InventoryIngredient>(null, "Select an essence to transmute:");

        RunMenu(4, 6);

        VerifyMessage("No essence selected for transmutation.", ConsoleColor.Red);
        VerifyReturnedToMenu();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    // ---------- Delegation and result display ----------

    [TestMethod]
    public void CraftingTable_CraftRune_ValidSelection_DelegatesAndDisplaysResult()
    {
        var recipe = AddCraftableRecipe();
        Select(recipe, "Select a rune to craft:");
        var ingredient = recipe.Ingredients.Single().Ingredient;
        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Returns(new CraftRuneResult(recipe.Rune, [new IngredientChange(ingredient, 2)]));

        RunMenu(1, 6);

        _craftingServiceMock.Verify(x => x.CraftRune(_player, recipe.Id), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage($"Successfully crafted {recipe.Rune.Name} (Tier 1)!", ConsoleColor.Green);
        VerifyMessage("Ingredients consumed:", ConsoleColor.Yellow);
        VerifyMessage($"{ingredient.Name} x2", ConsoleColor.White);
        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_ValidSelection_DelegatesAndDisplaysResult()
    {
        var rune = AddOwnedRune(tier: 2);
        Select(rune, "Select a rune to fuse:");
        _craftingServiceMock.Setup(x => x.FuseRune(_player, rune.RuneId, rune.Tier))
            .Returns(new FuseRuneResult(rune.Rune, 3, rune.Rune, 2));

        RunMenu(2, 6);

        _craftingServiceMock.Verify(x => x.FuseRune(_player, rune.RuneId, 2), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage($"Consumed: {rune.Rune.Name} (Tier 2) x3", ConsoleColor.Yellow);
        VerifyMessage($"Created: {rune.Rune.Name} (Tier 3)", ConsoleColor.Gray);
        VerifyReturnedToMenu();
    }

    [DataTestMethod]
    [DataRow("y")]
    [DataRow("Y")]
    public void CraftingTable_DestroyRune_Confirmed_DelegatesAndDisplaysResult(string confirmation)
    {
        var rune = AddOwnedRune(tier: 2);
        var ingredient = CreateEssence(30, "Common Essence", RarityLevel.Common);
        Select(rune, "Select a rune to destroy:");
        ConfirmDestruction(confirmation);
        _craftingServiceMock.Setup(x => x.DestroyRune(_player, rune.RuneId, rune.Tier))
            .Returns(new DestroyRuneResult(rune.Rune, rune.Tier, [new IngredientChange(ingredient, 2)]));

        RunMenu(3, 6);

        _craftingServiceMock.Verify(x => x.DestroyRune(_player, rune.RuneId, 2), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage($"Successfully destroyed {rune.Rune.Name} (Tier 2)!", ConsoleColor.Green);
        VerifyMessage("Ingredients recovered:", ConsoleColor.Yellow);
        VerifyMessage($"{ingredient.Name} x2", ConsoleColor.White);
        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_ValidSelection_DelegatesAndDisplaysResult()
    {
        var essence = AddOwnedEssence();
        var producedEssence = CreateEssence(31, "Uncommon Essence", RarityLevel.Uncommon);
        Select(essence, "Select an essence to transmute:");
        _craftingServiceMock.Setup(x => x.TransmuteEssence(_player, essence.IngredientId))
            .Returns(new TransmuteEssenceResult(essence.Ingredient, producedEssence));

        RunMenu(4, 6);

        _craftingServiceMock.Verify(x => x.TransmuteEssence(_player, essence.IngredientId), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage($"Successfully transmuted {essence.Ingredient.Name}!", ConsoleColor.Green);
        VerifyMessage($"Consumed: {essence.Ingredient.Name} x5", ConsoleColor.Yellow);
        VerifyMessage($"Produced: {producedEssence.Name} x1", ConsoleColor.Green);
        VerifyReturnedToMenu();
    }

    // ---------- Expected service exceptions ----------

    [TestMethod]
    public void CraftingTable_CraftRune_RecipeException_DisplaysErrorAndReturnsToMenu()
    {
        var recipe = AddCraftableRecipe();
        Select(recipe, "Select a rune to craft:");
        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Throws(new RecipeNotFoundException("Recipe unavailable."));

        RunMenu(1, 6);

        _craftingServiceMock.Verify(x => x.CraftRune(_player, recipe.Id), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage("Error crafting rune: Recipe unavailable.", ConsoleColor.Red);
        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_RuneException_DisplaysErrorAndReturnsToMenu()
    {
        var rune = AddOwnedRune();
        Select(rune, "Select a rune to fuse:");
        _craftingServiceMock.Setup(x => x.FuseRune(_player, rune.RuneId, rune.Tier))
            .Throws(new RuneNotFoundException("Rune unavailable."));

        RunMenu(2, 6);

        _craftingServiceMock.Verify(x => x.FuseRune(_player, rune.RuneId, rune.Tier), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage("Error fusing rune: Rune unavailable.", ConsoleColor.Red);
        VerifyReturnedToMenu();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CraftingTable_DestroyRune_ExpectedException_DisplaysErrorAndReturnsToMenu(bool recipeFailure)
    {
        var rune = AddOwnedRune();
        Select(rune, "Select a rune to destroy:");
        ConfirmDestruction("y");
        Exception exception = recipeFailure
            ? new RecipeNotFoundException("Destruction unavailable.")
            : new RuneNotFoundException("Destruction unavailable.");
        _craftingServiceMock.Setup(x => x.DestroyRune(_player, rune.RuneId, rune.Tier)).Throws(exception);

        RunMenu(3, 6);

        _craftingServiceMock.Verify(x => x.DestroyRune(_player, rune.RuneId, rune.Tier), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage("Error destroying rune: Destruction unavailable.", ConsoleColor.Red);
        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_IngredientException_DisplaysErrorAndReturnsToMenu()
    {
        var essence = AddOwnedEssence();
        Select(essence, "Select an essence to transmute:");
        _craftingServiceMock.Setup(x => x.TransmuteEssence(_player, essence.IngredientId))
            .Throws(new IngredientNotFoundException("Essence unavailable."));

        RunMenu(4, 6);

        _craftingServiceMock.Verify(x => x.TransmuteEssence(_player, essence.IngredientId), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage("Error transmuting essence: Essence unavailable.", ConsoleColor.Red);
        VerifyReturnedToMenu();
    }

    // ---------- Menu regression tests ----------
    // These two tests require the corresponding menu fixes:
    // interpolate the destruction tier and handle IngredientException in CraftRune.

    [TestMethod]
    public void CraftingTable_DestroyRune_ConfirmationPrompt_DisplaysActualTier()
    {
        var rune = AddOwnedRune(tier: 2);
        Select(rune, "Select a rune to destroy:");
        ConfirmDestruction("n");

        RunMenu(3, 6);

        _inputMock.Verify(x => x.ReadString(
            It.Is<string>(prompt => prompt.Contains($"{rune.Rune.Name} (Tier 2)") && !prompt.Contains("{rune.Tier}")),
            It.Is<string[]?>(values => values != null && values.SequenceEqual(new[] { "y", "n" }))), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_IngredientException_DisplaysErrorAndReturnsToMenu()
    {
        var recipe = AddCraftableRecipe();
        Select(recipe, "Select a rune to craft:");
        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Throws(new IngredientNotFoundException("Ingredient unavailable."));

        RunMenu(1, 6);

        _craftingServiceMock.Verify(x => x.CraftRune(_player, recipe.Id), Times.Once);
        _craftingServiceMock.VerifyNoOtherCalls();
        VerifyMessage("Error crafting rune: Ingredient unavailable.", ConsoleColor.Red);
        VerifyReturnedToMenu();
    }

    // ---------- Test helpers ----------

    private void RunMenu(params int[] choices)
    {
        var remaining = new Queue<int>(choices);
        _inputMock.Setup(x => x.ReadInt("\tSelect an option: ", 6, false))
            .Returns(() => remaining.Count > 0 ? remaining.Dequeue() : throw new InvalidOperationException("Unexpected extra menu prompt."));

        _helper.CraftingTable(_player);

        Assert.AreEqual(0, remaining.Count, "The menu exited before consuming the expected choices.");
    }

    private void Select<T>(T? selected, string prompt) where T : class
    {
        _inputMock.Setup(x => x.Selector(
                It.Is<List<T>>(items => items.Count > 0 && (selected == null || items.Contains(selected))),
                It.IsAny<Func<T, string>>(), prompt, It.IsAny<Func<T, ConsoleColor>?>()))
            .Returns(selected);
    }

    private void ConfirmDestruction(string response)
    {
        _inputMock.Setup(x => x.ReadString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns(response);
    }

    private void VerifyMessage(string message, ConsoleColor color)
    {
        _outputMock.Verify(x => x.WriteLine(It.Is<string>(actual => actual.Trim() == message), color), Times.Once);
    }

    private void VerifyReturnedToMenu()
    {
        VerifyMessage("Leaving the crafting table.", ConsoleColor.Green);
    }

    private Recipe AddCraftableRecipe()
    {
        var ownedIngredient = AddOwnedEssence();
        var rune = CreateRune();
        var recipe = new Recipe { Id = 10, Name = rune.Name + " Recipe", RuneId = rune.Id, Rune = rune };
        recipe.Ingredients.Add(new RecipeIngredient
        {
            RecipeId = recipe.Id, Recipe = recipe, IngredientId = ownedIngredient.IngredientId,
            Ingredient = ownedIngredient.Ingredient, Quantity = 2
        });
        _recipeDaoMock.Setup(x => x.GetAllRecipes()).Returns(new List<Recipe> { recipe });
        return recipe;
    }

    private InventoryRune AddOwnedRune(int tier = 1)
    {
        var rune = CreateRune();
        var ownedRune = new InventoryRune
        {
            InventoryId = _player.Inventory.Id, Inventory = _player.Inventory,
            RuneId = rune.Id, Rune = rune, Tier = tier, Quantity = 3
        };
        _player.Inventory.Runes.Add(ownedRune);
        return ownedRune;
    }

    private InventoryIngredient AddOwnedEssence()
    {
        var essence = CreateEssence(30, "Common Essence", RarityLevel.Common);
        var ownedEssence = new InventoryIngredient
        {
            InventoryId = _player.Inventory.Id, Inventory = _player.Inventory,
            IngredientId = essence.Id, Ingredient = essence, Quantity = 5
        };
        _player.Inventory.Ingredients.Add(ownedEssence);
        return ownedEssence;
    }

    private static WeaponRune CreateRune() => new()
    {
        Id = 20, Name = "Fire Rune", RuneType = "WeaponRune", Element = ElementType.Fire,
        Rarity = RarityLevel.Common, Power = 2, Duration = 3
    };

    private static Ingredient CreateEssence(int id, string name, RarityLevel rarity) => new()
    {
        Id = id, Name = name, ComponentType = ComponentType.Essence, EssenceRarity = rarity
    };
}