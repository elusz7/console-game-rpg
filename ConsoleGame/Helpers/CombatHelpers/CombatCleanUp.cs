using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Removes active effects associated with defeated combatants.
/// </summary>
public static class CombatCleanUp
{
    /// <summary>
    /// Clears all effects on a defeated monster and removes support skill
    /// effects originating from that monster on other combatants.
    /// Elemental effects on surviving combatants are preserved.
    /// </summary>
    public static void CleanupDeadMonster(Monster monster, Player player, IEnumerable<Monster> monsters)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        monster.ActiveEffectManager.ClearAll();

        player.ActiveEffectManager.ClearSupportSkillEffectsBySourceCaster(monster);

        foreach (var otherMonster in monsters)
        {
            if (ReferenceEquals(otherMonster, monster))
                continue;

            otherMonster.ActiveEffectManager.ClearSupportSkillEffectsBySourceCaster(monster);
        }
    }

    /// <summary>
    /// Clears all remaining active effects at the end of a combat encounter.
    /// </summary>
    public static void CleanupEncounter(Player player, IEnumerable<Monster> monsters)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        player.ActiveEffectManager.ClearAll();

        foreach (var monster in monsters)
            monster.ActiveEffectManager.ClearAll();
    }
}