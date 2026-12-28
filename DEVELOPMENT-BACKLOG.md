# Console Game RPG — Development Backlog

**Purpose:** Maintain a single list of remaining development work on `master` following the architecture and elemental-system refactors. The historical `DEVELOPMENT-ROADMAP.md` belongs on the refactor branches; completed roadmap work is not repeated here.

**Consolidated:** December 28, 2026.

- `[ ]` Outstanding work or a decision to be made.
- Each section separates established deferred work, observed follow-ups, and exploratory proposals. Proposed mechanics and numeric values are not commitments.
- Priorities and implementation order can change. Complete changes in focused branches, test them, and update this file as tasks are resolved.
- Preserve the stabilized gameplay baseline unless a feature or balance change explicitly warrants a difference.

## 1. Release handoff and outstanding verification

These items are a handoff checklist, not new features. Remove this section once the final refactor merge and its verification are recorded. The latest saved historical roadmap still marks Step 18 as not started; subsequent validation has been reported, but do not infer completion of the entire merge from that status.

- [ ] Confirm Step 18 sign-off: review completed steps; clean dependency restore; zero-warning Release build; full unit/integration suite; passing GitHub Actions; migration-history and data-preservation review; outstanding warning/debt review; README/setup review; final diff against `master`.
- [ ] Confirm final diagnostic smoke, integration, normalized regression and production regression results are archived with configuration, seed, baseline and acceptance decisions.
- [ ] Confirm the final-stabilization branch (`final-stablization` in the historical roadmap) is safely merged into `master`, then remove the historical roadmap from `master` while retaining it in refactor history. Keep this backlog on `master`.
- [ ] Confirm the Step 16 final combat-results heading retest and full gold/inventory reconciliation evidence if not already captured during Step 18. Investigate previously observed repeated merchant gifts after reload or lingering-effect messages after death only if still reproducible.

## 2. Technical debt — application and domain architecture

### 2.1 Adventure orchestration

- [ ] Further decompose `AdventureService` while retaining existing services and session behavior. Proposed responsibility boundaries:
  - `GameSessionInitializer`: character initialization, first-floor generation and scaling profiles.
  - `AdventureRoomInteraction`: combat, inspection, resting, merchant, equipment and crafting interactions.
  - `AdventureSessionLifecycle`: floor transitions, termination and persistence coordination.
  - `AdventureService`: gameplay loop and navigation orchestration.
- [ ] Introduce a typed entrance-room representation (e.g. Entrance subtype or explicit room type) rather than identifying entrances with `Room.Name == "Entrance"`; update generation, navigation, rendering, persistence and tests as appropriate.
- [ ] Revisit obsolete navigation dependency registrations/usages; remove only after confirming they are unused.

### 2.2 Combat and damage contracts

- [ ] Replace the Boolean return from `EquipmentHelper.UseConsumable()` with an expressive result type distinguishing success, cancellation and expected rejection/failure as appropriate; integrate with the combat action/result pipeline.
- [ ] Further refine combat exception boundaries to distinguish expected gameplay failures from unexpected programming errors; preserve logging and guaranteed encounter cleanup.
- [ ] Investigate whether `DamageCalculator.ValidateInputs()` should accept attacks where either standard or elemental damage is positive (including elemental-only attacks). Define zero/negative input behavior and test both conventional and elemental paths before changing validation.
- [ ] Revisit player offensive-stat modeling: replace separate Attack and Magic power contributions with a single Attack Power where appropriate; use archetype/damage type to distinguish martial, magical or hybrid behavior. Review equipment, skill power, status modifiers, seed data, persistence, UI, diagnostics and balance implications before committing to this design.

### 2.3 Gameplay input/output abstraction

- [ ] Introduce `IIOManager` and `IOManager` as an optional facade while preserving independent input and output interfaces and implementations.
- [ ] Register the facade through dependency injection; migrate helpers and menus that require both managers.
- [ ] Consolidate common menu rendering, selection, confirmations and standardized feedback.
- [ ] Remove obsolete legacy input methods identified in Step 16 once callers are migrated.
- [ ] Update unit and integration tests; verify no gameplay changes. Coordinate this work with the console presentation upgrade in Section 7.

