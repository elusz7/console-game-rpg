namespace ConsoleGameEntities.Interfaces.ItemCapabilities;

public interface ICursable
{
    void Curse();
    void Purify();
    void TargetCursed();
    bool IsCursed();
    decimal GetPurificationPrice();
}