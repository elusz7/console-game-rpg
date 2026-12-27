using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class AdminMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;

    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IInventoryDao> _inventoryDao = null!;
    private Mock<IItemDao> _itemDao = null!;
    private Mock<IRoomDao> _roomDao = null!;
    private Mock<IMonsterDao> _monsterDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private Mock<ISkillDao> _skillDao = null!;

    private Mock<IMapManager> _mapManager = null!;
    private Mock<IMapHelper> _mapHelper = null!;

    private PlayerMenu _playerMenu = null!;
    private InventoryMenu _inventoryMenu = null!;
    private RoomMenu _roomMenu = null!;
    private MonsterMenu _monsterMenu = null!;
    private ArchetypeMenu _archetypeMenu = null!;
    private SkillMenu _skillMenu = null!;

    private ServiceProvider _services = null!;
    private AdminMenu _menu = null!;

    private Dictionary<int, Mock<IInputManager>> _submenuInputs = null!;
    private List<int> _visitedCategories = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new(MockBehavior.Strict);
        _output = new();

        _playerDao = new(MockBehavior.Strict);
        _inventoryDao = new(MockBehavior.Strict);
        _itemDao = new(MockBehavior.Strict);
        _roomDao = new(MockBehavior.Strict);
        _monsterDao = new(MockBehavior.Strict);
        _archetypeDao = new(MockBehavior.Strict);
        _skillDao = new(MockBehavior.Strict);

        _mapManager = new(MockBehavior.Strict);
        _mapHelper = new(MockBehavior.Strict);

        _submenuInputs = [];
        _visitedCategories = [];

        _services = new ServiceCollection()
            .AddSingleton(_input.Object)
            .AddSingleton(_output.Object)
            .AddSingleton(_playerDao.Object)
            .AddSingleton(_inventoryDao.Object)
            .AddSingleton(_itemDao.Object)
            .AddSingleton(_roomDao.Object)
            .AddSingleton(_monsterDao.Object)
            .AddSingleton(_archetypeDao.Object)
            .AddSingleton(_skillDao.Object)
            .AddSingleton(_mapManager.Object)
            .AddSingleton(_mapHelper.Object)
            .AddTransient<PlayerManagement>()
            .AddTransient<InventoryManagement>()
            .AddTransient<ItemManagement>()
            .AddTransient<RoomManagement>()
            .AddTransient<RoomConnectionManagement>()
            .AddTransient<MonsterManagement>()
            .AddTransient<ArchetypeManagement>()
            .AddTransient<SkillManagement>()
            .BuildServiceProvider();

        _playerMenu = CreateSubmenu<PlayerMenu>(1);
        _inventoryMenu = CreateSubmenu<InventoryMenu>(2);
        _roomMenu = CreateSubmenu<RoomMenu>(3);
        _monsterMenu = CreateSubmenu<MonsterMenu>(4);
        _archetypeMenu = CreateSubmenu<ArchetypeMenu>(5);
        _skillMenu = CreateSubmenu<SkillMenu>(6);

        _menu = new AdminMenu(
            _input.Object,
            _output.Object,
            _playerMenu,
            _inventoryMenu,
            _roomMenu,
            _monsterMenu,
            _archetypeMenu,
            _skillMenu);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _services.Dispose();
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("playerMenu")]
    [DataRow("inventoryMenu")]
    [DataRow("roomMenu")]
    [DataRow("monsterMenu")]
    [DataRow("archetypeMenu")]
    [DataRow("skillMenu")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new AdminMenu(
                parameter == "inputManager" ? null! : _input.Object,
                parameter == "outputManager" ? null! : _output.Object,
                parameter == "playerMenu" ? null! : _playerMenu,
                parameter == "inventoryMenu" ? null! : _inventoryMenu,
                parameter == "roomMenu" ? null! : _roomMenu,
                parameter == "monsterMenu" ? null! : _monsterMenu,
                parameter == "archetypeMenu" ? null! : _archetypeMenu,
                parameter == "skillMenu" ? null! : _skillMenu));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Menu Display and Navigation

    [TestMethod]
    public void AdminMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);
        VerifyVisitedCategories();

        _output.Verify(o => o.Clear(), Times.Exactly(2));

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_DisplaysAvailableCategories()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyMessage("1. Player Management");
        VerifyMessage("2. Item and Inventory Management");
        VerifyMessage("3. Room Management");
        VerifyMessage("4. Monster Management");
        VerifyMessage("5. Archetype Management");
        VerifyMessage("6. Skill Management");
        VerifyMessage("0. Return to Main Menu");

        VerifyChoices(1);
        VerifyVisitedCategories();

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_DisplaysCategoriesInExpectedOrder()
    {
        // Arrange
        SetupChoices(0);

        const string expected =
            "1. Player Management"
            + "\n2. Item and Inventory Management"
            + "\n3. Room Management"
            + "\n4. Monster Management"
            + "\n5. Archetype Management"
            + "\n6. Skill Management"
            + "\n0. Return to Main Menu";

        // Act
        _menu.AdminMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            expected, It.IsAny<ConsoleColor>()), Times.Once);

        VerifyChoices(1);
        VerifyVisitedCategories();

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_UsesZeroAsReturnOption()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        _input.Verify(i => i.ReadMenuChoice(6, true), Times.Once);

        _input.Verify(i => i.ReadMenuKey(It.IsAny<int>()), Times.Never);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message =>
                message.Contains("7. Return to Main Menu")),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyMessage("0. Return to Main Menu");
        VerifyVisitedCategories();

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    #endregion

    #region Category Navigation

    [TestMethod]
    public void AdminMainMenu_PlayerManagement_ReturnsToAdminMenu()
    {
        AssertCategoryNavigation(1);
    }

    [TestMethod]
    public void AdminMainMenu_InventoryManagement_ReturnsToAdminMenu()
    {
        AssertCategoryNavigation(2);
    }

    [TestMethod]
    public void AdminMainMenu_RoomManagement_ReturnsToAdminMenu()
    {
        AssertCategoryNavigation(3);
    }

    [TestMethod]
    public void AdminMainMenu_MonsterManagement_ReturnsToAdminMenu()
    {
        AssertCategoryNavigation(4);
    }

    [TestMethod]
    public void AdminMainMenu_ArchetypeManagement_ReturnsToAdminMenu()
    {
        AssertCategoryNavigation(5);
    }

    [TestMethod]
    public void AdminMainMenu_SkillManagement_ReturnsToAdminMenu()
    {
        AssertCategoryNavigation(6);
    }

    #endregion

    #region Combined Navigation

    [TestMethod]
    public void AdminMainMenu_AllCategories_ExecutesInSelectedOrder()
    {
        // Arrange
        SetupChoices(1, 2, 3, 4, 5, 6, 0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(1, 2, 3, 4, 5, 6);

        VerifyChoices(7);
        VerifyMenuHeading(7);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_CategoriesSelectedInReverseOrder_ExecutesCorrectly()
    {
        // Arrange
        SetupChoices(6, 5, 4, 3, 2, 1, 0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(6, 5, 4, 3, 2, 1);

        VerifyChoices(7);
        VerifyMenuHeading(7);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_NonSequentialCategorySelection_ExecutesCorrectly()
    {
        // Arrange
        SetupChoices(3, 6, 1, 4, 0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(3, 6, 1, 4);

        VerifyChoices(5);
        VerifyMenuHeading(5);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void AdminMainMenu_RepeatedCategorySelection_ReturnsCorrectly(int category)
    {
        // Arrange
        SetupChoices(category, category, category, 0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(category, category, category);

        VerifyChoices(4);
        VerifyMenuHeading(4);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_CategoryRevisitedAfterOtherSelection_OpensCorrectCategory()
    {
        // Arrange
        SetupChoices(1, 3, 1, 5, 3, 0);

        // Act
        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(1, 3, 1, 5, 3);

        VerifyChoices(6);
        VerifyMenuHeading(6);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_MultipleInvocations_DoesNotRetainNavigationState()
    {
        // Arrange
        SetupChoices(1, 3, 0, 5, 6, 0);

        // Act
        _menu.AdminMainMenu();

        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            _visitedCategories.ToArray());

        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(1, 3, 5, 6);

        VerifyChoices(6);
        VerifyMenuHeading(6);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_ReturnImmediatelyThenReenter_OpensSelectedCategory()
    {
        // Arrange
        SetupChoices(0, 2, 0);

        // Act
        _menu.AdminMainMenu();

        Assert.AreEqual(0, _visitedCategories.Count);

        _menu.AdminMainMenu();

        // Assert
        VerifyVisitedCategories(2);

        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    #endregion

    #region Navigation Ordering

    [TestMethod]
    public void AdminMainMenu_SubmenuCompletesBeforeNextAdministrativeChoice()
    {
        // Arrange
        var operations = new List<string>();
        var choices = new Queue<int>([1, 3, 0]);

        _input.Setup(i => i.ReadMenuChoice(6, true))
            .Returns(() =>
            {
                if (choices.Count == 0)
                    throw new ApplicationException("Unexpected additional administrative input.");

                var choice = choices.Dequeue();
                operations.Add($"Admin:{choice}");

                return choice;
            });

        _submenuInputs[1].Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns(() =>
            {
                operations.Add("Player:Back");
                _visitedCategories.Add(1);

                return 0;
            });

        _submenuInputs[3].Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns(() =>
            {
                operations.Add("Room:Back");
                _visitedCategories.Add(3);

                return 0;
            });

        // Act
        _menu.AdminMainMenu();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "Admin:1",
                "Player:Back",
                "Admin:3",
                "Room:Back",
                "Admin:0"
            },
            operations.ToArray());

        Assert.AreEqual(0, choices.Count);

        VerifyVisitedCategories(1, 3);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_ReturnFromSubmenu_ReDisplaysAdministrativeHeading()
    {
        // Arrange
        var operations = new List<string>();
        var choices = new Queue<int>([3, 0]);

        _output.Setup(o => o.WriteLine(
                "\n=== Administration Menu ===", ConsoleColor.Cyan))
            .Callback(() => operations.Add("AdminHeading"));

        _input.Setup(i => i.ReadMenuChoice(6, true))
            .Returns(() =>
            {
                var choice = choices.Dequeue();
                operations.Add($"Admin:{choice}");

                return choice;
            });

        _submenuInputs[3].Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns(() =>
            {
                operations.Add("Room:Back");
                _visitedCategories.Add(3);

                return 0;
            });

        // Act
        _menu.AdminMainMenu();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "AdminHeading",
                "Admin:3",
                "Room:Back",
                "AdminHeading",
                "Admin:0"
            },
            operations.ToArray());

        VerifyVisitedCategories(3);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    #endregion

    #region Exception Handling

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void AdminMainMenu_UnexpectedSubmenuFailure_PropagatesException(int category)
    {
        // Arrange
        SetupChoices(category);

        var expected = new ApplicationException("Unexpected submenu failure.");

        _submenuInputs[category]
            .Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Throws(expected);

        // Act
        var actual = Assert.ThrowsException<ApplicationException>(
            () => _menu.AdminMainMenu());

        // Assert
        Assert.AreSame(expected, actual);

        VerifyChoices(1);
        VerifyMenuHeading(1);

        foreach (var (id, input) in _submenuInputs)
        {
            input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true),
                Times.Exactly(id == category ? 1 : 0));
        }

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    [TestMethod]
    public void AdminMainMenu_InputFailure_PropagatesExceptionWithoutOpeningSubmenu()
    {
        // Arrange
        var expected = new ApplicationException("Unexpected input failure.");

        _input.Setup(i => i.ReadMenuChoice(6, true))
            .Throws(expected);

        // Act
        var actual = Assert.ThrowsException<ApplicationException>(
            () => _menu.AdminMainMenu());

        // Assert
        Assert.AreSame(expected, actual);

        VerifyChoices(1);
        VerifyMenuHeading(1);
        VerifyVisitedCategories();

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    #endregion

    #region Helpers

    private TMenu CreateSubmenu<TMenu>(int category) where TMenu : class
    {
        var input = new Mock<IInputManager>(MockBehavior.Strict);

        input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns(() =>
            {
                _visitedCategories.Add(category);
                return 0;
            });

        _submenuInputs.Add(category, input);

        return ActivatorUtilities.CreateInstance<TMenu>(
            _services, input.Object, _output.Object);
    }

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(6, true));

        foreach (int choice in choices)
            sequence.Returns(choice);

        sequence.Throws(
            new ApplicationException("Unexpected additional administrative menu input."));
    }

    private void AssertCategoryNavigation(int category)
    {
        SetupChoices(category, 0);

        _menu.AdminMainMenu();

        VerifyVisitedCategories(category);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoDataAccess();
        VerifyNoUnexpectedInputCalls();
    }

    private void VerifyVisitedCategories(params int[] expected)
    {
        CollectionAssert.AreEqual(
            expected,
            _visitedCategories.ToArray(),
            "Administrative submenus should open in the selected order.");

        foreach (var (category, input) in _submenuInputs)
        {
            int expectedCount = expected.Count(c => c == category);

            input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true),
                Times.Exactly(expectedCount));
        }
    }

    private void VerifyChoices(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(6, true), Times.Exactly(count));
    }

    private void VerifyMenuHeading(int count)
    {
        _output.Verify(o => o.WriteLine(
            "\n=== Administration Menu ===",
            ConsoleColor.Cyan), Times.Exactly(count));
    }

    private void VerifyMessage(string expected, int count = 1)
    {
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.Exactly(count));
    }

    private void VerifyNoDataAccess()
    {
        _playerDao.VerifyNoOtherCalls();
        _inventoryDao.VerifyNoOtherCalls();
        _itemDao.VerifyNoOtherCalls();
        _roomDao.VerifyNoOtherCalls();
        _monsterDao.VerifyNoOtherCalls();
        _archetypeDao.VerifyNoOtherCalls();
        _skillDao.VerifyNoOtherCalls();

        _mapManager.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    private void VerifyNoUnexpectedInputCalls()
    {
        _input.VerifyNoOtherCalls();

        foreach (var input in _submenuInputs.Values)
            input.VerifyNoOtherCalls();
    }

    #endregion
}