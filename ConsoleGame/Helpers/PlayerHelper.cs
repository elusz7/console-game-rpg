using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers;

public class PlayerHelper(IInputManager inputManager, IOutputManager outputManager,
    IPlayerDao playerDao, IArchetypeDao archetypeDao, ILogger<PlayerHelper> logger)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IPlayerDao _playerDao = playerDao ?? throw new ArgumentNullException(nameof(playerDao));
    private readonly IArchetypeDao _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));
    private readonly ILogger<PlayerHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public Player? InitializePlayer(bool campaign)
    {
        _logger.LogDebug("Player initialization requested. Campaign mode: {IsCampaign}", campaign);

        return campaign
            ? CreateCharacter()
            : SelectCharacter();
    }

    private Player? CreateCharacter()
    {
        _logger.LogDebug("Starting creation of a new campaign character.");

        // Verify that character creation is possible before requesting input.
        var archetypes = _archetypeDao.GetAllArchetypes();

        _logger.LogTrace(
            "Retrieved archetypes for character creation. Available archetypes: {ArchetypeCount}",
            archetypes.Count);

        if (archetypes.Count == 0)
        {
            _logger.LogWarning("Character creation unavailable because no archetypes exist.");

            _outputManager.WriteLine(
                "No archetypes are available. Character creation is currently unavailable.",
                ConsoleColor.Yellow);

            return null;
        }

        var name = ReadCharacterName();

        if (name == null)
        {
            _logger.LogDebug("Character name entry cancelled during campaign character creation.");

            DisplayCreationCancelled();
            return null;
        }

        _logger.LogTrace("Entered name {PlayerName} for new campaign character.", name);

        _outputManager.WriteLine("\n");

        var archetype = _inputManager.Selector(
            archetypes,
            ColorfulToStringHelper.ArchetypeToString,
            $"Select the archetype of {name}",
            ColorfulToStringHelper.GetArchetypeColor);

        if (archetype == null)
        {
            _logger.LogDebug(
                "Archetype selection cancelled during creation of character {PlayerName}.",
                name);

            DisplayCreationCancelled();
            return null;
        }

        _logger.LogDebug(
            "Selected archetype {ArchetypeName} for new character {PlayerName}. Archetype ID: {ArchetypeId}, Archetype type: {ArchetypeType}",
            archetype.Name, name, archetype.Id, archetype.ArchetypeType);

        // Create independent runtime archetype and skill instances.
        var player = new Player
        {
            Name = name,
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        _logger.LogTrace(
            "Created runtime archetype for player {PlayerName}. Archetype ID: {ArchetypeId}, Runtime skills: {SkillCount}",
            player.Name, player.ArchetypeId, player.Archetype.Skills.Count);

        player.Initialize();

        _logger.LogDebug(
            "Initialized new player {PlayerName}. Level: {PlayerLevel}, Maximum health: {MaxHealth}, Current health: {CurrentHealth}, Maximum resource: {MaxResource}, Current resource: {CurrentResource}",
            player.Name, player.Level, player.MaxHealth, player.CurrentHealth,
            player.Archetype.MaxResource, player.Archetype.CurrentResource);

        _logger.LogTrace(
            "Persisting new campaign player {PlayerName}. Archetype ID: {ArchetypeId}",
            player.Name, player.ArchetypeId);

        _playerDao.AddPlayer(player);

        if (player.Id <= 0 || player.Inventory.Id <= 0)
        {
            _logger.LogError(
                "Persistence validation failed for new campaign player {PlayerName}. Player ID: {PlayerId}, Inventory ID: {InventoryId}",
                player.Name, player.Id, player.Inventory.Id);

            throw new InvalidOperationException(
                "Failed to persist the new campaign player and inventory.");
        }

        _logger.LogInformation(
            "Created campaign player {PlayerName}. Player ID: {PlayerId}, Inventory ID: {InventoryId}, Archetype ID: {ArchetypeId}, Level: {PlayerLevel}",
            player.Name, player.Id, player.Inventory.Id, player.ArchetypeId, player.Level);

        return player;
    }

    private Player? SelectCharacter()
    {
        var availableCharacters = _playerDao.GetAllPlayers();

        _logger.LogTrace(
            "Retrieved available characters for player selection. Available characters: {CharacterCount}",
            availableCharacters.Count);

        if (availableCharacters.Count == 0)
        {
            _logger.LogDebug("No existing characters are available for selection.");

            _outputManager.WriteLine(
                "No saved characters are available. Start a Campaign to create your first character.",
                ConsoleColor.Yellow);

            return null;
        }

        var selection = SelectPlayer(
            "Select a character to play with", availableCharacters);

        if (selection == null)
        {
            _logger.LogDebug("Existing character selection cancelled or unavailable.");

            _outputManager.WriteLine(
                "Character selection cancelled. Returning to the main menu.",
                ConsoleColor.Yellow);

            return null;
        }

        _logger.LogDebug(
            "Selected existing character {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}",
            selection.Name, selection.Id, selection.Level);

        // Load an independent player with reconstructed archetype progression.
        var player = _playerDao.GetPlayerByIdNoTracking(selection.Id);

        if (player == null)
        {
            _logger.LogWarning(
                "Unable to load selected character {PlayerName}. Player ID: {PlayerId}",
                selection.Name, selection.Id);

            _outputManager.WriteLine(
                $"Character [{selection.Name}] is no longer available. Select Adventure again to choose another character.",
                ConsoleColor.Yellow);

            return null;
        }

        _logger.LogTrace(
            "Loaded independent player state for {PlayerName}. Player ID: {PlayerId}, Archetype ID: {ArchetypeId}, Level: {PlayerLevel}",
            player.Name, player.Id, player.ArchetypeId, player.Level);

        InitializeRuntimeState(player);

        _logger.LogInformation(
            "Loaded existing character {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Current health: {CurrentHealth}, Current resource: {CurrentResource}",
            player.Name, player.Id, player.Level, player.CurrentHealth,
            player.Archetype.CurrentResource);

        return player;
    }

    private string? ReadCharacterName()
    {
        while (true)
        {
            var name = _inputManager.ReadOptionalString(
                "\nWhat is the name of your character?");

            if (name == null)
                return null;

            if (!string.IsNullOrWhiteSpace(name))
                return name.Trim();

            _outputManager.WriteLine(
                "Character name cannot be empty.", ConsoleColor.Yellow);
        }
    }

    private Player? SelectPlayer(string prompt, List<Player> players)
    {
        return _inputManager.Selector(
            players,
            ColorfulToStringHelper.PlayerToString,
            prompt,
            player => ColorfulToStringHelper.GetArchetypeColor(player.Archetype));
    }

    private void DisplayCreationCancelled()
    {
        _outputManager.WriteLine(
            "Character creation cancelled. Returning to the main menu.",
            ConsoleColor.Yellow);
    }

    private void InitializeRuntimeState(Player player)
    {
        _logger.LogTrace(
            "Initializing runtime state for player {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Skills: {SkillCount}",
            player.Name, player.Id, player.Level, player.Archetype.Skills.Count);

        // Initialize independent runtime skill state.
        foreach (var skill in player.Archetype.Skills)
        {
            skill.InitializeSkill(player.Level);

            _logger.LogTrace(
                "Initialized runtime skill {SkillName} for player {PlayerName}. Player level: {PlayerLevel}, Required level: {RequiredLevel}",
                skill.Name, player.Name, player.Level, skill.RequiredLevel);
        }

        // Restore runtime-only health.
        var healthBefore = player.CurrentHealth;

        player.CurrentHealth = player.MaxHealth;

        _logger.LogTrace(
            "Restored runtime health for player {PlayerName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Maximum health: {MaxHealth}",
            player.Name, healthBefore, player.CurrentHealth, player.MaxHealth);

        // Restore runtime-only resources.
        var resourceBefore = player.Archetype.CurrentResource;

        player.Archetype.InitializeResource();

        _logger.LogTrace(
            "Restored runtime resources for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Maximum resource: {MaxResource}",
            player.Name, resourceBefore, player.Archetype.CurrentResource,
            player.Archetype.MaxResource);

        _logger.LogDebug(
            "Completed runtime initialization for player {PlayerName}. Player ID: {PlayerId}, Initialized skills: {SkillCount}",
            player.Name, player.Id, player.Archetype.Skills.Count);
    }

    public void SavePlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug(
            "Saving player state for {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Gold: {CurrentGold}, Inventory items: {ItemCount}",
            player.Name, player.Id, player.Level, player.Inventory.Gold,
            player.Inventory.Items.Count);

        _playerDao.SavePlayerState(player);

        _logger.LogDebug(
            "Successfully saved player state for {PlayerName}. Player ID: {PlayerId}",
            player.Name, player.Id);
    }
}