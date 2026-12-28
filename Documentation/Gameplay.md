# Gameplay systems and persistence

[Back to README](../README.md) · [Architecture](Architecture.md)

## Session lifecycle

1. The engine selects mode and calls `AdventureService.SetUpCampaign` or `SetUpAdventure`.
2. PlayerHelper creates a campaign character or loads an existing player without tracking for adventure.
3. The scaling profile and floor are constructed, and the player enters the entrance.
4. Room actions are computed from current conditions (combat, examine, rest, merchant, equipment, movement, crafting, floor transition, map browsing, quit).
5. Defeated monsters can yield treasure and ingredients. Room cleanup must preserve any monster with pending rewards.
6. A floor is cleared when no living monsters remain. Clearing it is not itself the transition; the player returns to the entrance to advance or complete the campaign.
7. Quit, death or campaign completion changes the session status and invokes terminal campaign saving.

Campaign reaches completion after clearing floor 20 and choosing to finish. Adventure map selection is interactive. Diagnostic adventure simulation has a configurable maximum of 30; do not infer an interactive adventure cap from that diagnostic option.

## Saving and ownership

| Event | Campaign | Adventure |
|---|---|---|
| Rest at entrance | Restore current health; checkpoint while Running | Restore current health; no save |
| Quit | Save terminal player state | No save |
| Player death | Save terminal player state | No save |
| Campaign completion | Save terminal player state | Not applicable |
| Ordinary combat, crafting, merchant actions | Mutate session state; not an individual checkpoint | Temporary changes |

The checkpoint is a persisted character/inventory snapshot. It does not restore the exact floor layout, monster encounters, merchant stock, active effects or health state of an interrupted run. Ending the process or closing input is not a substitute for the normal save action; uncheckpointed changes can be lost.

`PlayerHelper.SavePlayer` delegates to `PlayerDao.SavePlayerState`. Review the new/existing-player branches, validation, graph synchronization and transaction handling before modifying save semantics. Preserve item identity and ownership, gold, quantities, equip/cursed flags and rune attachments. Repeated saves must not duplicate items or lose remaining rune copies. Never let administrative edits accidentally persist a detached gameplay session.

## Character progression

The canonical archetype roster in the migration history includes Warrior, Bruiser, Rogue, Mage, Cleric, Guardian, Necromancer, Chronomancer, Spellblade, Warden, Inquisitor and Dervish. Archetypes define stat growth, resource behavior and skill availability; actual current values are in the cumulative migrations and domain calculations. Advancing levels changes player progression and the scaling profile used for subsequent floors.

## Combat flow

- `CombatHelper` coordinates encounters; `CombatTurnScheduler` determines order from speed, and `CombatRoundCoordinator` manages the round lifecycle.
- At the start of the owner's turn, apply damage-over-time effects. Stop further damage ticks if lethal.
- Skip dead participants and revalidate legal targets. Resolve the chosen attack, skill, consumable or skip using domain behavior.
- Turn-based effects advance after the owning turn. Round-based support effects advance after a completed round, using the effect identities captured at round start so newly registered effects are not immediately decremented. Speed changes are reflected in subsequent round scheduling rather than reshuffling an in-progress round.
- Skills have a level requirement, resource cost and cooldown. Cooldown and resource recovery advance once per completed round. Track runtime instance state independently from the persisted definition and from other combatants.
- Support skills may boost allies/self or reduce enemy stats. Health support boosts health rather than implementing life drain. Boss phase transitions must not incorrectly remove a still-living boss from scheduling.
- Domain calculators/resolvers apply stats, damage types, mitigation, elemental modifiers and healing; combat messages are formatted in the application layer.

When changing timing, inspect the scheduler, coordinator, skill helper, active-effect manager and boss tests together. Cover death during ticks, equal speed, interrupted actions, effect expiration, resource/cooldown accounting and phase transitions.

## Elemental systems

Monsters have runtime affinity and may have an attack element, elemental power, vulnerability and resilience. Weapon runes add elemental offensive effects; armor runes contribute protective effects. Central damage/stat behavior calculates the effective result. Element definitions and enum values live in `ModelEnums.cs`; use current code rather than introducing independent multiplier tables.

## Loot and economy

`FloorFactory` and `ItemFactory` establish floor loot and merchant supply. ItemFactory applies level eligibility, budget and item-category rules; the generated item is distinct from the stored template. `LootService` processes treasure and ingredients independently and tracks completed rewards, preventing repeated claims. Ingredient chance is clamp(base drop rate + monster level / 3.0, 0, 100) percent; the roll must be strictly below that chance. Inspect `IngredientDropCalculator` before changing this formula.

Inventory enforces capacity and consumable limits. Merchant transactions must validate available gold, item state and capacity before mutating inventory or stock. Selling runed equipment consumes the attached rune along with the equipment and accounts for its value; it does not turn it back into a free rune. Removing a rune from equipment destroys that attachment. Review the equipment and rune-ownership behavior before changing any sale or replacement path.

The first merchant meeting sets the meeting flag so the real merchant name can be used, awards eligible gifts and a rune starter pack according to its received-state guard. Keep starter-pack and separate floor-meeting state distinct. Subsequent visits offer purchases, sales, purification, reforging and enchantment.

## Crafting

`CraftingHelper` handles menus; `CraftingService` executes:
- Craft: validate recipe and quantities before consuming materials and awarding a rune.
- Fuse: combine three copies of the same rune and tier to increase tier, with promotion to the next rarity when appropriate. Maximum tier is 3; maximum rarity cannot be promoted further.
- Destroy: consume a free rune and refund the ingredients in its recipe, using max(1, recipe ingredient quantity / 2) × tier (integer division). All refunds are validated before consumption.
- Transmute: exchange five essences for one of the next rarity, subject to valid rarity and sufficient materials.

Rune definitions, owned quantities, tier, and equipped attachments must not be conflated. Inspect CraftingService and PlayerEquipmentManager when modifying consumption or attachment behavior. Ensure partially rejected operations leave quantities unchanged. Test the transaction in memory and through a checkpoint/reload.

## Runtime troubleshooting

For an unexpected failure note mode, floor, room, steps, recent actions, and timestamp. Check the session log before changing database rows. For balance changes write a diagnostic report rather than relying on one playthrough; see [Testing and diagnostics](Testing-and-Diagnostics.md).
