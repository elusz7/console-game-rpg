namespace ConsoleGame.Diagnostics.Models;

public enum EncounterOutcome
{
    Victory = 0,
    Death = 1,
    Timeout = 2,
    Stall = 3,
    // Diagnostic termination with a living player, after the configured weaponless grace period.
    WeaponlessStall = 4
}

public static class EncounterOutcomeExtensions
{
    public static bool IsFailure(this EncounterOutcome outcome) => outcome is EncounterOutcome.Death or EncounterOutcome.Timeout or EncounterOutcome.Stall or EncounterOutcome.WeaponlessStall;
    public static bool IsStall(this EncounterOutcome outcome) => outcome is EncounterOutcome.Stall or EncounterOutcome.WeaponlessStall;
    public static bool IsWeaponlessStall(this EncounterOutcome outcome) => outcome == EncounterOutcome.WeaponlessStall;
}
