namespace ConsoleGame.Diagnostics.Random;

public sealed record DiagnosticRandomOptions(bool Enabled = false, int BaseSeed = 42, DiagnosticRandomMode Mode = DiagnosticRandomMode.Isolated)
{
    public bool IsSharedWorld => Enabled && Mode == DiagnosticRandomMode.SharedWorld;

    public void Validate()
    {
        if (!Enum.IsDefined(Mode)) throw new ArgumentOutOfRangeException(nameof(Mode));
        if (!Enabled && Mode != DiagnosticRandomMode.Isolated) throw new ArgumentException("Shared-world mode requires deterministic execution.");
    }

    // Retain the two-value deconstruction contract for existing callers.
    public void Deconstruct(out bool enabled, out int baseSeed)
    {
        enabled = Enabled;
        baseSeed = BaseSeed;
    }
}
