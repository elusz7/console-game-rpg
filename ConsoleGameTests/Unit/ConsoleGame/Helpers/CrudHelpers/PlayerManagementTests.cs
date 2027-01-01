using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class PlayerManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IInventoryDao> _inventories = null!;
    private PlayerManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new(MockBehavior.Strict);
        _output = new();
        _players = new(MockBehavior.Strict);
        _archetypes = new(MockBehavior.Strict);
        _inventories = new(MockBehavior.Strict);
        var inventory = new InventoryManagement(_input.Object, _output.Object, _players.Object, _inventories.Object);
        _management = new(_input.Object, _output.Object, _players.Object, _archetypes.Object, inventory);
    }

    [TestMethod]
    public void CreatePlayer_NoArchetypes_ReturnsWithoutWriting()
    {
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([]);

        _management.CreatePlayer();

        Message("No archetypes available");
        NoWrites();
    }

    [TestMethod]
    public void CreatePlayer_ValidInput_SavesNormalizedValues()
    {
        var archetype = Archetype(2);
        SetupArchetype(archetype, "Select archetype for new player");
        Text("Enter player name", "  Hero  ");
        Text("Enter player's health", "25");
        Text("Enter player's gold", 5.125M.ToString(System.Globalization.CultureInfo.CurrentCulture));
        Text("Enter player's weight carrying capacity", "20");
        Confirm("creation of player [Hero]", true);
        Confirm("assigning starting items to [Hero]", false);
        Player? saved = null;
        _players.Setup(d => d.AddPlayer(It.IsAny<Player>())).Callback<Player>(p => saved = p);

        _management.CreatePlayer();

        Assert.IsNotNull(saved);
        Assert.AreEqual("Hero", saved.Name);
        Assert.AreEqual(2, saved.ArchetypeId);
        Assert.AreEqual(25, saved.MaxHealth);
        Assert.AreEqual(1, saved.Level);
        Assert.AreEqual(5.13M, saved.Inventory.Gold);
        Assert.AreEqual(20M, saved.Inventory.Capacity);
        Assert.AreEqual(0, saved.Inventory.Items.Count);
        _players.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);
    }

    [TestMethod]
    public void CreatePlayer_BlankNameThenCancel_DoesNotSave()
    {
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([Archetype(2)]);
        _input.SetupSequence(i => i.ReadOptionalString("Enter player name", null)).Returns("  ").Returns((string?)null);

        _management.CreatePlayer();

        Message("Player name cannot be empty.");
        Message("Player creation cancelled.");
        NoWrites();
    }

    [TestMethod]
    public void CreatePlayer_DeclinedConfirmation_DoesNotSave()
    {
        SetupArchetype(Archetype(2), "Select archetype for new player");
        Text("Enter player name", "Hero");
        Text("Enter player's health", "25");
        Text("Enter player's gold", "5");
        Text("Enter player's weight carrying capacity", "20");
        Confirm("creation of player [Hero]", false);

        _management.CreatePlayer();

        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_NoPlayers_DoesNotWrite()
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([]);

        _management.EditPlayer();

        Message("No players available to edit.");
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_SelectionNoLongerExists_DoesNotWrite()
    {
        var player = CreatePlayer();
        SetupPlayer(player, "edit");
        _players.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns((Player?)null);

        _management.EditPlayer();

        Message("Player is no longer available.");
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_NoChanges_DoesNotWrite()
    {
        SetupPlayer(CreatePlayer(), "edit");
        Choices(7);

        _management.EditPlayer();

        Message("No changes to save.");
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_ConfirmedChanges_PassesOnlyDefinitionValues()
    {
        var player = CreatePlayer();
        var original = PlayerDefinitionValues.From(player);
        SetupPlayer(player, "edit");
        SetupArchetype(Archetype(3), "Select a new archetype");
        Choices(1, 2, 3, 4, 5, 6, 7);
        Text("Enter new player name", "  Renamed ");
        Text("Enter new health", "50");
        Text("Enter new level", "5");
        Text("Enter new gold", "15");
        Text("Enter new inventory capacity", "25");
        Confirm("saving changes to player [Hero] (ID: 1)", true);
        var expected = new PlayerDefinitionValues("Renamed", 50, 5, 3, 15M, 25M);
        _players.Setup(d => d.UpdatePlayerDefinition(player.Id, original, expected));

        _management.EditPlayer();

        _players.Verify(d => d.UpdatePlayerDefinition(player.Id, original, expected), Times.Once);
        Assert.AreEqual(original, PlayerDefinitionValues.From(player));
        Assert.AreEqual(2, player.Archetype.Id);
    }

    [TestMethod]
    public void EditPlayer_DiscardedChanges_DoNotMutateSnapshot()
    {
        var player = CreatePlayer();
        var original = PlayerDefinitionValues.From(player);
        SetupPlayer(player, "edit");
        Choices(1, 0);
        Text("Enter new player name", "Changed");
        Confirm("discarding unsaved changes to [Hero]", true);

        _management.EditPlayer();

        Assert.AreEqual(original, PlayerDefinitionValues.From(player));
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_DeclinedSave_RetainsDraftUntilDiscard()
    {
        var player = CreatePlayer();
        SetupPlayer(player, "edit");
        Choices(1, 7, 0);
        Text("Enter new player name", "Changed");
        Confirm("saving changes to player [Hero] (ID: 1)", false);
        Confirm("discarding unsaved changes to [Hero]", true);

        _management.EditPlayer();

        Message("Save cancelled. Changes remain unsaved.");
        Assert.AreEqual("Hero", player.Name);
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_CapacityBelowEquipmentWeight_RejectsField()
    {
        var player = CreatePlayer();
        player.Inventory.Items.Add(new Weapon { Weight = 15M });
        SetupPlayer(player, "edit");
        Choices(6, 7);
        Text("Enter new inventory capacity", "10");

        _management.EditPlayer();

        Message("below the inventory's carrying weight");
        Assert.AreEqual(20M, player.Inventory.Capacity);
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_CapacityBelowConsumableLimit_RejectsField()
    {
        var player = CreatePlayer();
        player.Inventory.Capacity = 50M;
        for (int i = 0; i < 5; i++)
            player.Inventory.Items.Add(new Consumable { ConsumableType = Enum.GetValues<ConsumableType>()[0] });
        SetupPlayer(player, "edit");
        Choices(6, 7);
        Text("Enter new inventory capacity", "20");

        _management.EditPlayer();

        Message("The proposed capacity permits only 3");
        Assert.AreEqual(50M, player.Inventory.Capacity);
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_UnknownArchetype_DoesNotSave()
    {
        var player = CreatePlayer();
        SetupPlayer(player, "edit");
        var available = new List<Archetype> { Archetype(3) };
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns(available);
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            "Select a new archetype", It.IsAny<Func<Archetype, ConsoleColor>>())).Returns(Archetype(99));
        Choices(4, 7);

        _management.EditPlayer();

        Message("The selected archetype is no longer available.");
        NoWrites();
    }

    [TestMethod]
    public void EditPlayer_DaoRejectsChanges_DoesNotMutateSnapshot()
    {
        // Arrange
        var player = CreatePlayer();
        var original = PlayerDefinitionValues.From(player);
        var proposed = original with { MaxHealth = 50 };

        SetupPlayer(player, "edit");
        Choices(2, 7);
        Text("Enter new health", "50");
        Confirm("saving changes to player [Hero] (ID: 1)", true);

        _players.Setup(d => d.UpdatePlayerDefinition(1, original, proposed))
            .Throws(new InventoryException("Capacity changed."));

        // Act
        _management.EditPlayer();

        // Assert
        Message("Player update failed: Capacity changed.");

        Assert.AreEqual(original, PlayerDefinitionValues.From(player));

        _players.Verify(d => d.UpdatePlayerDefinition(1, original, proposed), Times.Once);
    }

    [TestMethod]
    public void DeletePlayer_Cancelled_DoesNotWrite()
    {
        SetupPlayer(CreatePlayer(), "delete");
        Confirm("deletion of player [Hero] (ID: 1)", false);

        _management.DeletePlayer();

        Message("Deletion cancelled.");
        NoWrites();
    }

    [TestMethod]
    public void DeletePlayer_Confirmed_DeletesRefreshedPlayer()
    {
        var player = CreatePlayer();
        SetupPlayer(player, "delete");
        Confirm("deletion of player [Hero] (ID: 1)", true);
        _players.Setup(d => d.DeletePlayer(player));

        _management.DeletePlayer();

        _players.Verify(d => d.DeletePlayer(player), Times.Once);
        Message("Physical items will be released");
        Message("deleted successfully.");
    }

    private static Archetype Archetype(int id) => new(10) { Id = id, Name = $"Archetype {id}" };

    private static Player CreatePlayer() => new()
    {
        Id = 1, Name = "Hero", Level = 1, MaxHealth = 25, ArchetypeId = 2, Archetype = Archetype(2),
        Inventory = new Inventory { Id = 4, PlayerId = 1, Gold = 5M, Capacity = 20M }
    };

    private void SetupPlayer(Player player, string action)
    {
        var candidates = new List<Player> { player };
        _players.Setup(d => d.GetAllPlayers()).Returns(candidates);
        _input.Setup(i => i.Selector(candidates, It.IsAny<Func<Player, string>>(),
            $"Select a player to {action}", It.IsAny<Func<Player, ConsoleColor>>())).Returns(player);
        _players.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);
    }

    private void SetupArchetype(Archetype archetype, string prompt)
    {
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([archetype]);
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), prompt,
            It.IsAny<Func<Archetype, ConsoleColor>>())).Returns(archetype);
    }

    private void Choices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(7, true));
        foreach (var choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void Text(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void Confirm(string action, bool result) =>
        _input.Setup(i => i.ConfirmAction(action)).Returns(result);

    private void Message(string text) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(s => s.Contains(text)), It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    private void NoWrites()
    {
        _players.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);
        _players.Verify(d => d.UpdatePlayerDefinition(It.IsAny<int>(), It.IsAny<PlayerDefinitionValues>(), It.IsAny<PlayerDefinitionValues>()), Times.Never);
        _players.Verify(d => d.UpdatePlayer(It.IsAny<Player>()), Times.Never);
        _players.Verify(d => d.DeletePlayer(It.IsAny<Player>()), Times.Never);
        _inventories.VerifyNoOtherCalls();
    }
}