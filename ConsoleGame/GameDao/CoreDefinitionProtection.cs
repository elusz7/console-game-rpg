using ConsoleGameEntities.Data;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

internal static class CoreDefinitionProtection
{
    private const string CoreProperty = "IsCore";

    public static void EnsureNoProtectedChanges(GameContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.ChangeTracker.DetectChanges();

        var entries = context.ChangeTracker.Entries()
            .Where(entry =>
                entry.State is EntityState.Added
                    or EntityState.Modified
                    or EntityState.Deleted)
            .Where(entry => entry.Metadata.FindProperty(CoreProperty) != null)
            .ToList();

        foreach (var entry in entries)
        {
            string entityType = entry.Metadata.ClrType.Name;

            if (entry.State == EntityState.Added)
            {
                if (entry.Property(CoreProperty).CurrentValue is true)
                    throw new InvalidOperationException(
                        $"Core {entityType} definitions cannot be created through administration.");

                continue;
            }

            // Read the persisted values independently of the tracked values.
            var databaseValues = entry.GetDatabaseValues();

            if (databaseValues?.GetValue<bool>(CoreProperty) == true)
                throw new InvalidOperationException(
                    $"Core {entityType} definitions cannot be modified or deleted.");

            if (entry.State == EntityState.Modified &&
                entry.Property(CoreProperty).CurrentValue is true)
            {
                throw new InvalidOperationException(
                    $"Custom {entityType} definitions cannot be converted into core definitions.");
            }
        }
    }

    public static void SaveChanges(GameContext context)
    {
        EnsureNoProtectedChanges(context);
        context.SaveChanges();
    }
}