# Database configuration, migrations and recovery

[Back to README](../README.md)

## Configuration

The runtime uses SQL Server and EF Core lazy-loading proxies (see `ConsoleGameEntities/Helpers/ConfigurationHelper.cs`). The required key is `ConnectionStrings:DefaultConnection`.

Configuration priority (later sources win):

1. Required base `appsettings.json`.
2. Optional `appsettings.{DOTNET_ENVIRONMENT}.json` (default environment: Development).
3. Environment variables (double underscore represents colon in keys).

Runtime resolves JSON relative to `AppContext.BaseDirectory` (the built application's directory). The design-time `GameContextFactory` uses `Directory.GetCurrentDirectory()`; EF tooling may change that directory to the startup project. A connection environment variable does not eliminate the requirement for the base JSON file.

ConsoleGame.csproj includes EF Core Design 10.0.14, copies appsettings.json to output with Always, and copies appsettings.Development.json with PreserveNewest. The repository .gitignore excludes appsettings.Development.json. The actual settings contents were not supplied, so verify that the required base JSON exists and contains no secrets. A minimal base settings example (merge with your existing file; do not discard other settings):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": ""
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.EntityFrameworkCore": "Warning"
    }
  }
}
```

### Local settings examples

Windows PowerShell (LocalDB):

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\MSSQLLocalDB;Database=ConsoleGameRPG_Dev;Integrated Security=True;'
```

Bash (existing SQL Server with SQL authentication; substitute actual host and securely supply password):

```bash
export DOTNET_ENVIRONMENT=Development
read -rs -p 'SQL Server development password: ' DB_PASSWORD
echo
export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=ConsoleGameRPG_Dev;User ID=dev_user;Password=${DB_PASSWORD};Encrypt=True;TrustServerCertificate=True;"
unset DB_PASSWORD
```

Use TrustServerCertificate only for a trusted local dev server with a self-signed cert. For shared deployments use a valid trusted TLS certificate and least privilege. A password containing connection-string delimiters needs proper escaping. Prefer an approved secret manager outside local development. Do not commit secrets, database dumps, logs with sensitive data or machine-specific settings. Shell environment values are scoped to the shell and child processes; set them again in a new shell or IDE run configuration.

## Migration tooling

The latest supplied model snapshot identifies EF Core 10.0.14. Prefer a repository-local tool manifest if the repo provides one:

```powershell
dotnet tool restore
dotnet ef --version
```

