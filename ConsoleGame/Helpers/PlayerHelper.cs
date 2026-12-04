using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Helpers;

public class PlayerHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    IPlayerDao playerDao,
    IArchetypeDao archetypeDao)
{
    private readonly IInputManager _inputManager =
        inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly IPlayerDao _playerDao =
        playerDao ?? throw new ArgumentNullException(nameof(playerDao));

    private readonly IArchetypeDao _archetypeDao =
        archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));

    public Player? InitializePlayer(bool campaign)
    {
        return campaign
            ? CreateCharacter()
            : SelectCharacter();
    }

    private Player? CreateCharacter()
    {
        var name = _inputManager.ReadString(
            "\nWhat is the name of your character? ");

        _outputManager.WriteLine();

        var archetypes = _archetypeDao.GetAllArchetypes();

        var archetype = _inputManager.Selector(
            archetypes,
            ColorfulToStringHelper.ArchetypeToString,
            $"Select the archetype of {name}",
            ColorfulToStringHelper.GetArchetypeColor);

        if (archetype == null)
            return null;

        // Create independent runtime archetype and skill instances.
        var player = new Player
        {
            Name = name,
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        _playerDao.AddPlayer(player);

        if (player.Id <= 0 || player.Inventory.Id <= 0)
        {
            throw new InvalidOperationException(
                "Failed to persist the new campaign player and inventory.");
        }

        return player;
    }

    private Player? SelectCharacter()
    {
        var availableCharacters = _playerDao.GetAllPlayers();

        var selection = SelectPlayer(
            "Select a character to play with",
            availableCharacters);

        if (selection == null)
            return null;

        // Load an independent player with reconstructed
        // archetype progression.
        var player = _playerDao.GetPlayerByIdNoTracking(selection.Id);

        if (player == null)
            return null;

        InitializeRuntimeState(player);

        return player;
    }

    private Player? SelectPlayer(
        string prompt,
        List<Player> players)
    {
        return _inputManager.Selector(
            players,
            ColorfulToStringHelper.PlayerToString,
            prompt,
            player => ColorfulToStringHelper.GetArchetypeColor(
                player.Archetype));
    }

    private static void InitializeRuntimeState(Player player)
    {
        // Initialize independent runtime skill state.
        foreach (var skill in player.Archetype.Skills)
        {
            skill.InitializeSkill(player.Level);
        }

        // Restore runtime-only health and resources.
        player.CurrentHealth = player.MaxHealth;
        player.Archetype.InitializeResource();
    }

    public void SavePlayer(Player player)
    {
        _playerDao.SavePlayerState(player);
    }
}