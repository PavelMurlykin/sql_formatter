# T-SQL Formatter

T-SQL Formatter is a configurable Microsoft SQL Server formatting engine, editor
extension for Visual Studio and SQL Server Management Studio (SSMS), and
command-line tool for formatting and static analysis. All four IDE adapters and
the CLI share the same ScriptDom-based engine. Formatting and analysis work
locally without executing SQL or requiring a database connection.

The current local release is **1.0.13**. The original extension roadmap (stages 1–12) is
complete. Quick SQL stage 11 is in progress. The previous statement shortcut
worked automatically after upgrading a new SSMS 20 keyboard profile and the tested SSMS 22 profile.
In a second SSMS 20 profile, a shortcut cleared manually in 1.0.12 stayed unassigned.
[Shortcut setup](docs/user-manual.en.md#quick-sql-editor-commands) · [Installed editor results](release/VALIDATION.md#stage-11)

[Русское руководство](docs/user-manual.ru.md) · [English manual](docs/user-manual.en.md) ·
[Changelog](CHANGELOG.md) · [План Quick SQL для SSMS](docs/development/quick-sql-plan.ru.md)

SSMS 20 and 22 users can open **SQL Formatter → Settings… → Quick SQL**
to edit snippets, configure Tab expansion and JOIN mappings, assign shortcuts
and transfer settings. [Quick SQL settings](docs/user-manual.en.md#quick-sql-settings)

## Installation

Choose the package for your IDE. All extensions target .NET Framework 4.7.2
and include the formatter dependencies.

| Host | Supported versions | Installer |
| --- | --- | --- |
| Visual Studio 2022 | 17.14–17.x, x64 | [VS2022.vsix](release/TSqlFormatter.VS2022.vsix) |
| Visual Studio 2026 | 18.x, x64 | [VS2026.vsix](release/TSqlFormatter.VS2026.vsix) |
| SSMS 20 | 20.x, x86 | [SSMS20.vsix](release/TSqlFormatter.SSMS20.vsix) + [Install-SSMS20.ps1](release/Install-SSMS20.ps1) |
| SSMS 22 | 22.x, x64 | [SSMS22.vsix](release/TSqlFormatter.SSMS22.vsix) |
| CLI | .NET 10 Runtime | [TSqlFormatter.Tool.1.0.13.nupkg](release/TSqlFormatter.Tool.1.0.13.nupkg) |

SSMS 20 uses the bundled PowerShell installer. SSMS 22 uses the VSIX Installer
supplied with SSMS. Restart the IDE after installation. See the installation and
upgrade guides in [English](release/README.en.md) and [Russian](release/README.ru.md).

The packages are unsigned and distributed locally. Package SHA-256 values,
automated verification and installed-host evidence are recorded in the
[release manifest](release/release-manifest.json) and
[validation report](release/VALIDATION.md).

## Using the IDE extension

1. Open a `.sql` document. In Visual Studio choose **Extensions → SQL Formatter**.
   In SSMS, open the **SQL Formatter** menu.
2. Choose **Settings…** and select or import a formatting profile. Use
   **Save** or **Save and close** to apply it.
3. Press **Shift+Alt+F** (default) or use **Format Document** to format the selection or the whole active document
   when no text is selected. Formatting can be undone with one Undo.

Formatting is also available in the SQL editor context menu.
In Solution Explorer, right-click a SQL file, folder or project to format the selected file or recursively format SQL files in its hierarchy. Closed files are saved in their original Unicode encoding and open editor buffers are updated with Undo support.

### Features

| Area | Available functionality |
| --- | --- |
| Query editor (SSMS 20 and 22) | Press **Ctrl+Alt+Shift+S** to select a statement or **Ctrl+Alt+Shift+M** to jump to a matching pair. [Qualify names, wrap SQL and paste data](docs/user-manual.en.md#quick-sql-editor-commands). |
| Generate SQL in SSMS 20 and 22 | Press **Tab** after `EXEC dbo.GetClient`, `ALTER VIEW dbo.Clients` or `GB`. Enable data modification snippets for `INSERT` and `UPDATE`. [Examples and safeguards](docs/user-manual.en.md#sql-command-generation-with-tab). |
| JOIN conditions (SSMS 20 and 22) | Press **Tab** after a JOIN table or alias. A single trusted foreign key expands immediately. [Choose a condition](docs/user-manual.en.md#join-conditions-with-tab) for competing keys, rules and matches by name and type. |
| Expand SELECT columns (SSMS 20 and 22) | Press **Tab** at `*` or `alias.*` for all fields, **Shift+Tab** for [Column Picker](docs/user-manual.en.md#star-expansion-and-column-picker). CTEs, derived tables and batch-local declarations are supported. |
| SQL Server metadata (SSMS 20 and 22) | Press **Ctrl+Shift+D** in a connected tab to refresh the catalog used by column lists and JOINs. Catalog access is optional and reads metadata using the connection login. |
| Quick SQL (SSMS 20 and 22) | Search 100 templates in eight categories by name, category, shortcut or alias. Press Tab after a snippet shortcut such as `SF`, `SSF`, `SCF` or `ST250`. Tab and Shift+Tab move between fields and Esc ends editing. Snippets work offline. Expanding `*`, `alias.*` or a JOIN reads the current catalog over a separate connection. ON requires one unambiguous enabled foreign key. |
| Formatting | SELECT, JOIN/APPLY, CTE, subqueries, CASE, window functions, set operators, INSERT/UPDATE/DELETE/MERGE/OUTPUT, declarations, control flow, routines, tables, triggers and EXEC in supported forms |
| Editor settings | Named profiles, custom shortcut, grouped rules with search, editable syntax-highlighted SQL preview, Russian/English interface and IDE theme colors |
| Static analysis | TSQL001–TSQL005 findings, configurable rules/severities, source markers and navigation |
| Editor tools | Snippets, variable/alias rename, script outline, go to declaration, SQL transformations with preview, CRUD generation from CREATE TABLE |
| Local history | Snapshots on save and close (including unsaved text), configurable retention and restore to a new document |
| Environments | DEV/TEST/INT/PREPROD/PROD matching rules with a color palette and **Check Dangerous Commands** for DROP, TRUNCATE and UPDATE/DELETE without WHERE |
| Query results | Right-click a completed grid and choose **Save As** for XLSX, JSON or XML with type-aware conversion. Clipboard TSV conversion to IN or INSERT with preview, explicit headers/text mode, and numeric-cell statistics |

See the user manuals for each command's supported input, options and limits.

### Settings

The **General** tab contains the formatting shortcut, active profile,
import/export, local history and environment rules.
**Formatting** contains four rule groups, twelve pages, a search box and
side-by-side SQL preview. **Analysis** contains the static SQL analysis rules and severities.
**Save** stays visible below the scrollable General and Analysis settings and
above the Formatting rules. It applies the draft while keeping
the window open. **Save and close** also closes it. **Close** discards changes
made since the last save.

Visual Studio also provides optional format-on-save under **Tools → Options →
T-SQL Formatter → General**. It is off by default.

## Formatting profiles and configuration

The IDE provides built-in formatting styles. The CLI provides `Default`,
`Compact` and `Expanded`. Customize an IDE profile in the Formatting tab or
import a native JSON v1/v2 file through
**Settings… → General → Import profile…**, then save and select it.

A complete JSON v2 profile can record every native rule using `materializedDefaults`
to preserve default inheritance and layout activation. Use an extension or CLI
build with support for that field when importing a complete profile.

Optional rules control line width, indentation, casing, list layout, compact
subqueries, syntax normalization, single-line functions, comment normalization
and nested REPLACE. The **Format Selected Protected Region** command previews
eligible protected RETURN regions.

For shared project settings, export a profile as `.tsqlformatter.json` beside
your SQL files or in a parent project directory. Effective formatting options
are resolved in this order, with later sources taking precedence by field.

1. IDE active profile or CLI built-in profile (`Default` by default).
2. Supported `.editorconfig` properties.
3. Nearest `.tsqlformatter.json`.

Stdin uses the selected CLI built-in profile. The file lookup and all options
are documented in the [user manual](docs/user-manual.en.md#json-configuration).

## Command-line interface

Install the local .NET tool from the repository root using the .NET SDK.
Running the tool requires the .NET 10 Runtime.

```powershell
dotnet tool install TSqlFormatter.Tool --tool-path artifacts/tool-bin --source release --version 1.0.13
./artifacts/tool-bin/tsqlformat.exe query.sql --check
```

### Commands

The examples below use `tsqlformat` from the tool directory or `PATH`.

```powershell
# Format one file to stdout
tsqlformat query.sql
# Format stdin to stdout
'select Id from dbo.Items' | tsqlformat -
# Write formatted SQL to files
tsqlformat query.sql --write
# Check a directory recursively
tsqlformat ./sql --check
# Analyze without changing files
tsqlformat ./sql --analyze
# Select a built-in profile and exclude a subtree
tsqlformat ./sql --check --profile Compact --exclude generated
```

| Exit code | Meaning |
| --- | --- |
| `0` | Success, no formatting required in `--check`, or no findings in `--analyze` |
| `1` | Formatting required (`--check`) or findings reported (`--analyze`) |
| `2` | SQL, configuration, file or argument error |

Optional [GitHub Actions, Azure Pipelines and pre-commit examples](examples/ci/)
show how to integrate `--check` with a SQL repository. Set the SQL path for the
target project before enabling a check.

## Building and testing

### Requirements

- .NET 10 SDK (version 10.0.100 or a newer 10.0 feature band, per `global.json`).
- Windows and Visual Studio 2026 with the Visual Studio extension development
  component for the full solution and VSIX builds.
- Core and CLI can be built and tested independently on Windows or Linux.

### Build

```powershell
dotnet restore TSqlFormatter.sln
dotnet build TSqlFormatter.sln -c Release --no-restore
```

For the CLI alone, build `src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj`.

### Tests

```powershell
dotnet test TSqlFormatter.sln -c Release --no-build --no-restore
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Verify-SettingsUi.ps1
```

The suite covers Core, configuration, real CLI processes, valid and malformed
SQL corpora, golden formatting cases and seeded property/fuzz checks. The
standalone Windows settings smoke exercises the three shared tabs, profiles, preview,
editor feature settings, and dialog layout in Russian/English and light/dark.
Use `TSqlFormatter.SettingsUiSmoke.exe --quick-sql-headless` to construct the
SSMS tab without showing windows. Add `--english` or `--dark` for other variants.
The [GitHub Actions workflow](.github/workflows/ci.yml) runs Core/CLI and golden
tests on Linux and Windows, CLI packaging smoke, and Windows VSIX/settings
verification.

### Local release

For a Windows build without opening windows, run these commands from the repository root.
The second command requires SQL Server LocalDB with the `MSSQLLocalDB` instance and permission to create a database.
It verifies the six file hashes, then checks each SSMS package in its own PowerShell process and disposable database.

```powershell
powershell -NoProfile -File scripts/Build-Release.ps1 -Headless
powershell -NoProfile -File scripts/Verify-QuickSqlRelease.ps1
```

The headless check constructs the settings controls in memory. The following default build also runs the interactive settings smoke test.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1
```

This builds the solution, runs tests, verifies all four VSIX packages, checks
native JSON configuration and the shared settings UI, and packages and checks the CLI.
Deliverables and checksums are saved to `release/`, with build outputs and test
logs under `artifacts/`, `bin/` and `obj/`. See the
[release validation](release/VALIDATION.md) for results by host and package.

Private reference inputs live in an ignored local directory. Their verification
runs when the complete local set is available. See the [local reference configuration](examples/profiles/README.md).

## Project structure

| Directory | Purpose |
| --- | --- |
| [`src/TSqlFormatter.Core`](src/TSqlFormatter.Core/) | ScriptDom parser, token/layout engine, analysis and editor-independent SQL tools (`netstandard2.0`) |
| [`src/TSqlFormatter.Configuration`](src/TSqlFormatter.Configuration/) | JSON settings, profiles and file configuration discovery (`netstandard2.0`) |
| [`src/TSqlFormatter.Cli`](src/TSqlFormatter.Cli/) | Command-line tool (`net10.0`) |
| [`src/TSqlFormatter.IdeShared`](src/TSqlFormatter.IdeShared/) | Shared Windows editor UI and commands |
| [`src/TSqlFormatter.VisualStudio2022`](src/TSqlFormatter.VisualStudio2022/) / [`src/TSqlFormatter.VisualStudio`](src/TSqlFormatter.VisualStudio/) | VS 2022 and VS 2026 (`net472`) |
| [`src/TSqlFormatter.Ssms20`](src/TSqlFormatter.Ssms20/) / [`src/TSqlFormatter.Ssms`](src/TSqlFormatter.Ssms/) | SSMS 20 (x86) and SSMS 22 (x64), `net472` |
| [`tests/`](tests/) | Core, CLI, golden, settings UI, installer and package verification |
| [`benchmarks/`](benchmarks/) | Renderer benchmarks and SQL/workflow validation |
| [`examples/`](examples/) | Configuration guidance and CI examples |
| [`release/`](release/) | Local installers, CLI package, instructions and validation results |

`Directory.Build.props` and `.editorconfig` define the C# build/style baseline.
Dependency versions are pinned in `Directory.Packages.props`.

## Further documentation

- [Architecture decisions](docs/adr/) and [technical design (Russian)](docs/development/technical.ru.md)
- [Extension development roadmap](docs/development/ROADMAP.md)
- [Settings UI validation](docs/settings-ui-validation.md) and [release candidate guide](docs/release-candidate.md)
- [Large-procedure performance baseline](docs/performance/large-procedure-baseline.md) and [editor workflow validation](docs/performance/editor-workflow-validation.md)

## License

Released under the [MIT License](LICENSE).
