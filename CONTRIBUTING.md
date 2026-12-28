# Contributing to Console Game RPG

[Back to README](README.md)

This guide describes the proposed contributor workflow for the project. Before accepting third-party contributions, confirm the repository owner's licensing and contribution policy.

## Before starting

- Review the [architecture](Documentation/Architecture.md) and relevant gameplay or content guide.
- Discuss substantial features, balance changes or breaking schema changes before implementation; keep stabilization separate from new mechanics.
- Branch from the intended development branch (at the time of documentation, the roadmap work uses elemental-refactor; master is the stable branch). Verify locally rather than assuming branch names remain permanent.

```bash
git status
git branch --show-current
git switch -c feature/short-description
```

## Coding conventions

- Follow existing C# namespaces, PascalCase for classes/methods/properties and the project's private-field conventions.
- Keep formatting consistent; prefer readable single-line declarations and calls where practical instead of unnecessary line breaks.
- Preserve nullable annotations and validate arguments at public boundaries.
- Put game rules in appropriate domain methods/services; menus should collect input, validate presentation choices and display results, not duplicate formulas.
- Use constructor dependency injection, existing interfaces and IRandomProvider for new random behavior.
- Use structured ILogger messages; avoid logging secret or unnecessary identifying data.
- Handle expected domain failures at suitable workflow boundaries with actionable messages. Do not swallow unexpected failures.
- Preserve existing ownership and persistence invariants; protect core definitions.
- Never change an existing enum numeric value, discriminator or historic migration casually. Add migration(s) and review data compatibility when needed.

## Before committing

```bash
dotnet restore
dotnet build -c Release
dotnet test ConsoleGameTests -c Release
git diff --check
git status
```

Run relevant diagnostics and manual gameplay checks per [testing guide](Documentation/Testing-and-Diagnostics.md). A full suite should have no unexpected failures; investigate warnings rather than disabling analysis. For balance changes capture before/after comparable reports. For persistence changes, test clean and upgraded SQL Server databases and review Up/Down scripts.

Commit focused changes, explaining intent (e.g. `Fix campaign checkpoint rune ownership` or `docs: document architecture and developer workflows`). Review staged changes before pushing. Avoid committing build outputs, secrets, local backups, logs, generated diagnostics or test results except intentional versioned baselines.

## Pull request checklist

- [ ] Summarize behavior and motivation.
- [ ] Describe changed components and any affected gameplay rules.
- [ ] List build and test commands and actual results.
- [ ] Include diagnostics and reproduction settings when relevant.
- [ ] Describe migration, rollback, data-loss and save compatibility implications.
- [ ] Update player/developer docs and ADRs when responsibilities or decisions change.
- [ ] Remove unrelated changes and private configuration.

## Reporting a problem

Include expected/actual behavior, steps, branch/commit, game mode, floor, archetype and relevant sanitized log or diagnostic report. Include the smallest reproducible example. Do not share raw connection strings, personal information, or database backups.

## License and contribution policy

Project-level licensing and provenance are pending. The project began with instructor-provided code and has since been developed by Emmily Lusz without contributions from other developers. See [licensing status](LICENSING.md).

Until the relevant rights and permissions are clarified, coordinate proposed contributions with maintainers and confirm authorization before incorporating new third-party material or accepting changes that require licensing rights. Submit only material you are authorized to contribute. Record source, author and applicable license for any reused code or assets; preserve required notices and retain written permissions where applicable. Do not assume a pull request transfers copyright or grants unlimited reuse rights.

Do not add or change a project-wide license, require a contributor assignment, or publish new distributions without resolving the relevant rights and obligations. This contribution guide does not transfer ownership, override existing agreements or grant a license.
