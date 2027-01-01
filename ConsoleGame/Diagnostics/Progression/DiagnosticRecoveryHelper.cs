using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Diagnostics.Progression;

public class DiagnosticRecoveryHelper
{
    public static void Rest(Player player, CombatEnduranceStats stats, bool traceCombat)
    {
        if (player.CurrentHealth <= 0 || player.CurrentHealth >= player.MaxHealth) return;

        var restored = player.MaxHealth - player.CurrentHealth;

        player.CurrentHealth = player.MaxHealth;

        stats.RestCount++;
        stats.HealthRestoredByResting += restored;

        if (traceCombat)
            Console.WriteLine($"ENTRANCE REST: Restored {restored} HP. Health: {player.CurrentHealth}/{player.MaxHealth}");
    }

    public static int Charges(Player player, ConsumableType type)
    {
        return player.Inventory.Items.OfType<Consumable>()
            .Where(c => c.ConsumableType == type)
            .Sum(c => Math.Max(0, c.Durability));
    }
}