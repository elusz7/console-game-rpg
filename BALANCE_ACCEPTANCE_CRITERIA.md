# Base Game Balance — Definition of Done

## Purpose

Establish a fair, challenging, viable base game without pursuing perfect numerical balance. Acceptable ranges are completion criteria, not optimization targets. Archetypes may differ in difficulty and playstyle as long as each remains viable.

## 1. Campaign acceptance criteria

Evaluate all five archetypes in Campaign mode using **ThreatAware decisions, Skills-enabled combat and Adaptive equipment progression**. Use equal sample sizes per archetype. Legacy, Basic and Benchmark configurations are reserved for regression testing or targeted investigations, not routine balance acceptance.

| Metric | Acceptable range |
| --- | --- |
| Overall campaign completion | 45–75% |
| Individual archetype completion | 35–85% |
| Archetype completion disparity | ≤30 percentage points |
| Floor 1 clear rate | 98–100% |
| Floor 2 clear rate | 95–100% |
| Floor 3 clear rate | 90–100% |
| Reach floor 10 | 85–100% |
| Floor 10 boss clear rate | 65–90% |
| Floor 15 boss clear rate | 70–95% |
| Floor 20 boss clear rate | 70–95% |
| Combat stalls and timeouts | 0% |

**Measurement rules:** Campaign completion and reaching floor 10 are measured against campaigns started. Ordinary floor clear rates are measured against campaigns reaching that floor; boss victory rates are measured against campaigns attempting that boss (`BossWin/Try`). Report whole-floor clearance separately where relevant. Archetype disparity is the highest minus the lowest archetype completion rate, in percentage points. Apply aggregate thresholds across all five archetypes; assess individual completion separately. A missing denominator is not a passing result. The simulated player approximates competent gameplay; manual playtesting remains necessary.

## 2. Controlled boss acceptance criteria

Use Scheduled equipment, Skills combat, Limited consumables, Fresh starting condition and ThreatAware decisions. Measure victory rates across all five archetypes with equal sample sizes.

| Boss floor | Acceptable victory rate |
| --- | --- |
| 10 | 65–90% |
| 15 | 75–98% |
| 20 | 75–98% |

- Every archetype must be capable of defeating every boss with reasonable preparation.
- Underprepared players should face meaningful difficulty; upgrades and consumables should improve success.
- All three boss phases must remain mechanically meaningful. Poorly prepared configurations are not required to be viable.
- Baseline battles must have zero stalls and timeouts. Broader regression runs must not reveal unresolved blocking combat defects.

## 3. Combat and archetype acceptance criteria

| System | Expected behavior |
| --- | --- |
| Low threat | Reliably defeated with appropriate equipment. |
| Medium threat | Manageable health and resource expenditure. |
| High / Elite threat | Meaningful danger; beatable with appropriate preparation. |
| Multi-monster encounters | Generally harder than comparable single-monster encounters. |
| Initiative and evasion | Speed provides a meaningful advantage. |
| Skills and ultimates | Useful alternatives to basic attacks; ultimates do not trivialize all encounters. |
| Elemental combat | Meaningful contribution without dominating combat. |
| Durability | Maintenance matters without making progression unsustainable. |

Preserve archetype identities: **Bruiser** — durability and sustained physical combat; **Warrior** — balanced offense and defense; **Mage** — magical damage with lower survivability; **Cleric** — sustain, recovery and magical combat; **Rogue** — speed, evasion and precision. Equal completion rates are not required. Assess qualitative criteria through diagnostics, regression comparisons and manual playtesting rather than inventing additional numerical targets.

## 4. Economy regression criteria

Previously accepted systems require regression validation only:

- **Gold:** equipment, maintenance and consumable purchases remain sustainable.
- **Loot and equipment:** rewards and upgrades provide viable progression opportunities.
- **Ingredients and runes:** acquisition, crafting, fusion and transmutation remain functional and viable.

Do not reopen these systems unless a substantial regression or blocking issue is identified.

## 5. Diagnostic workflow and final validation

Use the following baseline configurations for routine tuning and final balance acceptance. All use ThreatAware decisions and Skills combat.

