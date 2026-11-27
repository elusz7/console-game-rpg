using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Services;

public class LootService(IMonsterDropDao monsterDropDao) : ILootService
{
    private readonly IMonsterDropDao _monsterDropDao = monsterDropDao;

    // Transfers a monster's treasure and removes the monster
    // from the room and floor after the attempt.
    public void LootMonster(GameSession session, IMonster monster)
    {
        // Validate inputs before accessing game state.
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(monster);

        if (monster.CurrentHealth >= 1)
            throw new TreasureException(
                $"You think it might be better to defeat {monster.Name} before trying to take its treasure.");

        try
        {
            if (!monster.IngredientsLooted)
            {
                LootIngredientsFromMonster(monster, session.Player);
                monster.IngredientsLooted = true;
            }

            if (!monster.TreasureLooted)
            {
                if (monster.Treasure is null)
                {
                    monster.TreasureLooted = true;
                }
                else
                {
                    session.Player.Loot(monster);
                    monster.TreasureLooted = true;
                }
            }
        }
        finally
        {
            if (monster is { TreasureLooted: true, IngredientsLooted: true })
            {
                session.Player.CurrentRoom?.Monsters.RemoveAll(existingMonster =>
                    ReferenceEquals(existingMonster, monster));

                session.CurrentFloor.Monsters.RemoveAll(existingMonster =>
                    ReferenceEquals(existingMonster, monster));
            }
        }
    }

    private void LootIngredientsFromMonster(IMonster monster, Player player)
    {
        if (monster.AttackElement is not { } element)
            return;

        var monsterDrops = _monsterDropDao
            .GetDropsByElementTypeAndThreatLevel(
                element,
                monster.ThreatLevel);

        if (monsterDrops.Count == 0)
            return;

        // Determine all successful drops before modifying inventory.
        var ingredientsToAward = new List<Ingredient>();

        foreach (var drop in monsterDrops)
        {
            var dropChance = Math.Clamp((double)drop.DropRate + monster.Level * 2.0, 0.0, 100.0);

            if (Random.Shared.NextDouble() * 100 < dropChance)
            {
                ingredientsToAward.Add(drop.Ingredient);
            }
        }

        // Aggregate awards so repeated ingredient IDs are handled together.
        var awards = ingredientsToAward
            .GroupBy(i => i.Id)
            .Select(g => new
            {
                Ingredient = g.First(),
                Quantity = g.Count()
            })
            .ToList();

        // Validate every award before changing the inventory.
        foreach (var award in awards)
        {
            var existingIngredient = player.Inventory.Ingredients
                .SingleOrDefault(i =>
                    i.IngredientId == award.Ingredient.Id);

            if (existingIngredient != null)
            {
                _ = checked(
                    existingIngredient.Quantity + award.Quantity);
            }
        }

        // Commit the validated ingredient awards.
        foreach (var award in awards)
        {
            player.AddIngredient(
                award.Ingredient,
                award.Quantity);
        }
    }
}