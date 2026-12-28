# Architecture and service responsibilities

[Back to README](../README.md)

## Design overview

The solution is a layered console application with a behavior-rich domain model. It is not a web application, network service, or distributed architecture.

```mermaid
flowchart TD
    A[Program / Startup] --> B[GameEngine / AdminMenu]
    B --> C[AdventureService and gameplay helpers]
    B --> D[Administrative CRUD helpers]
    C --> E[Focused services and factories]
    C --> F[Domain models and behavior]
    D --> F
    E --> F
    D --> G[DAO interfaces and implementations]
    E --> G
    G --> H[GameContext / EF Core]
    H --> I[(SQL Server)]
    J[Diagnostics] --> E
    J --> F
    J --> G
    K[Unit and integration tests] -. exercise .-> C
    K -. exercise .-> F
    K -. exercise .-> G
```

### Project boundaries

| Project | Responsibilities | Avoid |
|---|---|---|
| ConsoleGame | Presentation, orchestration, factories, persistence adapters, diagnostics, composition root | Embedding game rules solely in menus or duplicating domain formulas |
| ConsoleGameEntities | Domain entities, behavior, reusable calculations, exceptions, EF mappings and migrations | Depending on console menus or diagnostic policy |
| ConsoleGameTests | Deterministic unit tests, gameplay and relational integration tests | Using the developer's real database or expecting one random outcome without controlling randomness |

The project uses .NET dependency injection, Microsoft.Extensions.Logging, NReco file logging, EF Core SQL Server with lazy-loading proxies, MSTest and Moq. All three project files target net10.0 with nullable and implicit usings enabled. EF Core packages are pinned to 10.0.14, matching the model snapshot. Microsoft.Extensions.Logging.Console is pinned to 9.0.5 and System.Security.Cryptography.Pkcs to 9.0.21; not every dependency shares the same major version. Review package compatibility on upgrade. See the [dependency inventory](../THIRD-PARTY-NOTICES.md) for the declared versions.

## Entry points and composition

- `Program.Main`: selects normal game, administration, help, or diagnostics; invalid CLI arguments return exit code 2.
- `Program.GameMain`: creates a timestamped log path, builds the provider with scope/build validation, opens a scope, resolves the engine and optionally administration.
- `Startup.ConfigureServices`: configuration, logger providers, scoped DbContext and DAOs, gameplay services/factories/helpers, singleton terminal I/O and random provider. Default monster-scaling archetype weight is 0.50.
- `GameExecution.Run`: converts closed input into a clean exit and unhandled gameplay exceptions into a logged failure (exit code 1).
- `GameEngine.Run`: main menu and session setup; delegates gameplay to `IAdventureService`.

Keep registrations centrally located. Do not inject scoped DAOs into singleton services. Do not resolve business services from a global container when constructor injection is sufficient.

## Application service catalog

All files below are under `ConsoleGame/Services/`.

| Service | Responsibility |
|---|---|
| `GameEngine` | Main menu, campaign/adventure selection, session entry. |
| `GameExecution` | Runtime exception boundary and exit code. |
| `AdventureService` | Initializes and coordinates the session, room actions, encounter entry, rest, floor completion, crafting, merchant and termination. |
| `CampaignService` | `Checkpoint` saves running campaigns; `SaveIfCampaign` saves only terminal campaigns. Neither saves adventures. |
| `FloorProgressionService` | Processes outstanding rewards, advances player level, creates next floor, places player at entrance. |
| `RoomNavigationService` | Validates and changes current room; removes dead monsters after rewards are processed. |
| `LootService` | Collects monster treasure and ingredients with independent reward-state tracking. |
| `CraftingService` | Validates and performs rune crafting, fusion, destruction, and essence transmutation; returns structured results. |
| `MonsterScalingProfileService` | Builds reference/archetype-informed monster scaling profiles. |
| `MonsterSkillAssignmentService` | Assigns cloned runtime skills using threat, level, damage role, behavior weights, budgets and compatibility. |

`Models/GameSession.cs` owns the active player, floor, mode and session status. It replaces the need to pass unrelated state between workflows. `Models/Floor.cs` represents the generated floor, entrance, monsters and merchant state. Service-local UI flags are not persisted.

## Factories and presentation

| Component | Responsibility |
|---|---|
| `FloorFactory` | Compose map, monsters, treasure and floor-specific state. |
| `MapFactory` | Generate or assemble connected room layouts. |
| `MonsterFactory` | Select database templates, instantiate runtime monsters, scale statistics, assign elemental properties and strategy, populate skills. |
| `ItemFactory` | Select eligible item templates, create loot and merchant inventory/gifts, restock, apply pricing and loot-budget constraints. |
| `CombatHelper` | Interactive encounter workflow. |
| `Helpers/CombatHelpers/` | Turn scheduling, round coordination, skill selection, consumable and item handling. |
| `MerchantHelper` | Merchant first meeting, starter rewards, purchase/sale and equipment services. |
| `EquipmentHelper` | Equipment and rune-management workflows. |
| `CraftingHelper` | Crafting table UI; delegates operations to crafting service. |
| `PlayerHelper` | Character creation/selection/initialization and explicit player saves. |
| `MapHelper`, `MapManager` | Map construction/display support and current room presentation. |
| `InputManager`, `OutputManager`, `ConsoleTerminal` | Testable terminal interaction, validation, formatted output, closed-input handling. |
| `Menus/`, `Helpers/CrudHelpers/` | Administration menus, selecting and editing custom definitions. |

