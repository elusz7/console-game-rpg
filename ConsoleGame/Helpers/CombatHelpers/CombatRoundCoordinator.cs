using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGame.Helpers.CombatHelpers.CombatCleanUp;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Coordinates the execution and completion of a combat round.
/// </summary>
public class CombatRoundCoordinator(
    CombatTurnScheduler turnScheduler,
    ILogger<CombatRoundCoordinator> logger,
    ILogger<DamageResolver> damageResolverLogger)
{
    private readonly CombatTurnScheduler _turnScheduler =
        turnScheduler ?? throw new ArgumentNullException(nameof(turnScheduler));

    private readonly ILogger<CombatRoundCoordinator>
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private readonly ILogger<DamageResolver> _damageResolverLogger =
        damageResolverLogger ?? throw new ArgumentNullException(nameof(damageResolverLogger));

    public event Action<Monster, AttackResolutionResult, int, int>? MonsterAttackResolved;
    public event Action<Monster, SkillResolutionResult>? MonsterSupportResolved;
    public event Action<IReadOnlyList<CombatTurn>>? RoundScheduled;
    public event Action<Monster>? MonsterTurnStarted;
    public event Action<Monster>? MonsterActionExecuting;
    public event Action<Monster>? MonsterTurnSkipped;
    public event Action<Monster>? MonsterTurnPreventedByDefeat;

    /// <summary>
    /// Executes one complete combat round, including turn processing,
    /// support effect advancement, cooldown updates and resource recovery.
    /// </summary>
    public void ExecuteRound(Player player, List<Monster> monsters, Action playerTurn,
        Action<Monster> beforeMonsterTurn, Action displayActions,
        Action<Monster, ActiveEffectDoTDamageResults>? onMonsterDoT = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(playerTurn);
        ArgumentNullException.ThrowIfNull(beforeMonsterTurn);
        ArgumentNullException.ThrowIfNull(displayActions);

        _logger.LogDebug(
            "Starting combat round for player {PlayerName}. Player health: {CurrentHealth}, Monsters present: {MonsterCount}",
            player.Name, player.CurrentHealth, monsters.Count);

        var scheduledTurns = _turnScheduler.ScheduleTurns(player, monsters).ToList();
        RoundScheduled?.Invoke(scheduledTurns.AsReadOnly());

        _logger.LogTrace("Combat round scheduled for player {PlayerName}. Scheduled turns: {TurnCount}",
            player.Name, scheduledTurns.Count);

        var roundStartEffects = CaptureRoundBasedEffects(player, monsters);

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

            if (!ExecuteMonsterTurn(turn.Monster!, player, monsters, beforeMonsterTurn, displayActions, turnPosition,
                    onMonsterDoT))
                return;
        }

        // Support effects advance only after a complete combat round.
        if (scheduledTurns.Count > 0)
            AdvanceRoundBasedEffects(player, monsters, roundStartEffects);

        // Cooldowns and resource recovery happen once per completed round.
        ElapseTime(player, monsters);
        DisplayActions(displayActions);

        _logger.LogDebug(
            "Completed combat round for player {PlayerName}. Player health: {CurrentHealth}, Living monsters: {LivingMonsterCount}, Scheduled turns: {TurnCount}",
            player.Name, player.CurrentHealth, monsters.Count(monster => monster.CurrentHealth > 0),
            scheduledTurns.Count);
    }

    /// <summary>
    /// Captures support effects that are active at the beginning of the round.
    /// Effects registered during the round are excluded from duration advancement.
    /// </summary>
    private Dictionary<ITargetable, IReadOnlySet<long>> CaptureRoundBasedEffects(Player player, List<Monster> monsters)
    {
        var snapshots = new Dictionary<ITargetable, IReadOnlySet<long>>(ReferenceEqualityComparer.Instance)
            { { player, player.ActiveEffectManager.CaptureRoundBasedEffects() } };

        foreach (var monster in monsters.Where(m => m.CurrentHealth > 0))
        {
            snapshots.TryAdd(monster, monster.ActiveEffectManager.CaptureRoundBasedEffects());
        }

        _logger.LogTrace(
            "Captured round-based effects for player {PlayerName} and participating combatants. Combatants: {CombatantCount}, Support effects: {EffectCount}",
            player.Name, snapshots.Count, snapshots.Values.Sum(effects => effects.Count));

        return snapshots;
    }

    /// <summary>
    /// Advances support effects that existed at the beginning of the round.
    /// Newly applied effects retain their full initial duration.
    /// </summary>
    private void AdvanceRoundBasedEffects(Player player, List<Monster> monsters,
        IReadOnlyDictionary<ITargetable, IReadOnlySet<long>> roundStartEffects)
    {
        _logger.LogTrace("Starting end-of-round support effect advancement for player {PlayerName}.", player.Name);

        AdvanceCombatantRoundBasedEffects(player, player.Name, roundStartEffects);

        foreach (var monster in monsters.Where(m => m.CurrentHealth > 0)
                     .Distinct<Monster>(ReferenceEqualityComparer.Instance))
        {
            AdvanceCombatantRoundBasedEffects(monster, monster.Name, roundStartEffects);
        }

        _logger.LogTrace("Completed end-of-round support effect advancement for player {PlayerName}.", player.Name);
    }

    private void AdvanceCombatantRoundBasedEffects(ITargetable combatant, string combatantName,
        IReadOnlyDictionary<ITargetable, IReadOnlySet<long>> roundStartEffects)
    {
        if (!roundStartEffects.TryGetValue(combatant, out var effectIds) || effectIds.Count == 0)
            return;

        var result = combatant.ActiveEffectManager.TickRoundBased(effectIds);

        _logger.LogTrace(
            "Advanced round-based support effects for combatant {CombatantName}. Processed effects: {ProcessedEffectCount}, Expired effects: {ExpiredEffectCount}, Remaining effects: {ActiveEffectCount}",
            combatantName, result.ProcessedEffects.Count, result.ExpiredEffects.Count,
            combatant.ActiveEffectManager.ActiveEffects.Count);
    }

    private bool ExecutePlayerTurn(Player player, Action playerTurn, Action displayActions, int turnPosition)
    {
        _logger.LogTrace("Starting turn for player {PlayerName} at position {TurnPosition}. Health: {CurrentHealth}",
            player.Name, turnPosition, player.CurrentHealth);

        playerTurn();

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug(
                "Combat round interrupted: Player {PlayerName} died during their turn at position {TurnPosition}.",
                player.Name, turnPosition);

            return false;
        }

        player.ActiveEffectManager.TickTurnBased();

        _logger.LogTrace("Advanced turn-based effects for player {PlayerName}. Remaining effects: {ActiveEffectCount}",
            player.Name, player.ActiveEffectManager.ActiveEffects.Count);

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug(
                "Combat round interrupted: Player {PlayerName} died after turn-based effect advancement at position {TurnPosition}.",
                player.Name, turnPosition);

            return false;
        }

        DisplayActions(displayActions);

        _logger.LogTrace("Completed turn for player {PlayerName} at position {TurnPosition}. Health: {CurrentHealth}",
            player.Name, turnPosition, player.CurrentHealth);

        return true;
    }

    private bool ExecuteMonsterTurn(Monster monster, Player player, List<Monster> monsters,
        Action<Monster> beforeMonsterTurn, Action displayActions, int turnPosition,
        Action<Monster, ActiveEffectDoTDamageResults>? onMonsterDoT)
    {
        if (monster.CurrentHealth <= 0)
        {
            MonsterTurnSkipped?.Invoke(monster);

            _logger.LogTrace(
                "Skipping scheduled turn for defeated monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}",
                monster.Name, turnPosition, monster.CurrentHealth);

            return true;
        }

        MonsterTurnStarted?.Invoke(monster);

        _logger.LogTrace(
            "Starting turn for monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}",
            monster.Name, turnPosition, monster.CurrentHealth);

        var healthBeforeDoT = monster.CurrentHealth;
        var dotResults = monster.ActiveEffectManager.ProcessDoTTicks(monster);

        onMonsterDoT?.Invoke(monster, dotResults);

        var diedFromDoT = dotResults.TargetDied;

        _logger.LogTrace(
            "Processed damage-over-time effects for monster {MonsterName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Ticks: {TickCount}, Resolved damage: {ResolvedDamage}, Actual HP removed: {ActualHealthRemoved}, Boss phase transitions: {BossPhaseTransitions}, Target died: {TargetDied}",
            monster.Name, healthBeforeDoT, monster.CurrentHealth, dotResults.TickCount,
            dotResults.TotalFinalDamage, dotResults.TotalActualHealthRemoved,
            dotResults.EffectResults.Count(result => result.BossPhaseTransitioned), diedFromDoT);

        if (diedFromDoT)
        {
            MonsterTurnPreventedByDefeat?.Invoke(monster);

            _logger.LogDebug(
                "Monster {MonsterName} was defeated by damage-over-time effects at turn position {TurnPosition}.",
                monster.Name, turnPosition);

            CleanupDeadMonster(monster, player, monsters);

            _logger.LogTrace(
                "Completed combat death cleanup for monster {MonsterName}.", monster.Name);

            DisplayActions(displayActions);

            return true;
        }

        beforeMonsterTurn(monster);

        if (monster.CurrentHealth <= 0)
        {
            MonsterTurnPreventedByDefeat?.Invoke(monster);

            _logger.LogTrace(
                "Monster {MonsterName} was defeated before attacking at turn position {TurnPosition}.",
                monster.Name, turnPosition);

            CleanupDeadMonster(monster, player, monsters);

            DisplayActions(displayActions);

            return true;
        }

        if (player.CurrentHealth <= 0)
            return false;

        MonsterActionExecuting?.Invoke(monster);

        var monsterHealthBefore = monster.CurrentHealth;
        var playerHealthBefore = player.CurrentHealth;

        var result = ExecuteMonsterAction(monster, player, monsters);

        MonsterAttackResolved?.Invoke(monster, result, monsterHealthBefore, playerHealthBefore);

        _logger.LogTrace(
            "Monster {MonsterName} completed attack against player {PlayerName}. Standard damage: {StandardDamage}, Elemental damage: {ElementalDamage}, Dodged: {IsDodged}, Player health before: {HealthBefore}, Player health after: {HealthAfter}",
            monster.Name, player.Name, result.FinalStandardDamage, result.FinalElementalDamage,
            result.IsDodged, playerHealthBefore, player.CurrentHealth);

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug(
                "Combat round interrupted: Player {PlayerName} was defeated by monster {MonsterName} at turn position {TurnPosition}.",
                player.Name, monster.Name, turnPosition);

            return false;
        }

        monster.ActiveEffectManager.TickTurnBased();

        _logger.LogTrace(
            "Advanced turn-based effects for monster {MonsterName}. Remaining effects: {ActiveEffectCount}",
            monster.Name, monster.ActiveEffectManager.ActiveEffects.Count);

        DisplayActions(displayActions);

        _logger.LogTrace(
            "Completed turn for monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}",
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

        _logger.LogTrace(
            "Recovered resources for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Maximum resource: {MaxResource}",
            player.Name, resourceBefore, player.Archetype.CurrentResource, player.Archetype.MaxResource);

        _logger.LogTrace(
            "Completed end-of-round time advancement for player {PlayerName}. Monster skills processed: {MonsterSkillCount}, Player skills processed: {PlayerSkillCount}",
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

    private AttackResolutionResult ExecuteMonsterAction(Monster monster, Player player, List<Monster> monsters)
    {
        if (MonsterSupportResolved == null)
            return monster.Attack(player, monsters);

        var supportSkills = monster.Skills.OfType<SupportSkill>()
            .Distinct<SupportSkill>(ReferenceEqualityComparer.Instance)
            .ToArray();

        void OnSupportResolved(ITargetable caster, SkillResolutionResult result)
        {
            if (ReferenceEquals(caster, monster))
                MonsterSupportResolved?.Invoke(monster, result);
        }

        try
        {
            foreach (var skill in supportSkills)
                skill.ActivationResolved += OnSupportResolved;

            return monster.Attack(player, monsters);
        }
        finally
        {
            foreach (var skill in supportSkills)
                skill.ActivationResolved -= OnSupportResolved;
        }
    }
}