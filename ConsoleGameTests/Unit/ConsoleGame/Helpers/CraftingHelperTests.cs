using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.DisplayHelpers;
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

    private CraftingHelper _helper = null!;
    private RecipeMenu _recipeMenu = null!;
    private Player _player = null!;

    private readonly Queue<int> _menuChoices = new();

    private const string CraftingMenuHeading = "\n=== Crafting Table ===";
    private const string RecipeMenuHeading = "\n=== Rune Recipes ===";
    private const string FindRecipesHeading = "\n=== Find Recipes ===";

    private const string CraftPrompt = "Select a rune to craft";
    private const string FusePrompt = "Select a rune to fuse";
    private const string DestroyPrompt = "Select a rune to destroy";
    private const string TransmutePrompt = "Select an essence to transmute";

    private const string CraftCancelled = "Rune crafting cancelled.";
    private const string FuseCancelled = "Rune fusion cancelled.";
    private const string DestroyCancelled = "Rune destruction cancelled.";
    private const string TransmuteCancelled = "Essence transmutation cancelled.";

    private const string StaleResource =
        "The selected resource is no longer available for this operation.";

    private const string FusionWarning =
        "Fusion consumes three rune copies to create one upgraded rune.";

    private const string DestructionWarning =
        "The rune will be permanently destroyed in exchange for recovered ingredients. This action cannot be undone.";

    private const string TransmutationWarning =
        "Transmutation consumes five essences to create one essence of the next rarity.";

    private sealed record PreparedOperation(
        string Confirmation,
        string CancellationMessage,
        Action Invalidate);

    [TestInitialize]
    public void Setup()
    {
        _inputMock = new Mock<IInputManager>(MockBehavior.Strict);
        _outputMock = new Mock<IOutputManager>();
        _recipeDaoMock = new Mock<IRecipeDao>();
        _craftingServiceMock = new Mock<ICraftingService>(MockBehavior.Strict);

        _menuChoices.Clear();

        _recipeDaoMock.Setup(x => x.GetAllRecipes()).Returns([]);

        _recipeMenu = new RecipeMenu(
            _recipeDaoMock.Object, _inputMock.Object, _outputMock.Object);

        _helper = new CraftingHelper(
            _outputMock.Object, _inputMock.Object, _recipeDaoMock.Object,
            _craftingServiceMock.Object, _recipeMenu);

        _player = new Player
        {
            Id = 1,
            Name = "Crafting Tester"
        };

        _player.Inventory = new Inventory
        {
            Id = 2,
            PlayerId = _player.Id,
            Player = _player,
            Gold = 100m,
            Capacity = 100m
        };

        // Crafting Table has five positive options.
        _inputMock.Setup(x => x.ReadMenuChoice(5, true))
            .Returns(() => ReadScriptedMenuChoice(5));

        // Recipe Main Menu and Find Recipes each have three.
        _inputMock.Setup(x => x.ReadMenuChoice(3, true))
            .Returns(() => ReadScriptedMenuChoice(3));
    }

    #region Fixture Helpers

    private int ReadScriptedMenuChoice(int maximum)
    {
        Assert.IsTrue(_menuChoices.Count > 0,
            "Unexpected additional menu prompt.");

        var choice = _menuChoices.Dequeue();

        Assert.IsTrue(choice >= 0 && choice <= maximum,
            $"Invalid scripted menu choice {choice}. Maximum: {maximum}.");

        return choice;
    }

    private void RunMenu(params int[] choices)
    {
        foreach (var choice in choices)
            _menuChoices.Enqueue(choice);

        _helper.CraftingTable(_player);

        Assert.AreEqual(0, _menuChoices.Count,
            "The menu exited before consuming all expected choices.");
    }

    private void Select<T>(
        T? selected,
        string prompt,
        Action? beforeReturn = null) where T : class
    {
        _inputMock.Setup(x => x.Selector(
                It.Is<List<T>>(items =>
                    items.Count > 0 &&
                    (selected == null || items.Any(item =>
                        ReferenceEquals(item, selected)))),
                It.IsAny<Func<T, string>>(),
                prompt,
                It.IsAny<Func<T, ConsoleColor>?>()))
            .Returns(() =>
            {
                beforeReturn?.Invoke();

                return selected;
            });
    }

    private void Confirm(string action, bool confirmed = true)
    {
        _inputMock.Setup(x => x.ConfirmAction(action))
            .Returns(confirmed);
    }

    private void AssertConfirmation(string action)
    {
        _inputMock.Verify(x => x.ConfirmAction(action), Times.Once());

        _inputMock.Verify(x => x.ConfirmAction(It.IsAny<string>()),
            Times.Once());
    }

    private void AssertNoConfirmation()
    {
        _inputMock.Verify(x => x.ConfirmAction(It.IsAny<string>()),
            Times.Never());
    }

    private void VerifyMessage(string message, ConsoleColor color)
    {
        _outputMock.Verify(x => x.WriteLine(
            It.Is<string>(actual => actual.Trim() == message), color),
            Times.Once());
    }

    private void VerifyReturnedToMenu(int expectedCount = 2)
    {
        _outputMock.Verify(x => x.WriteLine(
            CraftingMenuHeading, ConsoleColor.Cyan),
            Times.Exactly(expectedCount));
    }

    private void AssertNoSuccessMessages()
    {
        _outputMock.Verify(x => x.WriteLine(
            It.Is<string>(message =>
                message.Contains("Successfully crafted") ||
                message.Contains("Rune fusion successful") ||
                message.Contains("Successfully destroyed") ||
                message.Contains("Successfully transmuted")),
            ConsoleColor.Green), Times.Never());
    }

    private static string CraftConfirmation(Recipe recipe) =>
        $"crafting {recipe.Rune.Name} (Tier 1)";

    private static string FuseConfirmation(InventoryRune rune) =>
        $"fusing 3 unequipped copies of {rune.Rune.Name} (Tier {rune.Tier})";

    private static string DestroyConfirmation(InventoryRune rune) =>
        $"destroying 1 unequipped copy of {rune.Rune.Name} (Tier {rune.Tier})";

    private static string TransmuteConfirmation(InventoryIngredient essence) =>
        $"transmuting 5 copies of {essence.Ingredient.Name}";

    private Recipe AddCraftableRecipe(int requiredQuantity = 2)
    {
        var ownedIngredient = AddOwnedEssence();

        var rune = CreateRune();

        var recipe = new Recipe
        {
            Id = 10,
            Name = rune.Name + " Recipe",
            RuneId = rune.Id,
            Rune = rune
        };

        recipe.Ingredients.Add(new RecipeIngredient
        {
            RecipeId = recipe.Id,
            Recipe = recipe,
            IngredientId = ownedIngredient.IngredientId,
            Ingredient = ownedIngredient.Ingredient,
            Quantity = requiredQuantity
        });

        _recipeDaoMock.Setup(x => x.GetAllRecipes())
            .Returns(new List<Recipe> { recipe });

        return recipe;
    }

    private InventoryRune AddOwnedRune(
        int tier = 1,
        int quantity = 3,
        int id = 20,
        RarityLevel rarity = RarityLevel.Common)
    {
        var rune = CreateRune(id, rarity);

        var ownedRune = new InventoryRune
        {
            InventoryId = _player.Inventory.Id,
            Inventory = _player.Inventory,
            RuneId = rune.Id,
            Rune = rune,
            Tier = tier,
            Quantity = quantity
        };

        _player.Inventory.Runes.Add(ownedRune);

        return ownedRune;
    }

    private InventoryIngredient AddOwnedEssence(
        int quantity = 5,
        int id = 30,
        RarityLevel rarity = RarityLevel.Common,
        string name = "Common Essence")
    {
        var essence = CreateEssence(id, name, rarity);

        var ownedEssence = new InventoryIngredient
        {
            InventoryId = _player.Inventory.Id,
            Inventory = _player.Inventory,
            IngredientId = essence.Id,
            Ingredient = essence,
            Quantity = quantity
        };

        _player.Inventory.Ingredients.Add(ownedEssence);

        return ownedEssence;
    }

    private static WeaponRune CreateRune(
        int id = 20,
        RarityLevel rarity = RarityLevel.Common) => new()
    {
        Id = id,
        Name = "Fire Rune",
        RuneType = nameof(WeaponRune),
        Element = ElementType.Fire,
        Rarity = rarity,
        Power = 2,
        Duration = 3
    };

    private static Ingredient CreateEssence(
        int id,
        string name,
        RarityLevel rarity) => new()
    {
        Id = id,
        Name = name,
        ComponentType = ComponentType.Essence,
        EssenceRarity = rarity
    };

    private PreparedOperation PrepareOperation(
        int option,
        bool invalidateDuringSelection = false)
    {
        switch (option)
        {
            case 1:
            {
                var recipe = AddCraftableRecipe();

                var ingredient = _player.Inventory.Ingredients.Single();

                Action invalidate = () => ingredient.Quantity = 1;

                Select(recipe, CraftPrompt,
                    invalidateDuringSelection ? invalidate : null);

                return new PreparedOperation(
                    CraftConfirmation(recipe),
                    CraftCancelled,
                    invalidate);
            }

            case 2:
            {
                var rune = AddOwnedRune();

                Action invalidate = () => rune.Quantity = 2;

                Select(rune, FusePrompt,
                    invalidateDuringSelection ? invalidate : null);

                return new PreparedOperation(
                    FuseConfirmation(rune),
                    FuseCancelled,
                    invalidate);
            }

            case 3:
            {
                var rune = AddOwnedRune();

                Action invalidate = () =>
                {
                    Assert.IsTrue(_player.Inventory.Runes.Remove(rune));
                };

                Select(rune, DestroyPrompt,
                    invalidateDuringSelection ? invalidate : null);

                return new PreparedOperation(
                    DestroyConfirmation(rune),
                    DestroyCancelled,
                    invalidate);
            }

            case 4:
            {
                var essence = AddOwnedEssence();

                Action invalidate = () => essence.Quantity = 4;

                Select(essence, TransmutePrompt,
                    invalidateDuringSelection ? invalidate : null);

                return new PreparedOperation(
                    TransmuteConfirmation(essence),
                    TransmuteCancelled,
                    invalidate);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(option));
        }
    }

    #endregion

    #region Constructor and Argument Validation

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CraftingHelper(
                null!, _inputMock.Object, _recipeDaoMock.Object,
                _craftingServiceMock.Object, _recipeMenu));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CraftingHelper(
                _outputMock.Object, null!, _recipeDaoMock.Object,
                _craftingServiceMock.Object, _recipeMenu));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRecipeDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CraftingHelper(
                _outputMock.Object, _inputMock.Object, null!,
                _craftingServiceMock.Object, _recipeMenu));

        Assert.AreEqual("recipeDao", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullCraftingService_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CraftingHelper(
                _outputMock.Object, _inputMock.Object, _recipeDaoMock.Object,
                null!, _recipeMenu));

        Assert.AreEqual("craftingService", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRecipeMenu_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CraftingHelper(
                _outputMock.Object, _inputMock.Object, _recipeDaoMock.Object,
                _craftingServiceMock.Object, null!));

        Assert.AreEqual("recipeMenu", exception.ParamName);
    }

    [TestMethod]
    public void CraftingTable_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.CraftingTable(null!));

        Assert.AreEqual("player", exception.ParamName);

        _inputMock.VerifyNoOtherCalls();
        _outputMock.VerifyNoOtherCalls();
        _recipeDaoMock.VerifyNoOtherCalls();
        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion

    #region Menu Navigation

    [TestMethod]
    public void CraftingTable_Back_DisplaysOptionsAndLeavesWithoutCallingService()
    {
        RunMenu(0);

        VerifyMessage("=== Crafting Table ===", ConsoleColor.Cyan);

        var options = new[]
        {
            "Craft Rune",
            "Fuse Runes",
            "Destroy Rune",
            "Transmute Essence",
            "View Recipes"
        };

        for (var i = 0; i < options.Length; i++)
            VerifyMessage($"{i + 1}. {options[i]}", ConsoleColor.Yellow);

        VerifyMessage("0. Back", ConsoleColor.Yellow);

        _inputMock.Verify(x => x.ReadMenuChoice(5, true),
            Times.Once());

        _recipeDaoMock.Verify(x => x.GetAllRecipes(),
            Times.Never());

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_Back_DoesNotDisplayLegacyExitMessage()
    {
        RunMenu(0);

        _outputMock.Verify(x => x.WriteLine(
            "Leaving the crafting table.",
            It.IsAny<ConsoleColor>()), Times.Never());

        _inputMock.Verify(x => x.ReadInt(
            It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()),
            Times.Never());
    }

    [TestMethod]
    public void CraftingTable_ViewRecipes_OpensRecipeMenuAndReturnsToCraftingTable()
    {
        // View Recipes -> Browse Recipes -> Recipe Back -> Crafting Back.
        RunMenu(5, 1, 0, 0);

        _recipeDaoMock.Verify(x => x.GetAllRecipes(),
            Times.Once());

        _outputMock.Verify(x => x.WriteLine(
            RecipeMenuHeading, ConsoleColor.Cyan),
            Times.Exactly(2));

        _outputMock.Verify(x => x.WriteLine(
            "1. Browse Recipes", ConsoleColor.Yellow),
            Times.Exactly(2));

        _outputMock.Verify(x => x.WriteLine(
            "1. Craft Rune", ConsoleColor.Yellow),
            Times.Exactly(2));

        VerifyMessage("No recipes are available.", ConsoleColor.Yellow);

        VerifyReturnedToMenu();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_ViewRecipesImmediatelyBack_DoesNotLoadCatalog()
    {
        RunMenu(5, 0, 0);

        _outputMock.Verify(x => x.WriteLine(
            RecipeMenuHeading, ConsoleColor.Cyan),
            Times.Once());

        VerifyReturnedToMenu();

        _recipeDaoMock.Verify(x => x.GetAllRecipes(),
            Times.Never());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FindRecipesBackNavigation_ReturnsToCraftingTable()
    {
        // Crafting -> Recipes -> Find Recipes -> Recipes -> Crafting -> Back.
        RunMenu(5, 3, 0, 0, 0);

        _outputMock.Verify(x => x.WriteLine(
            RecipeMenuHeading, ConsoleColor.Cyan),
            Times.Exactly(2));

        _outputMock.Verify(x => x.WriteLine(
            FindRecipesHeading, ConsoleColor.Cyan),
            Times.Once());

        VerifyReturnedToMenu();

        _recipeDaoMock.Verify(x => x.GetAllRecipes(),
            Times.Never());

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion

    #region Unavailable Operations

    [DataTestMethod]
    [DataRow(1, "You have no recipes available to craft.")]
    [DataRow(2, "You have no runes available to fuse.")]
    [DataRow(3, "You have no runes available to destroy.")]
    [DataRow(4, "You have no essence available to transmute.")]
    public void CraftingTable_NoAvailableOptions_DisplaysMessageWithoutCallingService(
        int option,
        string message)
    {
        RunMenu(option, 0);

        VerifyMessage(message, ConsoleColor.Yellow);

        VerifyReturnedToMenu();

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_InsufficientIngredients_DoesNotOfferRecipe()
    {
        AddCraftableRecipe(requiredQuantity: 6);

        RunMenu(1, 0);

        VerifyMessage(
            "You have no recipes available to craft.",
            ConsoleColor.Yellow);

        _inputMock.Verify(x => x.Selector(
            It.IsAny<List<Recipe>>(),
            It.IsAny<Func<Recipe, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Recipe, ConsoleColor>?>()),
            Times.Never());

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_InsufficientCopies_DoesNotOfferRune()
    {
        var rune = AddOwnedRune(quantity: 2);

        RunMenu(2, 0);

        VerifyMessage(
            "You have no runes available to fuse.",
            ConsoleColor.Yellow);

        Assert.AreEqual(2, rune.Quantity);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_InsufficientQuantity_DoesNotOfferEssence()
    {
        var essence = AddOwnedEssence(quantity: 4);

        RunMenu(4, 0);

        VerifyMessage(
            "You have no essence available to transmute.",
            ConsoleColor.Yellow);

        Assert.AreEqual(4, essence.Quantity);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion

    #region Cancelled Selections

    [TestMethod]
    public void CraftingTable_CraftRune_SelectionCancelled_DoesNotCallService()
    {
        AddCraftableRecipe();

        Select<Recipe>(null, CraftPrompt);

        RunMenu(1, 0);

        VerifyMessage(CraftCancelled, ConsoleColor.Yellow);

        VerifyReturnedToMenu();

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_SelectionCancelled_DoesNotCallService()
    {
        var rune = AddOwnedRune();

        Select<InventoryRune>(null, FusePrompt);

        RunMenu(2, 0);

        VerifyMessage(FuseCancelled, ConsoleColor.Yellow);

        Assert.AreEqual(3, rune.Quantity);

        VerifyReturnedToMenu();

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_SelectionCancelled_DoesNotRequestConfirmationOrCallService()
    {
        var rune = AddOwnedRune();

        Select<InventoryRune>(null, DestroyPrompt);

        RunMenu(3, 0);

        VerifyMessage(DestroyCancelled, ConsoleColor.Yellow);

        Assert.AreEqual(3, rune.Quantity);

        VerifyReturnedToMenu();

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_SelectionCancelled_DoesNotCallService()
    {
        var essence = AddOwnedEssence();

        Select<InventoryIngredient>(null, TransmutePrompt);

        RunMenu(4, 0);

        VerifyMessage(TransmuteCancelled, ConsoleColor.Yellow);

        Assert.AreEqual(5, essence.Quantity);

        VerifyReturnedToMenu();

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion

    #region Transaction Confirmation

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void CraftingTable_ConfirmationDeclined_DoesNotCallServiceOrModifyInventory(
        int option)
    {
        var operation = PrepareOperation(option);

        var originalInventory = _player.Inventory;
        var originalGold = originalInventory.Gold;

        var originalRunes = originalInventory.Runes
            .Select(r => (Entry: r, r.Quantity, r.Tier))
            .ToArray();

        var originalIngredients = originalInventory.Ingredients
            .Select(i => (Entry: i, i.Quantity))
            .ToArray();

        Confirm(operation.Confirmation, false);

        RunMenu(option, 0);

        VerifyMessage(
            operation.CancellationMessage, ConsoleColor.Yellow);

        AssertConfirmation(operation.Confirmation);

        Assert.AreSame(originalInventory, _player.Inventory);
        Assert.AreEqual(originalGold, _player.Inventory.Gold);

        Assert.AreEqual(originalRunes.Length,
            _player.Inventory.Runes.Count);

        Assert.AreEqual(originalIngredients.Length,
            _player.Inventory.Ingredients.Count);

        foreach (var rune in originalRunes)
        {
            Assert.IsTrue(_player.Inventory.Runes.Contains(rune.Entry));
            Assert.AreEqual(rune.Quantity, rune.Entry.Quantity);
            Assert.AreEqual(rune.Tier, rune.Entry.Tier);
        }

        foreach (var ingredient in originalIngredients)
        {
            Assert.IsTrue(
                _player.Inventory.Ingredients.Contains(ingredient.Entry));

            Assert.AreEqual(ingredient.Quantity, ingredient.Entry.Quantity);
        }

        VerifyReturnedToMenu();

        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_ConfirmationDisplaysRuneAndIngredientRequirements()
    {
        var recipe = AddCraftableRecipe();

        var ingredient = recipe.Ingredients.Single();

        Select(recipe, CraftPrompt);

        _inputMock.Setup(x => x.ConfirmAction(CraftConfirmation(recipe)))
            .Returns(() =>
            {
                _outputMock.Verify(x => x.WriteLine(
                    It.Is<string>(message =>
                        message.Contains("Ingredients required:")),
                    ConsoleColor.Yellow), Times.Once());

                _outputMock.Verify(x => x.WriteLine(
                    It.Is<string>(message =>
                        message.Contains(ingredient.Ingredient.Name) &&
                        message.Contains($"x{ingredient.Quantity}")),
                    It.IsAny<ConsoleColor>()), Times.AtLeastOnce());

                _craftingServiceMock.VerifyNoOtherCalls();

                return false;
            });

        RunMenu(1, 0);

        AssertConfirmation(CraftConfirmation(recipe));

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_ConfirmationDisplaysActualTierAndConsumption()
    {
        var rune = AddOwnedRune(tier: 2);

        Select(rune, FusePrompt);

        _inputMock.Setup(x => x.ConfirmAction(FuseConfirmation(rune)))
            .Returns(() =>
            {
                VerifyMessage(FusionWarning, ConsoleColor.Yellow);

                Assert.AreEqual(3, rune.Quantity);

                _craftingServiceMock.VerifyNoOtherCalls();

                return false;
            });

        RunMenu(2, 0);

        _inputMock.Verify(x => x.ConfirmAction(
            $"fusing 3 unequipped copies of {rune.Rune.Name} (Tier 2)"),
            Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_ConfirmationPrompt_DisplaysActualTier()
    {
        var rune = AddOwnedRune(tier: 2);

        Select(rune, DestroyPrompt);

        _inputMock.Setup(x => x.ConfirmAction(DestroyConfirmation(rune)))
            .Returns(() =>
            {
                VerifyMessage(DestructionWarning, ConsoleColor.Yellow);

                _craftingServiceMock.VerifyNoOtherCalls();

                return false;
            });

        RunMenu(3, 0);

        _inputMock.Verify(x => x.ConfirmAction(
            $"destroying 1 unequipped copy of {rune.Rune.Name} (Tier 2)"),
            Times.Once());

        Assert.AreEqual(3, rune.Quantity);

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_ConfirmationDisplaysConsumptionWarning()
    {
        var essence = AddOwnedEssence();

        Select(essence, TransmutePrompt);

        _inputMock.Setup(x => x.ConfirmAction(
                TransmuteConfirmation(essence)))
            .Returns(() =>
            {
                VerifyMessage(
                    TransmutationWarning, ConsoleColor.Yellow);

                Assert.AreEqual(5, essence.Quantity);

                _craftingServiceMock.VerifyNoOtherCalls();

                return false;
            });

        RunMenu(4, 0);

        _inputMock.Verify(x => x.ConfirmAction(
            $"transmuting 5 copies of {essence.Ingredient.Name}"),
            Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion

    #region Delegation and Result Display

    [TestMethod]
    public void CraftingTable_CraftRune_ValidSelection_DelegatesAndDisplaysResult()
    {
        var recipe = AddCraftableRecipe();

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        var ingredient = recipe.Ingredients.Single().Ingredient;

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Returns(new CraftRuneResult(
                recipe.Rune, [new IngredientChange(ingredient, 2)]));

        RunMenu(1, 0);

        AssertConfirmation(CraftConfirmation(recipe));

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            $"Successfully crafted {recipe.Rune.Name} (Tier 1)!",
            ConsoleColor.Green);

        VerifyMessage("Ingredients consumed:", ConsoleColor.Yellow);
        VerifyMessage($"{ingredient.Name} x2", ConsoleColor.White);

        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_MultipleConsumedIngredients_DisplaysEveryIngredient()
    {
        var recipe = AddCraftableRecipe();

        var firstIngredient = recipe.Ingredients.Single().Ingredient;

        var secondIngredient = CreateEssence(
            31, "Additional Essence", RarityLevel.Uncommon);

        recipe.Ingredients.Add(new RecipeIngredient
        {
            RecipeId = recipe.Id,
            Recipe = recipe,
            IngredientId = secondIngredient.Id,
            Ingredient = secondIngredient,
            Quantity = 1
        });

        _player.AddIngredient(secondIngredient, 1);

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Returns(new CraftRuneResult(recipe.Rune,
            [
                new IngredientChange(firstIngredient, 2),
                new IngredientChange(secondIngredient, 1)
            ]));

        RunMenu(1, 0);

        VerifyMessage("Ingredients consumed:", ConsoleColor.Yellow);

        VerifyMessage(
            $"{firstIngredient.Name} x2", ConsoleColor.White);

        VerifyMessage(
            $"{secondIngredient.Name} x1", ConsoleColor.White);

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_ValidSelection_DelegatesAndDisplaysResult()
    {
        var rune = AddOwnedRune(tier: 2);

        Select(rune, FusePrompt);
        Confirm(FuseConfirmation(rune));

        _craftingServiceMock.Setup(x => x.FuseRune(
                _player, rune.RuneId, rune.Tier))
            .Returns(new FuseRuneResult(
                rune.Rune, 3, rune.Rune, 2));

        RunMenu(2, 0);

        AssertConfirmation(FuseConfirmation(rune));

        _craftingServiceMock.Verify(x => x.FuseRune(
            _player, rune.RuneId, 2), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage("Rune fusion successful!", ConsoleColor.Green);

        VerifyMessage(
            $"Consumed: {rune.Rune.Name} (Tier 2) x3",
            ConsoleColor.Yellow);

        VerifyMessage(
            $"Created: {rune.Rune.Name} (Tier 3)",
            ColorfulToStringHelper.GetRarityColor(rune.Rune.Rarity));

        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_RarityPromotion_DisplaysResultRuneRarityAndTier()
    {
        var rune = AddOwnedRune(tier: 3);

        var resultRune = CreateRune(
            id: 21, rarity: RarityLevel.Uncommon);

        resultRune.Name = "Uncommon Fire Rune";

        Select(rune, FusePrompt);
        Confirm(FuseConfirmation(rune));

        _craftingServiceMock.Setup(x => x.FuseRune(
                _player, rune.RuneId, rune.Tier))
            .Returns(new FuseRuneResult(
                resultRune, 1, rune.Rune, 3));

        RunMenu(2, 0);

        VerifyMessage("Rune fusion successful!", ConsoleColor.Green);

        VerifyMessage(
            $"Consumed: {rune.Rune.Name} (Tier 3) x3",
            ConsoleColor.Yellow);

        VerifyMessage(
            $"Created: {resultRune.Name} (Tier 1)",
            ColorfulToStringHelper.GetRarityColor(resultRune.Rarity));

        _craftingServiceMock.Verify(x => x.FuseRune(
            _player, rune.RuneId, 3), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_Confirmed_DelegatesAndDisplaysResult()
    {
        var rune = AddOwnedRune(tier: 2);

        var ingredient = CreateEssence(
            30, "Common Essence", RarityLevel.Common);

        Select(rune, DestroyPrompt);
        Confirm(DestroyConfirmation(rune));

        _craftingServiceMock.Setup(x => x.DestroyRune(
                _player, rune.RuneId, rune.Tier))
            .Returns(new DestroyRuneResult(
                rune.Rune, rune.Tier,
                [new IngredientChange(ingredient, 2)]));

        RunMenu(3, 0);

        AssertConfirmation(DestroyConfirmation(rune));

        _craftingServiceMock.Verify(x => x.DestroyRune(
            _player, rune.RuneId, 2), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            $"Successfully destroyed {rune.Rune.Name} (Tier 2)!",
            ConsoleColor.Green);

        VerifyMessage("Ingredients recovered:", ConsoleColor.Yellow);
        VerifyMessage($"{ingredient.Name} x2", ConsoleColor.White);

        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_MultipleRecoveredIngredients_DisplaysEveryIngredient()
    {
        var rune = AddOwnedRune(tier: 2);

        var firstIngredient = CreateEssence(
            30, "Common Essence", RarityLevel.Common);

        var secondIngredient = CreateEssence(
            31, "Uncommon Essence", RarityLevel.Uncommon);

        Select(rune, DestroyPrompt);
        Confirm(DestroyConfirmation(rune));

        _craftingServiceMock.Setup(x => x.DestroyRune(
                _player, rune.RuneId, rune.Tier))
            .Returns(new DestroyRuneResult(rune.Rune, rune.Tier,
            [
                new IngredientChange(firstIngredient, 2),
                new IngredientChange(secondIngredient, 1)
            ]));

        RunMenu(3, 0);

        VerifyMessage("Ingredients recovered:", ConsoleColor.Yellow);

        VerifyMessage(
            $"{firstIngredient.Name} x2", ConsoleColor.White);

        VerifyMessage(
            $"{secondIngredient.Name} x1", ConsoleColor.White);

        _craftingServiceMock.Verify(x => x.DestroyRune(
            _player, rune.RuneId, 2), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_ValidSelection_DelegatesAndDisplaysResult()
    {
        var essence = AddOwnedEssence();

        var producedEssence = CreateEssence(
            31, "Uncommon Essence", RarityLevel.Uncommon);

        Select(essence, TransmutePrompt);
        Confirm(TransmuteConfirmation(essence));

        _craftingServiceMock.Setup(x => x.TransmuteEssence(
                _player, essence.IngredientId))
            .Returns(new TransmuteEssenceResult(
                essence.Ingredient, producedEssence));

        RunMenu(4, 0);

        AssertConfirmation(TransmuteConfirmation(essence));

        _craftingServiceMock.Verify(x => x.TransmuteEssence(
            _player, essence.IngredientId), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            $"Successfully transmuted {essence.Ingredient.Name}!",
            ConsoleColor.Green);

        VerifyMessage(
            $"Consumed: {essence.Ingredient.Name} x5",
            ConsoleColor.Yellow);

        VerifyMessage(
            $"Produced: {producedEssence.Name} x1",
            ConsoleColor.Green);

        VerifyReturnedToMenu();
    }

    #endregion

    #region Selection Display and Eligibility

    [TestMethod]
    public void CraftingTable_CraftRune_SelectorDisplaysIngredientAvailabilityAndRarity()
    {
        var recipe = AddCraftableRecipe();

        Select<Recipe>(null, CraftPrompt);

        RunMenu(1, 0);

        var selection = _inputMock.Invocations.Single(i =>
            i.Method.Name == nameof(IInputManager.Selector));

        var recipes = (List<Recipe>)selection.Arguments[0];

        var formatter = (Func<Recipe, string>)selection.Arguments[1];

        var colorSelector =
            (Func<Recipe, ConsoleColor>)selection.Arguments[3];

        CollectionAssert.AreEqual(new[] { recipe }, recipes);

        Assert.AreEqual(CraftPrompt, selection.Arguments[2]);

        Assert.AreEqual(
            ColorfulToStringHelper.RecipeToString(
                recipe, _player.Inventory.Ingredients),
            formatter(recipe));

        Assert.AreEqual(
            ColorfulToStringHelper.GetRarityColor(recipe.Rune.Rarity),
            colorSelector(recipe));
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_OnlyOffersRunesWithEnoughCopies()
    {
        var eligible = AddOwnedRune(
            id: 20, tier: 1, quantity: 3);

        AddOwnedRune(
            id: 21, tier: 1, quantity: 2);

        Select<InventoryRune>(null, FusePrompt);

        RunMenu(2, 0);

        var selection = _inputMock.Invocations.Single(i =>
            i.Method.Name == nameof(IInputManager.Selector));

        CollectionAssert.AreEqual(
            new[] { eligible },
            (List<InventoryRune>)selection.Arguments[0]);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_MaximumRarityAndTier_AreNotOffered()
    {
        AddOwnedRune(
            tier: 3, quantity: 3, rarity: RarityLevel.Mythic);

        RunMenu(2, 0);

        VerifyMessage(
            "You have no runes available to fuse.",
            ConsoleColor.Yellow);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(2, FusePrompt)]
    [DataRow(3, DestroyPrompt)]
    public void CraftingTable_RuneSelector_DisplaysAvailableQuantityAndRarity(
        int option,
        string prompt)
    {
        var rune = AddOwnedRune(
            tier: 2, quantity: 5, rarity: RarityLevel.Rare);

        Select<InventoryRune>(null, prompt);

        RunMenu(option, 0);

        var selection = _inputMock.Invocations.Single(i =>
            i.Method.Name == nameof(IInputManager.Selector));

        var formatter =
            (Func<InventoryRune, string>)selection.Arguments[1];

        var colorSelector =
            (Func<InventoryRune, ConsoleColor>)selection.Arguments[3];

        Assert.AreEqual(
            ColorfulToStringHelper.RuneToString(
                rune, rune.GetNumberOfUnequippedCopies()),
            formatter(rune));

        Assert.AreEqual(
            ColorfulToStringHelper.GetRarityColor(rune.Rune.Rarity),
            colorSelector(rune));
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_OnlyOffersEssencesWithEnoughQuantity()
    {
        var eligible = AddOwnedEssence(
            quantity: 5, id: 30);

        AddOwnedEssence(
            quantity: 4, id: 31, name: "Insufficient Essence");

        Select<InventoryIngredient>(null, TransmutePrompt);

        RunMenu(4, 0);

        var selection = _inputMock.Invocations.Single(i =>
            i.Method.Name == nameof(IInputManager.Selector));

        CollectionAssert.AreEqual(
            new[] { eligible },
            (List<InventoryIngredient>)selection.Arguments[0]);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_MaximumRarity_IsNotOffered()
    {
        AddOwnedEssence(
            quantity: 5,
            rarity: RarityLevel.Mythic,
            name: "Mythic Essence");

        RunMenu(4, 0);

        VerifyMessage(
            "You have no essence available to transmute.",
            ConsoleColor.Yellow);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_SelectorDisplaysNameRarityAndQuantity()
    {
        var essence = AddOwnedEssence(
            quantity: 7,
            rarity: RarityLevel.Uncommon,
            name: "Uncommon Essence");

        Select<InventoryIngredient>(null, TransmutePrompt);

        RunMenu(4, 0);

        var selection = _inputMock.Invocations.Single(i =>
            i.Method.Name == nameof(IInputManager.Selector));

        var formatter =
            (Func<InventoryIngredient, string>)selection.Arguments[1];

        var colorSelector =
            (Func<InventoryIngredient, ConsoleColor>)selection.Arguments[3];

        var display = formatter(essence);

        StringAssert.Contains(display, essence.Ingredient.Name);
        StringAssert.Contains(display, "Rarity: Uncommon");
        StringAssert.Contains(display, "Available Quantity: 7");

        Assert.AreEqual(
            ColorfulToStringHelper.GetRarityColor(RarityLevel.Uncommon),
            colorSelector(essence));
    }

    #endregion

    #region Stale Resource Validation

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void CraftingTable_ResourceBecomesUnavailableDuringSelection_DoesNotRequestConfirmation(
        int option)
    {
        PrepareOperation(option, invalidateDuringSelection: true);

        RunMenu(option, 0);

        VerifyMessage(StaleResource, ConsoleColor.Yellow);

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        VerifyReturnedToMenu();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void CraftingTable_ResourceBecomesUnavailableDuringConfirmation_DoesNotCallService(
        int option)
    {
        var operation = PrepareOperation(option);

        _inputMock.Setup(x => x.ConfirmAction(operation.Confirmation))
            .Returns(() =>
            {
                _craftingServiceMock.VerifyNoOtherCalls();

                operation.Invalidate();

                return true;
            });

        RunMenu(option, 0);

        AssertConfirmation(operation.Confirmation);

        VerifyMessage(StaleResource, ConsoleColor.Yellow);

        AssertNoSuccessMessages();

        VerifyReturnedToMenu();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_SelectorReturnsRecipeOutsideAvailableList_RejectsSelection()
    {
        var available = AddCraftableRecipe();

        var unavailableRune = CreateRune(id: 21);

        var unavailable = new Recipe
        {
            Id = 11,
            Name = "Unavailable Recipe",
            RuneId = unavailableRune.Id,
            Rune = unavailableRune
        };

        _inputMock.Setup(x => x.Selector(
                It.IsAny<List<Recipe>>(),
                It.IsAny<Func<Recipe, string>>(),
                CraftPrompt,
                It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Returns((List<Recipe> recipes,
                Func<Recipe, string> _,
                string _,
                Func<Recipe, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEqual(
                    new[] { available }, recipes);

                return unavailable;
            });

        RunMenu(1, 0);

        VerifyMessage(StaleResource, ConsoleColor.Yellow);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_SelectorReturnsIneligibleRune_RejectsSelection()
    {
        var eligible = AddOwnedRune(id: 20, quantity: 3);
        var ineligible = AddOwnedRune(id: 21, quantity: 2);

        _inputMock.Setup(x => x.Selector(
                It.IsAny<List<InventoryRune>>(),
                It.IsAny<Func<InventoryRune, string>>(),
                FusePrompt,
                It.IsAny<Func<InventoryRune, ConsoleColor>?>()))
            .Returns((List<InventoryRune> runes,
                Func<InventoryRune, string> _,
                string _,
                Func<InventoryRune, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEqual(
                    new[] { eligible }, runes);

                return ineligible;
            });

        RunMenu(2, 0);

        VerifyMessage(StaleResource, ConsoleColor.Yellow);

        Assert.AreEqual(3, eligible.Quantity);
        Assert.AreEqual(2, ineligible.Quantity);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_SelectorReturnsIneligibleEssence_RejectsSelection()
    {
        var eligible = AddOwnedEssence(quantity: 5, id: 30);
        var ineligible = AddOwnedEssence(quantity: 4, id: 31);

        _inputMock.Setup(x => x.Selector(
                It.IsAny<List<InventoryIngredient>>(),
                It.IsAny<Func<InventoryIngredient, string>>(),
                TransmutePrompt,
                It.IsAny<Func<InventoryIngredient, ConsoleColor>?>()))
            .Returns((List<InventoryIngredient> ingredients,
                Func<InventoryIngredient, string> _,
                string _,
                Func<InventoryIngredient, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEqual(
                    new[] { eligible }, ingredients);

                return ineligible;
            });

        RunMenu(4, 0);

        VerifyMessage(StaleResource, ConsoleColor.Yellow);

        Assert.AreEqual(5, eligible.Quantity);
        Assert.AreEqual(4, ineligible.Quantity);

        AssertNoConfirmation();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion

    #region Expected Service Exceptions

    [TestMethod]
    public void CraftingTable_CraftRune_RecipeException_DisplaysErrorAndReturnsToMenu()
    {
        var recipe = AddCraftableRecipe();

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Throws(new RecipeNotFoundException("Recipe unavailable."));

        RunMenu(1, 0);

        AssertConfirmation(CraftConfirmation(recipe));

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            "Unable to craft rune: Recipe unavailable.",
            ConsoleColor.Red);

        AssertNoSuccessMessages();

        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_IngredientException_DisplaysErrorAndReturnsToMenu()
    {
        var recipe = AddCraftableRecipe();

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Throws(new IngredientNotFoundException(
                "Ingredient unavailable."));

        RunMenu(1, 0);

        AssertConfirmation(CraftConfirmation(recipe));

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            "Unable to craft rune: Ingredient unavailable.",
            ConsoleColor.Red);

        AssertNoSuccessMessages();

        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_RuneException_DisplaysErrorAndReturnsToMenu()
    {
        var rune = AddOwnedRune();

        Select(rune, FusePrompt);
        Confirm(FuseConfirmation(rune));

        _craftingServiceMock.Setup(x => x.FuseRune(
                _player, rune.RuneId, rune.Tier))
            .Throws(new RuneNotFoundException("Rune unavailable."));

        RunMenu(2, 0);

        AssertConfirmation(FuseConfirmation(rune));

        _craftingServiceMock.Verify(x => x.FuseRune(
            _player, rune.RuneId, rune.Tier), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            "Unable to fuse rune: Rune unavailable.",
            ConsoleColor.Red);

        AssertNoSuccessMessages();

        VerifyReturnedToMenu();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CraftingTable_DestroyRune_ExpectedException_DisplaysErrorAndReturnsToMenu(
        bool recipeFailure)
    {
        var rune = AddOwnedRune();

        Select(rune, DestroyPrompt);
        Confirm(DestroyConfirmation(rune));

        Exception exception = recipeFailure
            ? new RecipeNotFoundException("Destruction unavailable.")
            : new RuneNotFoundException("Destruction unavailable.");

        _craftingServiceMock.Setup(x => x.DestroyRune(
                _player, rune.RuneId, rune.Tier))
            .Throws(exception);

        RunMenu(3, 0);

        AssertConfirmation(DestroyConfirmation(rune));

        _craftingServiceMock.Verify(x => x.DestroyRune(
            _player, rune.RuneId, rune.Tier), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            "Unable to destroy rune: Destruction unavailable.",
            ConsoleColor.Red);

        AssertNoSuccessMessages();

        VerifyReturnedToMenu();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_IngredientException_DisplaysErrorAndReturnsToMenu()
    {
        var essence = AddOwnedEssence();

        Select(essence, TransmutePrompt);
        Confirm(TransmuteConfirmation(essence));

        _craftingServiceMock.Setup(x => x.TransmuteEssence(
                _player, essence.IngredientId))
            .Throws(new IngredientNotFoundException(
                "Essence unavailable."));

        RunMenu(4, 0);

        AssertConfirmation(TransmuteConfirmation(essence));

        _craftingServiceMock.Verify(x => x.TransmuteEssence(
            _player, essence.IngredientId), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyMessage(
            "Unable to transmute essence: Essence unavailable.",
            ConsoleColor.Red);

        AssertNoSuccessMessages();

        VerifyReturnedToMenu();
    }

    #endregion

    #region Cancellation and Retry

    [TestMethod]
    public void CraftingTable_CraftRune_SelectionCancelledThenRetried_CraftsExactlyOnce()
    {
        var recipe = AddCraftableRecipe();

        var ingredient = recipe.Ingredients.Single().Ingredient;

        _inputMock.SetupSequence(x => x.Selector(
                It.IsAny<List<Recipe>>(),
                It.IsAny<Func<Recipe, string>>(),
                CraftPrompt,
                It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Returns((Recipe?)null)
            .Returns(recipe)
            .Throws(new AssertFailedException(
                "Unexpected additional recipe selection."));

        _inputMock.Setup(x => x.ConfirmAction(CraftConfirmation(recipe)))
            .Returns(() =>
            {
                _craftingServiceMock.VerifyNoOtherCalls();

                Assert.AreEqual(5,
                    _player.Inventory.Ingredients.Single().Quantity);

                return true;
            });

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Returns(new CraftRuneResult(
                recipe.Rune, [new IngredientChange(ingredient, 2)]));

        RunMenu(1, 1, 0);

        VerifyMessage(CraftCancelled, ConsoleColor.Yellow);

        VerifyMessage(
            $"Successfully crafted {recipe.Rune.Name} (Tier 1)!",
            ConsoleColor.Green);

        AssertConfirmation(CraftConfirmation(recipe));

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyReturnedToMenu(3);
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_ConfirmationDeclinedThenRetried_FusesExactlyOnce()
    {
        var rune = AddOwnedRune(tier: 2);

        Select(rune, FusePrompt);

        var confirmations = 0;

        _inputMock.Setup(x => x.ConfirmAction(FuseConfirmation(rune)))
            .Returns(() =>
            {
                _craftingServiceMock.VerifyNoOtherCalls();

                Assert.AreEqual(3, rune.Quantity);
                Assert.AreEqual(2, rune.Tier);

                return ++confirmations == 2;
            });

        _craftingServiceMock.Setup(x => x.FuseRune(
                _player, rune.RuneId, rune.Tier))
            .Returns(new FuseRuneResult(
                rune.Rune, 3, rune.Rune, 2));

        RunMenu(2, 2, 0);

        Assert.AreEqual(2, confirmations);

        VerifyMessage(FuseCancelled, ConsoleColor.Yellow);
        VerifyMessage("Rune fusion successful!", ConsoleColor.Green);

        _inputMock.Verify(x => x.ConfirmAction(
            FuseConfirmation(rune)), Times.Exactly(2));

        _craftingServiceMock.Verify(x => x.FuseRune(
            _player, rune.RuneId, 2), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyReturnedToMenu(3);
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_ConfirmationDeclinedThenRetried_DestroysExactlyOnce()
    {
        var rune = AddOwnedRune(tier: 2);

        var ingredient = CreateEssence(
            30, "Common Essence", RarityLevel.Common);

        Select(rune, DestroyPrompt);

        var confirmations = 0;

        _inputMock.Setup(x => x.ConfirmAction(DestroyConfirmation(rune)))
            .Returns(() =>
            {
                Assert.AreEqual(3, rune.Quantity);

                _craftingServiceMock.VerifyNoOtherCalls();

                return ++confirmations == 2;
            });

        _craftingServiceMock.Setup(x => x.DestroyRune(
                _player, rune.RuneId, rune.Tier))
            .Returns(new DestroyRuneResult(
                rune.Rune, rune.Tier,
                [new IngredientChange(ingredient, 2)]));

        RunMenu(3, 3, 0);

        Assert.AreEqual(2, confirmations);

        VerifyMessage(DestroyCancelled, ConsoleColor.Yellow);

        VerifyMessage(
            $"Successfully destroyed {rune.Rune.Name} (Tier 2)!",
            ConsoleColor.Green);

        _craftingServiceMock.Verify(x => x.DestroyRune(
            _player, rune.RuneId, 2), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyReturnedToMenu(3);
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_ConfirmationDeclinedThenRetried_TransmutesExactlyOnce()
    {
        var essence = AddOwnedEssence();

        var produced = CreateEssence(
            31, "Uncommon Essence", RarityLevel.Uncommon);

        Select(essence, TransmutePrompt);

        var confirmations = 0;

        _inputMock.Setup(x => x.ConfirmAction(
                TransmuteConfirmation(essence)))
            .Returns(() =>
            {
                Assert.AreEqual(5, essence.Quantity);

                _craftingServiceMock.VerifyNoOtherCalls();

                return ++confirmations == 2;
            });

        _craftingServiceMock.Setup(x => x.TransmuteEssence(
                _player, essence.IngredientId))
            .Returns(new TransmuteEssenceResult(
                essence.Ingredient, produced));

        RunMenu(4, 4, 0);

        Assert.AreEqual(2, confirmations);

        VerifyMessage(TransmuteCancelled, ConsoleColor.Yellow);

        VerifyMessage(
            $"Successfully transmuted {essence.Ingredient.Name}!",
            ConsoleColor.Green);

        _craftingServiceMock.Verify(x => x.TransmuteEssence(
            _player, essence.IngredientId), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        VerifyReturnedToMenu(3);
    }

    [TestMethod]
    public void CraftingTable_CraftRune_ServiceFailureThenRetry_DisplaysOneErrorAndOneSuccess()
    {
        var recipe = AddCraftableRecipe();

        var ingredient = recipe.Ingredients.Single().Ingredient;

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        _craftingServiceMock.SetupSequence(x =>
                x.CraftRune(_player, recipe.Id))
            .Throws(new IngredientNotFoundException(
                "Temporary ingredient failure."))
            .Returns(new CraftRuneResult(
                recipe.Rune, [new IngredientChange(ingredient, 2)]));

        RunMenu(1, 1, 0);

        VerifyMessage(
            "Unable to craft rune: Temporary ingredient failure.",
            ConsoleColor.Red);

        VerifyMessage(
            $"Successfully crafted {recipe.Rune.Name} (Tier 1)!",
            ConsoleColor.Green);

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Exactly(2));

        _craftingServiceMock.VerifyNoOtherCalls();

        _inputMock.Verify(x => x.ConfirmAction(
            CraftConfirmation(recipe)), Times.Exactly(2));

        VerifyReturnedToMenu(3);
    }

    #endregion

    #region Repeated Operations and Resource Reevaluation

    [TestMethod]
    public void CraftingTable_CraftRune_AfterIngredientsConsumed_ReevaluatesRecipeAvailability()
    {
        var recipe = AddCraftableRecipe(requiredQuantity: 5);

        var ingredient = _player.Inventory.Ingredients.Single();

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Callback(() =>
            {
                // Simulate the successful service consuming ingredients.
                ingredient.Quantity = 0;
            })
            .Returns(new CraftRuneResult(
                recipe.Rune,
                [new IngredientChange(ingredient.Ingredient, 5)]));

        RunMenu(1, 1, 0);

        VerifyMessage(
            $"Successfully crafted {recipe.Rune.Name} (Tier 1)!",
            ConsoleColor.Green);

        VerifyMessage(
            "You have no recipes available to craft.",
            ConsoleColor.Yellow);

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        AssertConfirmation(CraftConfirmation(recipe));

        _inputMock.Verify(x => x.Selector(
            It.IsAny<List<Recipe>>(),
            It.IsAny<Func<Recipe, string>>(),
            CraftPrompt,
            It.IsAny<Func<Recipe, ConsoleColor>?>()),
            Times.Once());
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_AfterCopiesConsumed_ReevaluatesRuneAvailability()
    {
        var rune = AddOwnedRune(quantity: 3);

        Select(rune, FusePrompt);
        Confirm(FuseConfirmation(rune));

        _craftingServiceMock.Setup(x => x.FuseRune(
                _player, rune.RuneId, rune.Tier))
            .Callback(() =>
            {
                _player.Inventory.Runes.Remove(rune);
            })
            .Returns(new FuseRuneResult(
                rune.Rune, 2, rune.Rune, 1));

        RunMenu(2, 2, 0);

        VerifyMessage("Rune fusion successful!", ConsoleColor.Green);

        VerifyMessage(
            "You have no runes available to fuse.",
            ConsoleColor.Yellow);

        _craftingServiceMock.Verify(x => x.FuseRune(
            _player, rune.RuneId, rune.Tier), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        AssertConfirmation(FuseConfirmation(rune));
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_AfterLastCopyDestroyed_ReevaluatesRuneAvailability()
    {
        var rune = AddOwnedRune(quantity: 1);

        var ingredient = CreateEssence(
            30, "Common Essence", RarityLevel.Common);

        Select(rune, DestroyPrompt);
        Confirm(DestroyConfirmation(rune));

        _craftingServiceMock.Setup(x => x.DestroyRune(
                _player, rune.RuneId, rune.Tier))
            .Callback(() =>
            {
                _player.Inventory.Runes.Remove(rune);
            })
            .Returns(new DestroyRuneResult(
                rune.Rune, rune.Tier,
                [new IngredientChange(ingredient, 1)]));

        RunMenu(3, 3, 0);

        VerifyMessage(
            $"Successfully destroyed {rune.Rune.Name} (Tier 1)!",
            ConsoleColor.Green);

        VerifyMessage(
            "You have no runes available to destroy.",
            ConsoleColor.Yellow);

        _craftingServiceMock.Verify(x => x.DestroyRune(
            _player, rune.RuneId, rune.Tier), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        AssertConfirmation(DestroyConfirmation(rune));
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_AfterQuantityConsumed_ReevaluatesEssenceAvailability()
    {
        var essence = AddOwnedEssence(quantity: 5);

        var produced = CreateEssence(
            31, "Uncommon Essence", RarityLevel.Uncommon);

        Select(essence, TransmutePrompt);
        Confirm(TransmuteConfirmation(essence));

        _craftingServiceMock.Setup(x => x.TransmuteEssence(
                _player, essence.IngredientId))
            .Callback(() =>
            {
                _player.Inventory.Ingredients.Remove(essence);
            })
            .Returns(new TransmuteEssenceResult(
                essence.Ingredient, produced));

        RunMenu(4, 4, 0);

        VerifyMessage(
            $"Successfully transmuted {essence.Ingredient.Name}!",
            ConsoleColor.Green);

        VerifyMessage(
            "You have no essence available to transmute.",
            ConsoleColor.Yellow);

        _craftingServiceMock.Verify(x => x.TransmuteEssence(
            _player, essence.IngredientId), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();

        AssertConfirmation(TransmuteConfirmation(essence));
    }

    #endregion

    #region Unexpected Exception Propagation

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void CraftingTable_ConfirmationThrows_PropagatesWithoutCallingService(
        int option)
    {
        var operation = PrepareOperation(option);

        var error = new InvalidOperationException(
            "Confirmation input failed.");

        _inputMock.Setup(x => x.ConfirmAction(operation.Confirmation))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(option)));

        Assert.AreEqual(0, _menuChoices.Count);

        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_RecipeDaoThrows_PropagatesOriginalException()
    {
        var error = new InvalidOperationException(
            "Recipe catalog failed.");

        _recipeDaoMock.Setup(x => x.GetAllRecipes())
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(1)));

        AssertNoConfirmation();
        AssertNoSuccessMessages();

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_UnexpectedServiceException_Propagates()
    {
        var recipe = AddCraftableRecipe();

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        var error = new InvalidOperationException(
            "Unexpected crafting failure.");

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(1)));

        AssertNoSuccessMessages();

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_FuseRunes_UnexpectedServiceException_Propagates()
    {
        var rune = AddOwnedRune();

        Select(rune, FusePrompt);
        Confirm(FuseConfirmation(rune));

        var error = new InvalidOperationException(
            "Unexpected fusion failure.");

        _craftingServiceMock.Setup(x => x.FuseRune(
                _player, rune.RuneId, rune.Tier))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(2)));

        AssertNoSuccessMessages();

        _craftingServiceMock.Verify(x => x.FuseRune(
            _player, rune.RuneId, rune.Tier), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_DestroyRune_UnexpectedServiceException_Propagates()
    {
        var rune = AddOwnedRune();

        Select(rune, DestroyPrompt);
        Confirm(DestroyConfirmation(rune));

        var error = new InvalidOperationException(
            "Unexpected destruction failure.");

        _craftingServiceMock.Setup(x => x.DestroyRune(
                _player, rune.RuneId, rune.Tier))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(3)));

        AssertNoSuccessMessages();

        _craftingServiceMock.Verify(x => x.DestroyRune(
            _player, rune.RuneId, rune.Tier), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_TransmuteEssence_UnexpectedServiceException_Propagates()
    {
        var essence = AddOwnedEssence();

        Select(essence, TransmutePrompt);
        Confirm(TransmuteConfirmation(essence));

        var error = new InvalidOperationException(
            "Unexpected transmutation failure.");

        _craftingServiceMock.Setup(x => x.TransmuteEssence(
                _player, essence.IngredientId))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(4)));

        AssertNoSuccessMessages();

        _craftingServiceMock.Verify(x => x.TransmuteEssence(
            _player, essence.IngredientId), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CraftingTable_CraftRune_ResultDisplayThrows_DoesNotRepeatSuccessfulServiceCall()
    {
        var recipe = AddCraftableRecipe();

        var ingredient = recipe.Ingredients.Single().Ingredient;

        Select(recipe, CraftPrompt);
        Confirm(CraftConfirmation(recipe));

        _craftingServiceMock.Setup(x => x.CraftRune(_player, recipe.Id))
            .Returns(new CraftRuneResult(
                recipe.Rune, [new IngredientChange(ingredient, 2)]));

        var error = new InvalidOperationException(
            "Crafting result display failed.");

        _outputMock.Setup(x => x.WriteLine(
                $"\nSuccessfully crafted {recipe.Rune.Name} (Tier 1)!",
                ConsoleColor.Green))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                RunMenu(1)));

        _craftingServiceMock.Verify(x => x.CraftRune(
            _player, recipe.Id), Times.Once());

        _craftingServiceMock.VerifyNoOtherCalls();
    }

    #endregion
}