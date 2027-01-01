using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Coordinates item-related actions during combat while preserving
/// the selection, execution, and cancellation behavior of the underlying helpers.
/// </summary>
public class CombatItemHelper(IEquipmentHelper equipmentHelper, CombatConsumableHelper consumableHelper)
{
    private readonly IEquipmentHelper _equipmentHelper = equipmentHelper ?? throw new ArgumentNullException(nameof(equipmentHelper));
    private readonly CombatConsumableHelper _consumableHelper = consumableHelper ?? throw new ArgumentNullException(nameof(consumableHelper));

    /// <summary>
    /// Attempts to equip a weapon during combat.
    /// Returns false when equipment selection is cancelled or unsuccessful.
    /// </summary>
    public bool EquipWeapon(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return _equipmentHelper.EquipItem(player, weaponsOnly: true);
    }

    /// <summary>
    /// Attempts to use a consumable during combat.
    /// Returns false when consumable use is cancelled or unsuccessful.
    /// </summary>
    public bool UseConsumable(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return _consumableHelper.UseConsumable(player);
    }
}