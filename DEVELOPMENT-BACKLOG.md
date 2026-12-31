# Console Game RPG — Development Backlog

**Purpose:** Maintain a single list of remaining development work on `master` following the architecture and elemental-system refactors. The historical `DEVELOPMENT-ROADMAP.md` belongs on the refactor branches; completed roadmap work is not repeated here.

**Consolidated and expanded:** December 28, 2026.

- `[ ]` Outstanding work or a decision to be made.
- Each section separates established deferred work, observed follow-ups, and exploratory proposals. Historical issue ideas are identified at their relevant entries, alongside the proposed updated implementation. New ideas are labeled as assistant proposals. Proposed mechanics and numeric values are not commitments.
- Priorities and implementation order can change. Complete changes in focused branches, test them, and update this file as tasks are resolved.
- Preserve the stabilized gameplay baseline unless a feature or balance change explicitly warrants a difference.

### How to read the historical ideas

- **Original idea (owner):** a proposal from the May–June 2025 issues or a later owner discussion; wording is summarized unless quoted.
- **Current code:** a finding from the supplied December 28, 2026 source/test archives. This is static inspection, not proof that a test was executed or a defect reproduced.
- **Proposed updated implementation:** a suggested replacement, extension, or refinement, not an approved specification.
- **New proposal (assistant):** an additional idea not attributed to the original issue list.
- **Disposition:** existing foundation, superseded, redesign, verification only, or outstanding. Completed foundations are not new implementation tasks. All new mechanics, names, values and priorities remain subject to owner approval.

### Historical issue cross-reference

| Source | Disposition | Backlog location |
| --- | --- | --- |
| Unnumbered item-rarity idea | Outstanding; reuse existing rarity vocabulary | 5.4 |
| #7 Skill Issue — multiple effects, narration, random rank, acquisition and skill XP | Expand and redesign | 4.1–4.5 |
| #6 Time To Party | Long-term exploratory | 14.1 |
| #5 Implement Monster Types — classifications | Existing foundation; add gameplay use | 6.1, 7.1 |
| #5 — contracts | Outstanding | 8.2 |
| #4 Merchant Repair Option | Superseded by blacksmith proposal; retain consumables | 8.1 |
| #3 Improve Rooms — locks, keys, traps | Outstanding | 7.2–7.3 |
| #3 — map colors, visited rooms, unlooted bodies, larger display | Partly implemented; extend map | 12 |
| #3 — duplicate rooms | Existing prevention and regression coverage; verify only if reproducible | 7.4 |
| #1 Implement Elemental Damage — damage, status effects, strengths/weaknesses, runes | Existing foundation; retain balance and extensions only | 3, 11 |
| #1 — resistance/status and damage consumables | Outstanding | 9.2 |
| Later owner discussion — mythos/family-specific dungeons and loot | Build on existing monster metadata | 7.1, 5.5 |

### Suggested expansion order (not a commitment)

1. Combat and character depth: multi-effect skills, readable narration, critical hits, consumables, armor weight and curse rules.
2. Dungeon identity: build a small vertical slice using existing mythos/family metadata, room types, map indicators and a themed reward; expand only after playtesting.
3. Loot identity: equipment rarity, named loot, affixes and boss rewards; introduce sets/accessories only if meaningful.
4. Exploration and world: traps, locks, optional events, NPCs and contracts.
5. Advanced progression: mastery, skill choices, specializations, bestiary and achievements.
6. Larger expansions: companions/party combat and multi-dungeon story arcs.

Address technical dependencies and verification as needed; these are feature groupings, not gates requiring all work in one group before the next.

## 1. Release handoff and outstanding verification

These items are a handoff checklist, not new features. Remove this section once the final refactor merge and its verification are recorded. The owner reported that everything was pushed to master successfully. Retain the remaining evidence/sign-off checklist until the merge and verification are recorded; the supplied source-only archives do not establish Git history or CI status.

- [ ] Confirm Step 18 sign-off: review completed steps; clean dependency restore; zero-warning Release build; full unit/integration suite; passing GitHub Actions; migration-history and data-preservation review; outstanding warning/debt review; README/setup review; final diff against `master`.
- [ ] Confirm final diagnostic smoke, integration, normalized regression and production regression results are archived with configuration, seed, baseline and acceptance decisions.
- [ ] Record confirmation that the final-stabilization branch (`final-stablization` in the historical roadmap) is safely merged into `master`, then remove the historical roadmap from `master` while retaining it in refactor history. Keep this backlog on `master`.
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
- [ ] Update unit and integration tests; verify no gameplay changes. Coordinate this work with the console presentation upgrade in Section 12.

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

