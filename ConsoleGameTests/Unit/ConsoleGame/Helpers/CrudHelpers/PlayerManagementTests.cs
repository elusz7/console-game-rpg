using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class PlayerManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private Mock<IInventoryDao> _inventoryDao = null!;
    private InventoryManagement _inventoryManagement = null!;
    private PlayerManagement _management = null!;
    private Player _player = null!;
    private Archetype _newArchetype = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new(MockBehavior.Strict);
        _output = new();
        _playerDao = new(MockBehavior.Strict);
        _archetypeDao = new(MockBehavior.Strict);
        _inventoryDao = new(MockBehavior.Strict);

        _inventoryManagement = new InventoryManagement(_input.Object, _output.Object, _playerDao.Object, _inventoryDao.Object);
        _management = new PlayerManagement(_input.Object, _output.Object, _playerDao.Object, _archetypeDao.Object, _inventoryManagement);

        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        archetype.Id = 1;
        _newArchetype = CreateArchetype("Mage", ArchetypeType.Magical);
        _newArchetype.Id = 2;
        _player = CreatePlayer("Hero", archetype, CreateInventory(100));
        _player.Id = 10;
        _player.ArchetypeId = archetype.Id;
        _player.MaxHealth = 100;
        _player.Level = 1;
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("playerDao")]
    [DataRow("archetypeDao")]
    [DataRow("inventoryManagement")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new PlayerManagement(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "playerDao" ? null! : _playerDao.Object,
            parameter == "archetypeDao" ? null! : _archetypeDao.Object,
            parameter == "inventoryManagement" ? null! : _inventoryManagement));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Creation Tests

    [TestMethod]
    public void CreatePlayer_NoArchetypes_DoesNotPromptOrPersist()
    {
        _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([]);

        _management.CreatePlayer();

        VerifyMessage("Cannot create player: No archetypes available.");
        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Once);
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void CreatePlayer_NameCancelled_DoesNotPersist()
    {
        SetupAvailableArchetypes();
        SetupText("Enter player name", null);

        _management.CreatePlayer();

        VerifyNoWrites();
        VerifyMessage("Player creation cancelled.");
    }

    [TestMethod]
    public void CreatePlayer_ArchetypeCancelled_DoesNotPersist()
    {
        SetupAvailableArchetypes();
        SetupText("Enter player name", "New Hero");
        SetupArchetypeSelection("Select archetype for new player", null);

        _management.CreatePlayer();

        VerifyNoWrites();
        VerifyMessage("Player creation cancelled.");
    }

    [TestMethod]
    [DataRow("Enter player's health")]
    [DataRow("Enter player's gold")]
    [DataRow("Enter player's weight carrying capacity")]
    public void CreatePlayer_NumericFieldCancelled_DoesNotPersist(string cancelledPrompt)
    {
        SetupCreationFields(
            cancelledPrompt == "Enter player's health" ? null : "120",
            cancelledPrompt == "Enter player's gold" ? null : "25",
            cancelledPrompt == "Enter player's weight carrying capacity" ? null : "30");

        _management.CreatePlayer();

        _input.Verify(i => i.ReadOptionalString(cancelledPrompt, null), Times.Once);
        VerifyNoWrites();
        VerifyMessage("Player creation cancelled.");
    }

    [TestMethod]
    public void CreatePlayer_ConfirmationDeclined_DoesNotPersist()
    {
        SetupCreationFields();
        SetupConfirmation("creation of player [New Hero]", false);

        _management.CreatePlayer();

        _input.Verify(i => i.ConfirmAction("creation of player [New Hero]"), Times.Once);
        VerifyNoWrites();
    }

    [TestMethod]
    public void CreatePlayer_Confirmed_PersistsExpectedProperties()
    {
        SetupCreationFields(gold: "0");
        SetupConfirmation("creation of player [New Hero]", true);
        SetupConfirmation("assigning starting items to [New Hero]", false);
        Player? created = null;
        _playerDao.Setup(d => d.AddPlayer(It.IsAny<Player>())).Callback<Player>(p => created = p);

        _management.CreatePlayer();

        Assert.IsNotNull(created);
        Assert.AreEqual("New Hero", created.Name);
        Assert.AreEqual(_player.ArchetypeId, created.ArchetypeId);
        Assert.AreEqual(120, created.MaxHealth);
        Assert.AreEqual(1, created.Level);
        Assert.AreEqual(0M, created.Inventory.Gold);
        Assert.AreEqual(30M, created.Inventory.Capacity);
        Assert.AreEqual(0, created.Inventory.Items.Count);
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);
        _input.Verify(i => i.ConfirmAction("assigning starting items to [New Hero]"), Times.Once);
        _inventoryDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreatePlayer_InvalidNumericInput_RetriesUntilValid()
    {
        SetupCreationFields();
        SetupTextSequence("Enter player's health", "abc", "0", "-1", "120");
        SetupTextSequence("Enter player's gold", "-1", "0");
        SetupTextSequence("Enter player's weight carrying capacity", "-1", "30");
        SetupConfirmation("creation of player [New Hero]", true);
        SetupConfirmation("assigning starting items to [New Hero]", false);
        Player? created = null;
        _playerDao.Setup(d => d.AddPlayer(It.IsAny<Player>())).Callback<Player>(p => created = p);

        _management.CreatePlayer();

        Assert.IsNotNull(created);
        Assert.AreEqual(120, created.MaxHealth);
        Assert.AreEqual(0M, created.Inventory.Gold);
        Assert.AreEqual(30M, created.Inventory.Capacity);
        _input.Verify(i => i.ReadOptionalString("Enter player's health", null), Times.Exactly(4));
        _input.Verify(i => i.ReadOptionalString("Enter player's gold", null), Times.Exactly(2));
        _input.Verify(i => i.ReadOptionalString("Enter player's weight carrying capacity", null), Times.Exactly(2));
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);
    }

    [TestMethod]
    public void CreatePlayer_InvalidOperation_DisplaysFailureWithoutAssigningItems()
    {
        SetupCreationFields();
        SetupConfirmation("creation of player [New Hero]", true);
        _playerDao.Setup(d => d.AddPlayer(It.IsAny<Player>())).Throws(new InvalidOperationException("Injected creation failure"));

        _management.CreatePlayer();

        VerifyMessage("Injected creation failure");
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);
        _input.Verify(i => i.ConfirmAction("assigning starting items to [New Hero]"), Times.Never);
        _inventoryDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreatePlayer_StartingItemsAccepted_OpensInventoryForCreatedPlayer()
    {
        SetupCreationFields();
        SetupConfirmation("creation of player [New Hero]", true);
        SetupConfirmation("assigning starting items to [New Hero]", true);
        Player? created = null;
        _playerDao.Setup(d => d.AddPlayer(It.IsAny<Player>())).Callback<Player>(p =>
        {
            p.Id = 99;
            p.Archetype = _player.Archetype;
            created = p;
        });
        _playerDao.Setup(d => d.GetPlayerById(99)).Returns(() => created);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        _management.CreatePlayer();

        Assert.IsNotNull(created);
        _playerDao.Verify(d => d.GetPlayerById(99), Times.Once);
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _playerDao.Verify(d => d.GetAllPlayers(), Times.Never);
        _inventoryDao.VerifyNoOtherCalls();
    }

    #endregion

    #region Editing Tests

    [TestMethod]
    public void EditPlayer_NoPlayers_DoesNotPromptOrPersist()
    {
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        _management.EditPlayer();

        VerifyMessage("No players available to edit.");
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditPlayer_SelectionCancelled_DoesNotPersist()
    {
        SetupPlayerSelection("Select a player to edit", null);

        _management.EditPlayer();

        VerifyMessage("Player selection cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow(1, "Enter new player name")]
    [DataRow(2, "Enter new health")]
    [DataRow(3, "Enter new level")]
    [DataRow(5, "Enter new gold")]
    [DataRow(6, "Enter new inventory capacity")]
    public void EditPlayer_FieldCancelled_PreservesOriginalValues(int choice, string prompt)
    {
        var original = Snapshot();
        SetupEditChoices(choice, 7, 0);
        SetupText(prompt, null);

        _management.EditPlayer();

        Assert.AreEqual(original, Snapshot());
        VerifyNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void EditPlayer_ArchetypeSelectionCancelled_PreservesRelationship()
    {
        var original = Snapshot();
        SetupEditChoices(4, 7, 0);
        SetupAvailableArchetypes();
        SetupArchetypeSelection("Select a new archetype", null);

        _management.EditPlayer();

        Assert.AreEqual(original, Snapshot());
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditPlayer_SaveWithoutChanges_DoesNotPersist()
    {
        SetupEditChoices(7, 0);

        _management.EditPlayer();

        VerifyMessage("No changes to save.");
        VerifyNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void EditPlayer_ConfirmedSave_AppliesAllStagedValuesOnlyAfterConfirmation()
    {
        var original = Snapshot();
        SetupEditChoices(1, 2, 3, 4, 5, 6, 7);
        SetupAllEdits();
        _input.Setup(i => i.ConfirmAction(SavePrompt)).Returns(() =>
        {
            Assert.AreEqual(original, Snapshot(), "The entity must not change before confirmation.");
            return true;
        });
        _playerDao.Setup(d => d.UpdatePlayer(_player)).Callback<Player>(_ => AssertEdited());

        _management.EditPlayer();

        AssertEdited();
        _playerDao.Verify(d => d.UpdatePlayer(_player), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_Cancelled_DiscardsAllStagedValues()
    {
        var original = Snapshot();
        SetupEditChoices(1, 2, 3, 4, 5, 6, 0);
        SetupAllEdits();
        _input.Setup(i => i.ConfirmAction(DiscardPrompt)).Returns(() =>
        {
            Assert.AreEqual(original, Snapshot(), "Staging must not modify a tracked entity.");
            return true;
        });

        _management.EditPlayer();

        Assert.AreEqual(original, Snapshot());
        VerifyNoWrites();
        _input.Verify(i => i.ConfirmAction(DiscardPrompt), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_SaveDeclined_ThenDiscarded_DoesNotPersist()
    {
        var original = Snapshot();
        SetupEditChoices(1, 7, 0);
        SetupText("Enter new player name", "Modified Hero");
        SetupConfirmation(SavePrompt, false);
        SetupConfirmation(DiscardPrompt, true);

        _management.EditPlayer();

        Assert.AreEqual(original, Snapshot());
        VerifyNoWrites();
        _input.Verify(i => i.ConfirmAction(SavePrompt), Times.Once);
        _input.Verify(i => i.ConfirmAction(DiscardPrompt), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_SaveDeclined_ThenConfirmed_RetainsStagedValues()
    {
        var original = Snapshot();
        SetupEditChoices(1, 7, 7);
        SetupText("Enter new player name", "Modified Hero");
        _input.SetupSequence(i => i.ConfirmAction(SavePrompt)).Returns(false).Returns(true);
        _playerDao.Setup(d => d.UpdatePlayer(_player)).Callback<Player>(_ =>
            Assert.AreEqual("Modified Hero", _player.Name));

        _management.EditPlayer();

        Assert.AreEqual("Modified Hero", _player.Name);
        Assert.AreEqual(original.Health, _player.MaxHealth);
        _playerDao.Verify(d => d.UpdatePlayer(_player), Times.Once);
        _input.Verify(i => i.ReadOptionalString("Enter new player name", null), Times.Once);
        _input.Verify(i => i.ConfirmAction(SavePrompt), Times.Exactly(2));
    }

    [TestMethod]
    public void EditPlayer_DiscardDeclined_RetainsStagedValuesForSave()
    {
        SetupEditChoices(1, 0, 7);
        SetupText("Enter new player name", "Modified Hero");
        SetupConfirmation(DiscardPrompt, false);
        SetupConfirmation(SavePrompt, true);
        _playerDao.Setup(d => d.UpdatePlayer(_player));

        _management.EditPlayer();

        Assert.AreEqual("Modified Hero", _player.Name);
        _playerDao.Verify(d => d.UpdatePlayer(_player), Times.Once);
        _input.Verify(i => i.ReadOptionalString("Enter new player name", null), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_ExpectedUpdateFailure_RestoresOriginalPlayerAndInventory()
    {
        var original = Snapshot();
        SetupEditChoices(1, 2, 3, 4, 5, 6, 7, 0);
        SetupAllEdits();
        SetupConfirmation(SavePrompt, true);
        // If the menu remains open after the failed save, allow discarding the staged values.
        SetupConfirmation(DiscardPrompt, true);
        _playerDao.Setup(d => d.UpdatePlayer(_player)).Throws(new InvalidOperationException("Injected update failure"));

        _management.EditPlayer();

        Assert.AreEqual(original, Snapshot());
        VerifyMessage("Injected update failure");
        _playerDao.Verify(d => d.UpdatePlayer(_player), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_UnexpectedUpdateFailure_RestoresStateAndPropagates()
    {
        var original = Snapshot();
        SetupEditChoices(1, 2, 3, 4, 5, 6, 7);
        SetupAllEdits();
        SetupConfirmation(SavePrompt, true);
        var expected = new ApplicationException("Unexpected failure");
        _playerDao.Setup(d => d.UpdatePlayer(_player)).Throws(expected);

        var actual = Assert.ThrowsException<ApplicationException>(() => _management.EditPlayer());

        Assert.AreSame(expected, actual);
        Assert.AreEqual(original, Snapshot());
        _playerDao.Verify(d => d.UpdatePlayer(_player), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_BackWithoutChanges_DoesNotRequestConfirmation()
    {
        SetupEditChoices(0);

        _management.EditPlayer();

        VerifyNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Deletion Tests

    [TestMethod]
    public void DeletePlayer_NoPlayers_DoesNotPromptOrPersist()
    {
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        _management.DeletePlayer();

        VerifyMessage("No players available to delete.");
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeletePlayer_SelectionCancelled_DoesNotPersist()
    {
        SetupPlayerSelection("Select a player to delete", null);

        _management.DeletePlayer();

        VerifyMessage("Player selection cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeletePlayer_ConfirmationDeclined_DoesNotPersist()
    {
        SetupPlayerSelection("Select a player to delete", _player);
        SetupConfirmation(DeletePrompt, false);

        _management.DeletePlayer();

        _input.Verify(i => i.ConfirmAction(DeletePrompt), Times.Once);
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeletePlayer_Confirmed_DeletesSelectedPlayer()
    {
        SetupPlayerSelection("Select a player to delete", _player);
        SetupConfirmation(DeletePrompt, true);
        _playerDao.Setup(d => d.DeletePlayer(_player));

        _management.DeletePlayer();

        _playerDao.Verify(d => d.DeletePlayer(_player), Times.Once);
        _input.Verify(i => i.ConfirmAction(DeletePrompt), Times.Once);
    }

    [TestMethod]
    public void DeletePlayer_InvalidOperation_DisplaysFailure()
    {
        SetupPlayerSelection("Select a player to delete", _player);
        SetupConfirmation(DeletePrompt, true);
        _playerDao.Setup(d => d.DeletePlayer(_player)).Throws(new InvalidOperationException("Injected deletion failure"));

        _management.DeletePlayer();

        VerifyMessage("Injected deletion failure");
        _playerDao.Verify(d => d.DeletePlayer(_player), Times.Once);
    }

    #endregion

    #region Helpers

    private const string SavePrompt = "saving changes to player [Hero] (ID: 10)";
    private const string DiscardPrompt = "discarding unsaved changes to [Hero]";
    private const string DeletePrompt = "deletion of player [Hero] (ID: 10)";

    private void SetupText(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void SetupTextSequence(string prompt, params string?[] values)
    {
        var sequence = _input.SetupSequence(i => i.ReadOptionalString(prompt, null));
        foreach (var value in values)
            sequence.Returns(value);
        sequence.Throws(new InvalidOperationException("Unexpected additional text input."));
    }

    private void SetupConfirmation(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private void SetupAvailableArchetypes() =>
        _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([_player.Archetype, _newArchetype]);

    private void SetupArchetypeSelection(string prompt, Archetype? selected) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), prompt,
            It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns(selected);

    private void SetupPlayerSelection(string prompt, Player? selected)
    {
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([_player]);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), prompt,
            It.IsAny<Func<Player, ConsoleColor>?>())).Returns(selected);
    }

    private void SetupCreationFields(string? health = "120", string? gold = "25", string? capacity = "30")
    {
        SetupAvailableArchetypes();
        SetupText("Enter player name", "New Hero");
        SetupArchetypeSelection("Select archetype for new player", _player.Archetype);
        SetupText("Enter player's health", health);
        SetupText("Enter player's gold", gold);
        SetupText("Enter player's weight carrying capacity", capacity);
    }

    private void SetupEditChoices(params int[] choices)
    {
        SetupPlayerSelection("Select a player to edit", _player);
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(7, true));
        foreach (var choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional edit menu input."));
    }

    private void SetupAllEdits()
    {
        SetupText("Enter new player name", "Modified Hero");
        SetupText("Enter new health", "250");
        SetupText("Enter new level", "5");
        SetupAvailableArchetypes();
        SetupArchetypeSelection("Select a new archetype", _newArchetype);
        SetupText("Enter new gold", "500");
        SetupText("Enter new inventory capacity", "75");
    }

    private (string Name, int Health, int Level, int ArchetypeId, Archetype Archetype, decimal Gold, decimal Capacity) Snapshot() =>
        (_player.Name, _player.MaxHealth, _player.Level, _player.ArchetypeId, _player.Archetype, _player.Inventory.Gold, _player.Inventory.Capacity);

    private void AssertEdited()
    {
        Assert.AreEqual("Modified Hero", _player.Name);
        Assert.AreEqual(250, _player.MaxHealth);
        Assert.AreEqual(5, _player.Level);
        Assert.AreEqual(_newArchetype.Id, _player.ArchetypeId);
        Assert.AreSame(_newArchetype, _player.Archetype);
        Assert.AreEqual(500M, _player.Inventory.Gold);
        Assert.AreEqual(75M, _player.Inventory.Capacity);
    }

    private void VerifyNoWrites()
    {
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.UpdatePlayer(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.DeletePlayer(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _inventoryDao.VerifyNoOtherCalls();
    }

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(message => message.Contains(expected)), It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    #endregion
}