### 2.4 Persistence architecture and migration history

- [ ] Decide whether to add save-by-ID APIs and automatic advancement checkpoints (historical deferred proposals); define save frequency and transaction semantics before implementation.
- [ ] Revisit historical migration modifications, particularly `InitialSeedData`, and document the supported upgrade path and limitations for databases with custom explicit-ID content or invalid legacy data.
- [ ] Retain the corrective migration `20261228171125_RestoreRoomForeignKeyTrust` and regression coverage for trusted room relationships. Document fresh database and legacy-upgrade checks. Step 18 previously reported successful validation (51 migrations, 21/21 players and 182/182 items preserved); this is follow-up documentation/compatibility debt, not a claim that a current data-loss defect exists.
- [ ] If broader save-state features are introduced, design and test migration compatibility, state reconstruction and rollback/recovery with existing saves.

### 2.5 Diagnostic statistics decomposition

`CombatEnduranceStats` currently combines combat outcomes, initiative/rounds, damage/DoT, health/resources, consumables/durability, equipment, merchant/gold and rune/ingredient progression. It is reused by several diagnostics, including IngredientEconomy, which does not itself simulate combat. No statistical defect was established solely from this design.

- [ ] Define cohesive metrics contracts. Candidate design (not final):

  | Component | Responsibility | Potential consumers |
  | --- | --- | --- |
  | `CombatEnduranceStats` | Campaign-specific aggregation and floor outcomes | Endurance |
  | `CombatMetrics` | Rounds, damage, initiative, skills and recovery | Boss, survival, encounter and endurance |
  | `EquipmentMetrics` | Purchases, enchantments, upgrades and merchant activity | Benchmark/adaptive merchant helpers; endurance |
  | `RuneProgressionMetrics` | Crafting, fusion, transmutation and replacement | Ingredient economy and endurance |

- [ ] Remove the need for `ManageAdaptiveRunes()` to accept a whole combat endurance accumulator solely to record rune progression.
- [ ] Review affected components: `DiagnosticCombatSimulator`, `DiagnosticCombatDecisionHelper`, `DiagnosticConsumableHelper`, `DiagnosticRecoveryHelper`, `DiagnosticMerchantHelper`, `DiagnosticAdaptiveMerchantHelper`, `DiagnosticRuneProgressionHelper`, `CombatEnduranceStats`, `CombatEnduranceReporter`, `CombatEnduranceValidator`, `IngredientEconomyStats`, `CombatSurvivalDiagnostic`, `EncounterDifficultyStats` and `BossProgressionDiagnostic`.
- [ ] Preserve reported metric definitions, accounting invariants, fingerprints, deterministic random streams and cross-scenario comparability.
- [ ] Compare against an unchanged shared-world baseline with identical configuration; verify numeric equivalence where behavior is unchanged and document any intentional report-schema changes.

### 2.6 Maintenance, tests and formatting

- [ ] Continue targeted coverage expansion for untested edge cases rather than pursuing coverage percentage alone; identify actual gaps against the current test inventory.
- [ ] Defer broader admin UI test expansion until the planned UI overhaul; maintain existing relevant admin regression coverage in the meantime.
- [ ] Resolve minor historical formatting and consistency debt in focused, behavior-neutral changes; keep readable C# statements and calls on one line where practical.
- [ ] Review dependency compatibility and update packages deliberately when appropriate. Consider log retention/rotation; no automatic retention policy was verified in Step 17 documentation.
- [ ] Keep configuration, README, developer guides and ADRs current when implementing future work. Logging configuration and output location were carried into Step 17 documentation, so they are not a separate outstanding Step 14 task.

## 3. Gameplay features — combat and elemental systems

### 3.1 Additional combat mechanics (former Step 7/8 deferrals and Step 12)

- [ ] Design critical-hit chance and damage multipliers.
- [ ] Define critical-hit interactions with dodge and mitigation, including ordering and appropriate use of the shared damage calculator.
- [ ] Review additional damage modifiers, elemental modifiers, resistance interactions and effect stacking.
- [ ] Implement approved mechanics without duplicated damage calculations; add deterministic focused tests and balance diagnostics.

