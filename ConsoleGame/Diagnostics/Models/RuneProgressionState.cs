using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public sealed class RuneProgressionState
{
    public ElementType WeaponElement { get; init; }
    public ElementType ArmorElement { get; init; }
    public bool PreferWeapon { get; set; }
    public bool CraftedThisFloor { get; set; }
}