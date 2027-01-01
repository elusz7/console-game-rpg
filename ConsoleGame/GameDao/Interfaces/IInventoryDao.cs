using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao.Interfaces;

public interface IInventoryDao
{
    void UpdateInventory(Inventory inventory);
    void AddItemToInventory(int playerId, int itemId);
    void RemoveItemFromInventory(int playerId, int itemId);

    List<Item> GetAvailableItems(Player player);
}