namespace ConsoleGame.Diagnostics.Models;

public sealed record RepairSupplySnapshot(
    int ItemCount,
    int Charges,
    long PotentialPower,
    long UsefulPotentialPower,
    int HighestPower,
    int LowestPower,
    int HighestUsefulPower,
    int RepairableEquipmentCount,
    int CriticalEquipmentCount,
    int BrokenEquipmentCount,
    long MissingDurability,
    long TargetReservePower,
    int TargetCharges)
{
    // BrokenEquipmentCount now counts compatible, level-eligible broken gear in inventory,
    // including items automatically unequipped by production break handling.
    public int BrokenEquippedEquipmentCount { get; init; }
    public bool HasUsableWeapon { get; init; }
    public int UsableCompatibleBackupCount { get; init; }
    public long EmergencyRepairShortfall { get; init; }
    public bool HasEmergencyRepairShortage => EmergencyRepairShortfall > 0;
    public bool HasMissingUsableWeapon => !HasUsableWeapon;

    public decimal AveragePowerPerCharge => Charges > 0 ? (decimal)PotentialPower / Charges : 0M;
    public decimal AverageUsefulPowerPerCharge => Charges > 0 ? (decimal)UsefulPotentialPower / Charges : 0M;
    public long ReserveShortfall => Math.Max(0L, TargetReservePower - UsefulPotentialPower);
    public int ChargeShortfall => Math.Max(0, TargetCharges - Charges);
    public bool HasAdequateReserve => ReserveShortfall == 0 && ChargeShortfall == 0;
}
