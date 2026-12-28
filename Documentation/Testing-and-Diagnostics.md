# Testing, diagnostics and troubleshooting

[Back to README](../README.md)

## Continuous integration

The repository contains `.github/workflows/dotnet.yml`. Push and pull_request events trigger a build-and-test job on Ubuntu 24.04. It checks out the repository, configures .NET 10.0.x, restores `console-game-rpg.sln`, builds Release with `--no-restore` and tests Release with `--no-build`. This verifies configured build/test steps, not a successful CI run. SQL Server migration testing and diagnostic workloads remain separate verification tasks.

## Automated tests

The MSTest suite is organized into Unit and Integration trees for the application and domain, with shared constructors in TestHelpers. Moq supports isolation from console I/O, DAO implementations, random draws and log providers. Many integration fixtures use SQLite in-memory connections kept open for the duration of a test; use these fixtures rather than a live player database.

From the repository root:

```powershell
dotnet restore
dotnet build -c Release
dotnet test ConsoleGameTests -c Release
dotnet test ConsoleGameTests -c Release --filter "FullyQualifiedName~Unit"
dotnet test ConsoleGameTests -c Release --filter "FullyQualifiedName~Integration"
dotnet test ConsoleGameTests -c Release --logger "trx;LogFileName=test-results.trx"
```

Check discovered tests rather than treating a zero-match filter as success. To focus on an existing suite, use a namespace/class substring e.g. `--filter "FullyQualifiedName~MerchantWorkflowIntegrationTests"`.

### Coverage responsibilities

| Change | Unit coverage | Integration coverage |
|---|---|---|
| Combat or skills | Stats, damage, healing, skills, effects, turn order, strategy, combat helpers | IntegratedCombatTests and combat/loot workflows |
| Equipment or item | Definition rules, durability, enchant, purchase/sale, capacity, equipment and factory tests | ItemDaoDefinitionTests, EquipmentPersistenceTests, InventoryDaoCapacityTests |
| Crafting or runes | Crafting service/helper, inventory stacks, equipment behavior, rune effects | CraftingWorkflowIntegrationTests and PlayerDao crafting-state/equipped-rune suites |
| Save/checkpoint | Player validation, CampaignService, adventure orchestration | PlayerDaoTests, CampaignLifecycleIntegrationTests, CampaignWorkflowIntegrationTests, PersistenceMutationRecoveryTests |
| Navigation and floors | Map/floor factory, map helpers, navigation, progression | FloorFactoryIntegrationTests, FloorLootRetryIntegrationTests |
| Admin | Input and definition validation, menu cancellation | DAO integrity and administrative CRUD integration |
| Logging | Structured log levels/templates/properties and error routing | Representative workflow and lifecycle behavior |

### Writing useful tests

- Use Arrange/Act/Assert with names describing method, condition and expected behavior.
- Control random input through IRandomProvider; avoid relying on machine time, randomized entity selection or shared static state.
- Test behavior, rejected operations and unchanged state after failure. Include exact boundary values, retry, repeated save and reload scenarios.
- For relational tests, use a fresh fixture/connection; dispose it and verify via a new context or cleared tracking. A tracked object matching itself is not proof of persistence.
- SQLite can validate many relational invariants, but SQL Server collation, precision, migrations and provider-specific SQL need real development SQL Server verification.
- Prefer existing helper patterns over creating a second test infrastructure. Run individual failures, then the full suite in Release.

## Developer diagnostics

Diagnostics live in `ConsoleGame/Diagnostics/` and are selected by Program. They provide simulations and assertions across systems; they are not normal gameplay and are not a substitute for unit/integration tests. Use a properly migrated development database and avoid changing balance during a comparison run.

```powershell
dotnet run --project ConsoleGame -c Release -- --help
dotnet run --project ConsoleGame -c Release -- diagnostics smoke --mode smoke
dotnet run --project ConsoleGame -c Release -- diagnostics integration --mode smoke --include-adventure --scaling-weight 0.5
```

### Families and presets

| Preset | Families / purpose |
|---|---|
| structural | seed, floor |
| stats | combat-stat, equipment, monster, consumable, durability |
| economy | merchant, loot, ingredient |
| mechanics | skill, elemental, rune |
| smoke | boss, encounter, survival, adaptive; one iteration |
| balance / normalization | boss, adaptive |
| acceptance | boss, encounter, survival, adaptive; Standard by default for acceptance |
| combat-regression | encounter, boss, survival, benchmark, adaptive with broader comparisons |
| shared-regression | combat-stat, skill, boss, encounter, survival, benchmark, adaptive |
| integration / all | Regular families except focused; integration requires Smoke mode |
| comprehensive | All families including focused |

Select individual names separated by spaces or commas. `focused`, `benchmark` and `adaptive` are endurance families; focused is a specialized comparison rather than the normal campaign policy.

### Options that affect comparability

| Option | Meaning |
|---|---|
| --mode smoke/quick/standard/thorough | Workload preset; smoke one iteration |
| --iterations N | Override sample count except seed integrity; mode/preset constraints apply |
| --campaign-level / --adventure-level | Caps 1–20 and 1–30 respectively |
| --seed N | Selection seed where supported, default 42 |
| --decision legacy/threataware/both | Decision policy; ThreatAware default |
| --combat basiconly/basic/skills/both/all | Skills default; both = Basic + Skills |
| --configuration baseline/comprehensive | Boss/encounter scenario matrix |
| --survival-mode MODE | Baseline, Primary, Preparation, Attrition, Controls, Comprehensive |
| --scaling-weight 0–1 | Archetype-specific weight; default 0.50 from Startup |
| --purchasing-strategy reservefirst/equipmentfocused | Adaptive only, default reservefirst |
| --archetypes NAMES | Adaptive archetype selection |
| --include-adventure / --adventure-only | Benchmark and adaptive adventure sampling; mutually exclusive |
| --deterministic --random-mode isolated/sharedworld | Reproducible streams for supported families |
| --profile / --trace-combat / --summary-only | Separate profiling, supported action traces, compact endurance details |
| --output PATH / --groupby NAME | Report parent and shared subfolder |

