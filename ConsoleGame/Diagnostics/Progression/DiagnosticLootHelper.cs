using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticLootHelper
{
    public static void CollectLoot(Player p, List<Monster> monsters, Floor floor, ILootService lootService,
        AdventureMode adventureMode, CombatEnduranceStats s, bool traceCombat, CombatEnduranceRunState? state = null)
    {
        var session = new GameSession(p, floor, adventureMode == AdventureMode.Campaign);

        foreach (var monster in monsters.Where(m => m.CurrentHealth <= 0))
        {
            var goldBefore = p.AvailableGold();
            var ingredientsBefore = p.Inventory.Ingredients.Sum(i => (long)i.Quantity);
            var ingredientsAlreadyLooted = monster.IngredientsLooted;

            var shared = state?.World != null && !ingredientsAlreadyLooted;
            var before = shared ? p.Inventory.Ingredients.GroupBy(i => i.IngredientId).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity)) : null;
            try
            {
                using var rewardEvent = shared ? state!.BeginEvent(DiagnosticRandomDomain.MonsterReward, floor.Level, state.MonsterIndex(monster)) : null;
                lootService.LootMonster(session, monster);
            }
            catch (TreasureException)
            {
                s.RejectedLoot++;
            }
            finally
            {
                if (shared && monster.IngredientsLooted)
                {
                    var rewards = p.Inventory.Ingredients.GroupBy(i => i.IngredientId)
                        .Select(g => new { IngredientId = g.Key, Quantity = g.Sum(i => (long)i.Quantity) - before!.GetValueOrDefault(g.Key) })
                        .Where(i => i.Quantity != 0).OrderBy(i => i.IngredientId).ToArray();
                    var rewardObservation = new
                    {
                        Ingredients = rewards,
                        Gold = p.AvailableGold() - goldBefore
                    };

                    var monsterIndex = state!.MonsterIndex(monster);

                    var fingerprints = state.WorldFingerprints
                                       ?? throw new InvalidOperationException("Missing endurance world fingerprint recorder.");

                    if (state.CanShareMonsterRewards)
                    {
                        fingerprints.Record(DiagnosticRandomDomain.MonsterReward, rewardObservation, floor.Level, monsterIndex);
                    }
                    else
                    {
                        fingerprints.RecordArchetypeSpecific(DiagnosticRandomDomain.MonsterReward,
                            rewardObservation, p.ArchetypeId, state.ScalingWeight, floor.Level, monsterIndex);
                    }
                }
                var ingredientGain = p.Inventory.Ingredients.Sum(i => (long)i.Quantity) - ingredientsBefore;

                s.Income += p.AvailableGold() - goldBefore;
                s.IngredientsLooted += checked((int)ingredientGain);

                if (!ingredientsAlreadyLooted && monster.IngredientsLooted)
                    s.MonstersLootedForIngredients++;

                if (traceCombat && ingredientGain > 0)
                    Console.WriteLine($"INGREDIENT LOOT: {monster.Name} awarded {ingredientGain} ingredients.");
            }
        }
    }
}