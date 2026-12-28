# Architecture decision records

[Back to README](../../README.md) · [Architecture guide](../Architecture.md)

These records document decisions reflected in the current source after roadmap Step 16. They are retrospective records of implementation, not invented historical approvals. The alternatives and trade-offs are explanatory assessments; the owner may revise them if they differ from original rationale.

| Record | Decision |
|---|---|
| [ADR-001](ADR-001.md) | Aligned .NET and EF Core toolchain |
| [ADR-002](ADR-002.md) | Layered single-process application and dependency injection |
| [ADR-003](ADR-003.md) | SQL Server persistence and versioned migrations |
| [ADR-004](ADR-004.md) | Runtime definitions, explicit character checkpoints and ownership |
| [ADR-005](ADR-005.md) | Domain combat rules and strategy-based monster AI |
| [ADR-006](ADR-006.md) | Isolated randomness, automated tests and diagnostic simulations |
| [ADR-007](ADR-007.md) | Structured logging and separate player/developer entry points |

For new decisions copy this structure: title, status, context, decision, alternatives, consequences, verification/revisit conditions. Keep a superseded record and link to its successor rather than erasing the history.
