# Content development

[Back to README](../README.md) · [Database operations](Database.md)

## Choose a content workflow

There are two different ways to add content:

- **Custom definition:** use the developer administration command against a development database. This is convenient for exploring values or testing validation. Such database changes are local and are not committed with source code.
- **Canonical content:** add version-controlled data through a new EF migration. Use the existing definition classes, discriminator values, stable identifiers and core protection semantics. Apply it to a fresh and an upgraded development database. Administrative CRUD is not a way to change protected core definitions.

A new instance of an existing type usually needs only content data. A new mechanical type or behavior needs code, validation, persistence review and tests. Do not rewrite an already-applied historical migration; add a new migration with a deliberate Up and Down.

## Add an item

### Custom item

1. Run `dotnet run --project ConsoleGame -c Release -- admin` against the development database.
2. Choose Item and Inventory Management > Create Item. Select Weapon, Armor, Valuable or Consumable and supply name, description, required level and type-specific fields.
3. Use the existing level-based stat generation if appropriate; verify the generated stats and value before confirming.
4. Browse or search the saved record. Use inventory administration to test ownership and capacity where appropriate.

An admin-created item is custom (`IsCore = false`). It **does not automatically enter normal loot or merchant generation**: `ItemDao.GetItemsAvailableAtLevel` selects core definitions only.

### Canonical item

1. Find the matching type under `ConsoleGameEntities/Models/Items/`.
2. Decide on name, description, required level, value, weight, durability, and type-specific properties:

   | Type | Additional fields |
   |---|---|
   | Weapon | AttackPower, DamageType |
   | Armor | DefensePower, Resistance, ArmorType |
   | Consumable | Power, ConsumableType |
   | Valuable | Value, weight and level; no equipment attachment |

3. Review `ItemDefinitionRules`: names/descriptions required, positive level, durability 0 through MAX_DURABILITY, nonnegative decimal weight/value with at most two decimals, valid enum values and nonnegative powers. For equipment, start unequipped, uncursed and unattached; base definitions must not have inventory or monster ownership.
4. Review neighboring rows in `20261128040324_ExpandItemSeedData.cs` and subsequent migrations. Choose values fitting the intended level band and economy. Use the mapped subtype discriminator (e.g. `Weapon`, not an unrelated label); set `IsCore` true for canonical loot templates.
5. Create a migration named for the content change. Insert new rows using the correct SQL Server column names/types. If using explicit IDs, check all previous migrations and actual dev rows for collisions, and make rollback target only new rows. Prefer stable, intentional IDs when references depend on them. Never delete owned equipment or reseed the whole table merely to undo a content addition.
6. Apply and inspect the new definition. Confirm `ItemDao.GetItemsAvailableAtLevel` returns it at the intended level, then exercise `ItemFactory.GenerateLoot`, `CreateMerchantItems` and `TargetedStockRefresh` where relevant.

### Verification

- Unit tests: ItemDefinitionRules, Weapon/Armor/Consumable/Valuable, inventory capacity, ItemFactoryTests.
- Integration: ItemDaoDefinitionTests, ItemDaoTests, EquipmentPersistenceTests, MerchantWorkflowIntegrationTests.
- Diagnostics: equipment, consumable, durability, merchant, loot; compare availability and item power/price/weight at adjacent levels.
- For a **new item subtype**, additionally update EF discriminator, model snapshot, DAO type filters, admin factory/editor, runtime copy paths, player checkpoint reconstruction, display, equipment logic and diagnostics.

## Add a skill

### Select an existing skill type

| CLR type | Category | Valid configuration highlights |
|---|---|---|
| MartialSkill | Basic | Martial or hybrid damage; single enemy or all enemies (player). |
| MagicSkill | Basic | Magical damage; single or all enemies (player). |
| SupportSkill | Support | Self/allied boost, enemy reduction; health is boost only. |
| UltimateSkill | Ultimate | Martial, magical or hybrid; positive cooldown; monster use restricted to elite/boss. |
| BossSkill | Ultimate | Single enemy, positive cooldown, boss threat restriction. |

Use `SkillDefinitionRules.Create` for custom drafts. Supply nonempty name/description, RequiredLevel >= 1, Power >= 1, Cost >= 0, allowed TargetType, cooldown and relevant subtype properties. Timed support duration must be positive and strictly less than cooldown; instant health support has duration 0. Check the current rules for minimum cooldown and allowed threat restrictions.

### Define ownership and availability

- A skill definition is owned by at most one archetype or monster, or is unassigned.
- A player skill should be associated with the appropriate archetype. Pure martial/magical skills must be compatible with owner damage/archetype classification.
- A generated monster draws skills from the unassigned skill pool by level; `MonsterSkillAssignmentService` filters by threat, allowed targeting, behavior and budget. An explicit monster assignment does not replace that runtime selection process.
- Monsters cannot use all-enemy skills in the current system; all-allies support requires at least High threat. Boss and ultimate restrictions are validated.
- Core skills and owner definitions are protected in administration; make canonical ownership changes through a reviewed migration.

### Workflow