### 3.2 Elemental skills and health effects (former Step 11 C8 and D1–D4)

- [ ] Review elemental skill models and identify skills that interact with elemental effects.
- [ ] Define how skills apply, consume, modify or remove effects.
- [ ] Explicitly distinguish healing, direct health damage and life drain in health-affecting `SupportSkill` behavior. Design life-drain rules, including actual damage dealt, mitigation, healing caps and lethal/boss-phase outcomes.
- [ ] Keep healing routed through `Heal()` and direct damage through dedicated damage paths; never substitute negative Health-stat modification for damage.
- [ ] Design single-target cleanse, mass cleanse (if multi-ally combat is supported) and category-specific counters. Decide which debuffs, DoT and boss-applied effects can be removed, along with costs and cooldowns. Cleansing stops future effects; it does not automatically restore health already lost.
- [ ] Define approved elemental pairings, reaction triggers, effects and balance values; decide whether reactions consume or preserve existing effects and prevent unintended reaction chains. Document before implementation.
- [ ] Implement approved elemental skills and combinations through `ActiveEffectManager` and the shared damage architecture; add deterministic tests for each.
- [ ] Validate reactions against existing statuses, DoT, bosses, expiration/refresh, armor mitigation, damage/death routing and chain prevention.

### 3.3 Elemental rune and skill redesign (exploratory)

- [ ] Evaluate whether elemental DoT should remain a weapon-rune mechanic or move into secondary skill effects.
- [ ] Evaluate separating base martial/magical damage from optional elemental effects, retaining the six elemental status identities.
- [ ] Decide whether DoT and stat-debuff effects should coexist on the same rune; rebalance rune rarity/tier progression and skill power if changed.
- [ ] Protect existing inventory, crafting and rune persistence when migrating any approved changes.

**Existing contracts to preserve unless deliberately revised:** `ActiveEffectManager` is authoritative; DoT durations advance only through scheduled ticks (including three ticks for duration three); stronger DoT refresh preserves original effect identity and source; Corrupted modifies DoT dynamically using original source; Blinded affects direct attacks only, using the established pre-mitigation split; elemental DoT routes through `ITargetable.ApplyElementalDamage()`; effective Speed is snapshotted at round start; boss phase changes retain effects; death, level-up as specified and encounter exits perform effect cleanup; healing/direct damage use dedicated paths.

## 4. Equipment, curses and player progression

### 4.1 Cursed equipment

- [ ] Persist `Weapon.Cursed` across sessions; review consistency for other cursed equipment.
- [ ] Implement the deferred rule that cursed equipped items cannot be unequipped until purified. Define behavior for swapping, selling, settlement and other inventory operations.
- [ ] Implement the proposed rule that cursed equipment does not lose durability while cursed, preventing escape from the curse merely by breaking the item.
- [ ] Verify purification, re-equipping, persistence, death/settlement, rune ownership, merchant interactions and balance.

### 4.2 Equipped state and session resume

- [ ] Decide whether to save/restore equipped weapon and armor state across sessions.
- [ ] If direct mid-combat or mid-floor resume is approved, define the additional session data, runtime health/resources, effects, cooldowns, boss phases, room state, random state and turn scheduling needed for a consistent resume.
- [ ] Add persistence mappings/migrations and reload tests for whichever scope is approved. Keep ordinary persistence free of unexpected gameplay side effects.

### 4.3 Armor weight and archetype identity

- [ ] Introduce armor weight classes (proposed light, medium, heavy); define archetype eligibility and how each class differs mechanically.
- [ ] Evaluate tying inventory capacity to base Health to create archetype-specific variation; decide independently or alongside armor classes.
- [ ] Rebalance equipment generation, seed data, equip restrictions, merchant inventory, rune interactions, combat utility and diagnostic equipment selection if approved.
- [ ] Test invalid equipment combinations and existing save compatibility.

## 5. Economy, NPCs and progression features

### 5.1 Blacksmith NPC (proposed design)

