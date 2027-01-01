using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Identifies which type of combatant takes a turn.
/// </summary>
public enum CombatantType
{
    Player,
    Monster
}

/// <summary>
/// Represents one scheduled combat turn.
/// Monster is null when the player is taking the turn.
/// EffectiveSpeed represents the combatant's speed at the start of the round.
/// </summary>
public record CombatTurn(CombatantType Type, Monster? Monster = null, decimal EffectiveSpeed = 0M);

/// <summary>
/// Determines the order in which combatants take their turns.
/// </summary>
public class CombatTurnScheduler(ILogger<CombatTurnScheduler> logger)
{
    private readonly ILogger<CombatTurnScheduler> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public IEnumerable<CombatTurn> ScheduleTurns(Player player, List<Monster> monsters)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        _logger.LogDebug("Scheduling combat turns for player {PlayerName}. Monsters present: {MonsterCount}",
            player.Name, monsters.Count);

        // Capture the player's effective Speed at the beginning of the round.
        var roundStartPlayerSpeed = player.GetStat(StatType.Speed);

        _logger.LogTrace("Captured round-start Speed for player {PlayerName}: {PlayerSpeed}",
            player.Name, roundStartPlayerSpeed);

        // Capture each living monster's effective Speed and original list index.
        var orderedMonsters = monsters
            .Select((monster, index) => new { Monster = monster, Index = index })
            .Where(x =>
            {
                if (x.Monster.CurrentHealth > 0)
                    return true;

                _logger.LogTrace("Excluding defeated monster {MonsterName} from turn scheduling. Health: {CurrentHealth}, Original index: {OriginalIndex}",
                    x.Monster.Name, x.Monster.CurrentHealth, x.Index);

                return false;
            })
            .Select(x =>
            {
                var speed = x.Monster.GetStat(StatType.Speed);

                _logger.LogTrace("Captured round-start Speed for monster {MonsterName}: {MonsterSpeed}. Original index: {OriginalIndex}",
                    x.Monster.Name, speed, x.Index);

                return new
                {
                    x.Monster,
                    x.Index,
                    Speed = speed
                };
            })
            .OrderByDescending(x => x.Speed)
            .ThenBy(x => x.Index)
            .ToList();

        // No living monsters means there is no combat round to schedule.
        if (orderedMonsters.Count == 0)
        {
            _logger.LogDebug("Skipping combat turn scheduling for player {PlayerName}: No living monsters remain.",
                player.Name);

            return Array.Empty<CombatTurn>();
        }

        // Build the complete turn sequence immediately using captured Speeds.
        var scheduledTurns = new List<CombatTurn>();
        var playerTurnScheduled = false;

        foreach (var entry in orderedMonsters)
        {
            // The player wins ties, using the round-start Speed snapshot.
            if (!playerTurnScheduled && roundStartPlayerSpeed >= entry.Speed)
            {
                if (roundStartPlayerSpeed == entry.Speed)
                {
                    _logger.LogTrace("Player {PlayerName} wins Speed tie against monster {MonsterName}. Effective Speed: {Speed}",
                        player.Name, entry.Monster.Name, roundStartPlayerSpeed);
                }

                playerTurnScheduled = true;
                scheduledTurns.Add(new CombatTurn(CombatantType.Player, EffectiveSpeed: roundStartPlayerSpeed));

                _logger.LogTrace("Scheduled player {PlayerName} at turn position {TurnPosition}. Effective Speed: {PlayerSpeed}",
                    player.Name, scheduledTurns.Count, roundStartPlayerSpeed);
            }

            scheduledTurns.Add(new CombatTurn(CombatantType.Monster, entry.Monster, entry.Speed));

            _logger.LogTrace("Scheduled monster {MonsterName} at turn position {TurnPosition}. Effective Speed: {MonsterSpeed}, Original index: {OriginalIndex}",
                entry.Monster.Name, scheduledTurns.Count, entry.Speed, entry.Index);
        }

        // If every monster was faster, the player acts last.
        if (!playerTurnScheduled)
        {
            scheduledTurns.Add(new CombatTurn(CombatantType.Player, EffectiveSpeed: roundStartPlayerSpeed));

            _logger.LogTrace("Scheduled player {PlayerName} last at turn position {TurnPosition}. Effective Speed: {PlayerSpeed}",
                player.Name, scheduledTurns.Count, roundStartPlayerSpeed);
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var turnOrder = string.Join(" -> ", scheduledTurns.Select(turn =>
                turn.Type == CombatantType.Player
                    ? $"Player: {player.Name}"
                    : $"Monster: {turn.Monster!.Name}"));

            _logger.LogDebug("Combat turn order for player {PlayerName}: {TurnOrder}",
                player.Name, turnOrder);
        }

        _logger.LogDebug("Completed combat turn scheduling for player {PlayerName}. Living monsters: {LivingMonsterCount}, Excluded monsters: {ExcludedMonsterCount}, Scheduled turns: {TurnCount}",
            player.Name, orderedMonsters.Count, monsters.Count - orderedMonsters.Count, scheduledTurns.Count);

        return scheduledTurns;
    }
}