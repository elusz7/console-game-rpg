using ConsoleGame.Models;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes.Recipes;

namespace ConsoleGame.Services.Interfaces;

public interface ILootService
{
    void LootMonster(GameSession session, IMonster monster, bool collectTreasure = true);
}