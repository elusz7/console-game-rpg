namespace ConsoleGame.Diagnostics.Models;

public sealed class SeedDataAudit
{
    public readonly List<(string Section, string Key, string Message)> Errors = new(), Warnings = new();
    public void Require(bool condition, string section, string key, string message)
    {
        if (!condition) Errors.Add((section, key, message));
    }
    public void Warn(bool condition, string section, string key, string message)
    {
        if (!condition) Warnings.Add((section, key, message));
    }
    public void Print()
    {
        foreach (var (section, key, message) in Errors.OrderBy(x => x.Section).ThenBy(x => x.Key))
            Console.WriteLine($"ERROR [{section}] {key}: {message}");
        foreach (var (section, key, message) in Warnings.OrderBy(x => x.Section).ThenBy(x => x.Key))
            Console.WriteLine($"WARNING [{section}] {key}: {message}");
        Console.WriteLine($"\nErrors: {Errors.Count:N0}; warnings: {Warnings.Count:N0}");
        Console.WriteLine(Errors.Count == 0 ? "STRUCTURAL AUDIT PASSED" : "STRUCTURAL AUDIT FAILED");
    }
}
