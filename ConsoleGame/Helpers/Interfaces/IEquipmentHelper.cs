using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Helpers.Interfaces;

public interface IEquipmentHelper
{
    void ManageEquipment(IPlayer player);
    bool EquipItem(IPlayer player, bool weaponsOnly = false);
    void EquipRune(IPlayer player);
}