If no manifest exists and dotnet-ef is not installed:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.14
# If already installed, use update rather than install:
# dotnet tool update --global dotnet-ef --version 10.0.14
```

From the **repository root**:

```powershell
dotnet ef dbcontext info --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
dotnet ef migrations list --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
```

If the design-time factory cannot find configuration, run from the startup directory where its base settings are present:

```powershell
Set-Location ConsoleGame
dotnet ef migrations list --project ../ConsoleGameEntities --startup-project . --context GameContext
Set-Location ..
```

Do not use `--startup-project .` from the repository root if it contains no project file. Use one command convention consistently.

## Create and review a migration

The migrations project is `ConsoleGameEntities`; the executable/startup project is `ConsoleGame`. The current migration chain contains 51 migrations and ends at `20261228171125_RestoreRoomForeignKeyTrust`.

1. Create a focused branch, build, and back up the development database.
2. Adjust entities and `GameContext.OnModelCreating` for schema changes. For a data-only change create an empty migration and add the appropriate InsertData/UpdateData or reviewed SQL.
3. Generate:

```powershell
dotnet ef migrations add AddExampleContent --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
```

4. Review the new migration (`Up`, `Down`), designer and model snapshot. Schema operations, discriminator values, precision, nullability, FK behaviors and constraints should match intentions. Preserve enum numeric values and existing identities.
5. For data migrations, inspect old/current row IDs, referenced saves, core ownership, dependent records and expected counts. Fail clearly if preconditions are not met rather than silently deleting or reassigning user data.
6. Generate a script for peer review (replace migration names with the actual previous/new names):

```powershell
dotnet ef migrations script RestoreRoomForeignKeyTrust AddExampleContent --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext --output migration-review.sql
dotnet ef migrations script --idempotent --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext --output migrations-idempotent.sql
```

Review before applying. Some historical migrations contain SQL Server-specific SQL, explicit identity handling or guarded seed replacements. SQLite tests do not execute and prove the full SQL Server migration chain. Idempotent scripts check migration history, not all data preconditions.

7. Apply to a fresh development DB and a copy of an existing DB:

```powershell
dotnet ef database update --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
dotnet ef migrations list --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
dotnet ef migrations has-pending-model-changes --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
```

8. Inspect data and play/test representative checkpoint, inventory, equipment, crafting and admin workflows. Run automated tests and seed diagnostics. Commit migration, designer, snapshot, related source and tests together.

For an unapplied migration you can remove it using `dotnet ef migrations remove` with the same project/startup/context options. For a migration already applied elsewhere, do not rewrite or remove history; create a corrective migration.

## Back up a development database

Backups are database copies, not source-control files. Stop game/admin processes and verify the SQL Server instance and database before maintenance. In SQL Server Management Studio (SSMS), connect to the correct instance, open a new query and execute:

```sql
SELECT @@SERVERNAME AS ServerName, DB_NAME() AS CurrentDatabase;
SELECT name, database_id FROM sys.databases WHERE name = N'ConsoleGameRPG_Dev';
```

Use your actual confirmed development database name throughout. Create a new uniquely named backup in an existing protected directory accessible to the **SQL Server process**, not necessarily your client machine.

```sql
BACKUP DATABASE [ConsoleGameRPG_Dev]
TO DISK = N'C:\SqlBackups\ConsoleGameRPG_Dev_before_change_20261227.bak'
WITH COPY_ONLY, CHECKSUM, STATS = 10;
RESTORE VERIFYONLY
FROM DISK = N'C:\SqlBackups\ConsoleGameRPG_Dev_before_change_20261227.bak'
WITH CHECKSUM;
```

The example path/date is illustrative; use a new path for every backup. VERIFYONLY is a useful check but not proof of recoverability. For consequential changes, test restoring the backup to a **separate** database. Keep backups outside Git, restrict access and follow a retention policy.

### Restore to a new development copy

Inspect logical file names first:

```sql
RESTORE FILELISTONLY
FROM DISK = N'C:\SqlBackups\ConsoleGameRPG_Dev_before_change_20261227.bak';
```

In SSMS, restore the backup as `ConsoleGameRPG_Recovery` and use the Files page to relocate data and log files to unique server-accessible paths. Alternatively use RESTORE DATABASE WITH MOVE for each logical file reported above; do not guess logical names or overwrite the original database. Reconnect to the restored copy, inspect migration history and player/inventory data, then use that copy's connection string. A test restore should include a gameplay smoke test.

## Reset a disposable development database

**Destructive:** a drop removes all player saves, custom definitions and migration history from the selected database. Never run against a shared, production, or irreplaceable database.

Recommended alternative: use a new database name (e.g. ConsoleGameRPG_DevFresh), apply migrations and leave the original untouched.

If a reset is explicitly intended:

1. Close gameplay/admin sessions.
2. Verify the environment connection string and target instance/database with SSMS or equivalent; do not print credentials.
3. Create and verify a backup; ideally test restore.
4. From the repository root, inspect the database selected by EF; then execute the drop **without** force so the tool prompts for confirmation.

```powershell
dotnet ef dbcontext info --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
dotnet ef database drop --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
dotnet ef database update --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
```

5. Verify migration list, seed data and gameplay. Recreate only intended local custom content.

### Roll back a development migration

A downgrade runs Down and may destroy new data. Back up and inspect the rollback before executing, and prefer restoring a known-good copy if Down is incomplete or lossy.

```powershell
dotnet ef migrations script AddExampleContent RestoreRoomForeignKeyTrust --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext --output rollback-review.sql
# After review and target verification:
dotnet ef database update RestoreRoomForeignKeyTrust --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
```

Never manually edit __EFMigrationsHistory to make an error disappear.

## Database troubleshooting

| Symptom | Inspect |
|---|---|
| No project found | Working directory and explicit project/startup paths. |
| appsettings.json missing | Runtime output directory or EF design-time working directory. |
| Connection error | Instance running, authentication, database name, certificate trust and effective environment override. |
| Migration fails with guarded seed error | Existing identities, dependent rows and migration preconditions. Work on a restored copy; do not disable guards. |
| Constraint violation | Ownership, positive quantities, tier ranges, duplicate keys or invalid references. Fix the data/model workflow, not the constraint. |
| SQLite test succeeds but SQL Server update fails | Provider-specific behavior and real migration SQL; reproduce against a disposable SQL Server database. |

## Verified database compatibility

As part of the final architecture stabilization, the following database
migration paths were successfully verified using SQL Server LocalDB:

- Fresh database creation using all 51 migrations.
- Upgrade from the original master schema containing two EF Core 6.0.35
  migrations to the consolidated EF Core 10.0.14 architecture.
- Preservation of representative player records, inventory ownership,
  gold balances, item values, and equipment durability.
- Validation of foreign key enforcement, constraint trust, and database
  integrity.
- Successful gameplay, saving, and reloading against the upgraded database.

The master-era test database was reconstructed using the original master
migration definitions. Compatibility with every possible customized
historical database is not guaranteed.

The RestoreRoomForeignKeyTrust migration validates existing room
relationships and restores SQL Server foreign key trust without deleting
or modifying room data.