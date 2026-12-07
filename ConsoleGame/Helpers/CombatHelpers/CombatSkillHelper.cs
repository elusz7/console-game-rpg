
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Determines which skills a player can currently use during combat.
/// </summary>
public class CombatSkillHelper(ILogger<CombatSkillHelper> logger)
{
    private readonly ILogger<CombatSkillHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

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

        _logger.LogTrace("Evaluating combat skill availability for player {PlayerName}. Level: {PlayerLevel}, Current resource: {CurrentResource}, Maximum resource: {MaxResource}, Total skills: {TotalSkillCount}",
            player.Name, player.Level, currentResource, maxResource, allSkills.Count);

        var usableSkills = new List<Skill>();
        var waitingSkills = new List<Skill>();
        var usableUltimateSkills = new List<Skill>();
        var waitingUltimateSkills = new List<Skill>();

        var unlockedSkillCount = 0;
        var lockedSkillCount = 0;
        var excludedSkillCount = 0;

        foreach (var skill in allSkills)
        {
            if (skill.RequiredLevel > player.Level)
            {
                lockedSkillCount++;

                _logger.LogTrace("Skill {SkillName} is locked for player {PlayerName}. Required level: {RequiredLevel}, Player level: {PlayerLevel}",
                    skill.Name, player.Name, skill.RequiredLevel, player.Level);

                continue;
            }

            unlockedSkillCount++;

            if (skill is UltimateSkill ultimateSkill)
            {
                if (!ultimateSkill.IsReady)
                {
                    waitingUltimateSkills.Add(skill);

                    _logger.LogTrace("Ultimate skill {SkillName} is waiting for readiness for player {PlayerName}.",
                        skill.Name, player.Name);
                }
                else if (skill.Cost <= currentResource)
                {
                    usableUltimateSkills.Add(skill);

                    _logger.LogTrace("Ultimate skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}",
                        skill.Name, player.Name, skill.Cost, currentResource);
                }
                else
                {
                    excludedSkillCount++;

                    _logger.LogTrace("Ultimate skill {SkillName} is ready but has insufficient resources for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}",
                        skill.Name, player.Name, skill.Cost, currentResource);
                }

                continue;
            }

            var hasSufficientResources = skill.Cost <= currentResource;
            var isOnCooldown = skill.IsOnCooldown;

            if (hasSufficientResources && !isOnCooldown)
            {
                usableSkills.Add(skill);

                _logger.LogTrace("Skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}",
                    skill.Name, player.Name, skill.Cost, currentResource);

                continue;
            }

            if (skill.Cost > maxResource)
            {
                excludedSkillCount++;

                _logger.LogTrace("Skill {SkillName} exceeds maximum resources for player {PlayerName}. Cost: {SkillCost}, Maximum resource: {MaxResource}",
                    skill.Name, player.Name, skill.Cost, maxResource);

                continue;
            }

            waitingSkills.Add(skill);

            _logger.LogTrace("Skill {SkillName} is waiting for player {PlayerName}. Insufficient resources: {InsufficientResources}, On cooldown: {IsOnCooldown}, Cost: {SkillCost}, Current resource: {CurrentResource}",
                skill.Name, player.Name, !hasSufficientResources, isOnCooldown, skill.Cost, currentResource);
        }

        // Preserve the original ordering: regular skills before ultimate skills.
        usableSkills.AddRange(usableUltimateSkills);
        waitingSkills.AddRange(waitingUltimateSkills);

        _logger.LogTrace("Evaluated skill unlock requirements for player {PlayerName}. Unlocked skills: {UnlockedSkillCount}, Locked skills: {LockedSkillCount}",
            player.Name, unlockedSkillCount, lockedSkillCount);

        _logger.LogDebug("Completed combat skill availability evaluation for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Locked skills: {LockedSkillCount}, Excluded skills: {ExcludedSkillCount}",
            player.Name, usableSkills.Count, waitingSkills.Count, lockedSkillCount, excludedSkillCount);

        return new CombatSkillAvailability(usableSkills, waitingSkills);
    }
}