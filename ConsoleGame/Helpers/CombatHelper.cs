using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGame.Helpers.AdventureEnums;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Helpers.CombatHelpers.CombatCleanUp;

namespace ConsoleGame.Helpers;

public class CombatHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    EquipmentHelper equipmentHelper,
    CombatRoundCoordinator roundCoordinator,
    CombatDisplayHelper displayHelper,
    CombatSkillHelper combatSkillHelper,
    ILogger<CombatHelper> logger)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly EquipmentHelper _equipmentHelper = equipmentHelper ?? throw new ArgumentNullException(nameof(equipmentHelper));
    private readonly CombatRoundCoordinator _roundCoordinator = roundCoordinator ?? throw new ArgumentNullException(nameof(roundCoordinator));
    private readonly CombatDisplayHelper _displayHelper = displayHelper ?? throw new ArgumentNullException(nameof(displayHelper));
    private readonly CombatSkillHelper _skillHelper = combatSkillHelper ?? throw new ArgumentNullException(nameof(combatSkillHelper));
    private readonly ILogger<CombatHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public void CombatRunner(Player player, List<Monster> monsters)
{
    ArgumentNullException.ThrowIfNull(player);
    ArgumentNullException.ThrowIfNull(monsters);

    var roundNumber = 0;

    try
    {
        _logger.LogInformation("Combat encounter started for player {PlayerName}. Level: {PlayerLevel}, Health: {CurrentHealth}, Living monsters: {LivingMonsterCount}",
            player.Name, player.Level, player.CurrentHealth, monsters.Count(m => m.CurrentHealth > 0));

        _roundCoordinator.ConfigureDamageResolvers(player, monsters);

        var resourceBefore = player.Archetype.CurrentResource;

        player.RecoverAllResourcePower();

        _logger.LogDebug("Restored resources at encounter start for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}",
            player.Name, resourceBefore, player.Archetype.CurrentResource);

        while (player.CurrentHealth > 0)
        {
            var aliveMonsters = monsters
                .Where(m => m.CurrentHealth > 0)
                .ToList();

            if (aliveMonsters.Count == 0)
                break;

            roundNumber++;

            _logger.LogDebug("Starting combat round {RoundNumber} for player {PlayerName}. Health: {CurrentHealth}, Resource: {CurrentResource}, Living monsters: {LivingMonsterCount}",
                roundNumber, player.Name, player.CurrentHealth, player.Archetype.CurrentResource, aliveMonsters.Count);

            _roundCoordinator.ExecuteRound(
                player,
                aliveMonsters,
                () =>
                {
                    _outputManager.Display();

                    try
                    {
                        PlayerCombatTurn(player, aliveMonsters);
                    }
                    finally
                    {
                        _outputManager.Clear();
                    }
                },
                LogMonsterTurnStats,
                () => _displayHelper.DisplayActionItems(player, aliveMonsters)
            );
        }

        _displayHelper.DisplayActionItems(player, monsters);

        if (player.CurrentHealth <= 0)
        {
            _logger.LogInformation("Combat encounter ended in defeat for player {PlayerName}. Rounds started: {RoundCount}, Health: {CurrentHealth}, Remaining monsters: {LivingMonsterCount}",
                player.Name, roundNumber, player.CurrentHealth, monsters.Count(m => m.CurrentHealth > 0));
        }
        else
        {
            _logger.LogInformation("Combat encounter ended in victory for player {PlayerName}. Rounds started: {RoundCount}, Remaining health: {CurrentHealth}, Remaining resource: {CurrentResource}, Monsters defeated: {DefeatedMonsterCount}",
                player.Name, roundNumber, player.CurrentHealth, player.Archetype.CurrentResource, monsters.Count(m => m.CurrentHealth <= 0));
        }
    }
    finally
    {
        player.ActiveEffectManager.ClearAll();

        foreach (var monster in monsters)
            monster.ActiveEffectManager.ClearAll();

        _logger.LogDebug("Completed combat encounter cleanup for player {PlayerName}. Monster effects cleared for {MonsterCount} monsters.",
            player.Name, monsters.Count);
    }
}

    /// <summary>
    /// Runs the player's combat menu until an action successfully consumes the turn.
    /// </summary>
    private void PlayerCombatTurn(Player player, List<Monster> validTargets)
{
    var healthBeforeDoT = player.CurrentHealth;

    var dotEffects = player.ActiveEffectManager.ProcessDoTTicks(player);

    var died = dotEffects.EffectResults.Any(er => er.TargetDied);

    _logger.LogTrace("Processed damage-over-time effects for player {PlayerName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Target died: {TargetDied}",
        player.Name, healthBeforeDoT, player.CurrentHealth, died);

    if (died)
    {
        _logger.LogDebug("Player {PlayerName} was defeated by damage-over-time effects before selecting a combat action.",
            player.Name);

        return;
    }

    _outputManager.WriteLine(
        $"\nYour turn! You have {player.CurrentHealth} health and {player.Archetype.CurrentResource} {player.Archetype.ResourceName}.\n",
        ConsoleColor.Green);

    while (true)
    {
        var action = SelectCombatAction(player, validTargets);

        if (action == null)
        {
            _logger.LogTrace("Combat action selection cancelled or unavailable for player {PlayerName}.",
                player.Name);

            continue;
        }

        var result = ExecuteCombatAction(player, action, validTargets);

        _logger.LogTrace("Combat action {ActionType} resolved for player {PlayerName}. Turn consumed: {TurnConsumed}, Defeated targets: {DeadTargetCount}",
            action.GetType().Name, player.Name, result.TurnConsumed, result.DeadTargets.Count);

        foreach (var deadMonster in result.DeadTargets)
        {
            CleanupDeadMonster(deadMonster, player, validTargets);

            _logger.LogDebug("Completed combat death cleanup for monster {MonsterName} following player action {ActionType}.",
                deadMonster.Name, action.GetType().Name);
        }

        if (result.TurnConsumed)
        {
            _logger.LogTrace("Combat turn consumed for player {PlayerName} by action {ActionType}.",
                player.Name, action.GetType().Name);

            return;
        }
    }
}
    
    /// <summary>
    /// Displays the combat menu and creates the action selected by the player.
    /// Returns null when the selection is canceled or unavailable.
    /// </summary>
    private CombatAction? SelectCombatAction(Player player, List<Monster> validTargets)
    {
        var options = new Dictionary<string, CombatOptions>
        {
            ["Attack"] = CombatOptions.Attack,
            ["Use Skill"] = CombatOptions.UseSkill
        };

        if (player.Inventory.ContainsConsumables())
            options["Use Consumable"] = CombatOptions.UseConsumable;

        options["Skip Turn"] = CombatOptions.SkipTurn;

        _displayHelper.DisplayOptions(options.Keys);

        var choice = options.ElementAt(
            _inputManager.ReadInt("\tSelect an option: ", options.Count) - 1);

        _logger.LogTrace("Player {PlayerName} selected combat option {CombatOption}. Available options: {OptionCount}",
            player.Name, choice.Value, options.Count);

        switch (choice.Value)
        {
            case CombatOptions.Attack:
            {
                var target = validTargets.Count == 1
                    ? validTargets[0]
                    : SelectTarget(validTargets, "attack");

                return target == null ? null : new AttackAction(target);
            }

            case CombatOptions.UseSkill:
                return SelectSkillAction(player, validTargets);

            case CombatOptions.UseConsumable:
                return new UseConsumableAction();

            case CombatOptions.SkipTurn:
                return new SkipTurnAction();

            default:
                _outputManager.WriteLine("Invalid choice. Please try again.", ConsoleColor.Red);
                return null;
        }
    }
    
    /// <summary>
    /// Determines which skills are available and creates the selected skill action.
    /// </summary>
    private CombatAction? SelectSkillAction(Player player, List<Monster> targets)
{
    var availability = _skillHelper.GetAvailableSkills(player);

    var usableSkills = availability.UsableSkills;
    var waitingSkills = availability.WaitingSkills;

    _logger.LogTrace("Evaluated skill availability for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Current resource: {CurrentResource}",
        player.Name, usableSkills.Count, waitingSkills.Count, player.Archetype.CurrentResource);

    if (usableSkills.Count == 0)
    {
        _logger.LogDebug("No usable combat skills available for player {PlayerName}. Waiting skills: {WaitingSkillCount}",
            player.Name, waitingSkills.Count);

        if (waitingSkills.Count != 0)
        {
            _inputManager.Viewer(
                waitingSkills,
                s => ColorfulToStringHelper.SkillStatsString(player, s),
                "",
                _ => ConsoleColor.DarkRed);
        }

        _outputManager.WriteLine("No skills available to use currently.", ConsoleColor.Red);
        return null;
    }

    var skill = SelectSkill(player, usableSkills, waitingSkills);

    if (skill == null)
    {
        _logger.LogTrace("Skill selection cancelled for player {PlayerName}.", player.Name);

        _outputManager.WriteLine("Skill selection cancelled.");
        return null;
    }

    Monster? target = null;

    if (skill.TargetType == TargetType.SingleEnemy)
    {
        _outputManager.WriteLine();

        target = targets.Count == 1
            ? targets[0]
            : SelectTarget(targets, $"use {skill.Name} on");

        if (target == null)
        {
            _logger.LogTrace("Target selection cancelled for skill {SkillName} by player {PlayerName}.",
                skill.Name, player.Name);

            _outputManager.WriteLine("\nSkill use cancelled.\n", ConsoleColor.Red);
            return null;
        }
    }

    _logger.LogDebug("Player {PlayerName} selected skill {SkillName}. Target type: {TargetType}, Selected target: {TargetName}",
        player.Name, skill.Name, skill.TargetType, target?.Name);

    return new UseSkillAction(skill, target);
}
    
    /// <summary>
    /// Executes a selected combat action and returns its outcome.
    /// </summary>
    private CombatActionResult ExecuteCombatAction(
        Player player,
        CombatAction action,
        List<Monster> targets)
    {
        switch (action)
        {
            case AttackAction attack:
                return ExecuteAttack(player, attack.Target);
    
            case UseSkillAction skill:
                return ExecuteSkill(player, skill, targets);

            case UseConsumableAction:
                return UseConsumable(player, targets);

            case SkipTurnAction:
                _logger.LogDebug("Player {PlayerName} skipped their combat turn.", player.Name);

                _outputManager.WriteLine("\nSkipping Turn...", ConsoleColor.DarkRed);
                return CombatActionResult.Skipped();
    
            default:
                throw new InvalidOperationException(
                    $"Unsupported combat action: {action.GetType().Name}");
        }
    }
    
    /// <summary>
    /// Executes an attack against a previously selected target.
    /// </summary>
    private CombatActionResult ExecuteAttack(Player player, Monster target)
    {
        try
        {
            _logger.LogTrace("Player {PlayerName} is attacking monster {MonsterName}. Target health: {CurrentHealth}",
                player.Name, target.Name, target.CurrentHealth);

            var result = player.Attack(target);

            _logger.LogDebug("Player {PlayerName} completed attack against monster {MonsterName}. Standard damage: {StandardDamage}, Elemental damage: {ElementalDamage}, Dodged: {IsDodged}, Target died: {TargetDied}, Remaining target health: {CurrentHealth}",
                player.Name, target.Name, result.FinalStandardDamage, result.FinalElementalDamage,
                result.IsDodged, result.TargetDied, target.CurrentHealth);

            _outputManager.WriteLine();

            if (result.TargetDied)
                return CombatActionResult.Success() with { DeadTargets = [target] };

            return CombatActionResult.Success();
        }
        catch (EquipmentException ex)
        {
            _logger.LogDebug(ex, "Attack prevented for player {PlayerName} because of an equipment issue. Reason: {Reason}",
                player.Name, ex.Message);

            _outputManager.WriteLine("\nYou cannot attack with your bare hands!", ConsoleColor.Red);

            _equipmentHelper.EquipItem(player, true);
            _outputManager.WriteLine();

            return CombatActionResult.Failed();
        }
    }
    
    /// <summary>
    /// Activates a selected skill and handles any optional follow-up attack.
    /// </summary>
    private CombatActionResult ExecuteSkill(Player player, UseSkillAction action, List<Monster> targets)
{
    var skill = action.Skill;
    var killedMonsters = new List<Monster>();
    var resourceBefore = player.Archetype.CurrentResource;

    _logger.LogDebug("Player {PlayerName} is activating skill {SkillName}. Category: {SkillCategory}, Target type: {TargetType}, Resource before: {ResourceBefore}",
        player.Name, skill.Name, skill.SkillCategory, skill.TargetType, resourceBefore);

    try
    {
        switch (skill.TargetType)
        {
            case TargetType.Self:
                skill.Activate(player);
                break;

            case TargetType.SingleEnemy:
            {
                var singleEnemyResult = skill.Activate(player, singleEnemy: action.Target);

                if (singleEnemyResult.AttackResults.Any(ar => ar.TargetDied))
                    killedMonsters.Add(action.Target!);

                break;
            }

            case TargetType.AllEnemies:
            {
                List<ITargetable> enemyTargets = [.. targets];
                var allEnemiesResult = skill.Activate(player, multipleEnemies: enemyTargets);

                List<Monster> resultingDeaths = allEnemiesResult.AttackResults
                    .Select((attackResult, index) => new { attackResult, index })
                    .Where(x => x.attackResult.TargetDied)
                    .Select(x => (Monster)enemyTargets[x.index])
                    .ToList();

                killedMonsters.AddRange(resultingDeaths);
                break;
            }
        }
    }
    catch (Exception ex) when (
        ex is SkillCooldownException
            or SkillResourceException
            or InvalidTargetException
            or InvalidSkillLevelException
            or InvalidSkillConfigurationException)
    {
        if (ex is InvalidSkillConfigurationException or InvalidSkillLevelException)
        {
            _logger.LogWarning(ex, "Skill {SkillName} activation failed for player {PlayerName} because of invalid skill state.",
                skill.Name, player.Name);
        }
        else
        {
            _logger.LogDebug(ex, "Skill {SkillName} activation rejected for player {PlayerName}. Exception type: {ExceptionType}, Reason: {Reason}",
                skill.Name, player.Name, ex.GetType().Name, ex.Message);
        }

        _outputManager.WriteLine(ex.Message, ConsoleColor.Red);

        return CombatActionResult.Failed() with
        {
            DeadTargets = killedMonsters
        };
    }

    _logger.LogDebug("Player {PlayerName} successfully activated skill {SkillName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Defeated targets: {DeadTargetCount}",
        player.Name, skill.Name, resourceBefore, player.Archetype.CurrentResource, killedMonsters.Count);

    var livingTargets = targets
        .Where(target => target.CurrentHealth > 0)
        .ToList();

    if (skill.SkillCategory == SkillCategory.Support && livingTargets.Count > 0)
    {
        var result = OfferFollowUpAttack(player, livingTargets);

        killedMonsters.AddRange(result.DeadTargets);
    }

    return CombatActionResult.Success() with { DeadTargets = killedMonsters };
}

    /// <summary>
    /// Selects a target and executes a follow-up or standalone attack.
    /// </summary>
    private CombatActionResult Attack(Player player, List<Monster> targets)
    {
        var target = targets.Count == 1
            ? targets[0]
            : SelectTarget(targets, "attack");

        if (target == null)
        {
            _logger.LogTrace("Attack target selection cancelled for player {PlayerName}.",
                player.Name);

            return CombatActionResult.Cancelled();
        }

        return ExecuteAttack(player, target);
    }

    /// <summary>
    /// Uses a consumable and handles any optional follow-up attack.
    /// </summary>
    private CombatActionResult UseConsumable(Player player, List<Monster> validTargets)
    {
        var healthBefore = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;

        var used = _equipmentHelper.UseConsumable(player);

        if (!used)
        {
            _logger.LogDebug("Consumable use cancelled or unsuccessful for player {PlayerName}.",
                player.Name);

            return CombatActionResult.Failed();
        }

        _logger.LogDebug("Player {PlayerName} successfully used a consumable. Health before: {HealthBefore}, Health after: {HealthAfter}, Resource before: {ResourceBefore}, Resource after: {ResourceAfter}",
            player.Name, healthBefore, player.CurrentHealth, resourceBefore, player.Archetype.CurrentResource);

        var result = OfferFollowUpAttack(player, validTargets);

        return CombatActionResult.Success() with { DeadTargets = result.DeadTargets };
    }

    /// <summary>
    /// Prompts the player to select a monster for a combat action.
    /// </summary>
    private Monster? SelectTarget(List<Monster> validTargets, string purpose)
    {
        var target = _inputManager.Selector(
            validTargets,
            m => m.Name,
            $"Select a target to {purpose}",
            _ => ConsoleColor.DarkRed
        );

        _logger.LogTrace("Combat target selection for purpose {Purpose}. Available targets: {TargetCount}, Selected target: {TargetName}, Cancelled: {IsCancelled}",
            purpose, validTargets.Count, target?.Name, target == null);

        return target;
    }

    /// <summary>
    /// Displays available skills and prompts the player to select one.
    /// </summary>
    private Skill? SelectSkill(Player player, List<Skill> usableSkills, List<Skill> waitingSkills)
    {
        _outputManager.WriteLine();
        for (int i = 0; i < usableSkills.Count; i++)
        {
            _outputManager.WriteLine($"{i + 1}. {ColorfulToStringHelper.SkillStatsString(player, usableSkills[i])}",
                ColorfulToStringHelper.GetSkillColor(usableSkills[i]));
        }

        
        foreach (var waitingSkill in waitingSkills)
        {
            _outputManager.WriteLine($"---{ColorfulToStringHelper.SkillStatsString(player, waitingSkill)}",
                ConsoleColor.DarkRed);
        }

        int index = _inputManager.ReadInt("\tSelect a skill to use (-1 to cancel): ", usableSkills.Count, true) - 1;

        if (index < 0)
            return null;

        return usableSkills[index];
    }
    
    /// <summary>
    /// Offers the player an optional follow-up attack after using
    /// a support skill or consumable.
    /// </summary>
    private CombatActionResult OfferFollowUpAttack(Player player, List<Monster> targets)
    {
        var answer = _inputManager.ReadString("\nYou may also make an attack if you wish (y/n): ", ["y", "n"]);

        bool wantsToAttack = string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase);

        _logger.LogTrace("Player {PlayerName} responded to follow-up attack offer. Accepted: {FollowUpAccepted}, Available targets: {TargetCount}",
            player.Name, wantsToAttack, targets.Count);

        if (wantsToAttack)
        {
            var result = Attack(player, targets);

            _logger.LogTrace("Follow-up attack resolved for player {PlayerName}. Attack consumed turn: {TurnConsumed}, Defeated targets: {DeadTargetCount}",
                player.Name, result.TurnConsumed, result.DeadTargets.Count);

            return result;
        }

        return CombatActionResult.Skipped();
    }
    
    /// <summary>
    /// Logs the monster's effective combat statistics before its attack.
    /// </summary>
    private void LogMonsterTurnStats(Monster monster)
    {
        if (!_logger.IsEnabled(LogLevel.Trace))
            return;

        _logger.LogTrace("Monster {MonsterName} combat statistics. Health: {CurrentHealth}/{MaxHealth}, Damage type: {DamageType}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}",
            monster.Name, monster.CurrentHealth, monster.MaxHealth, monster.DamageType,
            monster.GetStat(StatType.Attack), monster.GetStat(StatType.Defense), monster.GetStat(StatType.Resistance));
    }
}