Baseline presets require ThreatAware, Skills, baseline scenario configuration and Baseline survival. BasicOnly cannot be used with boss or encounter. SharedWorld supports the endurance families plus boss, encounter, survival, combat-stat and skill; do not combine it with unsupported families. Program help and argument validation are authoritative.

### Recommended change-validation commands

Use these from the repository root (PowerShell). Choose suites according to impact:

```powershell
dotnet run --project ConsoleGame -c Release -- diagnostics structural --mode smoke
dotnet run --project ConsoleGame -c Release -- diagnostics economy mechanics --mode smoke
dotnet run --project ConsoleGame -c Release -- diagnostics shared-regression --mode smoke --campaign-level 10 --adventure-level 10 --deterministic --random-mode sharedworld --scaling-weight 0.0 --groupby SharedSmoke
dotnet run --project ConsoleGame -c Release -- diagnostics shared-regression --mode smoke --campaign-level 10 --adventure-level 10 --deterministic --random-mode sharedworld --scaling-weight 0.5 --groupby ProductionSmoke
```

For a larger adaptive endurance comparison, repeat exactly the same settings across branches, varying only the intended parameter:

```powershell
dotnet run --project ConsoleGame -c Release -- diagnostics adaptive --iterations 100 --include-adventure --deterministic --random-mode sharedworld --seed 42 --scaling-weight 0.0 --purchasing-strategy reservefirst --profile --groupby Balance_ReserveFirst
dotnet run --project ConsoleGame -c Release -- diagnostics adaptive --iterations 100 --include-adventure --deterministic --random-mode sharedworld --seed 42 --scaling-weight 0.0 --purchasing-strategy equipmentfocused --profile --groupby Balance_EquipmentFocused
```

These are example workloads, not a claim that the current snapshot has been tested with them. Preserve the official historical baseline separately: `PreProductionBaseline_SharedWorld` (v2 shared-world, seed 42, scaling 0, ThreatAware/Skills, campaign 20/adventure 30, both purchasing strategies, 250 iterations per archetype in primary endurance reports). Compare only matching archetypes, configuration and sample parameters; later archetype expansion makes aggregate comparisons potentially misleading. Scaling 0 normalizes archetype-specific scaling, while 0.50 represents production configuration. Controlled shared-reference families retain their own reference profiles.

### Report interpretation

Record commit hash, migration state, seed, random mode/fingerprint version, archetypes, workload, level caps, scaling, combat/decision policy, and purchasing strategy. Store the complete reports and profiles with the comparison results rather than pasting only win rates.

Review completion rates together with floor progression, causes of encounter failure, health/resource attrition, gear/durability and investment statistics, ingredient/recipe availability and structural validation. Treat smoke as execution coverage, not statistical proof of balance. Larger runs should be repeatable and interpreted with sample size in mind.

The default output root is `Diagnostics` under the application's output directory (not the source Diagnostics folder). Use `--output` to select an explicit parent. Existing report names are preserved using suffixes when needed. Keep generated results outside commits unless deliberately archiving a baseline.

## Logging and troubleshooting

Normal gameplay logs to `Logs/log_yyyyMMdd-HHmmss-fff.txt` relative to AppContext.BaseDirectory (usually the build output directory). Startup creates Logs and disables raw logger output in normal console play. The log file options bind from Logging:File and level filters from Logging. Use e.g. `Logging__LogLevel__Default=Debug` in a development environment to increase detail; restore Information afterward. There is no verified automatic retention policy in the provided code; periodically archive or remove old nonessential logs, keeping evidence needed for open bugs.

Unexpected startup/shutdown failures may write a sanitized lifecycle message or a companion `.failure.txt` if the main file is locked. Runtime exception logs can include exception details; review/redact before sharing. Diagnostic invocations have separate console/report reporting and may print exceptions; do not distribute unreviewed diagnostic output.

| Issue | Check first |
|---|---|
| Game exits unexpectedly | Latest session log, base settings, SQL Server and DI registration. |
| Game hangs at menu or input ends | Terminal supports interactive input; InputManager handles closed input distinctly. |
| Build or migration tool fails | SDK/tool version, current directory, restore and project paths. |
| Unexpected save state | Confirm mode and checkpoint/terminal path, then reload with a separate context. |
| Balance regression | Reproduce using matching diagnostic settings and inspect detailed report, not single-run impressions. |

## Manual smoke checklist

- Launch normal game and create campaign; verify menu text and entrance merchant greeting.
- Fight a room with skills/consumables, collect treasure/ingredients, navigate and view map.
- Rest at entrance, buy/sell, repair via consumables, equip items, craft/fuse/attach a rune with available materials.
- Clear a floor and advance; quit normally and verify saved character can start an adventure.
- Modify the character in adventure and confirm saved progression is unchanged afterward.
- Run administration against disposable data; check core protections, valid creation, cancellation and invalid edits.
- Review log output and test a safe failure (e.g. missing connection in an isolated development shell), then restore the environment variable.
