namespace ConsoleGame.Diagnostics.Models;

public sealed record HealthSupplySnapshot(
    int MaxHealth,
    int ItemCount,
    int Charges,
    long PotentialPower,
    long UsefulPotentialPower,
    int HighestPower,
    int LowestPower,
    int HighestUsefulPower,
    int HighestEffectivePower,
    int TargetCharges,
    int EmergencyCharges,
    int TargetPeakPower,
    long TargetReservePower)
{
    public int ChargeShortfall => Math.Max(0, TargetCharges - Charges);
    public int PeakPowerShortfall => Math.Max(0, TargetPeakPower - HighestUsefulPower);
    public long ReserveShortfall => Math.Max(0L, TargetReservePower - UsefulPotentialPower);

    public bool HasAdequateReserve => ChargeShortfall == 0 && PeakPowerShortfall == 0 && ReserveShortfall == 0;
    public bool HasEmergencyShortage => Charges < EmergencyCharges;

    public decimal AverageUsefulPowerPerCharge => Charges > 0 ? (decimal)UsefulPotentialPower / Charges : 0M;
    public decimal AveragePowerPerCharge => Charges > 0 ? (decimal)PotentialPower / Charges : 0M;
}