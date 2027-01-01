using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;

namespace ConsoleGameEntities.Interfaces;

public interface IPlayer : ITargetable, IDamageResolverConfigurable
{
    int Id { get; set; }
    string Name { get; set; }
    int CurrentHealth { get; set; }
    int MaxHealth { get; set; }
    int Level { get; set; }
    Inventory Inventory { get; set; }
    Archetype Archetype { get; set; }
    AttackResolutionResult Attack(ITargetable target);
    void Equip(Item item);
    void Unequip(Item item);
    void LevelUp();

    Room? CurrentRoom { get; set; }
    List<IEquippable> Equipment { get; set; }

    decimal DodgeChance { get; set; }
    event Action<Player, ITargetable, AttackResolutionResult, int>? BasicAttackResolved;

    decimal GetEffectiveDodgeChance();
    PlayerDamageModifiers GetDamageModifiers(ElementType? element);

    void RebuildEquipment();
    void EquipRune(IEquippable item, InventoryRune rune);
    void Initialize();

    void UseResource(int cost);
    void RefundResource(int cost);
    void RecoverResource(int recoveryPower);
    void RecoverAllResourcePower();

    void Loot(IMonster monster);
    void Sell(Item item);
    void Buy(Item item);
    decimal AvailableGold();
    void ConsumeGold(decimal value);
    void RefundGold(decimal value);


    InventoryRune? GetRune(int runeId, int tier);
    InventoryIngredient? GetEssence(int essenceId);
    void RemoveRune(int runeId, int tier, int quantity);
    void RemoveIngredient(InventoryIngredient ingredient, int quantity);
    void AddIngredient(Ingredient ingredient, int quantity);
    void AddRune(Rune rune, int tier);
    List<Recipe> GetCraftableRecipes(List<Recipe> allRecipes);
    List<InventoryRune> GetDestroyableRunes();
    List<InventoryRune> GetFuseableRunes();
    List<InventoryIngredient> GetTransmutableEssence();
}