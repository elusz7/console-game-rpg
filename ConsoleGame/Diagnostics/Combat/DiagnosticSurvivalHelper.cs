
using ConsoleGame.Diagnostics.Random;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticSurvivalHelper
{
    public static void AddSupplies(Player player, IEnumerable<Item> pool, SurvivalRecoveryPolicy recovery, System.Random random)
        => AddSupplies(player, pool, recovery, random, null, null, null);

    public static void AddSupplies(Player player, IEnumerable<Item> pool, SurvivalRecoveryPolicy recovery, System.Random random,
        DiagnosticWorldSeedContext? world, IRandomProvider? runtimeRandom, DiagnosticWorldFingerprintHelper? fingerprints = null)
    {
        if (world != null && runtimeRandom == null)
            throw new ArgumentNullException(nameof(runtimeRandom));

        var preparation = world?.CreateRelatedScenario(player.Level, "preparation");

        if (fingerprints != null && fingerprints.Scenario != preparation)
            throw new ArgumentException("Supply fingerprints must use the shared preparation scenario.", nameof(fingerprints));

        var count = recovery switch
        {
            SurvivalRecoveryPolicy.LimitedSupplies => 1,
            SurvivalRecoveryPolicy.StockedSupplies => 3,
            _ => 0
        };

        foreach (var type in Enum.GetValues<ConsumableType>())
        for (var i = 0; i < count; i++)
        {
            Consumable template;

            using (DiagnosticProfiler.Measure(ProfileArea.SurvivalSupplySelection))
            {
                var selection = world == null ? random : new System.Random(DiagnosticSeedGenerator.GenerateEvent(preparation!, DiagnosticRandomDomain.SupplySelection, (int)type, i));

                template = PickItem(pool.OfType<Consumable>().Where(x => x.ConsumableType == type), selection, highest: true)
                    ?? throw new InvalidOperationException($"No eligible {type} supply at level {player.Level}.");
            }

            Consumable item;

            using (DiagnosticProfiler.Measure(ProfileArea.SurvivalSupplyGeneration))
            {
                if (world == null)
                {
                    item = GenerateConsumable(template);
                }
                else
                {
                    using var supplyEvent = world.BeginEvent(preparation!, DiagnosticRandomDomain.ItemStatRoll, 2, (int)type, i);

                    item = new Consumable(runtimeRandom ?? throw new ArgumentNullException(nameof(runtimeRandom)))
                    {
                        Name = template.Name,
                        Description = template.Description,
                        ItemType = template.ItemType,
                        RequiredLevel = template.RequiredLevel,
                        Weight = template.Weight,
                        ConsumableType = template.ConsumableType,
                        IsCore = false
                    };

                    item.CalculateStatsByLevel();
                    item.CalculateValue();

                    fingerprints?.Record(DiagnosticRandomDomain.SupplySelection, new
                    {
                        item.Name, item.RequiredLevel, item.ConsumableType,
                        item.Power, item.Durability, item.Value, item.Weight
                    }, (int)type, i);
                }
            }

            if (item.Power <= 0 || item.Durability <= 0)
                throw new InvalidOperationException("Invalid generated supply.");

            using (DiagnosticProfiler.Measure(ProfileArea.SurvivalSupplyInventory))
                player.Inventory.AddItem(item);
        }
    }

    // Counterfactual maintenance, including restoration of broken gear. Never used in production play.
    public static (long Health, long Durability) RecoverBetweenEncounters(Player player, IReadOnlyList<Item> equipment, SurvivalRecoveryPolicy policy)
    {
        long health = 0, durability = 0;

        if (policy is not (SurvivalRecoveryPolicy.PureCombat or SurvivalRecoveryPolicy.FullRecovery))
            return (0, 0);

        using (DiagnosticProfiler.Measure(ProfileArea.SurvivalEquipmentRecovery))
        {
            foreach (var item in equipment)
            {
                if (!player.Inventory.Items.Any(x => ReferenceEquals(x, item)))
                    throw new InvalidOperationException("Benchmark equipment disappeared.");

                durability += Item.MAX_DURABILITY - item.Durability;
                item.Durability = Item.MAX_DURABILITY;

                if (item is IEquippable e && !e.IsEquipped())
                    player.Equip(item);
            }
        }

        if (policy == SurvivalRecoveryPolicy.FullRecovery)
        {
            using var timing = DiagnosticProfiler.Measure(ProfileArea.SurvivalHealthRecovery);

            health = player.MaxHealth - player.CurrentHealth;
            player.CurrentHealth = player.MaxHealth;
        }

        player.ClearActionItems();

        return (health, durability);
    }
}
