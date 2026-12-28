namespace ConsoleGame.Diagnostics.Models;

/// <summary>Scratch storage owned by one preparation operation, never by a shared catalog.
/// The plan is borrowed until the next preparation request or refresh.</summary>
internal sealed class DiagnosticRunePreparationWorkspace
{
    internal Dictionary<int, int> InventoryQuantities { get; } = new();
    internal Dictionary<int, int> HypotheticalQuantities { get; } = new();
    internal List<int> Plan { get; } = new();
}
