using ConsoleGame.Models;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Helpers.Interfaces;

public interface IDungeonConfigurationHelper
{
    DungeonConfiguration? EstablishDungeonConfiguration(IPlayer player);
    bool ConfirmDungeonConfiguration(DungeonConfiguration configuration);
}