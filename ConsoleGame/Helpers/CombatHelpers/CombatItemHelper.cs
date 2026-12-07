using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Coordinates item-related actions during combat.
/// </summary>
public class CombatItemHelper(EquipmentHelper equipmentHelper, CombatConsumableHelper consumableHelper)
{
    private readonly EquipmentHelper _equipmentHelper = equipmentHelper ?? throw new ArgumentNullException(nameof(equipmentHelper));
    private readonly CombatConsumableHelper _consumableHelper = consumableHelper ?? throw new ArgumentNullException(nameof(consumableHelper));

    public bool EquipWeapon(Player player) => _equipmentHelper.EquipItem(player, true);

    public bool UseConsumable(Player player) => _consumableHelper.UseConsumable(player);
}