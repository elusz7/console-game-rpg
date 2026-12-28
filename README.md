# Console Game RPG

A turn-based, console-based role-playing game written in C# and built on .NET. Explore interconnected dungeon rooms, build a character, face mythological monsters, manage resources and equipment, and craft elemental runes as you progress through increasingly difficult floors.

The project also includes administrative tools for managing game data and a developer-only simulation framework for investigating game mechanics, economy, progression, and balance.

## Contents

- [Game features](#game-features)
- [Getting started](#getting-started)
- [Running the game](#running-the-game)
- [Solution architecture](#solution-architecture)
- [Developer documentation](#developer-documentation)
- [Testing](#testing)
- [Contributing and license](#contributing-and-license)

## Game features

- **Campaign:** Create a new character and progress through a 20-floor campaign. Resting at the entrance checkpoints character progress; quitting, death, and campaign completion trigger terminal saves.
- **Adventure:** Play with an existing saved character without permanently changing their progression. Choose configured or randomly generated maps.
- **Character progression:** Archetype-specific attributes, resources, skills, equipment, and level growth, with 12 canonical archetypes.
- **Tactical combat:** Speed-based turns, martial/magical/hybrid damage, support skills, ultimates, consumables, cooldowns, and timed effects. Monsters have distinct threat levels and behavior strategies; bosses have phase transitions.
- **Elemental mechanics:** Monster affinities, attack elements, vulnerabilities, resistances, elemental damage and damage-over-time effects.
- **Equipment and economy:** Weapons, armor, valuables, consumables, durability, curses, gold, inventory capacity, merchant stock, purchases, sales, enchantment, reforging and purification.
- **Rune crafting:** Collect ingredients from monster rewards, craft runes, fuse tiers, transmute essences, destroy runes for materials, and attach runes to equipment.
- **Administration:** Explicit command-line entry to custom player, item, inventory, room, monster, archetype, and skill management. Core definitions are protected from ordinary edits.
- **Diagnostics:** Automated simulations with configurable scenarios, random seeds, monster scaling, decision policies, purchasing strategies, and profiling.

## Getting started

### Prerequisites

- .NET 10 SDK (all three project files target net10.0).
- SQL Server, including LocalDB on supported Windows development machines.
- EF Core CLI **10.0.14**, matching the current migration model.
- Git and your preferred C# IDE or editor (e.g. Rider or Visual Studio).

The game uses SQL Server; SQLite is used by many integration tests, not as an interchangeable production database.

### 1. Clone and build

From a terminal:

```bash
git clone https://github.com/elusz7/console-game-rpg.git
cd console-game-rpg
dotnet --list-sdks
dotnet restore console-game-rpg.sln
dotnet build console-game-rpg.sln -c Release
```

Work from the repository root unless a guide explicitly says otherwise. For branch-specific development, check out the intended branch before making changes.

### 2. Configure a development database

Set a connection string for a database you own or are authorized to modify. Example for Windows PowerShell and LocalDB:

```powershell
$env:DOTNET_ENVIRONMENT = "Development"
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\MSSQLLocalDB;Database=ConsoleGameRPG_Dev;Integrated Security=True;'
```

Ensure the application has its required base `appsettings.json` in the output directory. Runtime configuration uses the application directory; EF design-time configuration uses its working directory. See [database configuration and migrations](Documentation/Database.md) before creating or altering a database.

### 3. Apply migrations

From the repository root, with your development connection configured:

```powershell
dotnet ef database update --project ConsoleGameEntities --startup-project ConsoleGame --context GameContext
```

The design-time factory also requires a base configuration file; if EF cannot find it, follow the explicit working-directory procedure in the database guide. Do not drop or migrate a shared database to resolve a configuration error.

### 4. Start playing

```bash
dotnet run --project ConsoleGame -c Release
```

## Running the game

| Command (after `dotnet run --project ConsoleGame -c Release --`) | Purpose |
|---|---|
| `game` (or no arguments) | Launch the normal main menu. |
| `admin` | Open administration before the main game menu. Intended for developers; not an authentication boundary. |
| `--help` | Show available commands and diagnostics without building services. |
| `diagnostics smoke --mode smoke` | Run a minimal baseline diagnostic suite. |

### Main menu

- **1 — Start Campaign** — create a new character.
- **2 — Start Adventure** — select an existing character for temporary play.
- **0 — Exit Game**.

Explore rooms, defeat living monsters before moving on, examine and collect rewards, and return to the entrance for available services. You may continue exploring after clearing a floor until you choose to advance. At floor 20, a cleared campaign can be completed at the entrance.

Campaign persistence is character checkpointing, **not** a complete snapshot of the current dungeon, monster states or active combat. Adventure sessions are not saved. For details see [gameplay and persistence](Documentation/Gameplay.md).

## Solution architecture

```text
ConsoleGame/                 Executable and application orchestration
  Factories/                 Runtime map, floor, monster and item generation
  GameDao/                   Persistence interfaces and implementations
  Helpers/                   Gameplay, combat, display and administrative workflows
  Managers/                  Terminal input/output and map display
  Menus/                     Administrative menus
  Models/                    Session, floor and application results
  Services/                  Gameplay services and state transitions
  Diagnostics/               Developer simulations, validation and reporting
  Program.cs                 Command routing and lifecycle boundary
  Startup.cs                 Dependency injection and logging configuration
ConsoleGameEntities/         Domain models, behavior, validation and persistence mappings
  Data/                      GameContext and design-time context factory
  Exceptions/                Expected domain failures
  Helpers/                   Shared calculations and configuration
  Interfaces/                Domain contracts
  Models/                    Entities, equipment, skills, monsters, runes and effects
  Migrations/                SQL Server schema and reference data history
ConsoleGameTests/            Automated tests
  Unit/                      Application and domain unit tests
  Integration/               Persistence and gameplay integration tests
  TestHelpers/               Shared test construction helpers
```

`ConsoleGame` depends on `ConsoleGameEntities`; tests exercise both. The domain has no dependency on the executable. Dependency injection wires application services and data access; the EF model defines persistence relationships. Runtime combat state is distinct from database definitions.

## Developer documentation

| Guide | When to use it |
|---|---|
| [Architecture and service responsibilities](Documentation/Architecture.md) | Understand component boundaries and find the correct class to change. |
| [Gameplay and persistence](Documentation/Gameplay.md) | Understand combat timing, reward collection, crafting, and save semantics. |
| [Content development](Documentation/Content-Development.md) | Add an item, skill, monster, behavior, room or rune-related definition. |
| [Database operations](Documentation/Database.md) | Configure SQL Server, create/apply migrations, back up, restore or reset a development database. |
| [Testing, diagnostics and troubleshooting](Documentation/Testing-and-Diagnostics.md) | Verify changes, reproduce problems and compare balance runs. |
| [Architecture decision records](Documentation/Decisions/README.md) | Understand major technical choices and their trade-offs. |

## Testing

```bash
dotnet build console-game-rpg.sln -c Release
dotnet test console-game-rpg.sln -c Release
```

Run unit and integration tests before requesting review. Changes to combat, progression, loot or generation should also exercise relevant diagnostics. Detailed commands and expectations are in [Testing and diagnostics](Documentation/Testing-and-Diagnostics.md).

The repository includes a GitHub Actions workflow at `.github/workflows/dotnet.yml` that restores, builds in Release, and tests the solution on pushes and pull requests with .NET 10 on Ubuntu 24.04.

## Contributing and license

See [CONTRIBUTING.md](CONTRIBUTING.md) for development conventions, review expectations, data changes and regression requirements.

This is a personal/portfolio project developed from instructor-provided starter code and subsequently developed by Emmily Lusz, with no other developers contributing since she began working on it. Its project-wide licensing terms have not yet been selected, and the original starter-code permissions and provenance are under review. No new license is granted by this README. See [licensing status](LICENSING.md) and the [third-party dependency inventory](THIRD-PARTY-NOTICES.md).
