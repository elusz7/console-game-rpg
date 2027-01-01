using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Determines which skills a player can currently use during combat
/// and provides contextual explanations for unavailable skills.
/// </summary>
public class CombatSkillHelper(ILogger<CombatSkillHelper> logger)
{
    private readonly ILogger<CombatSkillHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private enum SkillAvailabilityState
    {
        Locked,
        Usable,
        Waiting,
        Excluded
    }

    /// <summary>
    /// Determines whether a specific runtime skill belonging to the player
    /// is currently usable without constructing availability collections.
    /// </summary>
    public bool IsSkillUsable(Player player, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);

        return OwnsSkill(player, skill) &&
               ClassifySkill(player, skill) == SkillAvailabilityState.Usable;
    }

    /// <summary>
    /// Determines which unlocked skills are usable and which are waiting
    /// for sufficient resources or cooldown recovery.
    /// </summary>
    public CombatSkillAvailability GetAvailableSkills(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var currentResource = player.Archetype.CurrentResource;
        var maxResource = player.Archetype.MaxResource;
        var allSkills = player.Archetype.Skills;

        var traceEnabled = _logger.IsEnabled(LogLevel.Trace);
        var debugEnabled = _logger.IsEnabled(LogLevel.Debug);

        if (traceEnabled)
        {
            _logger.LogTrace("Evaluating combat skill availability for player {PlayerName}. Level: {PlayerLevel}, Current resource: {CurrentResource}, Maximum resource: {MaxResource}, Total skills: {TotalSkillCount}",
                player.Name, player.Level, currentResource, maxResource, allSkills.Count);
        }

        var usableSkills = new List<Skill>();
        var waitingSkills = new List<Skill>();
        var usableUltimateSkills = new List<Skill>();
        var waitingUltimateSkills = new List<Skill>();

        var unlockedSkillCount = 0;
        var lockedSkillCount = 0;
        var excludedSkillCount = 0;

        foreach (var skill in allSkills)
        {
            var state = ClassifySkill(player, skill);

            if (state == SkillAvailabilityState.Locked)
            {
                lockedSkillCount++;

                if (traceEnabled)
                {
                    _logger.LogTrace("Skill {SkillName} is locked for player {PlayerName}. Required level: {RequiredLevel}, Player level: {PlayerLevel}",
                        skill.Name, player.Name, skill.RequiredLevel, player.Level);
                }

                continue;
            }

            unlockedSkillCount++;

            var isUltimate = skill is UltimateSkill;

            switch (state)
            {
                case SkillAvailabilityState.Usable:
                    if (isUltimate)
                        usableUltimateSkills.Add(skill);
                    else
                        usableSkills.Add(skill);

                    break;

                case SkillAvailabilityState.Waiting:
                    if (isUltimate)
                        waitingUltimateSkills.Add(skill);
                    else
                        waitingSkills.Add(skill);

                    break;

                case SkillAvailabilityState.Excluded:
                    excludedSkillCount++;
                    break;

                default:
                    throw new InvalidOperationException("Unknown combat skill availability state.");
            }

            if (traceEnabled)
                LogSkillAvailability(player, skill, state);
        }

        // Preserve the original ordering: regular skills before ultimate skills.
        usableSkills.AddRange(usableUltimateSkills);
        waitingSkills.AddRange(waitingUltimateSkills);

        if (traceEnabled)
        {
            _logger.LogTrace("Evaluated skill unlock requirements for player {PlayerName}. Unlocked skills: {UnlockedSkillCount}, Locked skills: {LockedSkillCount}",
                player.Name, unlockedSkillCount, lockedSkillCount);
        }

        if (debugEnabled)
        {
            _logger.LogDebug("Completed combat skill availability evaluation for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Locked skills: {LockedSkillCount}, Excluded skills: {ExcludedSkillCount}",
                player.Name, usableSkills.Count, waitingSkills.Count, lockedSkillCount, excludedSkillCount);
        }

        return new CombatSkillAvailability(usableSkills, waitingSkills);
    }

    /// <summary>
    /// Returns all currently unavailable skills for informational presentation,
    /// including locked, waiting, and excluded skills.
    /// These skills must not be offered as selectable combat actions.
    /// </summary>
    public List<Skill> GetUnavailableSkills(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return player.Archetype.Skills
            .Where(skill => ClassifySkill(player, skill) != SkillAvailabilityState.Usable)
            .OrderBy(skill => skill is UltimateSkill)
            .ToList();
    }

    /// <summary>
    /// Explains why a runtime skill cannot currently be used.
    /// Returns null when the skill is available.
    /// This method does not modify combat state.
    /// </summary>
    public string? GetUnavailableSkillReason(Player player, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);

        if (!OwnsSkill(player, skill))
            return "This skill does not belong to the player.";

        var state = ClassifySkill(player, skill);

        if (state == SkillAvailabilityState.Usable)
            return null;

        if (state == SkillAvailabilityState.Locked)
            return $"Requires level {skill.RequiredLevel} (current level: {player.Level}).";

        var reasons = new List<string>();

        var currentResource = player.Archetype.CurrentResource;
        var maxResource = player.Archetype.MaxResource;

        var resourceName = string.IsNullOrWhiteSpace(player.Archetype.ResourceName)
            ? "resources"
            : player.Archetype.ResourceName;

        var remainingTurns = Math.Max(0L, (long)skill.Cooldown - skill.ElapsedTime);

        if (skill is UltimateSkill ultimateSkill)
        {
            if (!ultimateSkill.IsReady)
            {
                var turnLabel = remainingTurns == 1 ? "turn" : "turns";

                reasons.Add($"Charging: {remainingTurns} {turnLabel} remaining.");
            }
        }
        else if (skill.IsOnCooldown)
        {
            var turnLabel = remainingTurns == 1 ? "turn" : "turns";

            reasons.Add($"Cooldown: {remainingTurns} {turnLabel} remaining.");
        }

        if (skill.Cost > maxResource)
        {
            reasons.Add($"Requires {skill.Cost} {resourceName} (maximum: {maxResource}).");
        }
        else if (skill.Cost > currentResource)
        {
            reasons.Add($"Requires {skill.Cost} {resourceName} (available: {currentResource}).");
        }

        return reasons.Count > 0
            ? string.Join(" ", reasons)
            : "This skill is currently unavailable.";
    }

    // -------------------------------------------------------
    // Runtime ownership validation
    // -------------------------------------------------------

    private static bool OwnsSkill(Player player, Skill skill)
    {
        foreach (var runtimeSkill in player.Archetype.Skills)
        {
            if (ReferenceEquals(runtimeSkill, skill))
                return true;
        }

        return false;
    }

    // -------------------------------------------------------
    // Shared production availability classification
    // -------------------------------------------------------

    private static SkillAvailabilityState ClassifySkill(Player player, Skill skill)
    {
        if (skill.RequiredLevel > player.Level)
            return SkillAvailabilityState.Locked;

        var currentResource = player.Archetype.CurrentResource;

        if (skill is UltimateSkill ultimateSkill)
        {
            if (!ultimateSkill.IsReady)
                return SkillAvailabilityState.Waiting;

            return skill.Cost <= currentResource
                ? SkillAvailabilityState.Usable
                : SkillAvailabilityState.Excluded;
        }

        if (skill.Cost <= currentResource && !skill.IsOnCooldown)
            return SkillAvailabilityState.Usable;

        if (skill.Cost > player.Archetype.MaxResource)
            return SkillAvailabilityState.Excluded;

        return SkillAvailabilityState.Waiting;
    }

    // -------------------------------------------------------
    // Structured logging
    // -------------------------------------------------------

    private void LogSkillAvailability(Player player, Skill skill, SkillAvailabilityState state)
    {
        var currentResource = player.Archetype.CurrentResource;
        var maxResource = player.Archetype.MaxResource;

        if (skill is UltimateSkill)
        {
            switch (state)
            {
                case SkillAvailabilityState.Waiting:
                    _logger.LogTrace("Ultimate skill {SkillName} is waiting for readiness for player {PlayerName}.",
                        skill.Name, player.Name);
                    break;

                case SkillAvailabilityState.Usable:
                    _logger.LogTrace("Ultimate skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}",
                        skill.Name, player.Name, skill.Cost, currentResource);
                    break;

                case SkillAvailabilityState.Excluded:
                    _logger.LogTrace("Ultimate skill {SkillName} is ready but has insufficient resources for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}",
                        skill.Name, player.Name, skill.Cost, currentResource);
                    break;
            }

            return;
        }

        switch (state)
        {
            case SkillAvailabilityState.Usable:
                _logger.LogTrace("Skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}",
                    skill.Name, player.Name, skill.Cost, currentResource);
                break;

            case SkillAvailabilityState.Excluded:
                _logger.LogTrace("Skill {SkillName} exceeds maximum resources for player {PlayerName}. Cost: {SkillCost}, Maximum resource: {MaxResource}",
                    skill.Name, player.Name, skill.Cost, maxResource);
                break;

            case SkillAvailabilityState.Waiting:
                _logger.LogTrace("Skill {SkillName} is waiting for player {PlayerName}. Insufficient resources: {InsufficientResources}, On cooldown: {IsOnCooldown}, Cost: {SkillCost}, Current resource: {CurrentResource}",
                    skill.Name, player.Name, skill.Cost > currentResource, skill.IsOnCooldown, skill.Cost, currentResource);
                break;
        }
    }
}