**Original idea (owner, Issue #1):** elemental damage, status effects, elemental strengths/weaknesses, weapon runes for elemental damage and armor runes for resistance.
**Disposition:** Existing foundation. The current code has elemental/rune models, damage/status contracts and associated tests. Remaining work is extension, feedback and balance, not reimplementation. See Section 9.2 for the remaining original consumable ideas.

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

### 3.4 Additional tactical actions (new proposal — assistant)

- [ ] Explore counterattacks, guarding, conditional damage modifiers, multi-hit attacks, and delayed attacks; define action costs, turn ordering, interruptibility and interaction with existing mitigation.
- [ ] Prioritize mechanics that create readable counterplay and meaningful choices instead of adding complexity for its own sake. Coordinate with skill effects (Section 4) and boss mechanics (Section 10).

## 4. Skills and character progression

### 4.1 Multi-effect skill composition

**Original idea (owner, Issue #7, May 15, 2025):** skills can damage an enemy and heal the caster for half the damage, or cause damage and reduce speed.

**Current code:** `Skill.Activate()` returns `SkillResolutionResult`; existing damage/support/boss skill classes and `ActiveEffectManager` provide a foundation. `SupportSkill` uses a single stat/effect configuration; existing AoE and monster ally targeting must be preserved.

**Proposed updated implementation:** Represent ordered, individually targeted skill effects rather than create a separate skill subclass for every combination. Example effects: direct damage, healing, life drain, resource restoration, stat modifiers, elemental application, cleanse, and conditional follow-ups.

- [ ] Design typed effect definitions and resolution results; specify effect order, per-effect targets, success/failure conditions, actual damage dealt, caps, lethal hits, boss-phase transitions and effect attribution.
- [ ] Reuse shared damage and healing paths and existing active-effect scheduling (Section 3); spend resources and trigger cooldown once per accepted action, not once per effect.
- [ ] Define partial execution and failure handling without duplicating effects or refunds; migrate existing skill definitions, seed data, validation and admin UI safely.
- [ ] Update player and monster skill selection, diagnostic decision logic, cloning and persistence; test deterministic outcomes, target legality and cooldown/resource accounting.

### 4.2 Skill action narration

**Original idea (owner, Issue #7):** replace generic “monster uses smite” messages with descriptive actions such as calling down a radiant beam.

**Current code:** Skills already have `Description` and `Player.AddActionItem(Skill)` / `Monster.AddActionItem(Skill)` provide narration hooks.

**Proposed updated implementation:** Add optional action text/templates distinct from descriptions and mechanical result messages. Example: “The caster calls down a radiant beam” followed by actual damage and status results.

- [ ] Design actor/target-aware narration templates, safe fallback for custom skills, and optional variants for miss, resist, critical hit or defeat.
- [ ] Keep outcome messages factual and separate; preserve logging and deterministic gameplay random streams. Test player, enemy, AoE and multi-effect skill narration.

### 4.3 Skill ranks and mastery

**Original idea (owner, Issue #7, June 15, 2025):** all skills begin at level 1 with random F–SS rankings; F has lower output, slow progression and short cooldown, SS has higher output, faster progression and longer cooldown. Gain skill XP through use, monster kills and player level-ups.

**Current code:** Skill definitions have `RequiredLevel`, percentage-based `Power`, `Cost`, `Cooldown` and runtime elapsed time. There is no per-character mastery/rank system in the reviewed `Skill` model.

**Proposed updated implementation:** Keep archetype skill definitions and required-level progression; introduce independent per-character learned-skill mastery. Consider rank as optional potential/variation, not a mandatory random power hierarchy.

- [ ] Define persistent learned-skill state separately from shared definitions and transient cooldowns; decide scope for Campaign versus Adventure and migration defaults for existing players.
- [ ] Define XP from meaningful successful use, kills and level milestones; prevent repeatedly farming trivial encounters or harmless support actions.
- [ ] Explore mastery thresholds (Novice, Adept, Expert, Master), bounded efficiency/power improvements and mastery unlocks. Do not automatically grant faster growth and greater power to already superior skills without testing tradeoffs.
- [ ] If F–SS ranks are retained, evaluate weighted acquisition, cooldown/resource tradeoffs, fairness, and minimum viable builds. Preserve distinct archetype roles.
- [ ] Test XP attribution, duplicate awards, persistence, reset behavior, progression caps, balance and diagnostics.

### 4.4 Random acquisition and skill loadouts

**Original idea (owner, Issue #7):** characters start with three random skills and gain another random skill each level.

**Proposed updated implementation:** Guarantee archetype-defining starting abilities. Offer a small choice of randomized eligible skills at selected milestones (e.g. choose one of three); consider rare skill tomes, quest/boss unlocks and active loadout limits later.

- [ ] Decide how unlocked, learned, available and equipped skills differ; ensure essential roles remain viable and unavailable skills cannot be used.
- [ ] Preserve archetype, required-level, target, resource and cooldown rules; support deterministic acquisition and save/reload without reroll exploits.
- [ ] Adapt AI/diagnostic skill selection and measure build variance rather than assuming random acquisition improves balance.

### 4.5 Talents and specialization (new proposal — assistant)

- [ ] Explore mastery branches (e.g. Power Slash specializes in penetration or reduced-damage multi-target strikes) and archetype talents at milestones.
- [ ] Define meaningful tradeoffs such as offense versus defense, single-target versus area, burst versus efficiency, or healing versus support. Avoid mandatory optimal trees and redundant stat inflation.
- [ ] Decide respec rules, prerequisites, persistence and interaction with equipment/rune modifiers; test distinct viable builds before expanding trees.

## 5. Equipment, curses and loot identity

### 5.1 Cursed equipment

- [ ] Verify weapon and armor curse persistence end to end; `GameContext` already maps both `Cursed` properties and `PlayerDao.CopyCursed()` copies state. Retain existing mapping and add missing regression cases only if needed.
- [ ] Implement the deferred rule that cursed equipped items cannot be unequipped until purified. Define behavior for swapping, selling, settlement and other inventory operations.
- [ ] Implement the proposed rule that cursed equipment does not lose durability while cursed, preventing escape from the curse merely by breaking the item.
- [ ] Verify purification, re-equipping, persistence, death/settlement, rune ownership, merchant interactions and balance.

### 5.2 Equipped state and session resume

- [ ] Verify full player initialization/session restoration of equipped weapon and armor state. `GameContext` already maps both `Equipped` flags, `PlayerDao.CopyEquipped()` copies them and `EquipmentPersistenceTests` covers database reload; do not recreate existing persistence.
- [ ] If direct mid-combat or mid-floor resume is approved, define the additional session data, runtime health/resources, effects, cooldowns, boss phases, room state, random state and turn scheduling needed for a consistent resume.
- [ ] Add persistence mappings/migrations and reload tests for whichever scope is approved. Keep ordinary persistence free of unexpected gameplay side effects.

### 5.3 Armor weight and archetype identity

- [ ] Introduce armor weight classes (proposed light, medium, heavy); define archetype eligibility and how each class differs mechanically.
- [ ] Evaluate tying inventory capacity to base Health to create archetype-specific variation; decide independently or alongside armor classes.
- [ ] Rebalance equipment generation, seed data, equip restrictions, merchant inventory, rune interactions, combat utility and diagnostic equipment selection if approved.
- [ ] Test invalid equipment combinations and existing save compatibility.

### 5.4 Equipment rarity

**Original idea (owner, unnumbered historical backlog):** implement item rarity types.

**Current code:** `RarityLevel` defines Common, Uncommon, Rare, Epic, Legendary and Mythic; runes and ingredients already use rarity and `ColorfulToStringHelper.GetRarityColor()` renders it. The reviewed `Item` model does not define equipment rarity.

**Proposed updated implementation:** Reuse the six category names for equipment where suitable; define item rarity independently of equipped rune rarity and tier. Rarity should indicate interesting properties and scarcity, not automatically the strongest item for every build.

- [ ] Decide scope (weapon/armor first; other item types only if useful), existing equipment migration/default rarity, generation weights, level eligibility and merchant availability.
- [ ] Explore stat bonuses, durability, conditional effects, critical modifiers, skill resource modifiers, resistances or family-specific bonuses, with explicit caps and stacking.
- [ ] Integrate item definition versus owned instance, cloning, pricing, loot budget, inventory display, admin validation, diagnostics, and existing save compatibility.
- [ ] Measure upgrade frequency, effective power, value distribution and economy; ensure low-rarity items can remain useful.

### 5.5 Named loot and thematic rewards (new proposal — assistant; builds on later owner dungeon idea)

- [ ] Design named equipment and boss/dungeon-exclusive reward tables. Examples (not final): Gravewarden's Oath (Undead-oriented weapon), Emberscale Plate (fire resistance), Whisper of the Hollow (life-drain-oriented staff).
- [ ] Determine whether unique means a fixed definition, one per save, or simply uncommon; define repeat farming, duplicate rewards and fallback when no eligible theme loot exists.
- [ ] Introduce deterministic source-specific loot without silently exceeding floor budgets or invalidating the ordinary merchant/equipment progression.
- [ ] Explore separate bounded random affixes, equipment sets, rings/amulets, identification and dismantling only if they offer meaningful choices; defer until basic rarity and themed rewards are balanced.
- [ ] Preserve runes, curses, upgrade/repair ownership and sale accounting; migrate item definitions and test duplicate IDs, cloning, save/reload and reward integrity.

## 6. Monsters and encounter design

### 6.1 Creature families and mythology

**Original idea (owner, Issue #5):** implement monster types (e.g. undead, animal, abomination); question whether they serve a purpose.

**Current code / disposition: existing foundation.** `ModelEnums.CreatureFamily` already has Unclassified plus 16 families (including Beast, Undead, Construct, Aberration, Spirit, Humanoid, Dragon, Elemental, Fiend and others). `MythosType` already defines 40 mythos values, including Primordial and culturally inspired groups. `Monster` stores both properties, `MonsterFactory` copies them, admin creation/editing and display already expose the family, and DAO/admin tests cover metadata. Custom monsters are assigned Primordial in the current admin flow. Do not add redundant classification enums.

**Proposed updated implementation:** Make existing family and mythos metadata actively influence dungeon generation, contracts, bestiary, specialized drops and optional equipment bonuses. Mythos, family, elemental affinity, threat level and behavior should remain distinct.

- [ ] Audit existing seeded monster coverage by mythos, family, level and threat; identify gaps or misclassifications before adding more definitions.
- [ ] Design filters/weights and explicit fallback for incomplete pools and Unclassified/custom monsters; preserve the current unrestricted generation profile.
- [ ] Consider family-related skills, resistance and encounter identity only where gameplay and lore support them; avoid arbitrary blanket immunities or overriding elemental traits.
- [ ] Review culturally inspired content respectfully and document original fictional adaptations rather than treating living traditions as interchangeable monster categories.

### 6.2 Elite traits (new proposal — assistant)

- [ ] Explore optional traits such as Vampiric, Regenerating, Berserking, Armored, Swift, Runebound and Unstable (defeat-triggered effect).
- [ ] Reuse existing behavior strategies where they already provide the mechanic; distinguish runtime trait from persisted family, behavior and threat.
- [ ] Define compatibility, visible warnings, power budget, random allocation and boss interactions; avoid stacked traits with no counterplay.
- [ ] Test trait timing, death cleanup, interactions with elemental effects and seeded reproducibility.

### 6.3 Encounter formations (new proposal — assistant)

- [ ] Explore themed groups such as guardian + caster, healer + damage dealers, disruptor + slow attacker and boss + support minions.
- [ ] Build on the existing monster strategies and monster ally-targeting support rather than reimplementing them. Define weighted formation templates with count/threat caps, legal targets and readable priority clues.
- [ ] Evaluate formation difficulty, required counterplay, fallback when candidates are unavailable and diagnostic comparability.

## 7. Dungeon generation and exploration

### 7.1 Themed dungeons and mythos/family-specific rewards

**Original idea (owner, later discussion):** specific dungeons around monster mythos and creature types, with specific loot dropped during them.

**Current code:** `FloorFactory.CreateFloor()` coordinates `MapFactory`, `MonsterFactory`, and `ItemFactory`; current monster selection is primarily level/threat based, item loot is generated for the floor and assigned to monsters, and `LootService` selects ingredient drops by element and threat. Existing mythos/family metadata is the foundation (Section 6.1).

**Proposed updated implementation:** Introduce a data-driven dungeon theme/profile that coordinates room templates, monster selection and encounter formations, theme loot and ingredient eligibility, boss pool, hazards, NPCs and lore. Keep the ordinary generation profile available. Start with a small optional Adventure-mode vertical slice before deciding how themes change Campaign floors.

| Example theme (illustrative) | Family or mythos emphasis | Rooms/hazards | Reward identity |
| --- | --- | --- | --- |
| Forgotten Crypt | Undead / Spirit | Burial chambers, curses | Grave silver, anti-undead equipment |
| Wildwood | Beast / Plant / Arthropod | Nests, ambushes | Hides, venom, light armor |
| Abandoned Forge | Construct | Workshops, heat, mechanical traps | Enchanted alloys, durable equipment |
| Dragon's Lair | Dragon | Hoards, fire hazards | Scales, elemental equipment |
| Hollow Sanctum | Aberration | Arcane anomalies | Corrupted relics, unusual ingredients |
| Frozen Citadel | Elemental / frost-oriented creatures | Frozen chambers, cold hazards | Crystals, ice-resistant equipment |
| Mythos-led variants | e.g. Olympian, Runeborn, Spiritbound | Distinct original environments and lore | Theme-specific materials, named loot |

- [ ] Define theme eligibility, floor range, selection/unlock, weighting, fallback, and compatibility with configured and procedural maps. Family-led and mythos-led themes can overlap but need not always do so.
- [ ] Thread a theme context through floor/map/monster/item generation and loot distribution; design explicit theme-specific ingredient/drop extensions without disrupting existing rune ingredient economy.
- [ ] Add themed room descriptions, selected existing monsters, at least one distinctive encounter and one reward for a pilot theme; playtest before mass seeding.
- [ ] Define optional vs required themed dungeons, discovery/choice, repeatability, boss eligibility, completion rewards, reward budgets and return/exit behavior.
- [ ] Ensure identical seeds/configuration preserve existing unrestricted worlds unless intentionally opting into themes. Add isolated random domains or version fingerprints as needed, structural tests and themed economy/endurance diagnostics.

### 7.2 Typed rooms, locks, keys and secrets

**Original idea (owner, Issue #3):** implement locked rooms, give keys to monsters, and never trap a key behind the locked door it opens.

**Current code:** `Room` is a name/description and directional graph model with runtime monster list; `MapFactory` identifies Entrance by name (existing Section 2.1 debt).

**Proposed updated implementation:** Separate room templates from generated room-instance state; define typed or composable room features (entrance, combat, boss, rest, NPC, treasure, shrine, puzzle, event, secret). A room may have multiple features. Represent locks on traversable connections or room access conditions rather than relying on room names.

- [ ] Design stable room-instance identity, visit/discovery state, remaining loot and feature lifecycle; preserve directional navigation and configured maps.
- [ ] Start with optional locked treasure rooms and reachable key drops; later explore mandatory gates, shortcuts, boss access, multi-key or defeat conditions.
- [ ] Validate the graph with lock/key progression, not just geometric connectivity; all required keys accessible before their locks, no circular dependencies, no mandatory unreachable exits, no softlock after loss/consumption of keys.
- [ ] Specify key ownership, inventory capacity, reuse/consumption and recovery at floor settlement; avoid reusing ordinary loot ownership for keys without explicit semantics.
- [ ] Add map indicators, error/interaction feedback, deterministic structural tests, save/restore coverage as applicable, and custom room/admin validation.
- [ ] Explore secret rooms and optional puzzles with noncombat rewards; ensure unclear puzzles cannot prevent mandatory progression.

### 7.3 Traps, hazards, shrines and random events

**Original idea (owner, Issue #3):** implement traps.

**Proposed updated implementation:** Add readable environmental hazard/room interaction contracts with detection, avoidance, disarming or deliberate risk. Examples: poison darts, durability damage, alarms, resource depletion, temporary debuffs or curses. Integrate effects through existing damage/resource/effect pathways.

- [ ] Define trigger conditions, telegraphing, repeatability, damage caps, combat transition, escape and cleanup. Provide counterplay; avoid unannounced unavoidable lethal traps.
- [ ] Explore archetype-specific exploration abilities without making other archetypes unable to progress.
- [ ] Validate trap generation against room reachability, recovery opportunities and encounter budget.

**New proposal (assistant):** Shrines, travelers, imprisoned strangers, abandoned camps, mysterious portals, cursed chests and other optional choice-driven events.

- [ ] Design a small event set with meaningful choices, transparent costs/risks, one-time rewards and no reload duplication; e.g. offer gold or a rune to a shrine, accept an uncertain blessing or leave.
- [ ] Define effects, progression flags, NPC/reputation links and reward accounting. Keep optional events distinguishable from mandatory progression.

### 7.4 Duplicate-room regression (verification only)

**Original idea (owner, Issue #3, June 11, 2025):** duplicate rooms sometimes appeared in map generation.

**Current code / disposition:** Existing prevention and tests: `MapFactory` clones templates, `MapManager.PlaceRooms()` tracks reference identity and avoids coordinate overwrite; `CreateCampaignMapTests` covers duplicate references, entrance duplication and unique coordinates; `MapManagerTests` covers multiple paths and self-reference. Static inspection does not prove a residual bug is impossible.

- [ ] Investigate only if reproducible; distinguish multiple placements of one instance, duplicate IDs, coordinate collision, repeated legitimate room names and display truncation (five-character labels). Retain current regression coverage and extend for themed/locked graphs when implemented.

### 7.5 Dungeon modifiers (new proposal — assistant)

- [ ] Explore optional modifiers such as Overrun, Infested, Cursed, Unstable, Forsaken, Rich Veins, Haunted or Treasure Vault.
- [ ] Define difficulty, availability, risk/reward relationship, stacking exclusions, interface disclosure and reward scaling. Preserve a standard dungeon option.
- [ ] Validate seed/fingerprint identity, feasible encounter/loot budgets, availability of counters and difficulty by archetype; pilot single modifiers before combinations.

## 8. NPCs, quests and contracts

### 8.1 Blacksmith NPC (existing deferred design)

**Original idea (owner, Issue #4, May 15–18, 2025):** merchant repair service; later questioned whether durability consumables should be sufficient.

**Current code:** `Consumable.UseOn(Item)` repairs usable equipment but rejects broken or full-durability equipment; `Item.RecoverDurability()` also rejects broken items.

**Proposed updated implementation / disposition:** Supersede merchant repair with the existing distinct blacksmith proposal; retain consumables as a tactical alternative, not duplicate services.

- [ ] Introduce a blacksmith distinct from the merchant Senmothis, with a proposed first appearance on Floor 5; finalize unlock and encounter/room rules.
- [ ] Offer weapon and armor repair with a proposed service cap of durability 8; do not offer unnecessary repairs for equipment already at or above the cap.
- [ ] Preserve repair consumables as an alternative, including during combat. Proposed distinction: consumables repair usable equipment under current rules but cannot restore broken items; blacksmith can restore broken equipment for an additional fee.
- [ ] Determine whether broken-item restoration reduces maximum durability permanently (later proposal); define acceptable minimum max durability, repeat restoration behavior and interactions with cursed equipment.
- [ ] Preserve equipped runes and equipment stats during repairs except for the explicitly approved max-durability consequence.
- [ ] Design and balance the gold sink. Initial proposal: per-point cost `V * 0.05 * 1.15^d`, where V is item value and d is durability before the next restored point. Broken equipment adds a proposed one-time surcharge of 15% of item value. At value 100 G, proposed unrounded point costs displayed to two decimals are 20.00 G (0→1 including surcharge), 5.75, 6.61, 7.60, 8.75, 10.06, 11.57 and 13.30 G. Final values, rounding, affordability and caps require testing.
- [ ] Integrate repair transaction validation, NPC interactions, persistence, economy diagnostics and tests. Avoid making enchanted/high-rarity/runed gear irrecoverable solely because it broke unless a deliberate design decision changes this proposal.

### 8.2 Contracts and bounties

**Original idea (owner, Issue #5):** implement contracts through the merchant or another NPC.

**Proposed updated implementation:** Start with optional contracts issued by Senmothis or a guild representative; evaluate a distinct NPC only once the loop is useful.

- [ ] Define contract templates, accepted objectives, progress, completion, claim/abandon/expiry, repeatability and unique reward claim state.
- [ ] Use existing creature family/mythos and dungeon theme metadata. Pilot monster hunt, boss bounty, ingredient/artifact retrieval, exploration and full-clear contracts.
- [ ] Make objectives depend on meaningful events (defeat, successful loot collection, discoveries), not merely repeated UI interactions.
- [ ] Ensure achievable targets for the available dungeon/level, support save/reload and intentional failure/abandonment; avoid duplicate progress/reward grants.
- [ ] Balance contract gold, materials and unique rewards against ordinary progression; test persistence, ownership, eligibility and diagnostics.

### 8.3 NPC and quest expansion (new proposal — assistant)

- [ ] Explore distinct Runecrafter, Alchemist, Guild representative, Scholar and wandering NPCs alongside Senmothis and Blacksmith; unlock services progressively rather than creating redundant interfaces.
- [ ] Introduce discoverable lore and optional quest chains; consider branching outcomes, limited reputation/rewards and merchant availability only after contracts work.
- [ ] Define quest state, prerequisite and completion semantics, dialogue fallback, failure/recovery and compatibility with both game modes.
- [ ] Alchemist crafts elemental consumables from monster parts

## 9. Crafting, consumables and economy

### 9.1 Crafting NPC and elemental unlock progression (existing exploratory design)

- [ ] Evaluate moving recipe/crafting introduction to Floor 5 or 8 and introducing a dedicated NPC who accepts ingredients to craft runes instead of the current open-ended crafting menu.
- [ ] Decide how recipe discovery, rune starter gifts, ingredient drops, fusion, transmutation and destruction would interact with this unlock.
- [ ] If rune introduction moves later, align monster elemental generation with the same progression threshold so players have appropriate access to counters.
- [ ] Rebalance early-floor economy and validate both game modes and save compatibility.

### 9.2 Alchemist NPC and elemental consumable crafting

**Original idea (owner, Issue #1, May 15 and 23, 2025):** Introduce consumables that provide resistance to elemental damage or status effects, as well as consumables that deal direct elemental damage.

**Current code:** `ConsumableType` currently supports Health, Durability and Resource. Existing ingredient drops, inventory management, crafting transactions, elemental damage and active-effect systems provide foundations for expanding consumable functionality.

**Updated design (owner, December 28, 2026):** Introduce a dedicated Alchemist NPC who crafts elemental consumables using surplus element-specific monster parts. Elemental consumables are obtained through alchemy rather than purchased directly from merchants or the Alchemist.

#### Alchemist NPC

- [ ] Introduce an Alchemist NPC distinct from the merchant, blacksmith and proposed runecrafter.
- [ ] Determine the Alchemist's unlock level, availability and encounter rules.
- [ ] Provide an alchemy interface for selecting consumable recipes and eligible monster parts.
- [ ] Determine whether alchemy requires an additional gold crafting fee.
- [ ] Preserve ordinary health, durability and resource consumables within the existing merchant economy.

#### Ingredient requirements

- [ ] Use element-specific monster parts as the primary alchemical ingredients, creating an additional use for surplus ingredients.
- [ ] Require all submitted monster parts to match the element of the requested consumable.
- [ ] Establish a provisional requirement of five monster parts per consumable; evaluate whether five, ten or a rarity-dependent requirement is appropriate through economy diagnostics.
- [ ] Review existing ingredient classifications and rarity metadata; introduce explicit monster-part rarity where necessary without changing existing essence rarity semantics.
- [ ] Allow players to select different eligible monster parts and mix ingredient rarities within a crafting transaction.
- [ ] Preserve monster parts as ingredients for rune crafting, creating a meaningful choice between permanent equipment improvements and temporary consumable benefits.

#### Consumable rarity and crafting probabilities

**Updated design (owner):** Submitting the full required quantity of monster parts of the same rarity guarantees an elemental consumable of that rarity. Mixing ingredient rarities introduces a probability of producing a consumable of a higher rarity.

- [ ] Reuse the existing rarity hierarchy: Common, Uncommon, Rare, Epic, Legendary and Mythic.
- [ ] Guarantee the resulting rarity when all submitted ingredients share the same rarity.
- [ ] Calculate crafting outcome probabilities based on the rarity distribution of the submitted ingredients.
- [ ] Display all possible crafting outcomes and their probabilities before the player confirms the transaction.
- [ ] Define rules for mixtures containing more than two rarities or nonadjacent rarities.
- [ ] Prevent unintended exploitation through mixtures containing minimal quantities of extremely high-rarity ingredients.
- [ ] Ensure the resulting consumable cannot exceed the highest rarity of the submitted ingredients unless an explicit future mechanic permits it.
- [ ] Use the injected random provider for reproducible crafting outcomes and deterministic testing.

**Provisional probability model (five ingredients of two adjacent rarities):**

| Lower-rarity parts | Higher-rarity parts | Lower-rarity outcome | Higher-rarity outcome |
| ---: | ---: | ---: | ---: |
| 5 | 0 | 100% | 0% |
| 4 | 1 | 90% | 10% |
| 3 | 2 | 75% | 25% |
| 2 | 3 | 55% | 45% |
| 1 | 4 | 30% | 70% |
| 0 | 5 | 0% | 100% |

The above probabilities are illustrative starting values, not an approved final formula. Determine a consistent probability model that supports all six rarities and arbitrary eligible ingredient combinations.

#### Elemental consumable categories

Potential consumables for each of the six existing elements:

| Category | Proposed functionality |
| --- | --- |
| Elemental Ward | Temporarily increases resistance to a specific element. |
| Protective Elixir | Reduces the chance of receiving an associated elemental status effect. |
| Cleansing Potion | Removes an associated elemental status effect or damage-over-time effect. |
| Elemental Flask | Deals direct elemental damage to one or more enemies. |
| Elemental Infusion | Temporarily increases outgoing elemental damage. |

- [ ] Define which consumable categories are available for Fire, Lightning, Ice, Nature, Radiance and Abyssal.
- [ ] Determine whether recipes are automatically available, discovered, learned or unlocked through progression.
- [ ] Define how rarity influences potency, duration, application probability, number of uses or other relevant attributes.
- [ ] Establish appropriate targeting rules, combat action costs, effect durations, stacking restrictions and boss interactions.
- [ ] Distinguish elemental resistance from status-effect resistance and cleansing.
- [ ] Route direct elemental damage, healing and temporary effects through existing shared combat and active-effect systems.
- [ ] Resolve elemental-only damage validation (Section 2.2) before introducing consumables that deal exclusively elemental damage.
- [ ] Prevent elemental consumables from unintentionally replacing the usefulness of armor runes, weapon runes or elemental skills.

#### Crafting transactions and persistence

- [ ] Validate recipe eligibility, ingredient element, ingredient rarity, available quantities, inventory capacity and any crafting fee before confirming the transaction.
- [ ] Consume the submitted ingredients only when the crafting transaction succeeds.
- [ ] Prevent ingredient loss, duplicate consumable creation or partial inventory updates when crafting fails.
- [ ] Define cancellation behavior and ensure canceled transactions do not modify player state or resolve a crafting outcome.
- [ ] Integrate crafted consumables with inventory management, item ownership, persistence, cloning, combat actions and equipment-related interfaces where appropriate.
- [ ] Determine whether crafted elemental consumables can be sold, dismantled or otherwise converted; prevent profitable crafting and resale loops.

#### Economy, balancing and diagnostics

- [ ] Extend ingredient economy diagnostics to account for alchemical ingredient consumption alongside rune crafting.
- [ ] Measure surplus monster-part availability by element, rarity, floor, monster threat and dungeon theme.
- [ ] Measure expected consumable crafting frequency, rarity distribution, ingredient expenditure and first craftable floor.
- [ ] Evaluate competition between rune crafting and alchemy, ensuring that consumable crafting does not unintentionally prevent reasonable rune progression.
- [ ] Balance ingredient requirements, rarity probabilities, consumable potency, crafting fees and availability before finalizing values.
- [ ] Extend combat diagnostics to account for elemental consumable selection, effectiveness and resource consumption.
- [ ] Add deterministic crafting probability tests, transaction validation tests, persistence tests and combat integration tests.
- [ ] Preserve existing health, durability and resource consumable behavior, merchant stock rules and established ingredient economy baselines unless deliberate changes are approved.

### 9.3 Additional progression sinks

- [ ] If higher rune tiers/rarities or new ingredient/gold sinks are needed for extended progression, design and measure them before changing the established formulas.

- [ ] Explore crafting unique equipment or dismantling unneeded equipment after rarity and themed loot exist; consider salvage yield, rune ownership, curses and prevention of profitable conversion loops.

## 10. Bosses and late-game content

### 10.1 Existing late-game proposals

- [ ] Revisit equipment scaling beyond item level 19; determine whether additional equipment tiers/content are required for higher floors.
- [ ] Explore boss-specific drops/rewards, including repeatability and economy impact (coordinate with Section 5.5 and 7.1).

### 10.2 Boss encounter variety (new proposal — assistant)

**Current code:** `BossMonster`, boss skills, strategies and phase transitions already exist; `FloorFactory` has boss-only floor handling.

- [ ] Explore telegraphed charged attacks, interruptible actions, temporary shields, stances, summoning, controlled affinity changes, enrage and phase-specific effects. Preserve existing phase/effect contracts unless deliberately redesigned.
- [ ] Give players clear warnings and viable counterplay; define effects on scheduling, simultaneous defeat, summoned loot and resource costs.
- [ ] Pilot one distinctive theme boss, add deterministic phase/ability tests, monitor encounter survival and compare with the existing boss baseline.
- [ ] Explore optional challenge objectives and higher difficulty variants with appropriate exclusive rewards; no requirement to raise campaign cap until approved.

## 11. Balance, diagnostics and gameplay verification

### 11.1 Late-game loot and economy (observed, nonblocking)

- [ ] Investigate late-game loot coverage and valuable-allocation targets missed at levels 11–20 in Step 18. Example: level 11 produced five items versus a target of eight while remaining within budget.
- [ ] Revisit a guaranteed minimum loot coverage strategy, affordable candidate selection and the relationship between premium/valuable allocation, budget and desired item counts. Do not force coverage by silently violating the established budget rules.
- [ ] Review gold flows, merchant affordability, equipment upgrades, repairs, consumables, ingredient availability and crafting progression together. Maintain established rune/ingredient formulas, drop rates, gold/enchantment costs and archetype/scaling settings unless evidence justifies changes.
- [ ] Re-run structural and economy diagnostics under matched settings and document tolerances and acceptance decisions.

### 11.2 Survival and archetype balance (observed, nonblocking)

- [ ] Review completion, floor progression, failure causes and full-clear rates by archetype, mode, level and purchasing strategy; investigate the lower full-clear rates in Step 18 production level-10 runs (reported 115/120 floors reached and 103 cleared).
- [ ] Compare normalized and production regressions against the official `PreProductionBaseline_SharedWorld` / SharedWorld v2 evidence under matching seeds/configuration; avoid treating unmatched scenarios or historical runs as equivalent.
- [ ] Reassess late-game equipment power ceilings, preventative repair, power-aware purchases, spare weapon/armor selection and risk-aware equipment use where still lacking. These have been worked on in later diagnostics: verify existing implementation before opening new work, rather than reimplementing completed changes.
- [ ] Review failure-capture/reporting completeness and use remaining failure snapshots to decide whether further reserve or purchasing changes are warranted.

### 11.3 Elemental balance (former Step 11 E1–E2)

- [ ] Review player elemental damage across rune rarity/tier, monster elemental power across level/threat, vulnerability/resilience multipliers and armor-rune mitigation.
- [ ] Review conventional/elemental damage interaction and disproportionate scaling.
- [ ] Review status-effect power, probabilities, duration and refresh, relative value of all six effects, DoT damage/tick frequency and effectiveness of Corrupted and Blinded.
- [ ] Adjust values only through deliberate, tested decisions. Repeat the review after introducing new elemental skills, reactions or rune redesign.

### 11.4 Elemental feedback and final regression (former Step 11 E3–E5)

- [ ] Improve elemental damage, status application, resistance/failure, DoT tick/expiration, skill and reaction messages. Explain gameplay outcomes without exposing implementation details.
- [ ] Verify coverage, adding only missing or changed cases: zero-damage elemental hits; overkill/death; simultaneous effects; repeated refresh and expiration; boss phase transition; encounter interruption/exceptions; level-up cleanup; Speed changes; DoT application and expiration around turn boundaries (including three-tick duration).
- [ ] Run the complete combat/crafting regression suites, relevant unit and integration tests and full build; resolve regressions.
- [ ] Reconcile changes against the approved `C0.2.2 — Active Effect Architecture Design (Final)` and `Elemental Mechanics Specification`; verify approved decisions, update the elemental implementation results documentation (historically Step 11), and commit completed work.

### 11.5 Expansion evaluation (new proposal — assistant)

- [ ] Measure theme pool coverage, eligible bosses, graph/key reachability, encounter formations, reward-source integrity, item rarity and affordability, contract completion/claim accounting and character-build variance.
- [ ] Expand diagnostics only for approved mechanics; preserve seeded repeatability, explicit random domains/fingerprints and existing metric definitions. Keep original baseline configurations for behavior-neutral comparisons, and introduce separately named feature baselines for deliberate gameplay changes.
- [ ] Combine automated diagnostics with manual runs focused on choice quality, encounter readability, exploration pacing, reward variety and whether each feature makes the game more enjoyable.

## 12. Enhanced console experience and presentation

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

### Map exploration indicators — historical Issue #3

**Original idea (owner, May–June 2025):** color room names by highest monster threat; later preferred visited rooms in yellow, skull indicator for unlooted bodies, and larger maps.

**Current code:** `MapManager` uses a 9×9 display grid, highlights the current/viewed room green and supports arrow-key browsing via an independent viewing cursor. Tests cover browsing beyond the original viewport. `Monster` already tracks treasure/ingredient loot; `LootService` and `RoomNavigationService` manage completion and corpse cleanup.

**Proposed updated implementation:** Extend the existing map rather than replace its browsing behavior. Distinguish current, visited, discovered and unexplored rooms; prefer visit state as primary color and icons/text markers for known threat, NPC, locks, bosses, and unlooted loot. Do not reveal undiscovered monsters or secrets unintentionally.

- [ ] Track gameplay visitation independently from map browsing; use existing loot completion rules (including outstanding gold) for corpse markers rather than creating redundant loot flags.
- [ ] Preserve independent viewing and actual-player cursor; adapt viewport to terminal dimensions or add zoom/pagination and provide a collision-free readable legend.
- [ ] Add accessible non-color markers and avoid ambiguous abbreviations; test viewport, state updates, loot cleanup, locked paths and hidden information.

## 13. Bestiary, lore and achievements

### 13.1 Discoverable bestiary (new proposal — assistant)

- [ ] Build a player-facing bestiary using the existing monster definitions, family and mythos metadata; distinguish known facts from undiscovered information.
- [ ] Track sightings, defeats, observed abilities/affinities/resistances and discovered drops; decide how progressive research unlocks lore or hints without exposing undiscovered content.
- [ ] Use stable definition IDs rather than generated monster names; handle custom records and migration compatibility. Decide character versus account/save scope and test discovery/progress state.

### 13.2 Lore and milestones (new proposal — assistant)

- [ ] Add discoverable journals, artifacts and dungeon-specific lore, with optional quest or bestiary integration.
- [ ] Explore achievements for monster/boss defeats, themed dungeon clears, contracts, skill mastery, rare equipment, rune crafting, highest floor and campaign completion by archetype.
- [ ] Avoid repetitive grinding obligations; define one-time awards, scope and persistence independently of contract rewards.

## 14. Long-term gameplay expansions

### 14.1 Party play and companions

**Original idea (owner, Issue #6, Time To Party):** implement party play.

**Current code:** `ITargetable`, turn scheduler and monster ally skills provide building blocks; `Skill.ValidateAllyTarget()` currently requires monster combatants and enemy-target validation is based on player-versus-monster types. Player party combat is not supported by these contracts as written.

**Proposed updated implementation:** Start, if approved, with one AI-controlled recruitable companion before full party customization. This is a major expansion, not required for single-character gameplay.

- [ ] Design explicit combat teams, target legality, actor ownership, companion AI, skill/turn scheduling, individual health/resources/statuses, defeat/escape and cleanup; preserve single-player and monster support behavior.
- [ ] Define recruitment, dismissal, companion equipment/inventory, loot and XP allocation, progression, persistence, interaction and UI.
- [ ] Explore party buffs, ally-targeting skills, mass cleanse/healing and coordinated abilities after team-aware targeting exists.
- [ ] Build and test a limited companion encounter before expanding into full-party play; update balance diagnostics and migrate saves only after approval.

### 14.2 Extended dungeon progression (new proposal — assistant)

- [ ] Explore multi-dungeon quest arcs, unlocked regions, recurring rival encounters and optional challenge routes that connect existing dungeon themes.
- [ ] Evaluate whether progression beyond current Campaign/Adventure scope needs new equipment levels, more rune tiers or alternate rewards rather than uncontrolled stat inflation.

## 15. Licensing and project provenance

- [ ] Complete the instructor-provided starter code provenance review: locate original assignment, repository/archive, terms, any permissions and remaining adapted code/content/assets.
- [ ] Clarify applicable permissions and rights with the relevant parties where needed; review repository visibility and distribution scope pending resolution.
- [ ] Decide project-wide license only after the necessary rights/permissions are established. Add formal root LICENSE if appropriate, then update `LICENSING.md`, README and contribution policy.
- [ ] Keep `THIRD-PARTY-NOTICES.md` and dependency license inventory current. Do not represent the project as open source or exclusively owned while provenance/permissions remain unresolved.

## 16. Completion standard for backlog work

For each task: confirm current behavior and scope; settle open design decisions; add or update focused tests; run relevant unit/integration/diagnostic regressions and Release build; review migrations where applicable; update developer/player documentation; commit in a focused branch; mark the task complete only with evidence. Do not reopen completed refactor work merely because an older draft contains unchecked or superseded items.

**Source basis:** Latest available historical roadmap (`DEVELOPMENT-ROADMAP(3).md`), Step 16–18 follow-up decisions, earlier economy/diagnostic deferred proposals, and Step 17 licensing/developer documentation. Additional sources: owner-provided May–June 2025 issue list (#1, #3–#7 and unnumbered item rarity), owner discussion of mythos/family-specific dungeons, December 28 expansion discussion, and static review of the supplied ConsoleGame, ConsoleGameEntities and ConsoleGameTests archives. Older proposals with intervening implementations are explicitly framed as verification or design candidates rather than confirmed outstanding defects. No source modifications, tests, builds or diagnostic runs were performed during this backlog update.



###Notes for future
//side note dungeon is useful for if someone completes a campaign or dies before the finish but what if someobody dies at level 6
//they can only do adventure, which doesn't allow character progression?
//should i allow re-entering a campaign - add a flag in player model for admin modified - only allow re-entry if this flag is false

        //should i then save dungeons level 20 existing characters? like its a progression reward for completing the campaign? 
        //and then remove the ability to create a new character ? thoughts to be decided later

//also allow adventures to change starting level to higher level ? since it doesn't affect persistence, maybe they want to have fun at higher levels

//eventually with the limited number of rooms and the mosnter factory generation limits, higher levels with start to produce pretty much the same thing in every floor, though randomization will keep the combinations different, i think?