| Diagnostic | Baseline configuration | Minimum final run |
| --- | --- | --- |
| Boss progression | Scheduled / Limited / Fresh | 100 battles per configuration |
| Adaptive endurance | Campaign / Adaptive / acquired supplies / campaign state | 100 campaigns per archetype |
| Encounter difficulty | Campaign / Scheduled / Limited / Fresh; actual rooms | 25 sampling iterations per configuration |
| Combat survival | Baseline mode / Scheduled / LimitedSupplies | 25 sequences per configuration |

Use all five archetypes and campaign levels 1–20, with boss tests at floors 10, 15 and 20. Survival retains its baseline threat selection and kill limits. Controlled diagnostics supplement, rather than replace, the campaign simulation.

| CLI preset | Purpose |
| --- | --- |
| `smoke` | One iteration using baseline configurations; verify functionality. |
| `balance` | Boss and Adaptive endurance baseline; 25 iterations each by default. |
| `acceptance` | All four baseline diagnostics using the final iteration counts above. |
| `combat-regression` | Broad configuration coverage; use before the balance freeze and for targeted investigations. |

Example commands (after a successful Release build; 0.5 is the current experimental weight, not a final setting):

```bash
dotnet run --project ConsoleGame -c Release --no-build -- diagnostics smoke --scaling-weight 0.5
dotnet run --project ConsoleGame -c Release --no-build -- diagnostics balance --scaling-weight 0.5
dotnet run --project ConsoleGame -c Release --no-build -- diagnostics acceptance --scaling-weight 0.5
dotnet run --project ConsoleGame -c Release --no-build -- diagnostics combat-regression --mode standard --scaling-weight 0.5
```

Use the acceptance preset's diagnostic-specific defaults rather than a global iteration override. The acceptance preset covers combat only; complete the following separately before freezing balance:

| Validation | Requirement |
| --- | --- |
| Structural and economy regression | Standard mode |
| Broad combat regression | Standard mode; investigate genuine defects, not poor preparation alone |
| Automated tests | All unit and integration tests pass |
| Persistence integrity | Validation passes |
| Manual playtesting | At least one completed campaign per archetype |

All applicable statistical validators must pass. Keep the tested configuration fixed, record scaling weights, boss multipliers and diagnostic decision rules (including preventative consumable behavior), and retain the reports. Compare like-for-like configurations; do not pool different balance settings or decision policies. Confirm marginal or inconsistent results with an unchanged repeat or larger sample before tuning. Do not discard unfavorable runs simply because they are unfavorable.

## 6. Tuning and stopping rules

| Finding | Action |
| --- | --- |
| Blocking defect or persistent failure of acceptance criteria | Investigate, correct and revalidate affected systems. |
| Acceptable imperfection | Document and defer; no further tuning required. |
| Criteria satisfied | Accept and freeze the system. |

Remaining sequence:

1. Establish the ThreatAware / Skills / Adaptive baseline with revised boss multipliers and preventative consumable behavior, starting at 50% archetype scaling.
2. Compare other global weights or introduce archetype-specific scaling only if necessary to address persistent acceptance failures.
3. Allow at most two additional targeted tuning cycles after selecting the initial archetype-specific configuration, unless a blocking issue remains.
4. Perform final acceptance and regression validation, document the selected configuration and freeze base game balance.

Change one balance factor at a time where practical. A failed criterion after the tuning limit requires an explicit decision to resolve a blocker or revise scope; it is not an automatic reason to keep optimizing indefinitely. Acceptance criteria must not be changed merely to make an unfavorable result pass.

## 7. Release acceptance checklist

- [ ] Unit, integration, persistence and diagnostic validations pass.
- [ ] Campaign and controlled boss acceptance criteria are satisfied using baseline configurations.
- [ ] Ordinary combat behavior and archetype identities are preserved.
- [ ] Comprehensive combat, economy and equipment regression checks pass.
- [ ] Manual playtesting is complete with no outstanding blocking issues.
- [ ] Final balance settings, validation reports and deferred imperfections are documented.
- [ ] Base game balance is frozen and development returns to the roadmap.

**Once accepted, a system is considered complete until a subsequent change introduces a regression or a genuine blocking defect is discovered.**
