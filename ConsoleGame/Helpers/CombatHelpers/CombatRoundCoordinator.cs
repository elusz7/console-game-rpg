using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using static ConsoleGame.Helpers.CombatHelpers.CombatCleanUp;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Coordinates the execution and completion of a combat round.
/// </summary>
public class CombatRoundCoordinator(CombatTurnScheduler turnScheduler, ILogger<CombatRoundCoordinator> logger, ILogger<DamageResolver> damageResolverLogger)
{
    private readonly CombatTurnScheduler _turnScheduler = turnScheduler ?? throw new ArgumentNullException(nameof(turnScheduler));
    private readonly ILogger<CombatRoundCoordinator> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly ILogger<DamageResolver> _damageResolverLogger = damageResolverLogger ?? throw new ArgumentNullException(nameof(damageResolverLogger));

    /// <summary>
    /// Executes one complete combat round, including turn processing
    /// and end-of-round cooldown and resource updates.
    /// </summary>
    public void ExecuteRound(Player player, List<Monster> monsters, Action playerTurn, Action<Monster> beforeMonsterTurn, Action displayActions)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(playerTurn);
        ArgumentNullException.ThrowIfNull(beforeMonsterTurn);
        ArgumentNullException.ThrowIfNull(displayActions);

        _logger.LogDebug("Starting combat round for player {PlayerName}. Player health: {CurrentHealth}, Monsters present: {MonsterCount}",
            player.Name, player.CurrentHealth, monsters.Count);

        var scheduledTurns = _turnScheduler.ScheduleTurns(player, monsters).ToList();

        _logger.LogTrace("Combat round scheduled for player {PlayerName}. Scheduled turns: {TurnCount}",
            player.Name, scheduledTurns.Count);

        for (var index = 0; index < scheduledTurns.Count; index++)
        {
            var turn = scheduledTurns[index];
            var turnPosition = index + 1;

            if (turn.Type == CombatantType.Player)
            {
                if (!ExecutePlayerTurn(player, playerTurn, displayActions, turnPosition))
                    return;

                continue;
            }

            if (!ExecuteMonsterTurn(turn.Monster!, player, monsters, beforeMonsterTurn, displayActions, turnPosition))
                return;
        }

        // Cooldowns and resource recovery happen once per completed round.
        ElapseTime(player, monsters);
        DisplayActions(displayActions);

