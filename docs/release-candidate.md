# Local release packaging

Distributable installers are saved in repository-root `release/`, following
[AGENTS.md](../AGENTS.md). Reference profiles stay in `local/profiles/source/`.
Build intermediates and logs stay
in `artifacts/` or `bin/obj`.

## Build and verify

Use Windows, .NET 10 SDK, Visual Studio extension-development build tools and the
pinned NuGet dependencies. Run from the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1
```

When NuGet is unavailable and the packages are cached:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1 -RestoreSource "$env:USERPROFILE\.nuget\packages"
```

`Build-ReleaseCandidate.ps1` remains an alias for the same procedure. Its optional
`-OutputDirectory` accepts only root `release/`, including its absolute path.
Rerunning refreshes the deliverables. `-SkipRestore` requires previously restored
solution, release-smoke and settings-UI projects.
The shared assembly and CLI version is set in `Directory.Build.props`; the four
VSIX manifest versions must match it.

The builder performs a Release solution build and tests, checks the manifests and
required assets in each VSIX, tests local reference-profile import and formatting
and shared editor behavior against extracted package libraries when local inputs are
available, runs the SSMS20 upgrade regression and WinForms settings
scenario, and packs/installs/smoke-tests formatting and analysis in the local CLI. It writes
`release-manifest.json` with deliverable versions and SHA-256 values and
`profile-verification.json` with profile results. It does not install IDE
extensions or publish packages. Installation and UI checks are recorded
separately in [release validation](../release/VALIDATION.md).

## Deliverables

| Host | Package | Adapter version |
| --- | --- | --- |
| VS 2022 17.14 x64 | TSqlFormatter.VS2022.vsix | 1.0.13 |
| VS 2026 18.x x64 | TSqlFormatter.VS2026.vsix | 1.0.13 |
| SSMS 20 x86 | TSqlFormatter.SSMS20.vsix + Install-SSMS20.ps1 | 1.0.13 |
| SSMS 22 x64 | TSqlFormatter.SSMS22.vsix | 1.0.13 |
| CLI, .NET 10 Runtime | TSqlFormatter.Tool.1.0.13.nupkg | 1.0.13 |

Local reference inputs are described in [configuration guidance](../examples/profiles/README.md).

Use the [Russian](../release/README.ru.md) or [English](../release/README.en.md)
installation guide. SSMS 20 requires the supplied Administrator PowerShell script
because the standard VSIX Installer does not recognize its isolated legacy
shell. VS 2022 and VS 2026 share an extension identity but have disjoint manifest
version ranges. SSMS 20 has a separate identity and SDK 15 adapter; SSMS 22 uses
the modern SDK. The shared formatter and settings are bundled in all packages.

Install the additional local CLI without publishing:

```powershell
dotnet tool install TSqlFormatter.Tool --tool-path artifacts/eval-tool --source release --version 1.0.13
.\artifacts\eval-tool\tsqlformat.exe query.sql --check
```

These are unsigned local packages. Existing historical IDE matrices
describe only their stated versions; they do not certify the new four packages
or every minor host version. No stable public release is claimed.

Version 1.0.13 changes the SSMS default for Previous Statement to **Ctrl+Alt+Shift+B**. [Installed editor checks](../release/VALIDATION.md#stage-11) cover the upgrade from 1.0.12 in both SSMS generations.

Version 1.0.12 completes the Quick SQL regression and packaging stage. [Settings migration](user-manual.en.md#upgrading-quick-sql-from-1011) covers the 1.0.11 export format. [Package validation](../release/VALIDATION.md) records the large-catalog tests and installed-host results.

Version 1.0.11 adds [Quick SQL settings](user-manual.en.md#quick-sql-settings) in SSMS 20 and 22. Try copying a snippet, assigning a shortcut, exporting the draft and importing it in another test instance. [Verification results](../release/VALIDATION.md).

Version 1.0.10 adds [Quick SQL editor commands](user-manual.en.md#quick-sql-editor-commands) for SSMS 20 and 22. Try Ctrl+Alt+Shift+S to select a statement and Ctrl+Alt+Shift+M to jump to a matching pair. See [package and LocalDB results](../release/VALIDATION.md).

Version 1.0.9 adds [SQL command generation](user-manual.en.md#sql-command-generation-with-tab) in both SSMS editions. Use Tab after a table or module name. INSERT and UPDATE require data modification snippets. Try GB after a SELECT with aggregates. See [package and LocalDB results](../release/VALIDATION.md).

Version 1.0.8 adds [JOIN suggestions](user-manual.en.md#join-conditions-with-tab). Press Tab immediately after a joined table or alias. The picker previews foreign keys, configured mappings and same-name column matches.

Version 1.0.7 adds [star expansion and Column Picker](user-manual.en.md#star-expansion-and-column-picker) in both SSMS editions. Use Tab on `*` in a CTE or derived table query. Shift+Tab selects a subset. See [installed-host checks](../release/VALIDATION.md).

Version 1.0.6 adds [SQL Server metadata](user-manual.en.md#sql-server-metadata-in-ssms) with asynchronous catalog refresh in SSMS 20 and 22. Installed-host results are recorded in [validation](../release/VALIDATION.md).

Version 1.0.5 ships 100 categorized snippets. Tab expansion runs in SSMS 20 and 22. See the [library](user-manual.en.md#sql-snippet-library).

Version 1.0.4 extends [Quick SQL](user-manual.en.md#quick-sql-with-tab-in-ssms-20-and-22)
in SSMS 20 and 22 with offline shortcut expansion, numeric TOP shortcuts and field navigation.
The shared snippet picker includes `ssf`, `sf` and `scf` in all four IDE packages.

The 1.0.2 delivery added the default Shift+Alt+F shortcut and a result grid
submenu for XLSX, JSON and XML. Payload validation exercises environment/safety and TSV/IN/INSERT/statistics
features. Earlier installed-host feature checks and current package validation
are recorded separately in [release validation](../release/VALIDATION.md).
The SSMS20 installer now migrates managed backups outside the shell's package
search paths. Replace old copies of the installer script when upgrading.