- [ ] Introduce a blacksmith distinct from the merchant Senmothis, with a proposed first appearance on Floor 5; finalize unlock and encounter/room rules.
- [ ] Offer weapon and armor repair with a proposed service cap of durability 8; do not offer unnecessary repairs for equipment already at or above the cap.
- [ ] Preserve repair consumables as an alternative, including during combat. Proposed distinction: consumables repair usable equipment under current rules but cannot restore broken items; blacksmith can restore broken equipment for an additional fee.
- [ ] Determine whether broken-item restoration reduces maximum durability permanently (later proposal); define acceptable minimum max durability, repeat restoration behavior and interactions with cursed equipment.
- [ ] Preserve equipped runes and equipment stats during repairs except for the explicitly approved max-durability consequence.
- [ ] Design and balance the gold sink. Initial proposal: per-point cost `V * 0.05 * 1.15^d`, where V is item value and d is durability before the next restored point. Broken equipment adds a proposed one-time surcharge of 15% of item value. At value 100 G, proposed unrounded point costs displayed to two decimals are 20.00 G (0→1 including surcharge), 5.75, 6.61, 7.60, 8.75, 10.06, 11.57 and 13.30 G. Final values, rounding, affordability and caps require testing.
- [ ] Integrate repair transaction validation, NPC interactions, persistence, economy diagnostics and tests. Avoid making enchanted/high-rarity/runed gear irrecoverable solely because it broke unless a deliberate design decision changes this proposal.

### 5.2 Crafting NPC and elemental unlock progression (exploratory)

- [ ] Evaluate moving recipe/crafting introduction to Floor 5 or 8 and introducing a dedicated NPC who accepts ingredients to craft runes instead of the current open-ended crafting menu.
- [ ] Decide how recipe discovery, rune starter gifts, ingredient drops, fusion, transmutation and destruction would interact with this unlock.
- [ ] If rune introduction moves later, align monster elemental generation with the same progression threshold so players have appropriate access to counters.
- [ ] Rebalance early-floor economy and validate both game modes and save compatibility.

### 5.3 Additional content and late-game progression (historical candidates)

- [ ] Revisit equipment scaling beyond item level 19; determine whether additional equipment tiers/content are required for higher floors.
- [ ] Explore boss-specific drops/rewards, including repeatability and economy impact.
- [ ] If higher rune tiers/rarities or new ingredient/gold sinks are needed for extended progression, design and measure them before changing the established formulas.

## 6. Balance, diagnostics and gameplay verification

### 6.1 Late-game loot and economy (observed, nonblocking)

- [ ] Investigate late-game loot coverage and valuable-allocation targets missed at levels 11–20 in Step 18. Example: level 11 produced five items versus a target of eight while remaining within budget.
- [ ] Revisit a guaranteed minimum loot coverage strategy, affordable candidate selection and the relationship between premium/valuable allocation, budget and desired item counts. Do not force coverage by silently violating the established budget rules.
- [ ] Review gold flows, merchant affordability, equipment upgrades, repairs, consumables, ingredient availability and crafting progression together. Maintain established rune/ingredient formulas, drop rates, gold/enchantment costs and archetype/scaling settings unless evidence justifies changes.
- [ ] Re-run structural and economy diagnostics under matched settings and document tolerances and acceptance decisions.

### 6.2 Survival and archetype balance (observed, nonblocking)

- [ ] Review completion, floor progression, failure causes and full-clear rates by archetype, mode, level and purchasing strategy; investigate the lower full-clear rates in Step 18 production level-10 runs (reported 115/120 floors reached and 103 cleared).
- [ ] Compare normalized and production regressions against the official `PreProductionBaseline_SharedWorld` / SharedWorld v2 evidence under matching seeds/configuration; avoid treating unmatched scenarios or historical runs as equivalent.
- [ ] Reassess late-game equipment power ceilings, preventative repair, power-aware purchases, spare weapon/armor selection and risk-aware equipment use where still lacking. These have been worked on in later diagnostics: verify existing implementation before opening new work, rather than reimplementing completed changes.
- [ ] Review failure-capture/reporting completeness and use remaining failure snapshots to decide whether further reserve or purchasing changes are warranted.