## Domain model catalog

Paths relative to `ConsoleGameEntities/`:

- `Models/Entities/`: Player, Archetype, Inventory, Room, ownership stacks, inventory capacity, player definitions, stat and equipment behavior.
- `Models/Items/`: Item plus Weapon, Armor, Valuable and Consumable; item definition rules.
- `Models/Skills/`: Skill, DamageSkill, MartialSkill, MagicSkill, SupportSkill, UltimateSkill and BossSkill, with shared definition rules.
- `Models/Monsters/`: Monster, EliteMonster, BossMonster, monster stat/combat behaviors and strategy classes.
- `Models/Runes/`: Rune definitions, WeaponRune, ArmorRune, EquippedRune, ingredients, recipes and drop definitions.
- `Models/Combat/`: Damage and skill results, action messages, monster combat context and active-effect lifecycle.
- `Helpers/`: DamageResolver, DamageCalculator, HealingCalculator, ArmorContributionCalculator, GoldCalculator, health progression and monster scaling calculations.
- `Interfaces/`: Contracts for combat participants, randomness, equipment, inventory and behavior.
- `Exceptions/`: Domain failures distinguishing invalid actions, inventory capacity, death, recipe/ingredient errors and item failures.

Prefer the central domain methods for damage, stats, equipment, inventory and validation instead of implementing alternate calculations in the UI or persistence adapter.

## Persistence boundary

`GameDao/Interfaces` abstracts data access. Implementations handle loading, saving and database-specific validation.

| DAO | Data |
|---|---|
| PlayerDao | Character graphs, administrative definitions, checkpoint persistence, ownership validation. |
| InventoryDao / ItemDao | Inventories, item definitions and item ownership; eligible core item templates. |
| ArchetypeDao / SkillDao | Archetype and skill definitions, ownership and available skill queries. |
| MonsterDao / RoomDao | Monster templates, room definitions, graph connections. |
| RuneDao / IngredientDao / RecipeDao / MonsterDropDao | Rune definitions, ingredients, recipe relationships and drop tables. |

Additional protections live in `CoreDefinitionProtection`, `PlayerPersistenceValidator` and domain definition rules. Validate the proposed state and persisted ownership; an object handed to a DAO is not proof of permission to edit a core row.

### Entity relationship map (conceptual)

- Player has an inventory and an archetype. Archetypes own skill definitions; a skill may instead belong to a monster or remain unassigned.
- Inventory contains physical items, ingredient stacks and rune stacks; a physical item may belong to an inventory or a monster, never both.
- Rune definitions are separate from inventory rune stacks (inventory, rune, tier). An equipped rune references one stack and exactly one weapon or armor.
- Recipe identifies its rune and contains recipe ingredients; each ingredient can occur only once per recipe.
- MonsterDrop is keyed by element, threat level and ingredient; rate is constrained to 0–100.
- Room connections form a graph; names are unique and SQL Server mapping uses a case-insensitive collation for names.
- Item, Monster, Skill and Rune use table-per-hierarchy discriminators.
- Check constraints protect ownership, quantities, tier limits, gold/capacity and drop rates; foreign key delete behavior varies by relationship. Review `Data/GameContext.cs` before deleting or changing related data.

### Runtime versus persistent state

Definitions can be loaded without tracking for gameplay. Runtime monsters get generated health, damage, strategy, affinity, skills and effects; these are not the persisted monster definition. A saved player graph is synchronized through `PlayerDao.SavePlayerState`, not by blindly attaching a mutable runtime graph and saving all changes. Current health, cooldowns and encounter state are not complete persisted session state. See [gameplay](Gameplay.md).

## Cross-cutting patterns

- **Structured logging:** use `ILogger<T>` with message templates and named properties; distinguish routine debug/trace, meaningful information, recoverable warnings and unexpected errors. Do not log credentials.
- **Randomness:** inject `IRandomProvider` rather than constructing Random inside new production decisions; diagnostics can replace the implementation.
- **Expected failures:** validate before mutation; catch and translate expected domain exceptions at workflow boundaries; propagate unexpected failures to lifecycle handling.
- **Diagnostics:** use shared domain calculations and factories, but preserve the distinction between a simulation policy and interactive gameplay. Diagnostic caches and deterministic random contexts are configured only by the diagnostic entry path.
