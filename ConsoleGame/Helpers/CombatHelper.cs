using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGame.Helpers.CombatHelpers.CombatCleanUp;

namespace ConsoleGame.Helpers;

public class CombatHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    CombatItemHelper itemHelper,
    CombatRoundCoordinator roundCoordinator,
    CombatDisplayHelper displayHelper,
    CombatSkillHelper combatSkillHelper,
    ILogger<CombatHelper> logger) : ICombatHelper
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly CombatItemHelper _itemHelper = itemHelper ?? throw new ArgumentNullException(nameof(itemHelper));
    private readonly CombatRoundCoordinator _roundCoordinator = roundCoordinator ?? throw new ArgumentNullException(nameof(roundCoordinator));
    private readonly CombatDisplayHelper _displayHelper = displayHelper ?? throw new ArgumentNullException(nameof(displayHelper));
    private readonly CombatSkillHelper _skillHelper = combatSkillHelper ?? throw new ArgumentNullException(nameof(combatSkillHelper));
    private readonly ILogger<CombatHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private enum CombatOptions
    {
        Attack = 0,
        UseSkill = 1,
        UseConsumable = 2,
        SkipTurn = 3
    }

    private const string FollowUpAttackPrompt = "making a follow-up attack";

    public void CombatRunner(IPlayer player, List<Monster> monsters)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        var roundNumber = 0;

        var hasDisplayedResultsHeading = false;

        void DisplayPendingActions(List<Monster> participants)
        {
            if (_displayHelper.DisplayActionItems((Player)player, participants, includeHeading: !hasDisplayedResultsHeading))
                hasDisplayedResultsHeading = true;
        }

        try
        {
            _logger.LogInformation("Combat encounter started for player {PlayerName}. Level: {PlayerLevel}, Health: {CurrentHealth}, Living monsters: {LivingMonsterCount}",
                player.Name, player.Level, player.CurrentHealth, monsters.Count(m => m.CurrentHealth > 0));

            _roundCoordinator.ConfigureDamageResolvers((Player)player, monsters);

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
                    (Player)player,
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
                            hasDisplayedResultsHeading = false;
                        }
                    },
                    LogMonsterTurnStats,
                    () => DisplayPendingActions(aliveMonsters)
                );
            }

            DisplayPendingActions(monsters);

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
            CleanupEncounter((Player)player, monsters);

            _logger.LogDebug("Completed combat encounter cleanup for player {PlayerName}. Monster effects cleared for {MonsterCount} monsters.",
                player.Name, monsters.Count);
        }
    }

    /// <summary>
    /// Runs the player's combat menu until an action successfully consumes
    /// the turn or no living combat targets remain.
    /// </summary>
    private void PlayerCombatTurn(IPlayer player, List<Monster> validTargets)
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

        while (player.CurrentHealth > 0 && validTargets.Any(m => m.CurrentHealth > 0))
        {
            DisplayCombatStatus(player, validTargets);

            var action = SelectCombatAction(player, validTargets);

            if (action == null)
            {
                _logger.LogTrace("Combat action selection cancelled or unavailable for player {PlayerName}.",
                    player.Name);

                continue;
            }

            // No action should execute if the encounter ended during selection.
            if (player.CurrentHealth <= 0 || !validTargets.Any(m => m.CurrentHealth > 0))
                return;

            var result = ExecuteCombatAction(player, action, validTargets);

            _logger.LogTrace("Combat action {ActionType} resolved for player {PlayerName}. Turn consumed: {TurnConsumed}, Defeated targets: {DeadTargetCount}",
                action.GetType().Name, player.Name, result.TurnConsumed, result.DeadTargets.Count);

            foreach (var deadMonster in result.DeadTargets)
            {
                CleanupDeadMonster(deadMonster, (Player)player, validTargets);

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
    /// Displays current player health, resources, and living enemies.
    /// </summary>
    private void DisplayCombatStatus(IPlayer player, List<Monster> targets)
    {
        var resourceName = string.IsNullOrWhiteSpace(player.Archetype.ResourceName)
            ? "Resources"
            : player.Archetype.ResourceName;

        _outputManager.WriteLine("\nYour turn!", ConsoleColor.Green);

        _outputManager.WriteLine(
            $"Health: {player.CurrentHealth}/{player.MaxHealth}",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            $"{resourceName}: {player.Archetype.CurrentResource}/{player.Archetype.MaxResource}",
            ConsoleColor.Cyan);

        _outputManager.WriteLine("\nLiving Enemies", ConsoleColor.Yellow);

        foreach (var target in targets.Where(m => m.CurrentHealth > 0))
        {
            _outputManager.WriteLine(FormatTarget(target), ConsoleColor.White);
        }
    }

    /// <summary>
    /// Displays the combat menu and creates the selected combat action.
    /// Returns null when selection is cancelled, invalid, or unavailable.
    /// </summary>
    private CombatAction? SelectCombatAction(IPlayer player, List<Monster> validTargets)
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

        // Combat cannot be exited by cancelling the primary action menu.
        var selection = _inputManager.ReadMenuChoice(options.Count, false);

        if (selection < 1 || selection > options.Count)
        {
            _logger.LogDebug("Invalid combat menu choice {MenuChoice} for player {PlayerName}. Available options: {OptionCount}",
                selection, player.Name, options.Count);

            _outputManager.WriteLine("Invalid choice. Please try again.", ConsoleColor.Red);

            return null;
        }

        var choice = options.ElementAt(selection - 1).Value;

        _logger.LogTrace("Player {PlayerName} selected combat option {CombatOption}. Available options: {OptionCount}",
            player.Name, choice, options.Count);

        switch (choice)
        {
            case CombatOptions.Attack:
            {
                var target = SelectTarget(validTargets, "attack");

                if (target == null)
                {
                    _outputManager.WriteLine("Attack selection cancelled or unavailable.", ConsoleColor.Yellow);

                    return null;
                }

                return new AttackAction(target);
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
    /// No skills are activated during selection.
    /// </summary>
    private CombatAction? SelectSkillAction(IPlayer player, List<Monster> targets)
    {
        var availability = _skillHelper.GetAvailableSkills((Player)player);

        var usableSkills = availability.UsableSkills;
        var waitingSkills = availability.WaitingSkills;
        var unavailableSkills = _skillHelper.GetUnavailableSkills((Player)player)
            .Where(skill => skill.RequiredLevel <= player.Level)
            .ToList();

        _logger.LogTrace("Evaluated skill availability for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Current resource: {CurrentResource}",
            player.Name, usableSkills.Count, waitingSkills.Count, player.Archetype.CurrentResource);

        if (usableSkills.Count == 0)
        {
            _logger.LogDebug("No usable combat skills available for player {PlayerName}. Waiting skills: {WaitingSkillCount}",
                player.Name, waitingSkills.Count);

            if (unavailableSkills.Count > 0)
            {
                _outputManager.WriteLine("\n=== Combat Skills ===", ConsoleColor.Cyan);

                DisplayUnavailableSkills(player, unavailableSkills);
            }

            _outputManager.WriteLine("No skills available to use currently.", ConsoleColor.Red);

            return null;
        }

        var skill = SelectSkill(player, usableSkills, unavailableSkills);

        if (skill == null)
        {
            _logger.LogTrace("Skill selection cancelled for player {PlayerName}.",
                player.Name);

            _outputManager.WriteLine("Skill selection cancelled.", ConsoleColor.Yellow);

            return null;
        }

        Monster? target = null;

        if (skill.TargetType == TargetType.SingleEnemy)
        {
            target = SelectTarget(targets, $"use {skill.Name} on");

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
    /// Executes a previously selected combat action.
    /// </summary>
    private CombatActionResult ExecuteCombatAction(IPlayer player, CombatAction action, List<Monster> targets)
    {
        switch (action)
        {
            case AttackAction attack:
                if (!IsAvailableTarget(targets, attack.Target))
                {
                    _outputManager.WriteLine("The selected target is no longer available.", ConsoleColor.Red);

                    return CombatActionResult.Failed();
                }

                return ExecuteAttack(player, attack.Target);

            case UseSkillAction skill:
                return ExecuteSkill(player, skill, targets);

            case UseConsumableAction:
                return UseConsumable(player, targets);

            case SkipTurnAction:
                _logger.LogDebug("Player {PlayerName} skipped their combat turn.", player.Name);

                player.AddActionItem("Skipping Turn...");

                return CombatActionResult.Skipped();

            default:
                throw new InvalidOperationException(
                    $"Unsupported combat action: {action.GetType().Name}");
        }
    }

    /// <summary>
    /// Executes an attack against a previously selected target.
    /// </summary>
    private CombatActionResult ExecuteAttack(IPlayer player, Monster target)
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

            _itemHelper.EquipWeapon((Player)player);

            _outputManager.WriteLine();

            return CombatActionResult.Failed();
        }
    }

    /// <summary>
    /// Revalidates and activates a selected skill, then handles any
    /// optional follow-up attack.
    /// </summary>
    private CombatActionResult ExecuteSkill(IPlayer player, UseSkillAction action, List<Monster> targets)
    {
        var skill = action.Skill;

        // Availability may have changed since the skill was selected.
        if (!_skillHelper.IsSkillUsable((Player)player, skill))
        {
            var reason = _skillHelper.GetUnavailableSkillReason((Player)player, skill)
                         ?? "This skill is currently unavailable.";

            _logger.LogDebug("Selected skill {SkillName} is no longer available for player {PlayerName}. Reason: {Reason}",
                skill.Name, player.Name, reason);

            _outputManager.WriteLine($"{skill.Name}: {reason}", ConsoleColor.Red);

            return CombatActionResult.Failed();
        }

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
                    if (!IsAvailableTarget(targets, action.Target))
                        throw new InvalidTargetException("The selected target is no longer available.");

                    var singleEnemyResult = skill.Activate(player, singleEnemy: action.Target);

                    if (singleEnemyResult.AttackResults.Any(ar => ar.TargetDied))
                        killedMonsters.Add(action.Target!);

                    break;
                }

                case TargetType.AllEnemies:
                {
                    List<ITargetable> enemyTargets = [
                        .. targets.Where(target => target.CurrentHealth > 0)
                    ];

                    if (enemyTargets.Count == 0)
                        throw new InvalidTargetException("No living enemies are available.");

                    var allEnemiesResult = skill.Activate(player, multipleEnemies: enemyTargets);

                    List<Monster> resultingDeaths = allEnemiesResult.AttackResults
                        .Select((attackResult, index) => new { attackResult, index })
                        .Where(x => x.attackResult.TargetDied)
                        .Select(x => (Monster)enemyTargets[x.index])
                        .ToList();

                    killedMonsters.AddRange(resultingDeaths);

                    break;
                }

                default:
                    throw new InvalidTargetException("Unsupported combat skill target type.");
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

        return CombatActionResult.Success() with
        {
            DeadTargets = killedMonsters
        };
    }

    /// <summary>
    /// Selects and executes a follow-up or standalone attack.
    /// </summary>
    private CombatActionResult Attack(IPlayer player, List<Monster> targets)
    {
        var target = SelectTarget(targets, "attack");

        if (target == null)
        {
            _logger.LogTrace("Attack target selection cancelled for player {PlayerName}.",
                player.Name);

            _outputManager.WriteLine("Attack selection cancelled or unavailable.", ConsoleColor.Yellow);

            return CombatActionResult.Cancelled();
        }

        return ExecuteAttack(player, target);
    }

    /// <summary>
    /// Uses a consumable and handles any optional follow-up attack.
    /// </summary>
    private CombatActionResult UseConsumable(IPlayer player, List<Monster> validTargets)
    {
        var healthBefore = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;

        var used = _itemHelper.UseConsumable((Player)player);

        if (!used)
        {
            _logger.LogDebug("Consumable use cancelled or unsuccessful for player {PlayerName}.",
                player.Name);

            return CombatActionResult.Failed();
        }

        _logger.LogDebug("Player {PlayerName} successfully used a consumable. Health before: {HealthBefore}, Health after: {HealthAfter}, Resource before: {ResourceBefore}, Resource after: {ResourceAfter}",
            player.Name, healthBefore, player.CurrentHealth, resourceBefore, player.Archetype.CurrentResource);

        var result = OfferFollowUpAttack(player, validTargets);

        return CombatActionResult.Success() with
        {
            DeadTargets = result.DeadTargets
        };
    }

    /// <summary>
    /// Selects a living monster for a combat action.
    /// Automatically selects the target when only one living enemy remains.
    /// </summary>
    private Monster? SelectTarget(List<Monster> validTargets, string purpose)
    {
        var livingTargets = validTargets
            .Where(target => target.CurrentHealth > 0)
            .ToList();

        if (livingTargets.Count == 0)
        {
            _outputManager.WriteLine("No living targets are available.", ConsoleColor.Red);

            return null;
        }

        if (livingTargets.Count == 1)
            return livingTargets[0];

        _outputManager.WriteLine("\n=== Select Target ===", ConsoleColor.Cyan);

        var target = _inputManager.Selector(
            livingTargets,
            FormatTarget,
            $"Select a target to {purpose}",
            _ => ConsoleColor.DarkRed
        );

        // A returned target must have been offered and must remain alive.
        if (target != null &&
            (!IsAvailableTarget(livingTargets, target) ||
             !IsAvailableTarget(validTargets, target)))
        {
            _outputManager.WriteLine("The selected target is no longer available.", ConsoleColor.Red);

            target = null;
        }

        _logger.LogTrace("Combat target selection for purpose {Purpose}. Available targets: {TargetCount}, Selected target: {TargetName}, Cancelled: {IsCancelled}",
            purpose, livingTargets.Count, target?.Name, target == null);

        return target;
    }

    /// <summary>
    /// Displays available skills and prompts the player to select one.
    /// Unavailable skills are displayed without selection numbers.
    /// </summary>
    private Skill? SelectSkill(IPlayer player, List<Skill> usableSkills, List<Skill> unavailableSkills)
    {
        _outputManager.WriteLine("\n=== Combat Skills ===", ConsoleColor.Cyan);
        _outputManager.WriteLine("Available Skills", ConsoleColor.Yellow);

        for (var i = 0; i < usableSkills.Count; i++)
        {
            var skill = usableSkills[i];

            _outputManager.WriteLine(
                $"{i + 1}. {ColorfulToStringHelper.SkillStatsString((Player)player, skill)}",
                ColorfulToStringHelper.GetSkillColor(skill));
        }

        DisplayUnavailableSkills(player, unavailableSkills);

        _outputManager.WriteLine("0. Back", ConsoleColor.Yellow);

        while (true)
        {
            var selection = _inputManager.ReadMenuChoice(usableSkills.Count, true);

            if (selection == 0)
                return null;

            if (selection >= 1 && selection <= usableSkills.Count)
                return usableSkills[selection - 1];

            _outputManager.WriteLine("Invalid skill selection. Please try again.", ConsoleColor.Red);
        }
    }

    /// <summary>
    /// Displays contextual availability reasons without offering
    /// unavailable skills as selectable actions.
    /// </summary>
    private void DisplayUnavailableSkills(IPlayer player, List<Skill> unavailableSkills)
    {
        if (unavailableSkills.Count == 0)
            return;

        _outputManager.WriteLine("\nUnavailable Skills", ConsoleColor.Yellow);

        foreach (var skill in unavailableSkills)
        {
            var reason = _skillHelper.GetUnavailableSkillReason((Player)player, skill);

            if (reason == null)
                continue;

            _outputManager.WriteLine(
                $"{skill.Name} [Unavailable: {reason}]",
                ConsoleColor.DarkRed);
        }
    }

    /// <summary>
    /// Offers an optional follow-up attack after successful use
    /// of a support skill or consumable.
    /// </summary>
    private CombatActionResult OfferFollowUpAttack(IPlayer player, List<Monster> targets)
    {
        var livingTargets = targets
            .Where(target => target.CurrentHealth > 0)
            .ToList();

        if (player.CurrentHealth <= 0 || livingTargets.Count == 0)
            return CombatActionResult.Cancelled();

        _outputManager.WriteLine(
            "\nYou may also make an attack if you wish.",
            ConsoleColor.Yellow);

        var wantsToAttack = _inputManager.ConfirmAction(FollowUpAttackPrompt);

        _logger.LogTrace("Player {PlayerName} responded to follow-up attack offer. Accepted: {FollowUpAccepted}, Available targets: {TargetCount}",
            player.Name, wantsToAttack, livingTargets.Count);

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
    /// Determines whether the runtime target remains alive
    /// and belongs to the supplied combatant collection.
    /// </summary>
    private static bool IsAvailableTarget(IEnumerable<Monster> targets, Monster? target) =>
        target is { CurrentHealth: > 0 } &&
        targets.Any(monster => ReferenceEquals(monster, target));

    private static string FormatTarget(Monster monster) =>
        $"{monster.Name} [Level: {monster.Level}, Health: {monster.CurrentHealth}/{monster.MaxHealth}, Damage: {monster.DamageType}]";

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