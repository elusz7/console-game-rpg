using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class RecipeMenuTests
{
    private Mock<IRecipeDao> _recipeDao = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;

    private RecipeMenu _menu = null!;
    private Player _player = null!;

    private List<Recipe> _recipes = null!;
    private List<string> _messages = null!;
    private List<RecipeView> _views = null!;

    private readonly Queue<int> _menuChoices = new();

    private const string MainMenuHeading = "\n=== Rune Recipes ===";
    private const string FindMenuHeading = "\n=== Find Recipes ===";
    private const string NameSearchPrompt = "\nEnter recipe name: ";
    private const string ElementFilterPrompt = "Select an element";
    private const string RarityFilterPrompt = "Select a rarity";

    private sealed record RecipeView(
        List<Recipe> Recipes,
        string Heading,
        Func<Recipe, string> Formatter,
        Func<Recipe, ConsoleColor>? ColorSelector);

    [TestInitialize]
    public void Setup()
    {
        _recipeDao = new Mock<IRecipeDao>(MockBehavior.Strict);
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        _messages = [];
        _views = [];
        _recipes = [];

        _menuChoices.Clear();

        _player = new Player
        {
            Id = 17,
            Name = "Recipe Test Hero",
            Level = 5,
            Archetype = new Archetype
            {
                ArchetypeType = ArchetypeType.Martial
            },
            Inventory = new Inventory
            {
                Id = 9,
                Gold = 100m,
                Capacity = 100m
            }
        };

        _player.Inventory.Player = _player;

        _output.Setup(o => o.WriteLine(
                It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) =>
                _messages.Add(message));

        _recipeDao.Setup(d => d.GetAllRecipes())
            .Returns(() => _recipes.ToList());

        _input.Setup(i => i.ReadMenuChoice(3, true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.AreEqual(3, maximum);
                Assert.IsTrue(allowBack);

                Assert.IsTrue(_menuChoices.Count > 0,
                    "Unexpected additional recipe menu.");

                var choice = _menuChoices.Dequeue();

                Assert.IsTrue(choice >= 0 && choice <= maximum,
                    $"Invalid scripted recipe menu choice: {choice}.");

                return choice;
            });

        _input.Setup(i => i.Viewer(
                It.IsAny<List<Recipe>>(),
                It.IsAny<Func<Recipe, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Callback<List<Recipe>, Func<Recipe, string>, string, Func<Recipe, ConsoleColor>?>(
                (recipes, formatter, heading, colorSelector) =>
                {
                    _views.Add(new RecipeView(
                        [.. recipes], heading, formatter, colorSelector));
                })
            .Returns(() => null!);

        _menu = new RecipeMenu(
            _recipeDao.Object, _input.Object, _output.Object);
    }

    #region Fixture Helpers

    private Recipe AddRecipe(
        int id,
        string name,
        ElementType element = ElementType.Fire,
        RarityLevel rarity = RarityLevel.Common,
        int ingredientQuantity = 2,
        Ingredient? ingredient = null)
    {
        var rune = new WeaponRune
        {
            Id = id,
            Name = name,
            RuneType = nameof(WeaponRune),
            Element = element,
            Rarity = rarity,
            Power = 2,
            Duration = 3
        };

        ingredient ??= new Ingredient
        {
            Id = id + 100,
            Name = $"{name} Ingredient",
            ComponentType = ComponentType.Essence,
            EssenceRarity = rarity
        };

        var recipe = new Recipe
        {
            Id = id + 200,
            Name = name,
            RuneId = rune.Id,
            Rune = rune
        };

        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = id + 300,
            RecipeId = recipe.Id,
            Recipe = recipe,
            IngredientId = ingredient.Id,
            Ingredient = ingredient,
            Quantity = ingredientQuantity
        });

        _recipes.Add(recipe);

        return recipe;
    }

    private (
        Recipe CommonFire,
        Recipe RareFire,
        Recipe CommonIce,
        Recipe RareIce) AddRecipeCatalog()
    {
        var commonFire = AddRecipe(
            1, "Common Fire Rune",
            ElementType.Fire, RarityLevel.Common);

        var rareFire = AddRecipe(
            2, "Rare Fire Rune",
            ElementType.Fire, RarityLevel.Rare);

        var commonIce = AddRecipe(
            3, "Common Ice Rune",
            ElementType.Ice, RarityLevel.Common);

        var rareIce = AddRecipe(
            4, "Rare Ice Rune",
            ElementType.Ice, RarityLevel.Rare);

        return (commonFire, rareFire, commonIce, rareIce);
    }

    private void SupplyIngredients(Recipe recipe, int quantity)
    {
        foreach (var requirement in recipe.Ingredients)
            _player.AddIngredient(requirement.Ingredient, quantity);
    }

    private void SupplyRequiredIngredients(Recipe recipe)
    {
        foreach (var requirement in recipe.Ingredients)
        {
            _player.AddIngredient(
                requirement.Ingredient, requirement.Quantity);
        }
    }

    private void QueueMenuChoices(params int[] choices)
    {
        foreach (var choice in choices)
            _menuChoices.Enqueue(choice);
    }

    private void RunMenu()
    {
        _menu.RecipeMainMenu(_player);

        Assert.AreEqual(0, _menuChoices.Count,
            "Not all scripted recipe menu choices were used.");
    }

    private void Browse()
    {
        QueueMenuChoices(1, 0);
    }

    private void BrowseCraftable()
    {
        QueueMenuChoices(2, 0);
    }

    private void SearchByName(string? searchTerm)
    {
        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Returns(searchTerm);

        // Find Recipes -> Search by Name -> Back -> Back.
        QueueMenuChoices(3, 1, 0, 0);
    }

    private void FilterByElement(ElementType? element)
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Returns(element);

        // Find Recipes -> Filter by Element -> Back -> Back.
        QueueMenuChoices(3, 2, 0, 0);
    }

    private void FilterByRarity(RarityLevel? rarity)
    {
        _input.Setup(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Returns(rarity);

        // Find Recipes -> Filter by Rarity -> Back -> Back.
        QueueMenuChoices(3, 3, 0, 0);
    }

    private bool HasMessage(string fragment) =>
        _messages.Any(message =>
            message.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private RecipeView AssertSingleView(
        string expectedHeading,
        params Recipe[] expectedRecipes)
    {
        Assert.AreEqual(1, _views.Count,
            "Expected exactly one recipe viewer invocation.");

        var view = _views.Single();

        Assert.AreEqual(expectedHeading, view.Heading);

        CollectionAssert.AreEqual(
            expectedRecipes, view.Recipes.ToArray());

        Assert.IsNotNull(view.Formatter);
        Assert.IsNotNull(view.ColorSelector);

        return view;
    }

    private void AssertNoViewer()
    {
        Assert.AreEqual(0, _views.Count);

        _input.Verify(i => i.Viewer(
            It.IsAny<List<Recipe>>(),
            It.IsAny<Func<Recipe, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Recipe, ConsoleColor>?>()),
            Times.Never());
    }

    private void AssertNoRecipeRetrieval()
    {
        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Never());
    }

    private void AssertNoSearchInput()
    {
        _input.Verify(i => i.ReadOptionalString(
            It.IsAny<string>(), It.IsAny<string[]?>()),
            Times.Never());

        _input.Verify(i => i.GetOptionalEnumChoice<ElementType>(
            It.IsAny<string>()), Times.Never());

        _input.Verify(i => i.GetOptionalEnumChoice<RarityLevel>(
            It.IsAny<string>()), Times.Never());
    }

    private List<string> GetMenuRows()
    {
        return _messages
            .Where(message =>
            {
                var separator = message.IndexOf(". ", StringComparison.Ordinal);

                return separator > 0 &&
                       int.TryParse(message[..separator], out _);
            })
            .ToList();
    }

    #endregion

    #region Constructor and Argument Validation

    [TestMethod]
    public void Constructor_NullRecipeDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new RecipeMenu(null!, _input.Object, _output.Object));

        Assert.AreEqual("recipeDao", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new RecipeMenu(_recipeDao.Object, null!, _output.Object));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new RecipeMenu(_recipeDao.Object, _input.Object, null!));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void RecipeMainMenu_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _menu.RecipeMainMenu(null!));

        Assert.AreEqual("player", exception.ParamName);

        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _recipeDao.VerifyNoOtherCalls();
    }

    #endregion

    #region Menu Presentation and Navigation

    [TestMethod]
    public void RecipeMainMenu_DisplaysStandardMenu()
    {
        QueueMenuChoices(0);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            MainMenuHeading, ConsoleColor.Cyan), Times.Once());

        CollectionAssert.AreEqual(new[]
        {
            "1. Browse Recipes",
            "2. Craftable Recipes",
            "3. Find Recipes",
            "0. Back"
        }, GetMenuRows().ToArray());

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());

        AssertNoRecipeRetrieval();
        AssertNoViewer();
    }

    [TestMethod]
    public void RecipeMainMenu_Back_ReturnsWithoutLoadingRecipes()
    {
        QueueMenuChoices(0);

        RunMenu();

        AssertNoRecipeRetrieval();
        AssertNoViewer();
        AssertNoSearchInput();

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());

        _input.VerifyNoOtherCalls();
        _recipeDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void RecipeMainMenu_DoesNotUseLegacyMenuInput()
    {
        QueueMenuChoices(0);

        RunMenu();

        _input.Verify(i => i.ReadInt(
            It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()),
            Times.Never());

        _input.Verify(i => i.ReadMenuChoice(
            It.IsAny<int>(), false), Times.Never());

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());
    }

    [TestMethod]
    public void FindRecipes_DisplaysStandardSearchAndFilterMenu()
    {
        QueueMenuChoices(3, 0, 0);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Once());

        CollectionAssert.AreEqual(new[]
        {
            "1. Browse Recipes",
            "2. Craftable Recipes",
            "3. Find Recipes",
            "0. Back",

            "1. Search by Name",
            "2. Filter by Element",
            "3. Filter by Rarity",
            "0. Back",

            "1. Browse Recipes",
            "2. Craftable Recipes",
            "3. Find Recipes",
            "0. Back"
        }, GetMenuRows().ToArray());

        AssertNoRecipeRetrieval();
        AssertNoViewer();
        AssertNoSearchInput();
    }

    [TestMethod]
    public void FindRecipes_Back_ReturnsToRecipeMainMenu()
    {
        QueueMenuChoices(3, 0, 0);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            MainMenuHeading, ConsoleColor.Cyan), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Exactly(3));

        AssertNoRecipeRetrieval();
        AssertNoViewer();
    }

    [TestMethod]
    public void FindRecipes_BackThenBrowse_DisplaysAvailableRecipes()
    {
        var recipe = AddRecipe(1, "Fire Rune");

        QueueMenuChoices(3, 0, 1, 0);

        RunMenu();

        AssertSingleView("Browse Recipes", recipe);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            MainMenuHeading, ConsoleColor.Cyan), Times.Exactly(3));
    }

    #endregion

    #region Recipe Browsing

    [TestMethod]
    public void BrowseRecipes_DisplaysAllRecipes()
    {
        var catalog = AddRecipeCatalog();

        Browse();

        RunMenu();

        AssertSingleView(
            "Browse Recipes",
            catalog.CommonFire,
            catalog.RareFire,
            catalog.CommonIce,
            catalog.RareIce);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        AssertNoSearchInput();
    }

    [TestMethod]
    public void BrowseRecipes_NoRecipes_DisplaysFeedback()
    {
        Browse();

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nNo recipes are available.",
            ConsoleColor.Yellow), Times.Once());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        AssertNoViewer();
    }

    [TestMethod]
    public void BrowseRecipes_InsufficientIngredients_StillDisplaysRecipes()
    {
        var recipe = AddRecipe(
            1, "Unavailable Fire Rune", ingredientQuantity: 5);

        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);

        Browse();

        RunMenu();

        AssertSingleView("Browse Recipes", recipe);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());
    }

    [TestMethod]
    public void BrowseRecipes_ViewerReturns_DisplaysMainMenuAgain()
    {
        var recipe = AddRecipe(1, "Fire Rune");

        Browse();

        RunMenu();

        AssertSingleView("Browse Recipes", recipe);

        _output.Verify(o => o.WriteLine(
            MainMenuHeading, ConsoleColor.Cyan), Times.Exactly(2));

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Exactly(2));
    }

    [TestMethod]
    public void BrowseCraftableRecipes_OnlyDisplaysCraftableRecipes()
    {
        var catalog = AddRecipeCatalog();

        SupplyRequiredIngredients(catalog.CommonFire);
        SupplyRequiredIngredients(catalog.RareIce);

        // One ingredient short of crafting the Common Ice Rune.
        SupplyIngredients(catalog.CommonIce, 1);

        BrowseCraftable();

        RunMenu();

        AssertSingleView(
            "Craftable Recipes",
            catalog.CommonFire,
            catalog.RareIce);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());
    }

    [TestMethod]
    public void BrowseCraftableRecipes_NoCraftableRecipes_DisplaysFeedback()
    {
        AddRecipeCatalog();

        BrowseCraftable();

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nYou do not currently have enough ingredients to craft any available recipe.",
            ConsoleColor.Yellow), Times.Once());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        AssertNoViewer();
    }

    [TestMethod]
    public void BrowseCraftableRecipes_ExactRequiredQuantity_IncludesRecipe()
    {
        var recipe = AddRecipe(
            1, "Fire Rune", ingredientQuantity: 3);

        SupplyIngredients(recipe, 3);

        BrowseCraftable();

        RunMenu();

        AssertSingleView("Craftable Recipes", recipe);

        Assert.AreEqual(3,
            _player.Inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    public void BrowseCraftableRecipes_OneIngredientShort_ExcludesRecipe()
    {
        var recipe = AddRecipe(
            1, "Fire Rune", ingredientQuantity: 3);

        SupplyIngredients(recipe, 2);

        BrowseCraftable();

        RunMenu();

        AssertNoViewer();

        Assert.AreEqual(2,
            _player.Inventory.Ingredients.Single().Quantity);

        Assert.IsTrue(HasMessage(
            "not currently have enough ingredients"));
    }

    [TestMethod]
    public void BrowseCraftableRecipes_MultipleRequirements_MissingOneRequirementExcludesRecipe()
    {
        var recipe = AddRecipe(
            1, "Fire Rune", ingredientQuantity: 2);

        var additionalIngredient = new Ingredient
        {
            Id = 999,
            Name = "Additional Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Common
        };

        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = 1000,
            RecipeId = recipe.Id,
            Recipe = recipe,
            IngredientId = additionalIngredient.Id,
            Ingredient = additionalIngredient,
            Quantity = 1
        });

        _player.AddIngredient(
            recipe.Ingredients.First().Ingredient, 10);

        BrowseCraftable();

        RunMenu();

        AssertNoViewer();

        Assert.IsTrue(HasMessage(
            "not currently have enough ingredients"));
    }

    [TestMethod]
    public void BrowseCraftableRecipes_SharedIngredients_EvaluatesEachRecipeIndependently()
    {
        var sharedIngredient = new Ingredient
        {
            Id = 500,
            Name = "Shared Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Common
        };

        var first = AddRecipe(
            1, "First Rune",
            ingredientQuantity: 2,
            ingredient: sharedIngredient);

        var second = AddRecipe(
            2, "Second Rune",
            ingredientQuantity: 2,
            ingredient: sharedIngredient);

        _player.AddIngredient(sharedIngredient, 2);

        BrowseCraftable();

        RunMenu();

        // Both recipes are individually craftable. Browsing one recipe
        // must not reserve ingredients or reduce the availability of another.
        AssertSingleView("Craftable Recipes", first, second);

        Assert.AreEqual(2,
            _player.Inventory.Ingredients.Single().Quantity);
    }

    #endregion

    #region Recipe Display Formatting

    [TestMethod]
    public void DisplayRecipes_PreservesIngredientAvailability()
    {
        var available = AddRecipe(
            1, "Available Fire Rune", ingredientQuantity: 3);

        var unavailable = AddRecipe(
            2, "Unavailable Ice Rune",
            element: ElementType.Ice,
            ingredientQuantity: 5);

        SupplyIngredients(available, 4);
        SupplyIngredients(unavailable, 2);

        Browse();

        RunMenu();

        var view = AssertSingleView(
            "Browse Recipes", available, unavailable);

        foreach (var recipe in view.Recipes)
        {
            var expected = ColorfulToStringHelper.RecipeToString(
                recipe, _player.Inventory.Ingredients);

            var actual = view.Formatter(recipe);

            Assert.AreEqual(expected, actual);

            foreach (var requirement in recipe.Ingredients)
            {
                StringAssert.Contains(
                    actual, requirement.Ingredient.Name);
            }
        }

        Assert.AreEqual(4, _player.Inventory.Ingredients.Single(i =>
            i.IngredientId == available.Ingredients.Single().IngredientId).Quantity);

        Assert.AreEqual(2, _player.Inventory.Ingredients.Single(i =>
            i.IngredientId == unavailable.Ingredients.Single().IngredientId).Quantity);
    }

    [TestMethod]
    public void DisplayRecipes_UsesRecipeRarityColors()
    {
        var common = AddRecipe(
            1, "Common Rune", rarity: RarityLevel.Common);

        var uncommon = AddRecipe(
            2, "Uncommon Rune", rarity: RarityLevel.Uncommon);

        var rare = AddRecipe(
            3, "Rare Rune", rarity: RarityLevel.Rare);

        var mythic = AddRecipe(
            4, "Mythic Rune", rarity: RarityLevel.Mythic);

        Browse();

        RunMenu();

        var view = AssertSingleView(
            "Browse Recipes", common, uncommon, rare, mythic);

        Assert.IsNotNull(view.ColorSelector);

        foreach (var recipe in view.Recipes)
        {
            Assert.AreEqual(
                ColorfulToStringHelper.GetRarityColor(recipe.Rune.Rarity),
                view.ColorSelector(recipe),
                $"Incorrect display color for {recipe.Name}.");
        }
    }

    [TestMethod]
    public void DisplayRecipes_SearchResults_UseSameFormatterAndRarityColorsAsBrowsing()
    {
        var catalog = AddRecipeCatalog();

        SupplyRequiredIngredients(catalog.CommonFire);

        SearchByName("Fire");

        RunMenu();

        var view = AssertSingleView(
            "Recipes Matching [Fire]",
            catalog.CommonFire,
            catalog.RareFire);

        foreach (var recipe in view.Recipes)
        {
            Assert.AreEqual(
                ColorfulToStringHelper.RecipeToString(
                    recipe, _player.Inventory.Ingredients),
                view.Formatter(recipe));

            Assert.AreEqual(
                ColorfulToStringHelper.GetRarityColor(recipe.Rune.Rarity),
                view.ColorSelector!(recipe));
        }
    }

    #endregion

    #region Recipe Name Search

    [TestMethod]
    public void SearchByName_PartialMatch_DisplaysMatchingRecipes()
    {
        var catalog = AddRecipeCatalog();

        SearchByName("Fire");

        RunMenu();

        AssertSingleView(
            "Recipes Matching [Fire]",
            catalog.CommonFire,
            catalog.RareFire);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _input.Verify(i => i.ReadOptionalString(NameSearchPrompt, null),
            Times.Once());
    }

    [DataTestMethod]
    [DataRow("fire")]
    [DataRow("FIRE")]
    [DataRow("FiRe")]
    public void SearchByName_IgnoresCase(string searchTerm)
    {
        var catalog = AddRecipeCatalog();

        SearchByName(searchTerm);

        RunMenu();

        AssertSingleView(
            $"Recipes Matching [{searchTerm}]",
            catalog.CommonFire,
            catalog.RareFire);
    }

    [DataTestMethod]
    [DataRow(" Fire")]
    [DataRow("Fire ")]
    [DataRow("  Fire  ")]
    [DataRow("\tFire\t")]
    public void SearchByName_TrimsWhitespace(string searchTerm)
    {
        var catalog = AddRecipeCatalog();

        SearchByName(searchTerm);

        RunMenu();

        AssertSingleView(
            "Recipes Matching [Fire]",
            catalog.CommonFire,
            catalog.RareFire);
    }

    [TestMethod]
    public void SearchByName_ExactMatch_DisplaysOnlyMatchingRecipe()
    {
        var catalog = AddRecipeCatalog();

        SearchByName("Rare Ice Rune");

        RunMenu();

        AssertSingleView(
            "Recipes Matching [Rare Ice Rune]",
            catalog.RareIce);
    }

    [TestMethod]
    public void SearchByName_NoMatches_DisplaysFeedback()
    {
        AddRecipeCatalog();

        SearchByName("Nonexistent");

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nNo recipes found matching [Nonexistent].",
            ConsoleColor.Yellow), Times.Once());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        AssertNoViewer();
    }

    [TestMethod]
    public void SearchByName_Cancelled_DoesNotRetrieveRecipes()
    {
        AddRecipeCatalog();

        SearchByName(null);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nRecipe search cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoRecipeRetrieval();
        AssertNoViewer();

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Exactly(2));
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("     ")]
    [DataRow("\t")]
    [DataRow("\r\n")]
    public void SearchByName_Whitespace_DoesNotRetrieveRecipes(string searchTerm)
    {
        AddRecipeCatalog();

        SearchByName(searchTerm);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nRecipe search cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoRecipeRetrieval();
        AssertNoViewer();
    }

    [TestMethod]
    public void SearchByName_EmptyCatalog_DisplaysNoMatches()
    {
        SearchByName("Fire");

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nNo recipes found matching [Fire].",
            ConsoleColor.Yellow), Times.Once());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        AssertNoViewer();
    }

    #endregion

    #region Element Filtering

    [TestMethod]
    public void FilterByElement_OnlyDisplaysMatchingElement()
    {
        var catalog = AddRecipeCatalog();

        FilterByElement(ElementType.Fire);

        RunMenu();

        AssertSingleView(
            "Fire Recipes",
            catalog.CommonFire,
            catalog.RareFire);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _input.Verify(i => i.GetOptionalEnumChoice<ElementType>(
            ElementFilterPrompt), Times.Once());
    }

    [TestMethod]
    public void FilterByElement_NoMatches_DisplaysFeedback()
    {
        AddRecipe(1, "Fire Rune", element: ElementType.Fire);

        FilterByElement(ElementType.Ice);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nNo recipes found for element [Ice].",
            ConsoleColor.Yellow), Times.Once());

        AssertNoViewer();

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());
    }

    [TestMethod]
    public void FilterByElement_Cancelled_DoesNotRetrieveRecipes()
    {
        AddRecipeCatalog();

        FilterByElement(null);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nElement filtering cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoRecipeRetrieval();
        AssertNoViewer();

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Exactly(2));
    }

    [TestMethod]
    public void FilterByElement_DoesNotExcludeUncraftableRecipes()
    {
        var catalog = AddRecipeCatalog();

        SupplyRequiredIngredients(catalog.CommonFire);

        FilterByElement(ElementType.Fire);

        RunMenu();

        AssertSingleView(
            "Fire Recipes",
            catalog.CommonFire,
            catalog.RareFire);
    }

    #endregion

    #region Rarity Filtering

    [TestMethod]
    public void FilterByRarity_OnlyDisplaysMatchingRarity()
    {
        var catalog = AddRecipeCatalog();

        FilterByRarity(RarityLevel.Rare);

        RunMenu();

        AssertSingleView(
            "Rare Recipes",
            catalog.RareFire,
            catalog.RareIce);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _input.Verify(i => i.GetOptionalEnumChoice<RarityLevel>(
            RarityFilterPrompt), Times.Once());
    }

    [TestMethod]
    public void FilterByRarity_NoMatches_DisplaysFeedback()
    {
        AddRecipeCatalog();

        FilterByRarity(RarityLevel.Mythic);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nNo recipes found for rarity [Mythic].",
            ConsoleColor.Yellow), Times.Once());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        AssertNoViewer();
    }

    [TestMethod]
    public void FilterByRarity_Cancelled_DoesNotRetrieveRecipes()
    {
        AddRecipeCatalog();

        FilterByRarity(null);

        RunMenu();

        _output.Verify(o => o.WriteLine(
            "\nRarity filtering cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoRecipeRetrieval();
        AssertNoViewer();

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Exactly(2));
    }

    [TestMethod]
    public void FilterByRarity_DoesNotExcludeUncraftableRecipes()
    {
        var catalog = AddRecipeCatalog();

        SupplyRequiredIngredients(catalog.RareFire);

        FilterByRarity(RarityLevel.Rare);

        RunMenu();

        AssertSingleView(
            "Rare Recipes",
            catalog.RareFire,
            catalog.RareIce);
    }

    #endregion

    #region Repeated Navigation and Cancellation Recovery

    [TestMethod]
    public void FindRecipes_MultipleSearches_ReturnsToSearchMenu()
    {
        var catalog = AddRecipeCatalog();

        _input.SetupSequence(i => i.ReadOptionalString(
                NameSearchPrompt, null))
            .Returns("Fire")
            .Returns("Ice")
            .Throws(new AssertFailedException(
                "Unexpected additional recipe name search."));

        // Open Find Recipes, search twice, return, and leave.
        QueueMenuChoices(3, 1, 1, 0, 0);

        RunMenu();

        Assert.AreEqual(2, _views.Count);

        Assert.AreEqual("Recipes Matching [Fire]", _views[0].Heading);

        CollectionAssert.AreEqual(
            new[] { catalog.CommonFire, catalog.RareFire },
            _views[0].Recipes.ToArray());

        Assert.AreEqual("Recipes Matching [Ice]", _views[1].Heading);

        CollectionAssert.AreEqual(
            new[] { catalog.CommonIce, catalog.RareIce },
            _views[1].Recipes.ToArray());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            FindMenuHeading, ConsoleColor.Cyan), Times.Exactly(3));

        _output.Verify(o => o.WriteLine(
            MainMenuHeading, ConsoleColor.Cyan), Times.Exactly(2));
    }

    [TestMethod]
    public void FindRecipes_CancelledThenRetried_DisplaysMatchingRecipes()
    {
        var catalog = AddRecipeCatalog();

        var searches = 0;

        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Returns(() =>
            {
                searches++;

                if (searches == 1)
                    return null;

                if (searches == 2)
                {
                    AssertNoRecipeRetrieval();
                    AssertNoViewer();

                    return "Fire";
                }

                throw new AssertFailedException(
                    "Unexpected additional name search.");
            });

        QueueMenuChoices(3, 1, 1, 0, 0);

        RunMenu();

        Assert.AreEqual(2, searches);

        AssertSingleView(
            "Recipes Matching [Fire]",
            catalog.CommonFire,
            catalog.RareFire);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nRecipe search cancelled.",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void FindRecipes_ElementFilterCancelledThenRetried_DisplaysMatchingRecipes()
    {
        var catalog = AddRecipeCatalog();

        _input.SetupSequence(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Returns((ElementType?)null)
            .Returns(ElementType.Ice)
            .Throws(new AssertFailedException(
                "Unexpected additional element filter."));

        QueueMenuChoices(3, 2, 2, 0, 0);

        RunMenu();

        AssertSingleView(
            "Ice Recipes",
            catalog.CommonIce,
            catalog.RareIce);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nElement filtering cancelled.",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void FindRecipes_RarityFilterCancelledThenRetried_DisplaysMatchingRecipes()
    {
        var catalog = AddRecipeCatalog();

        _input.SetupSequence(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Returns((RarityLevel?)null)
            .Returns(RarityLevel.Rare)
            .Throws(new AssertFailedException(
                "Unexpected additional rarity filter."));

        QueueMenuChoices(3, 3, 3, 0, 0);

        RunMenu();

        AssertSingleView(
            "Rare Recipes",
            catalog.RareFire,
            catalog.RareIce);

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nRarity filtering cancelled.",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void FindRecipes_SwitchingSearchCriteria_DoesNotCarryOverPreviousFilter()
    {
        var catalog = AddRecipeCatalog();

        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Returns("Fire");

        _input.Setup(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Returns(ElementType.Ice);

        _input.Setup(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Returns(RarityLevel.Rare);

        // Search by name, filter by element, then filter by rarity.
        QueueMenuChoices(3, 1, 2, 3, 0, 0);

        RunMenu();

        Assert.AreEqual(3, _views.Count);

        CollectionAssert.AreEqual(
            new[] { catalog.CommonFire, catalog.RareFire },
            _views[0].Recipes.ToArray());

        CollectionAssert.AreEqual(
            new[] { catalog.CommonIce, catalog.RareIce },
            _views[1].Recipes.ToArray());

        CollectionAssert.AreEqual(
            new[] { catalog.RareFire, catalog.RareIce },
            _views[2].Recipes.ToArray());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Exactly(3));
    }

    [TestMethod]
    public void RecipeMainMenu_BrowseThenCraftable_RetrievesCatalogForEachOperation()
    {
        var catalog = AddRecipeCatalog();

        SupplyRequiredIngredients(catalog.CommonFire);

        QueueMenuChoices(1, 2, 0);

        RunMenu();

        Assert.AreEqual(2, _views.Count);

        CollectionAssert.AreEqual(
            _recipes.ToArray(),
            _views[0].Recipes.ToArray());

        CollectionAssert.AreEqual(
            new[] { catalog.CommonFire },
            _views[1].Recipes.ToArray());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Exactly(2));
    }

    [TestMethod]
    public void BrowseCraftableRecipes_InventoryChangesBetweenViews_ReevaluatesAvailability()
    {
        var recipe = AddRecipe(
            1, "Fire Rune", ingredientQuantity: 2);

        SupplyIngredients(recipe, 1);

        var requests = 0;

        // Simulate an inventory change between recipe browsing operations.
        _recipeDao.Setup(d => d.GetAllRecipes())
            .Returns(() =>
            {
                requests++;

                if (requests == 2)
                    SupplyIngredients(recipe, 1);

                return _recipes.ToList();
            });

        QueueMenuChoices(2, 2, 0);

        RunMenu();

        Assert.AreEqual(2, requests);

        AssertSingleView("Craftable Recipes", recipe);

        _output.Verify(o => o.WriteLine(
            "\nYou do not currently have enough ingredients to craft any available recipe.",
            ConsoleColor.Yellow), Times.Once());

        Assert.AreEqual(2,
            _player.Inventory.Ingredients.Single().Quantity);
    }

    #endregion

    #region Player Inventory and Catalog Integrity

    [TestMethod]
    public void RecipeMainMenu_Browsing_DoesNotModifyPlayerInventory()
    {
        var catalog = AddRecipeCatalog();

        SupplyRequiredIngredients(catalog.CommonFire);
        SupplyIngredients(catalog.RareFire, 1);

        _player.AddRune(catalog.CommonFire.Rune, 1);
        _player.AddRune(catalog.CommonFire.Rune, 2);

        var weapon = new Weapon
        {
            Id = 501,
            Name = "Existing Sword",
            RequiredLevel = 1,
            Weight = 1m,
            Value = 20m,
            Durability = 10,
            AttackPower = 5,
            DamageType = DamageType.Martial
        };

        _player.Inventory.AddItem(weapon);

        var inventory = _player.Inventory;
        var originalGold = inventory.Gold;
        var originalLevel = _player.Level;
        var originalItems = inventory.Items.ToArray();

        var originalIngredients = inventory.Ingredients
            .Select(i => (Entry: i, i.IngredientId, i.Quantity))
            .ToArray();

        var originalRunes = inventory.Runes
            .Select(r => (Entry: r, r.RuneId, r.Tier, r.Quantity))
            .ToArray();

        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Returns("Fire");

        _input.Setup(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Returns(ElementType.Ice);

        _input.Setup(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Returns(RarityLevel.Rare);

        // Exercise every browsing, searching, and filtering operation.
        QueueMenuChoices(
            1,       // Browse Recipes.
            2,       // Craftable Recipes.
            3,       // Find Recipes.
            1,       // Search by Name.
            2,       // Filter by Element.
            3,       // Filter by Rarity.
            0,       // Return to recipe main menu.
            0);      // Leave.

        RunMenu();

        Assert.AreEqual(5, _views.Count);

        // Exercise each display delegate as well.
        foreach (var view in _views)
        {
            foreach (var recipe in view.Recipes)
            {
                _ = view.Formatter(recipe);
                _ = view.ColorSelector!(recipe);
            }
        }

        Assert.AreSame(inventory, _player.Inventory);

        Assert.AreEqual(originalGold, inventory.Gold);
        Assert.AreEqual(originalLevel, _player.Level);

        CollectionAssert.AreEqual(
            originalItems, inventory.Items.ToArray());

        Assert.AreEqual(
            originalIngredients.Length, inventory.Ingredients.Count);

        foreach (var original in originalIngredients)
        {
            var current = inventory.Ingredients.Single(i =>
                i.IngredientId == original.IngredientId);

            Assert.AreSame(original.Entry, current);
            Assert.AreEqual(original.Quantity, current.Quantity);
        }

        Assert.AreEqual(originalRunes.Length, inventory.Runes.Count);

        foreach (var original in originalRunes)
        {
            var current = inventory.Runes.Single(r =>
                r.RuneId == original.RuneId &&
                r.Tier == original.Tier);

            Assert.AreSame(original.Entry, current);
            Assert.AreEqual(original.Quantity, current.Quantity);
        }

        Assert.AreSame(weapon, inventory.Items.Single());

        Assert.AreEqual(10, weapon.Durability);
        Assert.AreEqual(5, weapon.AttackPower);

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never());

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Exactly(5));

        _recipeDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void RecipeMainMenu_Filtering_DoesNotModifyOriginalCatalog()
    {
        AddRecipeCatalog();

        var originalCatalog = _recipes.ToArray();

        var originalRequirements = _recipes
            .SelectMany(r => r.Ingredients)
            .Select(i => (Entry: i, i.Quantity))
            .ToArray();

        // Return the actual list rather than a defensive copy to verify
        // that filtering does not mutate the DAO's supplied collection.
        _recipeDao.Setup(d => d.GetAllRecipes())
            .Returns(_recipes);

        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Returns("Fire");

        _input.Setup(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Returns(ElementType.Ice);

        _input.Setup(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Returns(RarityLevel.Rare);

        QueueMenuChoices(3, 1, 2, 3, 0, 1, 0);

        RunMenu();

        Assert.AreEqual(4, _views.Count);

        CollectionAssert.AreEqual(
            originalCatalog, _recipes.ToArray());

        CollectionAssert.AreEqual(
            originalCatalog, _views.Last().Recipes.ToArray());

        foreach (var requirement in originalRequirements)
            Assert.AreEqual(requirement.Quantity, requirement.Entry.Quantity);

        Assert.AreEqual(4, _recipes.Count);
    }

    #endregion

    #region Exception Propagation

    [TestMethod]
    public void RecipeMainMenu_RecipeDaoThrows_PropagatesException()
    {
        var error = new InvalidOperationException(
            "Unable to load recipes.");

        _recipeDao.Setup(d => d.GetAllRecipes())
            .Throws(error);

        QueueMenuChoices(1);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        Assert.AreEqual(0, _menuChoices.Count);

        AssertNoViewer();

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());
    }

    [TestMethod]
    public void BrowseCraftableRecipes_RecipeDaoThrows_PropagatesException()
    {
        var error = new InvalidOperationException(
            "Unable to load craftable recipes.");

        _recipeDao.Setup(d => d.GetAllRecipes())
            .Throws(error);

        QueueMenuChoices(2);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        AssertNoViewer();

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void FindRecipes_RecipeDaoThrows_PropagatesException(int searchOption)
    {
        var error = new InvalidOperationException(
            "Unable to load recipe search results.");

        _recipeDao.Setup(d => d.GetAllRecipes())
            .Throws(error);

        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Returns("Fire");

        _input.Setup(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Returns(ElementType.Fire);

        _input.Setup(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Returns(RarityLevel.Common);

        QueueMenuChoices(3, searchOption);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        AssertNoViewer();

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());
    }

    [TestMethod]
    public void SearchByName_InputThrows_DoesNotRetrieveRecipes()
    {
        var error = new InvalidOperationException(
            "Recipe search input failed.");

        _input.Setup(i => i.ReadOptionalString(NameSearchPrompt, null))
            .Throws(error);

        QueueMenuChoices(3, 1);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        AssertNoRecipeRetrieval();
        AssertNoViewer();
    }

    [TestMethod]
    public void FilterByElement_InputThrows_DoesNotRetrieveRecipes()
    {
        var error = new InvalidOperationException(
            "Element filter input failed.");

        _input.Setup(i => i.GetOptionalEnumChoice<ElementType>(
                ElementFilterPrompt))
            .Throws(error);

        QueueMenuChoices(3, 2);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        AssertNoRecipeRetrieval();
        AssertNoViewer();
    }

    [TestMethod]
    public void FilterByRarity_InputThrows_DoesNotRetrieveRecipes()
    {
        var error = new InvalidOperationException(
            "Rarity filter input failed.");

        _input.Setup(i => i.GetOptionalEnumChoice<RarityLevel>(
                RarityFilterPrompt))
            .Throws(error);

        QueueMenuChoices(3, 3);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        AssertNoRecipeRetrieval();
        AssertNoViewer();
    }

    [TestMethod]
    public void BrowseRecipes_ViewerThrows_PropagatesOriginalException()
    {
        AddRecipe(1, "Fire Rune");

        var error = new InvalidOperationException(
            "Recipe viewer failed.");

        _input.Setup(i => i.Viewer(
                It.IsAny<List<Recipe>>(),
                It.IsAny<Func<Recipe, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Throws(error);

        QueueMenuChoices(1);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(RunMenu));

        _recipeDao.Verify(d => d.GetAllRecipes(), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());

        Assert.AreEqual(0, _views.Count);
    }

    #endregion
}