using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;

namespace ConsoleGame.Helpers;

public class PlayerHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    IPlayerDao playerDao,
    IArchetypeDao archetypeDao)
{
    private readonly IInputManager _inputManager = inputManager;
    private readonly IOutputManager _outputManager = outputManager;
    private readonly IPlayerDao _playerDao = playerDao;
    private readonly IArchetypeDao _archetypeDao = archetypeDao;

    public Player? InitializePlayer(bool campaign)
    {
        if (campaign)
        {
            return CreateCharacter();
        }
        else
        {
            return SelectCharacter();
        }
    }

    private Player? CreateCharacter()
    {
        var name = _inputManager.ReadString("\nWhat is the name of your character? ");
        _outputManager.WriteLine();

        var archetypes = _archetypeDao.GetAllArchetypes();

        var archetype = _inputManager.Selector(
            archetypes,
            ColorfulToStringHelper.ArchetypeToString,
            $"Select the archetype of {name}",
            ColorfulToStringHelper.GetArchetypeColor);

        if (archetype == null)
        {
            return null;
        }

        var player = new Player
        {
            Name = name,
            ArchetypeId = archetype.Id,
            Archetype = archetype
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

        var player = _playerDao.GetPlayerByIdNoTracking(selection.Id);

        if (player == null)
            return null;

        LevelUpPlayer(player);

        return player;
    }

    private Player? SelectPlayer(string prompt, List<Player> players)
    {
        return _inputManager.Selector(
            players,
            ColorfulToStringHelper.PlayerToString,
            prompt,
            i => ColorfulToStringHelper.GetArchetypeColor(i.Archetype)
        );
    }

   
    private static void LevelUpPlayer(Player player)
    {
        // All level-up bonuses are already persisted.
        // Do not call Archetype.LevelUp() again.

        // Restore runtime skill state.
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