        _logger.LogDebug("Completed combat round for player {PlayerName}. Player health: {CurrentHealth}, Living monsters: {LivingMonsterCount}, Scheduled turns: {TurnCount}",
            player.Name, player.CurrentHealth, monsters.Count(monster => monster.CurrentHealth > 0), scheduledTurns.Count);
    }

    private bool ExecutePlayerTurn(Player player, Action playerTurn, Action displayActions, int turnPosition)
    {
        _logger.LogTrace("Starting turn for player {PlayerName} at position {TurnPosition}. Health: {CurrentHealth}",
            player.Name, turnPosition, player.CurrentHealth);

        playerTurn();

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug("Combat round interrupted: Player {PlayerName} died during their turn at position {TurnPosition}.",
                player.Name, turnPosition);

            return false;
        }

        player.ActiveEffectManager.TickTurnBased();

        _logger.LogTrace("Advanced turn-based effects for player {PlayerName}. Remaining effects: {ActiveEffectCount}",
            player.Name, player.ActiveEffectManager.ActiveEffects.Count);

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug("Combat round interrupted: Player {PlayerName} died after turn-based effect advancement at position {TurnPosition}.",
                player.Name, turnPosition);

            return false;
        }

        DisplayActions(displayActions);

        _logger.LogTrace("Completed turn for player {PlayerName} at position {TurnPosition}. Health: {CurrentHealth}",
            player.Name, turnPosition, player.CurrentHealth);

        return true;
    }

    private bool ExecuteMonsterTurn(Monster monster, Player player, List<Monster> monsters, Action<Monster> beforeMonsterTurn, Action displayActions, int turnPosition)
    {
        if (monster.CurrentHealth <= 0)
        {
            _logger.LogTrace("Skipping scheduled turn for defeated monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}",
                monster.Name, turnPosition, monster.CurrentHealth);

            return true;
        }

        _logger.LogTrace("Starting turn for monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}",
            monster.Name, turnPosition, monster.CurrentHealth);

        var healthBeforeDoT = monster.CurrentHealth;
        var dotResults = monster.ActiveEffectManager.ProcessDoTTicks(monster);
        var diedFromDoT = dotResults.EffectResults.Any(er => er.TargetDied);

        _logger.LogTrace("Processed damage-over-time effects for monster {MonsterName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Target died: {TargetDied}",
            monster.Name, healthBeforeDoT, monster.CurrentHealth, diedFromDoT);

        if (diedFromDoT)
        {
            _logger.LogDebug("Monster {MonsterName} was defeated by damage-over-time effects at turn position {TurnPosition}.",
                monster.Name, turnPosition);

            CleanupDeadMonster(monster, player, monsters);

            _logger.LogTrace("Completed combat death cleanup for monster {MonsterName}.",
                monster.Name);

            DisplayActions(displayActions);
            return true;
        }

        beforeMonsterTurn(monster);

        // A monster may have been defeated before its scheduled attack.
        if (monster.CurrentHealth <= 0)
        {
            _logger.LogTrace("Monster {MonsterName} was defeated before attacking at turn position {TurnPosition}.",
                monster.Name, turnPosition);

            return true;
        }

        var playerHealthBefore = player.CurrentHealth;
        var result = monster.Attack(player);

        _logger.LogTrace("Monster {MonsterName} completed attack against player {PlayerName}. Standard damage: {StandardDamage}, Elemental damage: {ElementalDamage}, Dodged: {IsDodged}, Player health before: {HealthBefore}, Player health after: {HealthAfter}",
            monster.Name, player.Name, result.FinalStandardDamage, result.FinalElementalDamage,
            result.IsDodged, playerHealthBefore, player.CurrentHealth);

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug("Combat round interrupted: Player {PlayerName} was defeated by monster {MonsterName} at turn position {TurnPosition}.",
                player.Name, monster.Name, turnPosition);

            return false;
        }

        monster.ActiveEffectManager.TickTurnBased();

        _logger.LogTrace("Advanced turn-based effects for monster {MonsterName}. Remaining effects: {ActiveEffectCount}",
            monster.Name, monster.ActiveEffectManager.ActiveEffects.Count);

        DisplayActions(displayActions);

        _logger.LogTrace("Completed turn for monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}",
            monster.Name, turnPosition, monster.CurrentHealth);

        return true;
    }

    private void DisplayActions(Action displayActions)
    {
        displayActions();

        _logger.LogTrace("Displayed pending combat actions.");
    }

    /// <summary>
    /// Advances monster and player skill cooldowns and recovers player resources.
    /// </summary>
    private void ElapseTime(Player player, List<Monster> monsters)
    {
        _logger.LogTrace("Starting end-of-round time advancement for player {PlayerName}.",
            player.Name);

        var monsterSkillCount = 0;

        foreach (var monster in monsters)
        {
            foreach (var skill in monster.Skills)
            {
                skill.UpdateElapsedTime();
                monsterSkillCount++;
            }

            _logger.LogTrace("Advanced skill cooldowns for monster {MonsterName}. Skills processed: {SkillCount}",
                monster.Name, monster.Skills.Count);
        }

        foreach (var skill in player.Archetype.Skills)
        {
            skill.UpdateElapsedTime();
        }

        _logger.LogTrace("Advanced skill cooldowns for player {PlayerName}. Skills processed: {SkillCount}",
            player.Name, player.Archetype.Skills.Count);

        var resourceBefore = player.Archetype.CurrentResource;

        player.Archetype.RecoverResource();

        _logger.LogTrace("Recovered resources for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Maximum resource: {MaxResource}",
            player.Name, resourceBefore, player.Archetype.CurrentResource, player.Archetype.MaxResource);

        _logger.LogTrace("Completed end-of-round time advancement for player {PlayerName}. Monster skills processed: {MonsterSkillCount}, Player skills processed: {PlayerSkillCount}",
            player.Name, monsterSkillCount, player.Archetype.Skills.Count);
    }
    
    /// <summary>
    /// Configures damage resolution for all combatants participating in an encounter.
    /// </summary>
    public void ConfigureDamageResolvers(Player player, List<Monster> monsters)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        player.ConfigureDamageResolver(_damageResolverLogger);

        foreach (var monster in monsters)
            monster.ConfigureDamageResolver(_damageResolverLogger);

        _logger.LogTrace("Configured damage resolution logging for player {PlayerName} and {MonsterCount} monsters.",
            player.Name, monsters.Count);
    }
}