1. For a custom definition, launch admin > Skill Management and choose Create Skill. Specify fields according to the prompts; use assignment options to attach to an eligible custom owner.
2. For a canonical skill, review existing migrations, especially `20261223032657_ExpandArchetypeSkillSeedData.cs`, `20261223202858_RebalancePlayerSkillPowerCostsAndCooldowns.cs`, and the later Guardian/Necromancer balance migration. For monster skills also inspect December 9 monster-skill migrations.
3. Choose the appropriate mapped discriminator and SkillCategory; include applicable fields such as DamageType, TargetType, SupportEffect, Duration, StatAffected, MinimumThreatLevel. Use null for nonapplicable nullable columns as appropriate to the model. Set exactly the intended owner FK or leave both null.
4. Add a migration and verify the resulting row, progression level and cost against the character's resource progression.
5. Test actual use of the skill, not just successful insertion: legal targets, insufficient resource, cooldown, damage or healing, effect expiration, and repeated use on distinct runtime instances.

For a new mechanical skill type, review `Models/Skills`, damage/healing resolvers, combat helpers, monster skill selector and assignment, definition validation, EF mapping, admin menus, display and diagnostic simulation. Keep runtime cooldown isolated from definitions and other actors.

**Verification:** SkillDefinitionRules unit tests, concrete skill tests, CombatSkillHelper tests, active-effect tests, SkillDao integration, diagnostic skill/boss/encounter/survival for the affected role.

## Add a monster

### Template definition

1. Choose a name, description, minimum eligible Level, ThreatLevel, DamageType, Mythos and CreatureFamily.
2. Match concrete class to threat: Low/Medium/High = Monster, Elite = EliteMonster, Boss = BossMonster. Use `MonsterDefinitionRules.Create` and `ValidateForPersistence` for custom definitions.
3. Use admin > Monster Management > Create Monster for a local custom definition; for canonical bestiary additions use a migration following `20261209210741_RebuildOlympianBestiary.cs` and subsequent migrations. Do not reuse its reserved IDs or repeat its deletion logic.
4. Avoid assigning fixed runtime health, attack, defense, affinity, strategy or cooldown data to persisted template columns. `MonsterFactory.CreateMonster` constructs a fresh runtime actor and scales it for the encounter floor. Its template level represents eligibility.
5. Confirm `MonsterDao.GetNonBossMonstersByMaxLevel` or `GetMonstersByMaxLevelAndThreatLevel` can select it. These queries are not restricted to IsCore; a custom monster may affect the generation pool.
6. Confirm generated elemental combinations, treasure and skill availability. Ingredient drops are keyed by element and threat rather than a monster name.
7. Validate early/late generation and floors with small template pools, elite/boss limits, and duplicate name handling.

### Existing behaviors

The runtime factory chooses a behavior for normal/elite monsters (bosses use boss behavior). Behavior isn't a persistent monster template attribute. Existing strategies in `Models/Monsters/Strategies/` include:
Default, Offensive, Berserker, Assassin, Defensive, Cautious, Guardian, Cunning, Disruptor, Commander, Tactician, Elite and Boss.

A new template does not guarantee a particular behavior; changing the mapping/selection policy is a separate gameplay change.

### Add a new behavior

1. Add a unique `MonsterBehaviorType` value in `Models/Entities/ModelEnums.cs`. Preserve existing numeric enum values.
2. Implement the `IMonsterStrategy` contract using an existing strategy as a pattern. Receive an `IMonsterSkillSelector` and operate on `MonsterCombatContext`, not console input or persistence.
3. Define when to attack, use support or choose a skill; use existing skill validation, affordability, cooldown and targeting logic. Retain safe fallback behavior if no suitable skill is available.
4. Register the strategy in `Monster.GetStrategyFor`; inspect override behavior for EliteMonster/BossMonster and update `MonsterFactory.GetRandomBehavior` as appropriate.
5. Add corresponding category/skill weights and compatibility in `MonsterSkillAssignmentService`; review `MonsterSkillSelector` and diagnostics for exhaustive switches or assumptions.
6. Keep randomness injectable and never mutate a template's shared skill instance.
7. Add unit strategy tests with controlled combat context and integration/diagnostic coverage through generation, skill assignment and encounter execution.

**Verification:** MonsterDefinitionRules, MonsterFactory, monster stat generation, all affected strategy and selector tests, MonsterDao integration, diagnostics monster/floor/skill/boss/encounter.

## Extend related content

| Change | Start here | Important checks |
|---|---|---|
| Archetype | Archetype, ArchetypeDao, archetype/resource/skill migrations | Resource cap and recovery, stat growth, skill compatibility, scaling profile; rerun progression and endurance diagnostics. |
| Room | Room, RoomDao.Administration, RoomAdministrationRules, MapFactory | Unique names, reciprocal connections, reachable entrance, no dangling links; run floor tests and diagnostics. |
| Rune/ingredient/recipe | Models/Runes, CraftingService, RecipeDao, RuneDao, IngredientDao | Unique rune type/element/rarity, one valid recipe per rune, positive ingredient counts, fusion and transmutation boundaries, attachment ownership. |
| Ingredient drop | MonsterDrop, MonsterDropDao, IngredientDropCalculator | Unique element/threat/ingredient key, valid reference and rate; run ingredient/rune economy diagnostics. |

## Content-change checklist

- [ ] Existing subtype or new mechanic explicitly identified.
- [ ] Required fields, enum values, levels and references validated.
- [ ] Canonical data represented by a new migration, not just local admin edits.
- [ ] Up reviewed against existing saves and Down reviewed for data-loss risk.
- [ ] Unit and integration tests added/updated.
- [ ] Relevant generation and balance diagnostics recorded.
- [ ] Documentation updated for changed rules.
