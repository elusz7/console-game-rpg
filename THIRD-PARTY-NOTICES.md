# Third-party dependency inventory

[Project licensing status](LICENSING.md)

**Scope:** Initial Step 17 inventory of package declarations in the three supplied project files. This is a dependency identification and licensing review, **not** a complete redistribution notice set or legal clearance. Package-level license files, third-party notices and any separate terms included in the exact resolved artifacts are authoritative. No project-level license is granted by this inventory.

## Runtime and development dependencies

| Declared package | Version | Project | License / reference |
|---|---|---|---|
| Microsoft.EntityFrameworkCore | 10.0.14 | Entities | [MIT (package)](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore/10.0.14) |
| Microsoft.EntityFrameworkCore.Design | 10.0.14 | Game, Entities | [EF Core MIT project](https://github.com/dotnet/efcore/blob/main/LICENSE.txt); development tooling, PrivateAssets=all |
| Microsoft.EntityFrameworkCore.Proxies | 10.0.14 | Entities | [EF Core MIT project](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Proxies/10.0.14) |
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.14 | Entities | [EF Core MIT project](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.SqlServer/10.0.14) |
| Microsoft.EntityFrameworkCore.Tools | 10.0.14 | Entities | [EF Core MIT project](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Tools/10.0.14); PrivateAssets=all |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 10.0.14 | Entities | [MIT library family](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.EnvironmentVariables/10.0.14) |
| Microsoft.Extensions.Configuration.Json | 10.0.14 | Entities | [MIT library family](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.Json/10.0.14) |
| Microsoft.Extensions.Logging.Console | 9.0.5 | Game | [MIT (package)](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Console/9.0.5) |
| NReco.Logging.File | 1.2.1 | Entities | [MIT, linked upstream license](https://github.com/nreco/logging/blob/master/LICENSE); [package](https://www.nuget.org/packages/NReco.Logging.File/1.2.1) |
| System.Security.Cryptography.Pkcs | 9.0.21 | Entities | [MIT (package)](https://www.nuget.org/packages/System.Security.Cryptography.Pkcs/9.0.21) |

Game = ConsoleGame; Entities = ConsoleGameEntities.

## Test/development dependencies

These declarations occur in ConsoleGameTests. The MSTest project SDK can bring additional dependencies; Update statements modify SDK-provided references rather than necessarily adding independent dependencies.

| Declaration | Version | License / reference |
|---|---|---|
| MSTest.Sdk (project SDK) | 3.6.4 | [MIT family](https://github.com/microsoft/testfx/blob/main/LICENSE) |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.14 | [EF Core MIT project](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.14) |
| Moq | 4.20.72 | [BSD-3-Clause (package)](https://www.nuget.org/packages/Moq/4.20.72) |
| Microsoft.NET.Test.Sdk (Update) | 17.13.0 | [Visual Studio Test Platform upstream license](https://github.com/microsoft/vstest/blob/main/LICENSE); verify exact resolved artifact |
| Microsoft.Testing.Extensions.CodeCoverage (Update) | 17.14.2 | [Microsoft .NET Library License (package terms)](https://www.nuget.org/packages/Microsoft.Testing.Extensions.CodeCoverage/17.14.2/License); not MIT |
| Microsoft.Testing.Extensions.TrxReport (Update) | 1.6.3 | [MIT (package)](https://www.nuget.org/packages/Microsoft.Testing.Extensions.TrxReport/1.6.3) |
| MSTest.Analyzers (Update) | 3.8.3 | [MIT family](https://github.com/microsoft/testfx/blob/main/LICENSE); PrivateAssets=all |
| MSTest.TestAdapter (Update) | 3.8.3 | [MIT family](https://github.com/microsoft/testfx/blob/main/LICENSE) |
| MSTest.TestFramework (Update) | 3.8.3 | [MIT family](https://github.com/microsoft/testfx/blob/main/LICENSE) |

MIT and BSD-3-Clause components generally require preservation of copyright and license notices when redistributed. The separate Microsoft code coverage terms have additional conditions; exclude test tools from a game release unless deliberately required and reviewed. The .NET runtime and SQL Server have their own distribution/use terms; the game does not grant rights to those products. See [.NET license information](https://github.com/dotnet/core/blob/main/license-information.md).

## Complete before publishing a distributable release

From the repository root, restore and enumerate the actual graph (including transitive packages):

```powershell
dotnet restore console-game-rpg.sln
dotnet list console-game-rpg.sln package --include-transitive
```

Review each resolved package's NuGet metadata, embedded license, and THIRD-PARTY-NOTICES files. Compare with the actual files in the publish output for each target runtime and distribution mode. Include the necessary copyright, license text and notices as required by those artifacts; do not treat links or this initial table as sufficient for redistribution. Retain all existing notices. Review native dependencies, runtime packs, assets, and any installer separately.

The restore, transitive inventory, packaged artifact inspection, and non-package content clearance were not performed in this source-only review. The instructor-provided starter code is a separate provenance question; it is not resolved by package licensing. See [LICENSING.md](LICENSING.md).
