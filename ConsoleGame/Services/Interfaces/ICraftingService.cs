using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGame.Models.Results.CraftingResults;

namespace ConsoleGame.Services.Interfaces;

public interface ICraftingService
{
    CraftRuneResult CraftRune(Player player, int recipeId);
    FuseRuneResult FuseRune(Player player, int runeId, int tier);
    DestroyRuneResult DestroyRune(Player player, int runeId, int tier);
    TransmuteEssenceResult TransmuteEssence(Player player, int essenceId);
}