### 6.3 Elemental balance (former Step 11 E1–E2)

- [ ] Review player elemental damage across rune rarity/tier, monster elemental power across level/threat, vulnerability/resilience multipliers and armor-rune mitigation.
- [ ] Review conventional/elemental damage interaction and disproportionate scaling.
- [ ] Review status-effect power, probabilities, duration and refresh, relative value of all six effects, DoT damage/tick frequency and effectiveness of Corrupted and Blinded.
- [ ] Adjust values only through deliberate, tested decisions. Repeat the review after introducing new elemental skills, reactions or rune redesign.

### 6.4 Elemental feedback and final regression (former Step 11 E3–E5)

- [ ] Improve elemental damage, status application, resistance/failure, DoT tick/expiration, skill and reaction messages. Explain gameplay outcomes without exposing implementation details.
- [ ] Verify coverage, adding only missing or changed cases: zero-damage elemental hits; overkill/death; simultaneous effects; repeated refresh and expiration; boss phase transition; encounter interruption/exceptions; level-up cleanup; Speed changes; DoT application and expiration around turn boundaries (including three-tick duration).
- [ ] Run the complete combat/crafting regression suites, relevant unit and integration tests and full build; resolve regressions.
- [ ] Reconcile changes against the approved `C0.2.2 — Active Effect Architecture Design (Final)` and `Elemental Mechanics Specification`; verify approved decisions, update the elemental implementation results documentation (historically Step 11), and commit completed work.

## 7. Enhanced console experience and presentation

**Candidate library:** Spectre.Console, subject to evaluation. Keep presentation independent of domain/gameplay code.

### Foundation

- [ ] Evaluate console UI libraries.
- [ ] Introduce renderer-independent semantic styles, RGB/hex colors and a consistent game-wide palette.
- [ ] Preserve a plain-text fallback and isolate third-party UI dependencies from gameplay/domain models.
- [ ] Implement console-width wrapping and console-height pagination.

### Gameplay presentation

- [ ] Introduce styled menus and interactive selection prompts.
- [ ] Improve health/resource displays, combatant panels and combat log presentation.
- [ ] Display active effects and remaining durations; explore live-updating combat displays and combat animations.
- [ ] Improve equipment/inventory tables, item detail and detailed equipment comparisons.
- [ ] Define distinct item/rune rarity colors and consistent elemental colors.
- [ ] Improve merchant, crafting and recipe displays; polish dialogue.
- [ ] Improve dungeon map visualization.

### Verification

- [ ] Verify supported terminals, narrow/short windows and accessibility without color.
- [ ] Preserve automated input/output tests and verify unchanged gameplay/persistence behavior.
- [ ] Document terminal requirements and configuration. Coordinate with the I/O facade in Section 2.3.

## 8. Licensing and project provenance

- [ ] Complete the instructor-provided starter code provenance review: locate original assignment, repository/archive, terms, any permissions and remaining adapted code/content/assets.
- [ ] Clarify applicable permissions and rights with the relevant parties where needed; review repository visibility and distribution scope pending resolution.
- [ ] Decide project-wide license only after the necessary rights/permissions are established. Add formal root LICENSE if appropriate, then update `LICENSING.md`, README and contribution policy.
- [ ] Keep `THIRD-PARTY-NOTICES.md` and dependency license inventory current. Do not represent the project as open source or exclusively owned while provenance/permissions remain unresolved.

## 9. Completion standard for backlog work

For each task: confirm current behavior and scope; settle open design decisions; add or update focused tests; run relevant unit/integration/diagnostic regressions and Release build; review migrations where applicable; update developer/player documentation; commit in a focused branch; mark the task complete only with evidence. Do not reopen completed refactor work merely because an older draft contains unchecked or superseded items.

**Source basis:** Latest available historical roadmap (`DEVELOPMENT-ROADMAP(3).md`), Step 16–18 follow-up decisions, earlier economy/diagnostic deferred proposals, and Step 17 licensing/developer documentation. Older proposals with intervening implementations are explicitly framed as verification or design candidates rather than confirmed outstanding defects.
