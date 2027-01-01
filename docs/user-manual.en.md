# T-SQL Formatter — user manual

## Current status

T-SQL parsing, token navigation, comment classification, offset-to-line mapping, layout document construction and rendering, keyword casing, and formatting for supported `SELECT`, `INSERT`, `UPDATE`, `DELETE`, and `MERGE` forms are available through `TSqlFormatter.Core`, including CTEs, subqueries, `CASE`, window functions, `FROM`, `JOIN`, `APPLY`, and simple control-flow and stored-code forms. JSON settings, named profiles, and a limited `.editorconfig` subset are available through `TSqlFormatter.Configuration`. The CLI formats SQL from stdin or one file to stdout; multiple files and directories support `--write` and `--check` with configuration discovery for each file. The CLI can be built and installed as a local `dotnet tool`. The VSIX formats selected text or the entire active `.sql` document and loads file configuration. Separate SSMS 20 and 22 VSIX packages format the active `.sql` document.

Formatting settings can be edited in the IDE, exchanged as native JSON, or shared through project configuration. The available options and formatting limits are described in the JSON configuration and statement-specific sections below.

### Control flow and stored code

The CLI and editor commands use the same engine. For simple statements it lays out multiple-variable `DECLARE`, `SET`, `IF`/`ELSE`, `BEGIN`/`END`, `WHILE`, `BEGIN TRY`/`BEGIN CATCH`, `THROW`, and the bodies of `CREATE`/`ALTER PROCEDURE`, `FUNCTION`, and `VIEW` queries. For example, `begin set @a=1; set @b=2; end` becomes a `BEGIN` line, two indented `SET` lines, and a closing `END`. Formatting does not change string literals or execute SQL. If control-flow headers or statement gaps contain comments, or a shape is unsupported, the original layout is retained; recognized keyword casing may still change according to settings. Review the result before saving an important script.

### Column alignment

JSON configuration can enable `alignment.selectAliases`, `alignment.setAssignments`, and `alignment.declareTypes` (all `false` by default). The first aligns explicit `AS` keywords and aliases in a simple `SELECT` list; the second aligns `=` signs in simple `UPDATE ... SET` assignments; the third aligns data types in a multi-variable `DECLARE`. For example, with `"selectAliases": true`, `Id AS CustomerId, LongName AS Name` is placed on separate lines with the `AS` keywords in one column. Alignment falls back to the previous layout for a particular list when it contains comments or complex forms, uses tabs, or would exceed `general.maxLineLength`. It does not align a standalone `SET @x = ...` or implicit aliases. These settings are available in VS/SSMS All settings and `.tsqlformatter.json`; native profile import retains alignment.

## Setup

You need the project source and a .NET 10 SDK (newer 10.0 feature bands are accepted). Building the whole solution, including the VSIX scaffold, also requires Windows, Visual Studio 2026 with the Visual Studio extension development component, and NuGet access. To use only the CLI, you can build `src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj` without Visual Studio. The shared Core and Configuration remain compatible with `netstandard2.0`, and the IDE extensions with `net472`. Run these commands from the repository root:

```powershell
dotnet restore TSqlFormatter.sln
dotnet build TSqlFormatter.sln --no-restore
dotnet test TSqlFormatter.sln --no-build --no-restore
```

To use the parser in your C# project, add a reference to `src/TSqlFormatter.Core/TSqlFormatter.Core.csproj`.

## Local dotnet tool and CI examples

The CLI packs as `TSqlFormatter.Tool` version `1.0.13` with the `tsqlformat` command. Building needs a .NET 10 SDK and running needs a .NET 10 Runtime; a .NET 8 Runtime alone is insufficient. From the repository root, build and install into a Git-ignored directory (PowerShell):

```powershell
dotnet pack src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj -c Release -o release
dotnet tool install TSqlFormatter.Tool --tool-path artifacts/tool-bin --source release --version 1.0.13
.\artifacts\tool-bin\tsqlformat.exe query.sql --check
```

The tool is not published on NuGet; these commands install only the locally built package, so the CI examples assume this project's source tree is available. When upgrading from preview `0.1.0-preview.1`, install the .NET 10 Runtime and reinstall the package. `tsqlformat` accepts stdin or one SQL file for stdout, and multiple files or a directory with `--check` or `--write`. For each file, `--check` returns `0` (formatted), `1` (formatting needed), or `2` (error); batch exit-code rules are described below.

`examples/ci/` contains optional [GitHub Actions](../examples/ci/github-actions.yml), [Azure Pipelines](../examples/ci/azure-pipelines.yml), and [pre-commit](../examples/ci/.pre-commit-config.yaml) examples plus the helper `check_sql_files.py`. Checking user SQL through these examples is not active in this repository. Replace `database` with your SQL directory and copy the YAML into the appropriate project location. The GitHub Actions and Azure Pipelines examples build the local package and run `tsqlformat database --check` directly, without Python. Pre-commit still uses Python 3 and the helper for passed `.sql` files; install `tsqlformat` beforehand and add its directory to `PATH`. The helper returns `0` if all files are formatted, `1` if changes are needed, and `2` on errors or a missing tool.

The repository also has an active [GitHub Actions workflow](../.github/workflows/ci.yml) for pushes/PRs to `main` and manual runs. It builds and tests Core/CLI on Linux and Windows, packs, installs, and smoke-tests the CLI, and builds the solution and verifies the Visual Studio VSIX package on Windows. The workflow does not publish a package, run the extension inside an IDE, or check user SQL files. Making checks mandatory for merging requires separate GitHub branch-protection settings.

## Installers and local release

The repository-root `release/` directory contains four version **1.0.13** packages and CLI `1.0.13`. Choose `TSqlFormatter.VS2022.vsix` for VS 2022 17.14 (x64), `TSqlFormatter.VS2026.vsix` for VS 2026 18.x (x64), `TSqlFormatter.SSMS20.vsix` for SSMS 20 (x86) or `TSqlFormatter.SSMS22.vsix` for SSMS 22 (x64). Running the extensions does not require the .NET 10 SDK.

Close the IDE before installation. For Visual Studio, open the corresponding VSIX. For SSMS 22, use the VSIX Installer from its installation directory. For SSMS 20, keep the VSIX beside `Install-SSMS20.ps1` and run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SSMS20.ps1` from that folder in an Administrator PowerShell. The script checks the generation and backs up an earlier installation when updating; the standard VSIX Installer does not work for this legacy shell. See the [installation guide](../release/README.en.md) for details and custom paths.

The bundled `release/Install-SSMS20.ps1` installs the adjacent SSMS20 VSIX;
use `-PackagePath <path-to-VSIX>` for a custom package. It keeps backups in
`%LOCALAPPDATA%\TSqlFormatter\SSMS20\Backups` and migrates managed backups left
by the old installer inside the IDE directory, where the shell could load an old DLL.
Use `-BackupDirectory` to choose another directory outside the IDE.
The fixed installer is included in this release; replace older copies of the script.

Choose a built-in formatting style or import your own native JSON using **Settings… → General → Import profile…**, then click **Save**. The nearest `.tsqlformatter.json` retains precedence.

To reproducibly build and verify all four extensions and the CLI, run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1` from the repository root. The previous `Build-ReleaseCandidate.ps1` name invokes the same process. If NuGet is unavailable, pass a local cache through `-RestoreSource`. Rerunning updates the files in `release/`. Temporary files and logs stay in `artifacts/`. SHA-256 values are in `release-manifest.json`. [Release validation](../release/VALIDATION.md) records automated package checks and installed-IDE results.

## VS and SSMS: formatting a document

The VSIX files in `release/` include the completed stages 1–11: analysis settings, editor tools and save/close history. Install the matching package and restart the IDE. In Visual Studio open **Extensions → SQL Formatter**; in SSMS find the **SQL Formatter** menu (top-level in SSMS20). It contains **Format Document**, **Format Selected Protected Region**, **Analyze Document**, **Insert Snippet**, **Rename Symbol**, **Script Outline**, **Go To Declaration**, the three **SQL transformation** commands, **Generate CRUD from CREATE TABLE**, **Restore Closed Script**, **Check Dangerous Commands**, **Paste as IN (…)**, **Generate INSERT**, **Selection Statistics (Clipboard)**, **Clear Analysis Markers** (shown when markers exist) and **Settings…** in a separate group below the other commands. Commands, tabs, built-in profiles, rules and values use the IDE UI language: Russian for ru, English for other languages. Restart the IDE after changing its language.

**Format Document** is available for the active `.sql` tab, including its text editor context menu. A nonempty selection formats only that fragment; without a selection it formats the entire active document. Selections may contain several statements, an expression list or a query clause. Text outside the selection stays unchanged. For example, selecting `where Id=1 and Amount>0` in a SELECT formats only that condition. A boundary cutting a token or a fragment that cannot safely be processed leaves the text unchanged with a diagnostic. Fully selected standalone statements can be formatted even with invalid SQL outside the selection.

Every invocation obtains the current document tab again, including after opening Output or settings. Parsing and formatting run in the background; one Undo transaction applies the edit only to the original unchanged active buffer. The limit is 16 Mi UTF-16 characters. Caret/selection positions are retained by offset; SQL is never executed and the file is saved separately. VS uses its status bar and Output pane; SSMS uses a shell message. No database connection is required.

The active profile supplies IDE defaults. `.editorconfig` and the nearest `.tsqlformatter.json` still override them. A configuration or SQL error prevents an edit. [Release validation](../release/VALIDATION.md) distinguishes new-package checks from installed-host validation; a successful build does not verify behavior inside VS/SSMS.

Experimental VS save formatting remains under **Tools → Options → T-SQL Formatter → General**: `Format on save` defaults to Off, supports ActiveSqlDocument and RequireProjectConfig, and `Save exclusions` takes `;`-separated patterns. Automatic save formatting is limited to 8192 characters with a nominal two-second cooperative timeout. Ordinary Ctrl+V does not trigger formatting.

## VS and SSMS: formatting from Solution Explorer

Right-click a single node in Solution Explorer. The context menu has a separate formatting group:

- **Format this file** — format the selected `.sql` file in full, even if a different document is active.
- **Format all files in this folder** — recursively format `.sql` files in the selected folder and its subfolders. Physical folders also include SQL files on disk within them. Logical solution folders include their nested projects.
- **Format all files in this project** — recursively format SQL files in the selected project's item hierarchy, including linked files and nested project items.

File extensions are matched case-insensitively. Each distinct full path is processed once; non-SQL files are ignored. Directory links are skipped. The active IDE profile, applicable `.editorconfig` and nearest `.tsqlformatter.json` are resolved separately for each file. SQL is formatted as a complete document, without execution or a database connection.

Closed files are updated on disk and retain their original UTF-8 encoding (with or without BOM), or BOM-marked UTF-16/UTF-32 encoding. Unsupported encodings, read-only files, invalid SQL, configuration errors and concurrent changes are reported without overwriting the affected file. Open files use their current editor buffers, including unsaved edits; each change has one Undo operation and must be saved in the IDE. The limit per file is 16 Mi UTF-16 characters (and 64 MiB on disk for closed files). Errors in individual files do not prevent formatting the remaining files. The completion report includes saved, edited, unchanged and failed counts.

The commands use the standard project-system context menus in Visual Studio and SSMS. See [release validation](../release/VALIDATION.md) for the installed-host verification status.

## VS and SSMS: static SQL analysis

**Analyze Document** is available for the active `.sql` tab, including its editor context menu. It analyzes a background snapshot, underlines findings and opens a modeless report with code, severity and location; double-click or Enter navigates to a finding. **Clear Analysis Markers** removes the markers and closes the report. Analysis runs only on command, does not modify SQL or files, and does not connect to a server.

**Settings… → Analysis** provides the analysis switch, checkboxes for the five rules `TSQL001`–`TSQL005`, and each rule's severity: Default, Info, Warning or Error. UPDATE/DELETE without WHERE default to Error; the other rules default to Warning. Use **Save** or **Save and close**; closing without saving discards edits. Disabled analysis explicitly reports that it is disabled and clears the previous report rather than claiming the SQL is issue-free.

These per-user IDE settings are separate from formatting profiles: switching, importing or exporting a profile does not change them. The nearest `.tsqlformatter.json` overrides explicitly supplied `analysis` fields over IDE defaults: `enabled` is the overall switch, `disabled` replaces the complete list of disabled rules, and `severity` overrides individual severities. Missing fields retain IDE defaults; `disabled: []` enables all rules. Example for configuration version 1 or 2:

```json
{"version":2,"analysis":{"enabled":true,"disabled":["TSQL003"],"severity":{"TSQL004":"warning"}}}
```

The CLI uses the same section but does not read IDE settings: without configuration it uses built-in defaults. `analysis.enabled: false` disables rules; syntax and configuration errors still return exit code 2 in the CLI. With editor analysis enabled, a parse error leaves no markers. Installed-host evidence and limitations are recorded in the [stage 3 and 9 validation](development/stages-3-9-validation.md).

## VS and SSMS: SQL snippets

**Insert Snippet** is available in the SQL Formatter menu and the editor context menu for the active `.sql` tab. The dialog filters by category, shortcut, alias, name and description; Enter or double-click inserts the template at the caret (a nonempty selection is replaced). Insertion is one Undo transaction.

Write parameters as `$name$`. The first parameter is selected on insertion. In Visual Studio and in SSMS with Quick SQL disabled, repeating the command cycles through parameters while the text stays unchanged. With Quick SQL enabled in SSMS, you can also use **Tab** and **Shift+Tab**.

### SQL snippet library

Version 1.0.13 includes 100 templates in eight categories and 45 alternative shortcuts. Open **SQL Formatter → Insert Snippet** and search by category, name, description or any shortcut. In SSMS 20 and 22, type a shortcut and press **Tab**. For an inline expression, type `SELECT now` and press **Tab** right after `now` to get `SELECT GETDATE()`. Both `DBNAME` and `SDB` at the start of a query insert `SELECT DB_NAME();`.

In SSMS the **Data** category is hidden in the picker and disabled for Tab by default. To enable its seven templates, open **Tools → Options → T-SQL Formatter (SSMS) → General → Quick SQL → Enable data modification snippets**. UPDATE and DELETE templates contain `WHERE 1 = 0`. Check the table and replace the predicate before executing. TRUNCATE applies to an entire table. This setting controls template categories. Review the SQL in your custom templates before running it.

| Category | Count | Primary shortcuts |
| --- | ---: | --- |
| Clauses | 18 | `ca`, `cj`, `fj`, `gb`, `hav`, `ij`, `lj`, `loj`, `oa`, `ob`, `obd`, `offrows`, `rj`, `ua`, `w10`, `w11`, `we`, `wne` |
| Data | 7 | `del`, `df`, `ii`, `iis`, `insert`, `tr`, `upd` |
| Diagnostics | 13 | `rc`, `sdb`, `sio`, `sph`, `spi`, `spid`, `spt`, `spw`, `statoff`, `staton`, `sti`, `sver`, `tc` |
| Expressions | 17 | `aggstr`, `cas`, `coa`, `conv`, `cwh`, `da`, `dd`, `eom`, `gd`, `isn`, `jsv`, `nif`, `obj`, `sdt`, `tcas`, `tconv`, `uid` |
| Flow | 13 | `be`, `cte`, `dec`, `ie`, `ife`, `ifne`, `prn`, `ret`, `snc`, `sxa`, `tran`, `try`, `whl` |
| Objects | 15 | `ap`, `at`, `cap`, `cav`, `cci`, `cf`, `ci`, `cni`, `cp`, `ct`, `ctt`, `ctv`, `cv`, `dtt`, `proc` |
| Queries | 9 | `scf`, `sdf`, `select`, `sf`, `ssf`, `st10`, `st100`, `st1000`, `sutc` |
| Windows | 8 | `cntov`, `dr`, `lag`, `lead`, `rk`, `rn`, `rnp`, `rsum` |

To wrap a selection, select one or more queries and choose **Insert Snippet**. Filter by `wrap` and select `be` to surround the SQL with BEGIN and END. In a template body, `$selected$` inserts the selection verbatim. It expands to an empty string without a selection. The first `$cursor$` or `$end$` places the caret when Tab navigation finishes. With no fields the caret moves there immediately.

The extension applies the active profile before substituting the selection and computing field positions. Incomplete fragments use casing and indentation. Repeated fields are edited independently.

### Custom templates

Place a JSON object or array in `%USERPROFILE%\.tsqlformatter\snippets\*.json`. Include `name` and `body`. Set `shortcut` and optional `aliases` for keyboard expansion. Use `category` for grouping, `description` for the picker and `context` for placement (`statement`, `expression` or `clause`). Files load in alphabetical order. Reuse a primary shortcut to replace its template and inherit its aliases. Use one alias as a primary shortcut to override only that spelling. Changes are loaded without restarting. Invalid files are skipped.

```json
{
  "name": "Preview rows",
  "category": "Team",
  "shortcut": "previewrows",
  "aliases": ["peekrows"],
  "body": "SELECT TOP (25) $columns$ FROM $source$ WHERE $cursor$"
}
```

```json
{
  "name": "Audit query",
  "shortcut": "audit",
  "description": "Last audit rows",
  "body": "SELECT TOP (100) $columns$\nFROM dbo.Audit\nORDER BY Id DESC;"
}
```

## Quick SQL with Tab in SSMS 20 and 22

### Shortcuts without a database connection

In SSMS 20 and 22, type a shortcut with no selection and press **Tab** immediately after it. Shortcuts are case insensitive. Statement shortcuts work at the start of the script or after `;`, `GO` or `BEGIN`. Press **Ctrl+Z** once immediately after insertion to restore the shortcut.

| Shortcut | Result |
| --- | --- |
| `SSF` | `SELECT * FROM ` |
| `ST250` | `SELECT TOP (250) * FROM `. Replace 250 with any integer from 0 to 9223372036854775807 without signs or separators. |
| `SCF` | `SELECT COUNT(*) FROM ` |
| `SF` | `SELECT columns FROM source` with two editable fields |
| `proc`, `try`, `tran`, `select`, `insert` | Corresponding template from **Insert Snippet** |

After `SF` and **Tab**, replace the selected `columns` with `CustomerId, Name`, press **Tab** and replace `source` with `dbo.Customers`. **Shift+Tab** goes back one field and wraps from the first to the last. **Tab** on the last field ends editing and moves the caret to the end of the template. **Esc** ends editing and retains the text. Navigation also works after insertion from the menu. Repeated occurrences of the same parameter are edited separately.

For custom JSON snippets, set `shortcut` to a word made of letters, digits and underscores starting with a letter or underscore. An exact match such as `st250` takes precedence over a generated numeric `ST` shortcut. Use the menu for snippets without a shortcut. SSMS handles **Tab** in comments, strings, quoted and bracketed identifiers and when no expansion applies.

### Working with metadata

1. At the start of a query, type `SSF` and press **Tab**. This inserts `SELECT * FROM ` with a trailing space. The shortcut is case insensitive and works offline. You can override the `ssf` snippet in JSON.
2. Type `dbo.Customers AS c LEFT JOIN dbo.Orders AS o` and press **Tab** immediately after `o`, before a space. If the sole option is the trusted foreign key `Orders.CustomerId → Customers.CustomerId`, the editor inserts ` ON o.CustomerId = c.CustomerId`. For other options, pick the condition from the list.
3. Place the caret immediately before or after `*` and press **Tab**. The resulting list shows visible columns in source and column order, for example `c.CustomerId, c.Name, c.[Order], o.OrderId, o.CustomerId, o.Amount`. Use `c.*` for one table only.

For catalog-backed actions the extension reads the current database catalog over a separate connection. It never runs the SQL in the editor. Wait for the edit to appear. Changing the text or moving the caret discards the pending result.

### Quick SQL settings

In SSMS 20 or 22, open **SQL Formatter → Settings… → Quick SQL**. Upgrading keeps your switches and JOIN rules from **Quick SQL** on the SSMS **General** options page. Choose a section on the left to edit the draft. **Save** applies your changes. Cancelling the dialog discards edits made since the last save.

| Section | What you can change |
| --- | --- |
| General | By default, both `ssf` and `SSF` expand with Tab. Enable Space separately for snippets. You can also adjust formatting, field navigation, wrapping a selection and access to the Data category. |
| Snippets | Search by name or shortcut. Duplicate a snippet, edit its SQL, context, description, category and aliases, disable it or delete it. **Restore** restores the original version of an edited built-in or file-based snippet. |
| Column expansion | For `*` and `alias.*`, choose prefixes and the layout from your profile, inline or one column per line. You can open the column picker first. |
| JOIN conditions | Choose whether to insert a single trusted foreign key automatically and compare names and types. Enter one mapping per line, for example `dbo.Orders.ClientId = dbo.Clients.Id`. Combine parts of a composite key with `AND`. |
| SQL generation | Configure SQL commands, GROUP BY, type comments and EXEC input declarations. To generate INSERT and UPDATE with Tab, also enable Data under General. |
| Metadata | Set the cache lifetime to 0–60 minutes (default 2) and the suggestion timeout to 1–60 seconds (default 8). Zero disables caching. To stop catalog reads and clear the cache, disable database metadata and save. |
| Keyboard shortcuts | Focus one of the 17 command fields and press Ctrl or Alt with a Latin letter or digit, or use F1–F24. Shift is optional. Delete clears the binding. **Reset** restores the command default. If a shortcut conflicts, choose another and save again. |

To add a query, choose **Snippets → New**, enter the shortcut `mycount`, a name and the template `SELECT COUNT(*) FROM $table$;`. Select **Statement** and save. Type `mycount` at the start of a query and press **Tab**. Replace the `table` field with your table name. Separate aliases with commas. Each active shortcut or alias must be unique.

**Export…** writes all seven draft sections, key assignments and personal templates, including those from the snippets folder. Review SQL text and object names in JOIN mappings before sharing the file. Unmodified built-ins come from the installed version. **Import…** accepts JSON up to 4 MiB. A full file replaces the Quick SQL draft. A snippet file merges into the library by shortcut. Review the draft and click **Save**. **Reset Quick SQL** resets all seven sections and keeps your personal files on disk.

#### Upgrading Quick SQL from 1.0.11

In the old installation, use **Export…** to keep a backup of your Quick SQL settings. In the new installation, open **Import…**, select the file and review the draft. Check your aliases, disabled built-ins, JOIN rules and keyboard shortcuts, then click **Save**. If SSMS reports a shortcut conflict, change or clear that assignment and save again. To transfer formatting profiles, use the separate formatting profile export.

When several schemas contain the same table name, specify the schema in the query, for example `SELECT i.* FROM sales.Invoice AS i`. The current database and your permissions determine which columns are available. If JOIN suggests both a foreign key and an unrelated column with a matching name, choose the condition that links the intended rows. After a schema change, use **Refresh SQL Metadata** to reload the catalog.

### Quick SQL editor commands

In a query tab in SSMS 20 or 22, open **Tools → SQL Formatter → Quick SQL**. Enable **Expand SQL with Tab** under **Tools → Options → T-SQL Formatter (SSMS) → General → Quick SQL**. Use an ordinary stream selection. The editor commands support documents up to 256 Ki characters.

| Shortcut | Action |
| --- | --- |
| **Ctrl+Alt+Shift+S** | Select the statement at the caret. Inside a block, select the innermost statement. |
| **Ctrl+Alt+Shift+B** / **Ctrl+Alt+Shift+N** | Move to the start of the previous or next statement, including across `GO` boundaries. |
| **Ctrl+Alt+Shift+M** | Jump between `BEGIN` or `CASE` and the matching `END`. In `INSERT … VALUES`, move from a column to its first-row value or from a value in any row back to its column. |
| **Ctrl+Alt+Shift+Q** | Add schemas to table and view names. In a simple `SELECT`, prefix columns that have a unique source with the alias or table name. |

In 1.0.13, **Previous Statement** defaults to **Ctrl+Alt+Shift+B**. In 1.0.12, **Ctrl+Alt+Shift+P** could trigger `Edit.PasteParameterTip`. To check the shortcut, type `SELECT 43 AS a; SELECT 71 AS b;`, place the caret at the start of the second `SELECT` and press **Ctrl+Alt+Shift+B**. The caret should move to the first `SELECT`.

After the upgrade from 1.0.12 to 1.0.13, SSMS assigned the shortcut automatically in a new SSMS 20 keyboard profile and in the tested SSMS 22 profile. In a second SSMS 20 profile, where we had manually assigned and removed B in 1.0.12, the field stayed empty. Search for `PreviousStatement` under **Tools → Options → Environment → Keyboard**. In SSMS 20, `SQLFormatter.SQLFormatter.PreviousStatement` should show `Ctrl+Shift+Alt+B (Text Editor)`.

If the field is empty, use **SQL Formatter → Quick SQL → Previous Statement**. To restore the shortcut in 1.0.13, open **SQL Formatter → Settings… → Quick SQL → Keyboard shortcuts**, click **Reset** on the **Previous Statement** row and save. If SSMS reports a conflict, choose a free shortcut.

Selection and navigation need a script that parses successfully. If another extension handles a shortcut, use its menu command in Quick SQL. To qualify names, connect to the target database, enable catalog reads and put the caret in the statement. For example, when `Orders` resolves to the `dbo` schema, `SELECT Amount FROM Orders AS o` becomes `SELECT o.Amount FROM dbo.Orders AS o`. Qualify ambiguous columns manually. The command skips complex scopes, temporary tables, cross-database references and statements following `USE`. Changing the tab, document, caret, selection or connection during lookup discards the result.

#### Wrappers and user snippets

Select text and choose **Quick SQL → Surround Selection**. Parentheses preserve expression precedence. Square brackets escape `]` and Unicode strings double embedded apostrophes. To wrap by typing, enable **Surround selection when typing**, which is off by default. With text selected, type `(`, `[` or `'`.

Wrap a single `SELECT` in a CTE, `IF EXISTS` or a derived table. For `TRY/CATCH` or a transaction, select complete statements in one batch. The transaction template checks `@@TRANCOUNT`, skips the block if a transaction is already open and rolls back on error before rethrowing with `THROW`. The extension checks the generated syntax and inserts the text for review and manual execution.

To create a personal template, select SQL and choose **Quick SQL → Create Snippet from Selection…**. Choose an unused shortcut of up to 64 characters. Start with a letter and use letters, digits and underscores. The command creates a new `snippet-<shortcut>.json` file in the user snippets directory. For example, save `SELECT DB_NAME() AS CurrentDb;` as `mydb8`, type `mydb8` and press **Tab**.

#### Paste clipboard rows with Tab

Copy rows from a result grid or a tab-separated table. Type the shortcut as a separate word and press **Tab**. Choose how to treat the first row and cell types, review the SQL and confirm the edit. Cancel keeps the original text. For `INSCL` and `TTCL` with Tab, turn on **Enable data modification snippets**, which is off by default. The paste commands are also available on the **SQL Formatter** menu.

| Shortcut | Where to use it |
| --- | --- |
| `INCL` | After an expression, for example `WHERE ClientId INCL`. One column becomes an `IN (…)` list. |
| `NINCL` | After an expression for `NOT IN (…)`. Check the list for `NULL`. |
| `INSCL` | Start a statement with this shortcut to build an `INSERT`. Enter the target table in the dialog. |
| `VALCL` | Start a statement or use after `(` for a `VALUES` block. For two columns, type `SELECT * FROM (VALCL`, press Tab and append `) AS v(Id, Label);`. |
| `TTCL` | Start a statement to generate `SELECT … INTO #Clipboard`. Headers supply column names. Without headers the names are `Column1`, `Column2` and so on. |

Check quoting, `NULL` and decimal separators in the preview. Rename the temporary table in the text before running the statement if needed. One **Ctrl+Z** undoes a paste. A user snippet with the same shortcut takes precedence.

### SQL command generation with Tab

In SSMS 20 or 22, connect the query tab to the target database. Type a command prefix and press **Tab** immediately after the object name. The extension inserts editable SQL. Review the values and row filter before running the statement yourself.

Under **Tools → Options → T-SQL Formatter (SSMS) → General → Quick SQL**, enable **Expand SQL with Tab**, **Read catalog for \* and JOIN** and **Generate SQL commands**. **INSERT** and **UPDATE** also require **Enable data modification snippets**, which is off by default.

| Type before Tab | Result in the editor |
| --- | --- |
| `INSERT INTO dbo.Client` or `INSERT dbo.Client` | Columns and editable values in table order. Columns with defaults use `DEFAULT`. Tables containing only server-generated columns use `DEFAULT VALUES`. |
| `UPDATE dbo.Client` | `SET` includes writable columns outside the primary key. `WHERE` includes each primary key column in key order. Without an active primary key, the template uses **`WHERE 1 = 0`** with a reminder to supply a filter. |
| `EXEC dbo.GetClient` or `EXECUTE dbo.GetClient` | Named parameters in declaration order. Inputs start as `NULL` or `DEFAULT` when a default is visible in the definition. Output and table parameters get variables. Output arguments include `OUTPUT`. |
| `ALTER PROCEDURE dbo.GetClient` | The visible module definition with an `ALTER` header. Also accepts `PROC`, `VIEW`, `FUNCTION` and `TRIGGER`. Use a separate batch. Encrypted definitions and mismatched names leave the text intact. |

Start a standalone statement with a one- or two-part name from the current database. Use brackets around names containing spaces. Select the database in the query connection. If the script contains `USE` before the caret, open a fresh query tab in the target database.

Write lists omit identity, computed, hidden, generated-always and rowversion columns. Replace the variables with values or declare them. **Tab** and **Shift+Tab** move between fields. **Esc** ends navigation. **Include type comments** controls type and nullability hints. **Declare EXEC input variables** adds a `DECLARE` block for required inputs.

Type `GB` where the grouping clause belongs and press **Tab**. The following example expands to `GROUP BY c.Id, UPPER(c.Name)`.

```sql
SELECT c.Id, UPPER(c.Name) AS ClientName, SUM(o.Amount) AS Total
FROM dbo.Client AS c
JOIN dbo.Orders AS o ON o.ClientId = c.Id
GB
```

**Generate GROUP BY** works offline. It reads expressions from the current `SELECT`, skipping aliases, constants and aggregates. For stars, window functions, subqueries and ambiguous expressions, fill in the regular snippet field. Clear **Generate GROUP BY** to always edit this field manually.

### JOIN conditions with Tab

In a connected SSMS 20 or 22 query tab, place the caret immediately after the new table name or its alias, before a space, and press **Tab**. The extension compares the new table with each earlier source in the same join. Aliases from other query scopes do not participate.

```sql
SELECT c.ContractId, p.ClientName
FROM dbo.Clients p
LEFT JOIN dbo.Contracts AS c
```

With two foreign keys, choose which client to show. For example, `FK_Billing` produces `ON c.BillingId = p.ClientId` and `FK_Shipping` produces `ON c.ShippingId = p.ClientId`. **Choose JOIN condition** shows the full text and its source. Filter by constraint, column or alias. Use **↑** and **↓** to change the selection. **Enter**, double-click or **Insert** confirms the condition. **Esc** closes the list and keeps the original query. **Ctrl+Z** undoes the insertion. Press **F5** separately to execute the query in SSMS.

Insertion is automatic only when the sole distinct condition comes from an enabled, trusted foreign key. A composite constraint produces all pairs in key order separated by `AND`. Disabled keys are skipped. Untrusted keys (`is_not_trusted = 1`), rules and name/type matches require confirmation even for a single option. For a self-join, assign distinct aliases and choose the direction. If there are no matches, the status bar reports this.

Open **Tools → Options → T-SQL Formatter (SSMS) → General → Quick SQL**. In addition to **Expand SQL with Tab** and **Read catalog for * and JOIN**, the following settings are available:

- **Suggest JOIN conditions** defaults to on. Clear this option to disable JOIN suggestions.
- **Match JOIN columns by name and type** defaults to on. Matches require case-sensitive identical visible column names, compatible types and matching string collations. Supported pairs include identical comparable system types, any two integer types and decimal/numeric. Same-name guesses are skipped for self-joins. Clear this option to keep only foreign keys and mappings.
- **JOIN mapping rules** starts empty. Click the value and open its multiline editor. Enter one relationship per nonblank line. Click **OK** to save. The first example maps different names. The second matches two pairs together.

```text
dbo.Contracts.BillingId = dbo.Clients.ClientId
dbo.Deliveries.TenantId = dbo.Locations.TenantId AND dbo.Deliveries.LocationId = dbo.Locations.LocationId
```

Use `schema.object.column` with catalog spelling, including case. Use brackets around spaces and reserved words. You can define up to 256 relationships, with up to 32 pairs and 4096 characters per line. Each line contains equality comparisons between the same two objects in the same direction. The extension handles reversed JOIN order. Omit `ON`, semicolons and expressions. Mappings apply across connections in the current SSMS profile. The extension builds SQL from catalog fields and query aliases. Identical conditions appear once, with the highest-priority source first. A missing or incompatible field skips the entire rule. A syntax error cancels expansion and reports the line in the status bar.

Use ordinary tables and views visible in the current database catalog. Condition expansion skips `CROSS JOIN`, existing `ON`, CTEs, derived tables and temporary tables. Press **Ctrl+Shift+D** after changing keys. Changes to the text, tab, caret or connection invalidate a pending edit.

### Star expansion and Column Picker

In **SSMS 20 and 22**, place the caret immediately before or after `*`. Press **Tab** to expand all columns. For a subset press **Shift+Tab** or choose **SQL Formatter → Column Picker** where the host exposes the extension menu. The Russian command is **Выбор столбцов**. Away from the star, Shift+Tab keeps its usual editor behavior.

```sql
WITH src AS (SELECT o.Id, o.[Order] AS Amount FROM dbo.Orders AS o)
SELECT d.*
FROM (SELECT s.*, s.Amount * 2 AS [Double sum] FROM src AS s) AS d;
```

Press Tab next to the outer star. The extension replaces `d.*` with `d.Id, d.Amount, d.[Double sum]` and keeps the inner `s.*`. It reads explicit CTE column lists, expression aliases and derived table headings, takes names from the first UNION branch and follows JOIN source order. Use `alias.*` for one source. The generated list uses the alias in the current SELECT and quotes reserved words and special characters. The active profile controls line width, column stacking and comma placement.

The picker starts with every field checked. Type part of a column or source name to filter the list. Select all, Clear all and Invert apply to visible rows. Filtering preserves hidden selections. Check the count on **Insert**. Catalog fields show type, primary key membership and nullability where available. Computed fields may have blank details. You can omit qualifiers or place each column on its own line. Keep qualifiers for matching names from different sources. **Cancel** closes the picker. **Ctrl+Z** undoes the insertion in one step.

Named projections, `VALUES` with a column list, `CREATE TABLE #t` and `DECLARE @t TABLE` work offline. Place the declaration in a separate statement before the query in the same batch. Schema changes, conditional definitions, dynamic SQL and temporary objects created outside the script may prevent expansion. Name computed expressions or supply an outer column list. The extension skips ambiguous or unknown outputs and limits an expansion to 4,096 columns.

For catalog tables and views use a connected query tab with access to metadata in the current database on SQL Server 2016 or later. A nested star over a physical table requires that table’s column metadata. Automatic `ON` generation still requires ordinary tables. Cross-database names and statements following `USE` are skipped. The script must parse after accounting for a missing `ON`. The limits are 64 catalog sources and 262,144 characters in the editor.

### SQL Server metadata in SSMS

Open a connected **.sql** tab and select the target database in SSMS. Press **Ctrl+Shift+D** or choose **SQL Formatter → Refresh SQL Metadata**. The status bar reports counts of tables, views, columns, foreign keys and parameters. The command follows the extension language. Use the menu if the shortcut is already assigned.

The first metadata expansion loads the catalog asynchronously. For `SELECT * FROM dbo.Customers c`, place the caret next to the star and press **Tab**. For a join, press **Tab** immediately after the second table alias. The extension reads system views over a separate connection using the tab's login and current database. It never executes the editor text to discover structure. Changes confined to the editor session, local temporary tables, uncommitted transactions and session-level `EXECUTE AS` impersonation are outside that connection. SQL Server 2016 or later is required.

The catalog combines visible schemas, types, tables, views, columns, indexes and their key and included columns, foreign keys and column pairs, and procedure and function parameters. The service reads SQL module definitions separately by ID when permitted. Encrypted or inaccessible text is unavailable. The cache holds no passwords, connection strings or module definitions.

By default the extension keeps up to four snapshots in memory for two minutes. Change the lifetime in **Settings… → Quick SQL → Metadata**. Each lookup checks server, database, login, database user and access context. It also checks visibility and modification dates of the requested objects. After DDL or a permissions change, press **Ctrl+Shift+D** to force a reload. Expansion times out after 8 seconds and manual refresh after 20 seconds. Each snapshot is limited to 250,000 metadata rows. Interrupted reads leave the SQL intact.

To turn off catalog access entirely, clear **Read catalog for * and JOIN** under **Tools → Options → T-SQL Formatter (SSMS) → General → Quick SQL**. This cancels pending reads, clears cached entries and disables manual refresh. Local snippets and field navigation remain available. **Expand SQL with Tab** controls keyboard expansion separately.

## VS and SSMS: renaming variables and aliases

**Rename Symbol** (menu and editor context menu) works on the active `.sql` tab and recognizes two symbol kinds under the caret:

- a **local `@variable`** — the declaration and every reference within the same batch (up to the next `GO`) are renamed;
- a **table alias** (`FROM dbo.T AS t`) — the alias and all `t.Column` qualifiers within the declaring query are renamed, including correlated references from nested subqueries; a same-name alias declared in a nested query shadows the outer one and is left untouched.

After you type the new name (a variable is `@` plus an identifier; an alias is a plain identifier without `@`), a preview lists position, old and new text; applying happens in one Undo transaction. Names are limited to 128 characters, including a variable's `@`. Reserved SQL words such as `SELECT` cannot be new aliases; `@select` is a valid variable name. Invalid names are rejected before the preview. When no supported symbol is under the caret, a message is shown. Limitations: aliases in `UPDATE`/`DELETE` statements (no query specification) and quoted aliases `[t]` are not supported; conflicts with existing names are not checked.

## VS and SSMS: script outline and navigation

**Script Outline** opens a modeless window with the tree of the active document: batches, modules (`PROCEDURE`/`FUNCTION`/`VIEW`/`TRIGGER` with full names), statements (SELECT/INSERT/UPDATE/…, including nested `IF`/`WHILE`/`BEGIN…END`), CTEs and `@variable` declarations. Double-click or Enter moves the caret to the corresponding place; re-running the command rebuilds the tree from the current text. Parsing runs in the background over a buffer snapshot; a parse error leaves the outline unavailable.

**Go To Declaration** (menu and editor context menu) moves the caret from a `@variable` under the cursor to the nearest `DECLARE` above within the same batch. When the variable is not declared above or the caret is not on a variable, a message is shown.

## VS and SSMS: SQL transformations

Three commands transform the statement under the caret and show a before/after preview before applying; the result is formatted with the active profile and applied to the whole document in one Undo transaction:

- **Convert INSERT to UPDATE** — a single-row `INSERT … (columns) VALUES (…)` becomes `UPDATE … SET column = value` with a `WHERE 1 = 1 /* TODO */` stub. An explicit column list and exactly one row are required.
- **Convert VALUES to UNION ALL** — a multi-row `VALUES` becomes a `SELECT … UNION ALL SELECT …` chain; the first row's columns get aliases from the INSERT column list.
- **EXEC: Capture Return Code** — the `DECLARE @returnCode AS INT;` declaration and `EXEC @returnCode = …` call are placed in one `BEGIN…END` block. The block stays inside the original `IF`/`ELSE` branch or `WHILE` body, preserving the call's execution condition. When the EXEC already captures a return code, an error is reported.

The commands target the statement under the caret of the active `.sql` tab; an unsuitable statement produces a clear message without changing the text. Parsing runs in the background over a buffer snapshot. VALUES conversion preserves delimited column names, including `[Order Id]` and `[a]]b]`. Both the raw replacement and the final document are parsed again: syntactically invalid results (such as a SELECT with DEFAULT) are rejected without offering an edit.

## VS and SSMS: generating CRUD from CREATE TABLE

**Generate CRUD from CREATE TABLE** parses the first `CREATE TABLE` of the document (or of the selection, when nonempty) and, after a preview, inserts data-access templates into the document: a `SELECT` of all columns, an `INSERT` with an explicit column list and parameters, an `UPDATE` with `SET` and a WHERE stub, a `DELETE` with a WHERE stub, and a `CREATE OR ALTER PROCEDURE <schema>.usp_<Table>_Upsert` stub with per-column parameters (in its own batch after `GO`). The output is formatted with the active profile; the insertion happens right after the `CREATE TABLE` statement in one Undo transaction.

IDENTITY columns are excluded from INSERT/UPDATE and procedure parameters; columns without an explicit `NULL`/`NOT NULL` constraint count as nullable (the T-SQL default). Generation requires an explicit key: the `WHERE` clauses of UPDATE/DELETE and the procedure are marked `/* TODO: key */` — fill in the key condition before use. No live database connection is required or performed. When no `CREATE TABLE` is found in the scope, a message is shown and the text stays unchanged.

CRUD generation retains necessary brackets around schema, table, column and user-defined type names. Columns that cannot form valid parameter names, such as `[Order Id]`, use names such as `@column1` with a suffix on collision; the same mapping is used throughout the templates. Procedure names are limited to 128 characters while keeping `usp_` and `_Upsert`. Syntactically invalid generated SQL produces an error without inserting text.

## VS and SSMS: editor history and restore

The extension stores local snapshots on save and close of SQL documents, including unsaved `.sql` documents and edits discarded when closing without saving. History is independent of Format on save. Text is retained in memory until the buffer closes; non-SQL documents and oversized snapshots are not stored. Before the final document is released, queued background writes are allowed to complete. SQL is never executed.

**Settings… → General → Local SQL history** provides:

- history enabled (on by default);
- maximum snapshots: 1–10000, default 100;
- maximum characters per snapshot: 1–16777216, default 1000000;
- retention: 0–36500 days, default 0 for no age limit.

Settings are committed only by **Save** / **Save and close**. The old Keep editor history value is migrated when the new settings are first used. Lower limits take effect when saving settings, creating the next snapshot or opening history; rotation uses snapshot UTC time rather than file copy time. Disabling stops collection and clears cached text, but neither deletes nor rotates previously stored files.

Snapshots are JSON files in `%USERPROFILE%\.tsqlformatter\history`, with a unique file for every save. Legacy snapshots remain readable without migration. Data stays local. When the active SSMS SQL editor exposes connection context, only server and database names are stored, without passwords or connection strings; disconnected editors or ordinary SQL files may have no context. History never opens a database connection.

**Restore Closed Script** lists snapshots searchable by name, path, content, server and database. The preview helps select a version; **Open in a new document** restores text only, without execution or automatic connection. Existing history remains browsable with collection disabled. Clear the history directory to remove all snapshots.

SSMS integration remains experimental. Tested generations, close scenarios and context limitations are listed in the [stage 3 and 9 validation](development/stages-3-9-validation.md).

## VS and SSMS: environments and dangerous commands

Stage 10 ships in the `release/` packages for version 1.0.13.
Install the package matching your IDE generation
and restart the IDE; these features do not require a source build. Package
contents and actual checks are recorded in [release validation](../release/VALIDATION.md).

Under **Settings… → General → Environments**, add rules:

| Field | Meaning |
|---|---|
| Environment | DEV, TEST, INT, PREPROD or PROD, in that order |
| Server contains / Database contains | Substring of a name available from the active SSMS editor context |
| Path / moniker contains | Explicit document-path substring; also works for offline SQL files |
| Color | Click the color cell to open the palette. Defaults are DEV green, TEST ochre, INT blue, PREPROD purple and PROD red. |

For example, choose PROD and server `sql-prod`, leaving other match fields empty.
For local files, use a path such as `\production\` instead of a server condition.
Every filled field in a row must match; at least one is required. Matching uses
case-insensitive substrings, without `*` wildcards or regular expressions; leading
and trailing match-field whitespace is trimmed. There may be up to 100 rules and
1024 characters per field. Overlaps resolve as **PROD → PREPROD → INT → TEST → DEV**; the first
matching row wins within the same environment. Use **Save** / **Save and close**.
An invalid row prevents saving; closing without saving discards the draft.
These per-user IDE settings are independent of formatting profiles and project
`.tsqlformatter.json` files.

In an active `.sql`, invoke **Check Dangerous Commands** from SQL Formatter or the
editor context menu. Environment is resolved when the command runs. The dialog
shows a colored label, available server/database names and document. PROD has a
separate prominent warning regardless of the configured color. No rules exist by
default, so the label is **UNKNOWN**. Missing context never defaults to DEV; a
server/database condition cannot match an unavailable name. Paths are not guessed
to be server names.

The check examines statically parsed statements throughout the document, including
module bodies and nested branches: `DROP` — TSQL006, `TRUNCATE TABLE` — TSQL007,
`UPDATE` without WHERE — TSQL004 and `DELETE` without WHERE — TSQL005. Findings show
original line/column positions. Select a finding and use **Go to**, Enter or
double-click; navigation only applies to the original unchanged document/context.
Disabling normal analysis or its TSQL004/TSQL005 rules does not disable this command.
A syntax error is reported as an incomplete check, never a clean result.

SQL and connection settings are unchanged; the check opens no connection and does
not intercept query execution. It runs explicitly, without automatic typing or
execution monitoring. Strings, comments and dynamic SQL are not interpreted as
commands. WHERE presence is checked syntactically; predicate truth is not evaluated.
`USE`, three-part names and procedure calls do not change the environment label,
which reflects the captured editor context. Tabs are not recolored; the indicator
appears in the dialog. Actual evidence and limits are in
[stage 10 validation](development/stage-10-validation.md).

## VS and SSMS: saving a result grid

In version 1.0.13, wait for **Results to Grid** to finish loading. Right-click the desired grid and choose **Save As → Excel (\*.xlsx)…**, **JSON (\*.json)…** or **XML (\*.xml)…**. Choose a destination and save the file. The command exports all rows and columns in that grid regardless of the selection. Save each grid separately when a query returns multiple results. The extension reads the grid without rerunning SQL or accessing the clipboard.

* **XLSX** includes headers, numbers, Boolean values and dates. Long identifiers, exact numbers at risk of rounding, dates with offsets and timestamps finer than milliseconds are written as text. Strings starting with `=` stay text. SQL `NULL` produces a blank cell. Each sheet holds up to 1,048,575 data rows and repeats the headers. Use JSON or XML for cells longer than 32,767 characters or grids wider than 16,384 columns.
* **JSON** contains an array of objects. A `bit` becomes `true` or `false` and SQL `NULL` becomes `null`. Large integers and decimals at risk of losing precision become strings. In JSON and XLSX, unnamed columns receive positional names (`Column1`, `Column2`) and duplicate names receive suffixes such as `_2` and `_3`.
* **XML** stores original names and SQL types in `columns`, including precision and scale when available. The `ordinal` attribute links each cell to its column. SQL `NULL` uses `xsi:nil="true"`. Choose XML to keep the original headers or the schema of an empty result.

JSON and XML use ISO 8601 dates. All three formats use Base64 for binary data. If a value reaches the grid storage limit, a warning appears before the export completes. To retrieve a complete value, cancel the export, raise the editor's limit and rerun the query. Cancellation and errors preserve the existing file.

## VS and SSMS: query results through the clipboard

Stage 11 ships in the `release/` packages for
**VS 1.0.13 / SSMS 1.0.13**, stages 1–11. Install the VSIX for your IDE generation
and restart the IDE; use the bundled installer script for SSMS20. A source build
is unnecessary. [Package validation](../release/VALIDATION.md) is separate from
[the VS2022 implementation check](development/stage-11-validation.md).

Copy result cells as TSV: tabs separate columns and newlines separate records.
Return to the SQL editor and open **SQL Formatter** (under **Extensions** in VS)
or the editor context menu.

| Command | Action |
|---|---|
| **Paste as IN (…)** | Converts one column to an `IN (…)` fragment |
| **Generate INSERT** | Converts all columns to INSERT; enter the table in the dialog |
| **Selection Statistics (Clipboard)** | Numeric-cell count, sum and average; reads the clipboard, not selected SQL |

All rows are data by default. If column names were copied, enable **First row
contains headers**: that row is skipped, and INSERT uses it as the column list.
Names must be nonempty, unique ignoring case, at most 128 characters and contain
no control characters. Without headers, INSERT has no column list: check the
target column order. Table names contain one to three parts: `dbo.Items`,
`[dbo].[Order Details]`, `WorkDb.dbo.Items`; brackets and escaped `]]` are supported.
Input is limited to 512 characters; arbitrary SQL is rejected.

Auto mode infers each whole column. Integers and decimals using a point become
numeric literals when combined column precision stays within 38 digits. Leading
zeros (`001`), TSV quoting, mixed types, decimal commas and exponents keep the
column as text. Strings use Unicode `N'…'` with escaped apostrophes; empty cells
become `N''`. Exact unquoted NULL (case-insensitive) becomes SQL NULL; `"NULL"`
and ` NULL ` remain strings. **All values as text, including NULL** disables
type inference.

ISO `yyyy-MM-dd` and `yyyy-MM-ddTHH:mm:ss` (or a space instead of T), optionally
with 1–7 fractional-second digits, use explicit CONVERT expressions for date /
datetime2(7). Other formats and time zones remain text; mixing dates and arbitrary
strings makes the whole column text. No database schema is read: review target
types, IDENTITY and constraints before executing the result.

Output uses the active profile with the nearest `.editorconfig` and
`.tsqlformatter.json`. In the **Before / After** preview, **Apply** replaces the
selection or inserts SQL at the caret. One Undo restores the original text;
**Cancel** makes no edit. A changed document, text snapshot or caret/selection
rejects insertion. An active SQL buffer of at most 16 Mi characters is required;
rectangular selections with multiple spans are unsupported. IN adds no column
name or WHERE, retains duplicates and does not rewrite NULL as IS NULL. INSERT
is split into statements of at most [1000 rows](https://learn.microsoft.com/en-us/sql/t-sql/queries/table-value-constructor-transact-sql).

For example, one column containing `1`, `2`, `NULL` produces `IN (1, 2, NULL)`.
For the TSV below (values separated by tabs), enable headers and choose `dbo.Items`:

```text
Id	Name
1	O'Brien
2	NULL
```

This produces the equivalent of `INSERT INTO [dbo].[Items] (Id, Name) VALUES
(1, N'O''Brien'), (2, NULL);`, laid out by the active profile.

Statistics scans all data cells, including quoted numeric text, trimming
surrounding numeric whitespace. It accepts signs, digits and a decimal point,
without grouping separators or exponents. Nonnumeric values, NULL and empty cells
are skipped. The sum is exact; a numeric cell or final sum that cannot fit decimal
without rounding rejects the report. Average is rounded to decimal precision
In SSMS 20 open **SQL Formatter → Settings… → Quick SQL**. In SSMS 22 open **Tools → Options → T-SQL Formatter (SSMS) → All settings → Quick SQL**. Under **General**, check **Expand shortcuts and SQL with Tab**. Under **Metadata**, enable **Read active database metadata**. Under **SQL generation**, enable **Generate INSERT, UPDATE, EXEC and ALTER**.

For `INSERT` and `UPDATE`, also select **General → Allow Data snippets, INSERT and UPDATE with Tab** and save. This option is off by default. With the option on, Tab inserts editable SQL text. Check the filter before execution. Without a primary key, `UPDATE` inserts `WHERE 1 = 0` and a reminder to add a filter.
For `1`, `2.5`, `NULL`, `text`, the result is 2 numeric cells, sum 3.5 and average
1.75. This command also works without an open SQL document.

CRLF/LF/CR, empty cells and double-quoted TSV fields with embedded tabs/newlines
and escaped `""` are supported. One final record separator adds no record;
interior blank rows are preserved. All rows must have the same column count.
Limits: **1 Mi characters, 10000 rows including headers, 256 columns, 100000 cells**.
Invalid quotes, NUL, unequal rows and excess limits are rejected. If the source
does not quote tabs/newlines inside values, they become separators and the original
structure cannot be recovered. Commands leave the clipboard unchanged, open no
database connection and execute no SQL. COM ResultsGrid, HTML/CSV, direct grid
access and CLI commands for these operations are not used.

## Formatting settings and profiles in VS/SSMS

Open **SQL Formatter → Settings…**. The resizable window uses current IDE theme colors and highlights SQL keywords, literals, numbers, variables and comments. The first tab, **General**, contains the shortcut, active profile selection/name, import and export, local history and environment rules. The second tab, **Formatting**, repeats the active profile selector and places **Save** at the top. The third tab, **Analysis**, contains the SQL analysis settings.

To assign a shortcut, focus the field and press a combination such as Ctrl+Alt+F. A single combination with Ctrl/Alt/Shift or a function key is supported. Backspace/Delete clears it. Click **Save** to assign it to the IDE command. A conflict with another command in the same scope is rejected with that command's name. The default in the text editor is **Shift+Alt+F**. The field displays the current IDE assignment, including any customization. For two-step chords or additional scopes use **Tools → Options → Environment → Keyboard**, command `SQLFormatter.FormatDocument`.

The **Formatting** tree has four bold group headings: **Global**, **Queries**, **Data changes**, and **Schema and code**. They contain one level of child pages, with 12 entries in total. Row spacing is increased; individual rules and values stay in the right pane. For example, **Routines and triggers** combines procedures, functions, triggers and EXEC, with parameter, body and clause details under headings on the right. **Basics** combines indent style/size, line width and endings.

The magnifier search finds labels, groups and technical keys, for example `EXEC vertically` or `rules.execute.parameters.stackList`. The tree retains matching pages and the right pane shows matching sections with all their related parameters. The automatic SQL example corresponds to the matching section. Clear the search to restore all pages and details. Numeric input is bounded: general indent size 0–10, line width 1–4096 and up to ten blank lines; thresholds and offsets are also bounded. Previously imported larger values are retained until that field is first edited.

Compound indentation includes enablement, offset, style, new-line-only application and nested indentation retention. `relative`/`absolute`/`anchor` offsets use general indent steps; `relativeSpaces`/`absoluteSpaces` use spaces. Disable **Inherit SELECT settings** for independent subquery rules. Inactive values are retained. Path/source/inheritance/reset/project-preview explanatory labels have been removed.

The bottom contains **Format example**, source SQL and formatted SQL. Preview uses the profile being edited. Rule changes refresh it after a 300 ms pause; for custom SQL click the button or press Ctrl+Enter. Custom SQL is retained across group changes. Enter inserts a newline. The example limit is 8192 characters with a nominal two-second timeout. Errors show a diagnostic without output; stale output is cleared. Preview never edits the IDE document.

### Single-line functions

Open **Formatting → Global → Basics → Single-line functions** or search for `CONCAT`. The two preferences are saved independently. Changing a preference loads an error-handling or window function example. If you have entered your own SQL, the editor keeps it in the example pane.

| Setting in the JSON v2 profile's `rules` object | Values |
|---|---|
| **Keep CONCAT on one line** · `layout.concatSingleLine` | `inherit` uses general settings (default), `errorLogging` targets built-in `CONCAT` calls with `ERROR_MESSAGE()` inside `CATCH`, and `always` targets all built-in `CONCAT` calls. |
| **Keep window functions on one line (OVER)** · `layout.windowFunctionSingleLine` | `false` uses general settings (default). `true` requests one line for the entire call including `OVER (...)`. |

**CONCAT formatting works in the formatter and preview.** Choose **When logging errors** to keep only error messages on one line. To combine this mode with single-line window functions, add both keys to `rules` in the project’s `.tsqlformatter.json` or use the minimal file below.

```json
{
  "version": 2,
  "rules": {
    "layout.concatSingleLine": "errorLogging",
    "layout.windowFunctionSingleLine": true
  }
}
```

Inside `CATCH`, a `CONCAT` call containing `ERROR_MESSAGE()` can exceed the configured line width when `layout.concatSingleLine` is set to `errorLogging`. A long assignment can be formatted as follows.

```sql
SET @message =
    CONCAT('Processing failure ', ERROR_NUMBER(), ' on line ', ERROR_LINE(), ' in module ', ISNULL(ERROR_PROCEDURE(), 'Called from ' + @module), '. Original error: ', ERROR_MESSAGE());
```

The rule also applies to a call nested in an `IIF` branch. General settings still control line breaks in the surrounding `IIF` and assignment. The error number can come from a variable. The rule excludes `CONCAT_WS` and schema-qualified calls.

The formatter skips compaction if the call contains a comment or a multiline literal. A comment after the call is fine. When formatting a selection, include the entire call. The formatter preserves regions protected by `SQL Prompt formatting off/on` directives.

**Window functions.** Enable **Keep window functions on one line (OVER)** or set `"layout.windowFunctionSingleLine": true` in `rules`. The formatter and preview keep the entire call including `OVER (...)` on one line, even when it exceeds the line width or the threshold for parentheses.

```sql
SELECT
    le.event_id
    , SUM(le.amount) OVER (PARTITION BY le.account_id ORDER BY le.effective_date DESC, le.event_id ASC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS running_total
FROM dbo.ledger_entry AS le;
```

This rule applies in the `SELECT` list and the outer `ORDER BY`, including queries with `TOP (1) WITH TIES`. Sort directions and `ROWS` or `RANGE` frames are preserved. General settings still control indentation, list commas and aliases. To format a selection, include the entire call from the function name through the closing parenthesis of `OVER`. The same safeguards for comments, literals and protected regions apply as for `CONCAT`.

Older profiles without these keys use general settings. If the project’s `.tsqlformatter.json` specifies only one key, the other preference is inherited from the active profile. Before importing a profile with the new keys into an older version of the application, remove them from a copy of the JSON file.

### Saving and exchanging profiles

Both selectors list built-in styles and user profiles. Selecting one loads it into the draft and synchronizes General and Formatting. **Active profile name** saves changes under a name of 1–100 characters. Editing a user profile updates it; editing a built-in style saves a user copy. Another existing name requires replacement confirmation; names are case-insensitive. Switching profiles retains the previous profile's edits in the window draft.

**Save** stays visible below the scrollable settings on **General** and **Analysis**, and at the top of **Formatting**. It persists settings, profiles, active selection and shortcut without closing. **Save and close** also closes the window. **Close**, the window close button or Esc discards changes made since the last save. The compatible **All settings** page in classic IDE options contains the same editor and supports OK/Apply.

**Import profile…** accepts native JSON v1/v2 up to 1 MiB, including all rules/alignment, and suggests the file name as the profile name. Click **Save** after each import. **Export profile…** writes the current JSON snapshot immediately, prompting before overwriting; closing the window does not undo that file. User profiles are stored in per-user IDE settings; export `.tsqlformatter.json` beside SQL for the CLI. User profile names are not `--profile` IDs.

A complete JSON v2 profile stores every supported native setting in `rules`.
Its optional `materializedDefaults` array identifies settings whose recorded values
are defaults. These retain the previous inheritance and layout activation behavior.
A changed value for a listed rule becomes an active override. Importing, saving,
editing and exporting a complete profile retain the full rule set. Use an extension
or CLI build that understands `materializedDefaults` before importing such a file.

This interface ships in VS **1.0.13** and SSMS **1.0.13** packages. Shared WinForms editor scenarios cover Russian/English and light/dark themes; this is separate from installed Visual Studio validation. See [UI validation](settings-ui-validation.md).

### Indentation units and formatting safety

`relativeSpaces` and `absoluteSpaces` measure `offset` in spaces, from the anchor line's
indentation and the left margin respectively. A value of 5 means five spaces regardless of
`indent.size`. Negative offsets reduce indentation to a minimum of zero.
`relative`, `absolute` and `anchor` measure offsets in indent levels. The other fields
(`enabled`, `onNewLineOnly`, `transparent`) retain their meaning. For example.

```json
{"enabled":true,"offset":5,"onNewLineOnly":true,"style":"relativeSpaces","transparent":false}
```

With space offsets or enabled syntax rules, the engine normalizes interacting nested rules
until the layout stabilizes, with a limit of eight passes. If the result fails to stabilize
or tokens change beyond permitted casing and syntax edits, the formatter preserves the original
SQL with warning TSF3006 or TSF3007. Multiline literal text stays intact.

## CLI: stdin, files, and directories

After building, pass SQL through stdin from the repository root:

```powershell
'select Id from T' | dotnet run --project src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj --no-restore
```

Formatted SQL goes to stdout; `-` can be passed instead of no argument. `--help` shows brief usage. Diagnostics go to stderr. Exit code `0` means formatting succeeded; `2` means a SQL parse, configuration, I/O, or argument error. Code `1` is used with `--check` (formatting required) and with `--analyze` (findings reported). No SQL is printed on a parse error. The CLI uses `Default` unless `--profile` selects `Default`, `Compact`, or `Expanded` (case-insensitive); this works for stdin, one file, and batches. No other settings flags are supported.

To read one `query.sql` file from the current directory:

```powershell
dotnet run --project src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj --no-restore -- query.sql
```

The CLI reads one file as UTF-8 (including BOM support), writes formatted SQL to stdout, and does not modify the source file. A missing or unreadable file returns code `2`, writes an error to stderr, and leaves stdout empty. Multiple files without `--check` or `--write` are rejected: there is no combined stdout format.

To write the result back to the same file, add `--write` after its path:

```powershell
dotnet run --project src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj --no-restore -- query.sql --write
```

This mode leaves stdout empty. The CLI writes a file only if its text or required BOM changes. By default it preserves the presence or absence of a UTF-8 BOM. Invalid SQL or a write error leaves the source file unchanged, returns code `2`, and writes diagnostics to stderr. `--write` is not available for stdin (`-`).

To check without changing the file, use `--check`:

```powershell
dotnet run --project src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj --no-restore -- query.sql --check
$LASTEXITCODE
```

Code `0` means the file is already formatted; `1` means formatting is needed; `2` means a SQL, configuration, read, or argument error. `--check` never writes the file and leaves stdout empty. It is not available for stdin (`-`) yet.

### Static SQL analysis (`--analyze`)

The `--analyze` mode runs the static analyzer and never modifies files:

```powershell
dotnet run --project src/TSqlFormatter.Cli/TSqlFormatter.Cli.csproj --no-restore -- query.sql --analyze
tsqlformat ./sql --analyze
'select * from T' | tsqlformat - --analyze
```

Findings are printed to stdout one per line as `path(line,column): CODE [severity] message`, for example `query.sql(1,8): TSQL001 [Warning] SELECT * is used; list the required columns explicitly.`. stdin reports the path `-`. SQL parse errors (`TSF1000`) and configuration errors go to stderr. Exit codes: `0` — no findings, `1` — findings reported, `2` — input, parse, or configuration error. Directories are scanned recursively for `.sql` files with `--exclude` support, as in `--check`; `--analyze` cannot be combined with `--write`/`--check` and requires an explicit `-` for stdin.

Rules are configured in the optional `analysis` section of `.tsqlformatter.json` (works with versions 1 and 2):

```json
{
  "version": 1,
  "analysis": {
    "disabled": ["TSQL003"],
    "severity": { "TSQL004": "warning" }
  }
}
```

`disabled` turns rules off by code; `severity` overrides the severity (`info`, `warning`, `error`, case-insensitive). The configuration is discovered per file exactly as for formatting; stdin uses the default rule set. Current rules: `TSQL001` — `SELECT *`, `TSQL002` — `INSERT` without a column list, `TSQL003` — `TOP` without `ORDER BY`, `TSQL004` — `UPDATE` without `WHERE`, `TSQL005` — `DELETE` without `WHERE`.

### Batch checking and writing

A directory or multiple files require `--check` or `--write`; without either mode the CLI returns `2`. For example:

```powershell
tsqlformat ./sql --check
tsqlformat first.sql second.sql --write
tsqlformat ./sql --check --exclude generated --exclude reports/legacy.sql
```

Directories are scanned recursively for `.sql` extensions case-insensitively, including hidden files; file and directory links are not followed. An explicitly named file may have any extension. Duplicate and overlapping paths are processed once in sorted order. Repeat `--exclude` only with a directory operand: it is a literal path relative to each specified directory, naming a file or subtree. The named path and everything beneath a named directory are skipped; globs, absolute paths, and `..` are not supported. Path matching is case-insensitive on Windows and case-sensitive elsewhere. A directory with no selected SQL files reports `TSF9000` and makes the overall exit code `2`.

Batch `--check` keeps stdout empty and lists files needing changes on stderr as `Would reformat: path`. The overall exit code is `2` if any path, SQL, or configuration fails; otherwise `1` if any file needs formatting; otherwise `0`. Batch `--write` also keeps stdout empty and handles files independently: an error in one file does not prevent successful files from being written, but the failing file is left untouched. Its overall code is `2` on any error, otherwise `0`; there is no transaction across the batch. Each file uses its own discovered configuration. A single file without a mode still writes its result to stdout.

### Configuration discovery for files

For `query.sql`, including `--write` and `--check`, the CLI starts with the selected built-in profile (`Default` when omitted), overlays `.editorconfig` properties from the SQL file's directory and parents up to `root = true` or the filesystem root, and finally overlays the nearest `.tsqlformatter.json`. A nearer `.editorconfig` and a later matching section take precedence; JSON search stops after the directory containing a `.git` marker or at the filesystem root. JSON properties override `.editorconfig` and the profile by field. A relative SQL path is made absolute from the current directory; parent traversal does not resolve symbolic links. Stdin uses only the selected profile and does not trigger discovery.

For example, `tsqlformat query.sql --profile Expanded` uses one SELECT item per line unless the JSON file overrides `select.columns`. `tsqlformat ./sql --check --profile Compact` applies Compact separately to each selected file before that file's configuration. Unknown profile IDs return `TSF2000`; a missing or repeated `--profile` value returns `TSF9000`, code `2`, and no SQL output. The same resolver is used by CLI, Visual Studio, and SSMS: their baselines differ only when IDE option pages are set. For the same SQL text and effective options, all adapters call the same Core formatter.

The formatter reads `[*]` and `[*.sql]` sections in `.editorconfig`. Supported properties include `indent_style` (`space`/`tab`), numeric `indent_size` from 0 to 32, `end_of_line` (`lf`/`crlf`/`cr`), and `insert_final_newline` (`true`/`false`). Use `unset` to remove an inherited property. Complex globs and `tab_width` are unsupported. The formatter reads UTF-8 files up to 1 MiB. Read and encoding errors produce `TSF9000`. Oversized files produce `TSF9001`.

Builds from current source support two more properties for `.sql` files.

- `charset = utf-8-bom` requires a BOM and `charset = utf-8` removes it. If the property is missing, set to `unset`, or unsupported, the CLI preserves the original BOM state. Even when only the BOM changes, `--check` returns `1` and `--write` updates the file. The CLI reads UTF-8 only. The formatter never inserts a BOM into standard output, query text, a selection or the editor buffer.
- `trim_trailing_whitespace = true` removes spaces and tabs at line ends during document formatting. It applies only to gaps between tokens outside protected regions. Use `false` to disable this pass. A separate setting controls whitespace inside comments.

The file is read as UTF-8, validated as version 1, and its settings overlay the selected profile and `.editorconfig`. Invalid configuration produces `TSF2000` and the config path on stderr, returns `2`, prints no SQL, and does not perform `--write`. Read failures produce `TSF9000`. If no configuration exists, the profile and any applicable `.editorconfig` settings apply.

### Large inputs

The CLI limits each SQL or JSON configuration file to 64 MiB and decoded input to 16 Mi UTF-16 code units (stdin has the character limit); `.editorconfig` has a separate 1 MiB limit. Exceeding a limit returns code `2` with `TSF9001` on stderr: no SQL is printed and `--write` does not run. Invalid UTF-8 produces `TSF9000`. The parser still operates on a complete string, so arbitrarily large files are not supported yet.

Ctrl+C requests cancellation, prints `TSF9002` on stderr, and exits with code `130`. If canceled before file replacement, `--write` leaves the original file unchanged and removes its temporary file. ScriptDom parsing is synchronous, so cancellation may be observed only after the current parser call finishes.

## JSON configuration

To read and write settings, reference `src/TSqlFormatter.Configuration/TSqlFormatter.Configuration.csproj`. Version 1 of `.tsqlformatter.json` supports the current options-model sections:

```json
{
  "version": 1,
  "general": { "maxLineLength": 100, "lineEnding": "lf", "finalNewLine": false },
  "indent": { "style": "spaces", "size": 4 },
  "keywords": { "case": "upper" },
  "select": { "columns": "auto" },
  "alignment": { "selectAliases": false, "setAssignments": false, "declareTypes": false },
  "joins": { "clauseNewLine": true, "conditionNewLine": true },
  "where": { "conditionNewLine": true, "booleanOperatorNewLine": true },
  "clauses": { "groupByLayout": "auto", "orderByLayout": "auto" }
}
```

`lineEnding` accepts `lf`, `crlf`, or `cr`; `indent.style` accepts `spaces` or `tabs`; `keywords.case` accepts `upper`, `lower`, or `preserve`; layouts accept `auto` or `onePerLine`. The four JOIN/WHERE line-break fields are booleans. `general.maxLineLength` must be an integer of at least 1, and `indent.size` an integer of at least 0. Missing sections and properties use built-in defaults (or IDE defaults in the VSIX). Serialization writes all supported properties and a final LF.

Configuration version `2` retains the existing sections and adds a `"rules"` object. Seven casing rules are available: `textCase.keyword`, `textCase.builtin`, `textCase.dataType`, `textCase.identifier`, `textCase.variable`, and `textCase.alias` accept `inherit`, `preserve`, `upper`, or `lower`; `textCase.formatQuotedIdentifier` accepts `true` or `false`. For example:

```json
{"version":2,"rules":{"textCase.keyword":"lower","textCase.builtin":"upper","textCase.identifier":"preserve","textCase.formatQuotedIdentifier":false}}
```

For keywords, `inherit` uses the older `keywords.case`; for functions and data types, it preserves the former token behavior (including keyword casing where applicable). Identifiers, variables, and aliases retain their spelling by default, and identifiers in `[]` or `""` stay unchanged even when `textCase.identifier` is set. Enable `textCase.formatQuotedIdentifier` explicitly to change those; name casing can matter under a case-sensitive SQL Server collation. Built-in casing applies to recognized calls from the supported list, not schema-qualified user functions. String literals and comments stay unchanged. Unknown rule keys produce `TSF2000`. Version-1 configurations keep their previous output, and ordinary serialization without new rules still writes version 1. Call `SqlFormatterConfigurationSerializer.SerializeV2(options)` for an explicit migration.

Use `SqlFormatterConfigurationSerializer.SerializeCompleteV2(options)` to record
the full catalog of rule values while preserving the original active overrides.

Ten spacing rules are also available in `rules`: `spacing.beforeComma`, `spacing.afterComma`, `spacing.beforeDot`, `spacing.afterDot`, `spacing.beforeScopeResolution`, `spacing.afterScopeResolution`, `spacing.arithmeticOperators`, `spacing.beforeFunctionArguments`, `spacing.withinEmptyFunctionArguments`, and `spacing.withinFunctionArguments`. Each accepts `inherit` (default: retain prior layout), `insert` (exactly one space), or `remove` (no space). For example, `{"version":2,"rules":{"spacing.afterComma":"remove","spacing.beforeFunctionArguments":"insert"}}`. `::` is the scope-resolution operator; the arithmetic rule applies only to binary operators recognized in the syntax tree. These rules do not move tokens across lines or change literals or comments, and are skipped if the result fails reparsing or changes the token sequence.

Vertical lists support `stackedList.commaPlacement` (`inherit`, `leading`, `trailing`) and `stackedList.spaceAfterLeadingComma` (`inherit`, `insert`, `remove`). They only change commas between items already separated by a line break. To see the effect on a `SELECT` list, set `"select":{"columns":"onePerLine"}` alongside `leading`. With the standard space, `leading` produces `a\n    , b`; `remove` produces `a\n    ,b`. General `spacing.*` rules run first, and vertical-list settings take precedence for this comma. Both defaults are `inherit`, leaving prior output unchanged.

`misc.packageDelimiterBlankLine` (default `false`) enables empty lines around a standalone `GO` line; `misc.packageDelimiterBlankLineMode` selects `after` (default), `before`, or `both`. For example, `{"version":2,"rules":{"misc.packageDelimiterBlankLine":true,"misc.packageDelimiterBlankLineMode":"both"}}` inserts one empty line on each side of `GO` if not already present. Strings and comments containing `GO` are not delimiters. Changes require ScriptDom to parse the SQL successfully and are revalidated; the `GO 2` repeat count is not supported by the parser in this mode.

For a simple top-level `SELECT`, version 2 can compact the statement onto one line using `select.singleLine.maxWords` and `select.singleLine.maxCharacters` (objects such as `{"enabled":true,"value":10}`), or the Boolean `select.singleLine.whenFitsMargin`. Any enabled condition may qualify, but the result must always fit `general.maxLineLength`; a query with comments is not collapsed. The expression list has `select.list.breakBeforeFirstColumn` (`inherit`/`always`/`never`), `select.list.stackColumns` (`inherit`/`on`/`off`), and `select.list.stackMode` (`onePerLine`/`auto`, effective with `on`). For example, `{"version":2,"rules":{"select.list.stackColumns":"on","select.list.stackMode":"onePerLine","select.list.breakBeforeFirstColumn":"always"}}`. Threshold-based compactness takes precedence over the vertical list when the statement qualifies.

`select.list.indent` accepts `{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false}`. `relative` adds `offset` to the former indentation level; `absolute` sets the level directly; `transparent:true` removes list indentation. With `onNewLineOnly:false`, extra indentation also applies before the first column kept on the `SELECT` line. Defaults retain the previous JSON v1 behavior.

The `SELECT INTO`, `FROM`, and `JOIN`/`APPLY` settings live under `select.into.*`, `select.from.*`, and `select.join.*` in `rules`. Boundaries named `breakBefore`/`breakAfter`, and `onBreakBefore`/`onBreakAfter` for `ON`, accept `inherit` (default), `always`, or `never`. Separate indentation rules `keywordIndent`, `tableIndent`, `listIndent`, `onKeywordIndent`, `onConditionIndent`, and `nestedConditionIndent` use the same `enabled`/`offset`/`onNewLineOnly`/`style`/`transparent` object as `select.list.indent`. For example, `{"version":2,"rules":{"select.from.breakAfter":"always","select.from.listIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false}}}` moves the first table after `FROM` to a new line and adds one indentation level. These settings are independent of similarly named DML clauses; nested `SELECT` lists choose their source through `subquery.useSelectFormatting`.

`select.from.stackList` accepts `inherit`/`on`/`off`, while `select.from.stackMode` chooses `onePerLine` or `auto` with `on` for comma-separated sources. `select.join.wrapCondition` accepts `inherit`/`none`/`and`/`or`/`both`; `select.join.wrapBeforeOperator` and `select.join.wrapAfterOperator` independently accept `inherit`/`always`/`never` around `AND` and `OR` in `ON`. An explicit operator-side rule takes precedence over the general wrap mode. Rules act only at recognized token boundaries of a top-level `SELECT`; gaps containing comments are not rewritten, and the result is reparsed and compared by token sequence. For `SELECT INTO`, only token boundaries are changed so far; full structural layout of the construct is not claimed. When an SC-07 compactness threshold is met, compactness runs after these breaks and may fold the statement back onto one line.

Top-level `SELECT` now has separate `select.where.*`, `select.having.*`, `select.groupBy.*`, and `select.orderBy.*` settings. Each group has its own `breakBefore`, `breakAfter`, `keywordIndent`, and content indent (`conditionIndent` or `listIndent`); breaks accept `inherit`/`always`/`never`, and indents use the object described above. For example, `{"version":2,"rules":{"select.where.breakAfter":"always","select.having.breakAfter":"never"}}` separates `WHERE` and `HAVING` policies even in one query. `GROUP BY` and `ORDER BY` also have `stackList` (`inherit`/`on`/`off`) and `stackMode` (`onePerLine`/`auto`) for comma-separated items.

`WHERE` and `HAVING` conditions independently offer `wrapCondition` (`inherit`/`none`/`and`/`or`/`both`), `wrapBeforeOperator`, `wrapAfterOperator` (`inherit`/`always`/`never`), and `nestedConditionIndent`. An explicit `AND`/`OR` side rule takes precedence over the general wrap mode. `select.where.*` does not change `HAVING`, or vice versa; the older shared JSON v1 switches still establish the initial layout under `inherit`. As in SC-08, only safe gaps between tokens are changed; comments are retained and output is revalidated. SC-07 one-line compactness runs last.

The remaining top-level `SELECT` version-2 settings are in `select.cte.*`, `select.for.*`, `select.option.*`, and `select.compute.*`. CTEs offer independent breaks after `WITH`, before/after `AS`, and around column-list parentheses; `stackColumns` (`inherit`/`on`/`off`) with `stackMode` (`onePerLine`/`auto`); and local `expressionIndent`, `columnListIndent`, `columnBraceIndent`, and `subqueryBraceIndent`. For example, `{"version":2,"rules":{"select.cte.breakAfterWith":"always","select.cte.stackColumns":"on","select.cte.stackMode":"onePerLine"}}`. `FOR XML` offers `select.for.breakBefore`, `select.for.breakAfterXml`, `keywordIndent`, and `specIndent`; `OPTION` hints offer `select.option.breakBefore`, `breakAfter`, `keywordIndent`, and `hintsIndent`. Breaks accept `inherit`/`always`/`never`, and indents use the object described above. Only recognized gaps are changed, after which SQL is reparsed and checked for the same token sequence.

Legacy `COMPUTE` is supported only by the SQL Server 2008 (`Sql2008`) dialect. For a script containing `COMPUTE`, `Auto` tries the `Sql100` parser if the modern parser rejects it and the entire script is valid under `Sql100`; other `Auto` scripts continue to use `Sql180`. `select.compute.breakBefore`, `breakAfter`, `keywordIndent`, and `expressionIndent` act only through this compatibility path. An explicitly selected modern dialect leaves the source unchanged and reports `TSF3005`. This does not imply that `Auto` supports other legacy constructs.

For subqueries in JSON v2, `subquery.useSelectFormatting` defaults to `true`: nested SELECT lists inherit explicit `select.list.*` overrides. When `false`, those overrides are ignored and the list uses independent `subquery.list.indent`, `breakBeforeFirstColumn`, `stackColumns` (`inherit`/`on`/`off`), and `stackMode` (`onePerLine`/`auto`). Four parenthesis boundaries — `subquery.breakBeforeOpen`, `breakAfterOpen`, `breakBeforeClose`, and `breakAfterClose` — accept `inherit`/`always`/`never`. `subquery.indent` sets the body indent with the `enabled`/`offset`/`onNewLineOnly`/`style`/`transparent` object. These independent rules apply with `useSelectFormatting:false`; otherwise the earlier layout remains. Example:

```json
{"version":2,"rules":{"subquery.useSelectFormatting":false,"subquery.list.stackColumns":"on","subquery.list.stackMode":"onePerLine","subquery.breakAfterOpen":"always"}}
```

Five `subquery.singleLine.*` groups cover `allAnySomeExists`, `cteQueries`, `fromList`, `inOperator`, and `other`. Each has Boolean `any` and `whenFitsMargin`, plus threshold objects `maxWords` and `maxCharacters` such as `{"enabled":true,"value":10}`. One satisfied condition is enough: `any` compacts regardless of the right margin; `whenFitsMargin` requires the line to fit `general.maxLineLength`; thresholds require the word/character count to be **less than** the given value. For example, `{"version":2,"rules":{"subquery.useSelectFormatting":false,"subquery.singleLine.inOperator.whenFitsMargin":true}}`. A subquery with comments is not flattened. By default a newline in a literal or quoted identifier prevents formatting of the script. [Layout and syntax normalization](#layout-and-syntax-normalization) explains when code around a literal can be formatted. Changed SQL is reparsed and checked for the same token sequence. Body indent currently applies to space indentation, not tabs.

For a nested query with `subquery.useSelectFormatting:false`, independent groups are available: `subquery.from.*`, `subquery.join.*`, `subquery.where.*`, `subquery.groupBy.*`, `subquery.having.*`, `subquery.orderBy.*`, `subquery.cte.*`, and `subquery.for.*`. Names after the prefix match the `select.*` rules described above: separate `breakBefore`/`breakAfter`, local indents, list stacking, and `AND`/`OR` wrapping. For example, `{"version":2,"rules":{"subquery.useSelectFormatting":false,"subquery.where.breakAfter":"always","subquery.from.stackList":"on","subquery.from.stackMode":"onePerLine"}}`. CTE rules affect its header and column list, while `subquery.for.*` affects valid `FOR XML` in a scalar subquery. `ORDER BY` in a derived subquery needs a valid context such as `TOP`; `OPTION (...)` inside a scalar/derived subquery or CTE definition is not valid T-SQL. The `subquery.option.*` group is therefore unavailable. If a nested query body contains a comment, structural layout of that body is conservatively skipped and the original comment is retained.

```csharp
using System.IO;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;

var serializer = new SqlFormatterConfigurationSerializer();
var options = serializer.Deserialize(File.ReadAllText(".tsqlformatter.json"));
var result = new ScriptDomSqlFormatter().Format(
    "select Id from T", options, new FormatRequest());
File.WriteAllText(".tsqlformatter.json", serializer.Serialize(options));
```

This explicitly reads a file in your application. The CLI and VSIX discover configuration automatically for a named SQL file; `ScriptDomSqlFormatter` itself does not. Other integrations can call `new SqlFormatterConfigurationResolver().ResolveForSqlFile("query.sql")` for `Default` or validated settings and error diagnostics. The plan's example also shows future fields (`expressions`, `aliases`, and others); the current serializer rejects them as unknown.

To handle invalid input without an exception, use `Parse`:

```csharp
var parsed = serializer.Parse(File.ReadAllText(".tsqlformatter.json"));
if (!parsed.Succeeded)
{
    foreach (var diagnostic in parsed.Diagnostics)
        System.Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
    return;
}

var validatedOptions = parsed.Options!;
```

Unknown sections and properties, unsupported versions, duplicate keys, wrong types, and invalid values produce `TSF2000` diagnostics with `Error` severity. On any error, `Options` is `null`; independent field errors are collected together. `Deserialize` throws `JsonSerializationException` for invalid configuration. For example, the plan's `lineEnding: "auto"` is not supported yet; use `lf`, `crlf`, or `cr` instead.

### Option precedence

`SqlFormatterConfigurationResolver` combines the selected profile (`Default` by default), an explicitly supplied file's contents, and explicitly supplied options in that order. The final layer replaces only specified fields; other file and profile settings remain intact. Pass `null` for a missing file. Invalid JSON returns diagnostics and no partially applied options.

```csharp
var json = File.ReadAllText(".tsqlformatter.json");
var resolved = new SqlFormatterConfigurationResolver().Resolve(
    json,
    new FormattingOptionsOverrides(maxLineLength: 120, keywordCase: KeywordCase.Lower));
if (!resolved.Succeeded)
    throw new System.InvalidOperationException(resolved.Diagnostics[0].Message);
var effectiveOptions = resolved.Options!;
```

`FormattingOptionsOverrides` parameters map to supported JSON fields, including `maxLineLength`, `lineEnding`, `finalNewLine`, `indentSize`, `useTabs`, `keywordCase`, `selectColumns`, `groupByLayout`, `orderByLayout`, `alignSelectAliases`, `alignSetAssignments`, and `alignDeclareTypes`. This is an application API; the CLI loads a discovered file automatically and accepts `--profile`, but does not accept per-field settings flags.

### Named profiles

`FormattingProfileCatalog` provides `Default` (standard values), `Compact` (line width 120), and `Expanded` (line width 80; `SELECT` columns and `GROUP BY`/`ORDER BY` items one per line). IDs are matched case-insensitively. Select a profile with `profileId`:

```csharp
var projectProfile = new FormattingProfile(
    "project", "Project", FormattingOptions.Default.With(indent: new IndentOptions(2)));
var catalog = new FormattingProfileCatalog(new[] { projectProfile });
var configured = new SqlFormatterConfigurationResolver(catalog).Resolve(
    json, profileId: "project");
```

An application can supply custom user or project profiles when creating the catalog. Duplicate IDs, including collisions with built-ins, are rejected. An unknown `profileId` returns `TSF2000` with `Options == null`. File fields overlay the profile rather than resetting it to `Default`. The CLI and VSIX expose built-in profile selection; the VSIX also supports portable options import/export. Named custom profiles in JSON and custom profile IDs in the CLI or VSIX are not implemented.

To check comment preservation separately, run the golden suite:

```powershell
dotnet test tests/TSqlFormatter.GoldenTests/TSqlFormatter.GoldenTests.csproj --no-restore
```

The suite contains 60 fixed expected-SQL cases with leading, inline, block, and standalone comments. It checks that each comment appears once and that formatting again does not change the result. These checks are also included in `dotnet test TSqlFormatter.sln`.

## Parsing T-SQL

```csharp
using System;
using TSqlFormatter.Core.Parsing;

ISqlParser parser = new ScriptDomSqlParser();
var result = parser.Parse("SELECT 1;", SqlDialectVersion.Auto);

if (result.ParseSucceeded)
{
    // result.Root contains the ScriptDom AST; result.Tokens contains source tokens.
}
else
{
    foreach (var diagnostic in result.Diagnostics)
    {
        Console.Error.WriteLine($"{diagnostic.Line}:{diagnostic.Column}: {diagnostic.Message}");
    }
}
```

`result.Source` retains the input text. `result.Diagnostics` provides the ScriptDom error number, message, offset, line, and column. On failure, `result.Root` may be partial, so use it only after checking `ParseSucceeded`.

`SqlDialectVersion` accepts `Auto`, `Sql2008`, `Sql2016`, `Sql2017`, `Sql2019`, `Sql2022`, and `Latest`. `Sql2008` uses ScriptDom `Sql100`, and `Latest` uses `Sql180`. `Auto` normally uses `Sql180` but can safely fall back to `Sql100` for a parseable `COMPUTE`; it does not detect the server version. `ScriptDomSqlParser` enables quoted identifiers by default; pass `initialQuotedIdentifiers: false` to change the initial setting.

## Navigating tokens and fragments

After a successful parse, create a `SqlTokenNavigator` for the same result:

```csharp
using System;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

var result = new ScriptDomSqlParser().Parse("SELECT /* note */ 1;", SqlDialectVersion.Auto);
if (result.ParseSucceeded)
{
    var navigator = new SqlTokenNavigator(result);
    var script = (TSqlScript)result.Root!;
    var statement = script.Batches[0].Statements[0];

    var firstToken = navigator.GetToken(statement.FirstTokenIndex);
    var next = navigator.GetNextMeaningfulToken(statement.FirstTokenIndex);
    var tokens = navigator.GetFragmentTokens(statement);
    var span = navigator.GetTextSpan(statement);
    var originalText = result.Source.Substring(span.StartOffset, span.Length);

    Console.WriteLine($"{firstToken.Text} -> {next?.Text}; tokens: {tokens.Count}");
    Console.WriteLine(originalText);
}
```

`GetToken(index)` returns the token at that exact index in `result.Tokens`. `GetPreviousMeaningfulToken(index)` and `GetNextMeaningfulToken(index)` search strictly before and after the specified token, skipping whitespace, single-line and multiline comments, and the end-of-file marker; they return `null` when no suitable token exists. These methods throw `ArgumentOutOfRangeException` for an index outside the token range.

`GetFragmentTokens(fragment)` returns every token from `FirstTokenIndex` through `LastTokenIndex`, inclusive, preserving comments and whitespace inside the fragment. `GetTextSpan(fragment)` returns a range in the original source: `StartOffset`, `Length`, and exclusive `EndOffset`. Offsets are zero-based .NET character positions. A `null` fragment raises `ArgumentNullException`; a fragment with invalid bounds raises `ArgumentException`. Token navigation remains available when parsing reports errors, but AST fragments may be partial.

## Classifying comments

`SqlTriviaScanner` inspects parse-result tokens without modifying the SQL source:

```csharp
using TSqlFormatter.Core.Parsing;

var parsed = new ScriptDomSqlParser().Parse(
    "SELECT Id, -- note\nName FROM T", SqlDialectVersion.Auto);
var comments = new SqlTriviaScanner().Scan(parsed);
foreach (var comment in comments)
{
    System.Console.WriteLine($"{comment.Placement}: {comment.Text}");
}
```

Each `SqlCommentTrivia` carries an exact `Span`, original `Text`, `Kind` (`Line`/`Block`), `TokenIndex`, and `Placement`: `Trailing` follows a SQL token on the same line; `Leading` is adjacent to the next token (including a contiguous chain of comments); `Standalone` has no such attachment, for example when separated by a blank line. `AnchorTokenIndex` refers to the attached SQL token in `parsed.Tokens`; it is `null` for `Standalone`. The scanner also works with available tokens after a parse error. The formatter uses this classification for line and block comments after commas and before the next column in `SELECT`, and before supported clauses; other placements do not yet have dedicated formatting rules.

## Positions in the original source

Every `SqlParseResult` contains a `LineMap` built from the unchanged source text:

```csharp
using System;
using TSqlFormatter.Core.Parsing;

var result = new ScriptDomSqlParser().Parse("SELECT 1;\r\nSELECT 2;", SqlDialectVersion.Auto);
var offset = result.Source.IndexOf("SELECT 2;", StringComparison.Ordinal);
var position = result.LineMap.GetLinePosition(offset);
Console.WriteLine($"{position.Line}:{position.Column}"); // 2:1
Console.WriteLine(result.LineMap.GetOffset(position)); // original offset
```

`GetLinePosition(offset)` converts an offset to a `SqlLinePosition` with `Line` and `Column` properties; `GetOffset(line, column)` or `GetOffset(position)` performs the reverse conversion. `LineCount` reports the number of lines. Offsets start at 0 and include the position after the last character; lines and columns start at 1. Columns count UTF-16 code units, not visible characters. LF, CRLF, and lone CR line endings are supported. Both code units of CRLF belong to the preceding line, and the next line starts after LF; this makes every offset, including one inside CRLF, round-trip exactly. Empty text has one line with position `1:1`. Invalid offsets and positions raise `ArgumentOutOfRangeException`.

## Layout document model for developers

In `TSqlFormatter.Core.Layout`, you can compose a tree from `TextDoc`, `ConcatDoc`, `SoftLineDoc.Instance`, `HardLineDoc.Instance`, `IndentDoc`, `GroupDoc`, and `IfBreakDoc`. For example:

```csharp
using System;
using TSqlFormatter.Core.Layout;

Doc document = new GroupDoc(new ConcatDoc(new Doc[]
{
    new TextDoc("SELECT"),
    SoftLineDoc.Instance,
    new IndentDoc(1, new TextDoc("Id"))
}));

var rendered = new DocRenderer().Render(
    document,
    new DocRenderOptions(maxLineWidth: 6, finalNewline: true));
Console.Write(rendered); // SELECT\n    Id\n
```

`SoftLineDoc` means a space in flat mode or a newline in broken mode; `HardLineDoc` means an unconditional newline. `GroupDoc` tries to keep content on one line if it fits. `IndentDoc` specifies a nonnegative number of indentation levels, and `IfBreakDoc(broken, flat)` selects an alternative according to the group mode.

By default, `DocRenderOptions` uses a width of 100 UTF-16 code units, 4 spaces per indentation level, LF, and no final newline. You can set `maxLineWidth`, `indentWidth`, `lineEnding` (`Lf`, `CrLf`, `Cr`), `finalNewline`, and `useTabs`. The selected EOL applies to document breaks; line endings inside `TextDoc` are preserved. The renderer removes generated trailing spaces but does not change literal `TextDoc` content. An empty document stays empty even with `finalNewline: true`.

For developers, `SqlLayoutPolicy.Resolve` now merges fields in global → statement → clause → local order, while `SqlLayoutPrimitives` composes breaks, comma-separated lists, parentheses, and safely aligned pairs. Automatic layout requires a `GroupDoc`; unsafe alignment (for example, comments, tabs, or excessive width) returns `null`. These internal primitives do not yet add user-facing switches or change existing output.

## Measuring renderer performance

From the repository root, after `dotnet restore TSqlFormatter.sln`, run BenchmarkDotNet in Release:

```powershell
dotnet run --project benchmarks/TSqlFormatter.Benchmarks/TSqlFormatter.Benchmarks.csproj -c Release --no-restore -- --filter '*DocRendererBenchmarks*'
```

The `SmallFlat`, `MediumWrapped`, and `LargeWrapped` scenarios measure only `DocRenderer.Render` on prebuilt documents with 5, 50, and 500 columns. The report includes time and allocations; it does not measure SQL parsing, tree construction, or end-to-end formatting. Add `--job Dry` for a quick execution check, but do not use its single measurement for performance comparisons. The first run may need NuGet access for BenchmarkDotNet's child project.

## Keyword casing

`ScriptDomSqlFormatter` implements `ISqlFormatter.Format(source, options, request, cancellationToken)`. It changes the case of tokens ScriptDom recognizes as keywords and of supported AST-confirmed `JOIN`/`APPLY` operators; strings, comments, and identifiers are preserved. The default is `Upper`; `Lower` and `Preserve` are also available:

```csharp
using TSqlFormatter.Core.Formatting;

ISqlFormatter formatter = new ScriptDomSqlFormatter();
var result = formatter.Format("select 'from' from dbo.Items",
    new FormattingOptions(keywords: new KeywordOptions(KeywordCase.Upper)),
    new FormatRequest());
System.Console.WriteLine(result.Text); // SELECT 'from' FROM dbo.Items
```

`FormatRequest` defaults to whole-document scope (`Document`), the `Auto` dialect, and strict parse-failure behavior (`Strict`). `Selection` requires a `SqlTextSpan` and formats only the top-level statement containing the selection; unsafe boundaries or multiple statements produce `TSF3003` without changes. For `Statement`, pass the caret as `new SqlTextSpan(offset, 0)` in the `selection` argument: the nearest top-level statement is chosen; an invalid position or no statement produces `TSF3004`, while a missing position produces `TSF3000`. In `Strict` mode, a syntax error leaves the source unchanged and produces no edits: `ParseSucceeded == false` with one or more `TSF1000` diagnostics of `Error` severity. If generated SQL fails re-parsing, the original source is also preserved and `TSF3001` is an error (`ParseSucceeded` still describes the successful parse of the original SQL).

The supplied `cancellationToken` is checked during AST traversal, rendering, and edit application. Cancellation throws `OperationCanceledException` rather than returning a partial `FormatResult`; a synchronous ScriptDom parse call cannot be interrupted midway.

Experimental `Safe` is available through `new FormatRequest(parseFailureBehavior: ParseFailureBehavior.Safe)`. When the whole script fails to parse, it attempts to format only separate statements found in the partial AST and successfully parsed in isolation; invalid statements and the gaps between them remain untouched. The result can have `Changed == true` while `ParseSucceeded == false` and retains `TSF1000` diagnostics; the full script may still be syntactically invalid. For wholly valid SQL, `Safe` acts like `Strict`. The CLI always uses `Strict` and never writes a partial result. `TokenFallback` is not implemented yet: requesting it returns `TSF3002` without changes.

`FormattingOptions` groups settings into `General` (width 100, LF, no final newline), `Indent` (4 spaces, no tabs), `Keywords` (`Upper`), `Select` (`Auto`), `Clauses` (`Auto` for `GROUP BY` and `ORDER BY`), `Joins`, and `Where` (line breaks on). Indentation and EOL apply to supported `SELECT`, `INSERT`, `UPDATE`, `DELETE`, and `MERGE` output; width and list layouts affect supported `SELECT` lists. JOIN/ON and WHERE/HAVING/AND/OR line-break settings apply only to supported constructs. `FormatResult` carries final text, `TextEdit` changes, diagnostics, change status, and parse success.

`FormattingOptions.Default` supplies the same values as `new FormattingOptions()`. `With` creates a new option set by replacing only the supplied sections, leaving the original unchanged:

```csharp
var options = FormattingOptions.Default.With(
    general: new GeneralOptions(maxLineWidth: 120),
    keywords: new KeywordOptions(KeywordCase.Lower));
```

The public sections currently include only options backed by implemented behavior. `CASE` and set-operator rules are available through JSON v2; comment layout and other future rules are not yet part of the API.

## Basic SELECT

For a simple `SELECT` of literals or columns, the formatter normalizes spacing between items, retains names and aliases, and places `FROM` on a separate line:

```csharp
var result = new ScriptDomSqlFormatter().Format(
    "select u.Id as UserId,u.Name from dbo.Users u;",
    new FormattingOptions(), new FormatRequest());
System.Console.WriteLine(result.Text);
// SELECT u.Id AS UserId, u.Name
// FROM dbo.Users u;
```

Structural formatting currently covers simple column lists, one table in `FROM`, and basic `WHERE`, `GROUP BY`, `HAVING`, and `ORDER BY`. Line and block comments after commas in the column list and before clauses are handled separately; for other comments inside a construct or an unsupported clause, original layout is retained, although keyword casing may still change. A trailing semicolon is preserved.

### WHERE conditions

Basic comparisons (`=`, `<>`, `!=`, `<`, `>`, `<=`, `>=`, `!<`, `!>`) are spaced around the operator. `AND` and `OR` conditions start on new lines beneath `WHERE`:

```sql
SELECT Id
FROM Items
WHERE
    Id >= @Min
    AND State = 'open';
```

`IS NULL`, `IS NOT NULL`, `LIKE`, and `NOT LIKE` are supported in the same `WHERE`/`HAVING`/`ON` boolean trees. `LIKE ... ESCAPE` and predicates with comments inside the operator retain their original layout, although keyword casing may change. Internal whitespace in scalar expressions is preserved.

### Nested parentheses

Logical groups made of supported comparisons and `AND`/`OR` can be nested. Parentheses are retained, with an additional indent for their contents:

```sql
WHERE
    (
        A = 1
        OR B = 2
    )
    AND C = 3
```

A derived table can also contain a parenthesized query expression, such as `FROM ((SELECT Id FROM T)) AS d`. Each parenthesis level is emitted as a separate nested block. Other complex query expressions retain their original layout for now.

### GROUP BY, HAVING, and ORDER BY

Basic `GROUP BY` and `ORDER BY` lists use trailing commas between items. `ASC` and `DESC` are preserved. `HAVING` supports the same simple comparisons and `AND`/`OR` as `WHERE`:

```sql
SELECT Category, count(*) AS Total
FROM Sales
GROUP BY Category
HAVING
    count(*) > 1
ORDER BY Total DESC;
```

`QueryClauseOptions.GroupByLayout` and `OrderByLayout` accept `ClauseItemLayout.Auto` (the default) or `OnePerLine`. `Auto` keeps the list on one line if it fits within `GeneralOptions.MaxLineWidth`, otherwise it puts each item on its own line. `OnePerLine` always breaks. For example: `new FormattingOptions(clauses: new QueryClauseOptions(ClauseItemLayout.OnePerLine, ClauseItemLayout.OnePerLine))`. `ROLLUP`/`CUBE` groupings, `ORDER BY ALL`, and `OFFSET/FETCH` are not structurally formatted yet.

### Common table expressions (CTEs)

One or more simple CTEs before the main `SELECT`, `INSERT`, `UPDATE`, or `DELETE` are supported. Each CTE's nested query is indented; an optional column-name list is preserved:

```sql
WITH A (Id) AS (
    SELECT Id
    FROM T
),
B AS (
    SELECT Id
    FROM A
)
SELECT Id
FROM B;
```

CTEs with `XMLNAMESPACES`, nested `WITH`, an unsupported query expression, or a comment between the CTE block and DML retain their original layout for now.

### Subqueries

A simple `SELECT` inside a scalar subquery, derived table, `EXISTS`, `IN`, or `NOT IN` is formatted as a separate indented block. Scalar subqueries are supported in the select list and on either side of a basic comparison; subquery predicates work in supported `WHERE`/`HAVING`/`ON` conditions, including combinations with `AND`/`OR`:

```sql
SELECT Id
FROM T
WHERE
    Id IN (
        SELECT Id
        FROM U
    )
    AND EXISTS (
        SELECT 1
        FROM V
    );
```

A scalar subquery in the select list may have an alias; a derived-table example appears below. Parentheses and original keyword spelling under `KeywordCase.Preserve` are retained. Comments in unsupported positions do not receive structural layout: the formatter keeps the construct's original layout, though keyword casing may still change.

### CASE expressions

Both simple `CASE value WHEN ...` and searched `CASE WHEN condition ...` are formatted branch by branch in the `SELECT` list and as an operand of a basic comparison. `THEN` receives an extra indent; `ELSE` is optional:

```sql
SELECT
    CASE Status
        WHEN 1
            THEN 'New'
        ELSE 'Other'
    END AS Label
FROM T
```

In JSON v2, `case.*` controls boundaries through `breakBeforeCase`, `breakBeforeEnd`, `breakBeforeInput` (simple `CASE` only), `breakBeforeThen`, `breakBeforeWhenElse`, and `breakAfterThenElse`. Values are `inherit` (default), `always`, and `never`. Seven independent indents — `caseIndent`, `codeIndent` (the `THEN`/`ELSE` result), `inputIndent`, `thenKeywordIndent`, `whenExpressionIndent`, `whenKeywordIndent`, and `nestedConditionIndent` — use the `enabled`/`offset`/`onNewLineOnly`/`style`/`transparent` object described for `select.list.indent`. Searched `CASE` conditions support `wrapCondition` (`inherit`/`none`/`and`/`or`/`both`), `wrapBeforeOperator`, and `wrapAfterOperator` (`inherit`/`always`/`never`); an explicit operator-side rule takes precedence. For example:

```json
{"version":2,"rules":{"case.breakAfterThenElse":"always","case.wrapCondition":"and","case.codeIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false}}}
```

Condition and result text, as well as comments, is preserved. A comment between `CASE` parts can prevent structural layout; the new rules only change safe whitespace gaps at recognized tokens and never cross a comment. Output is reparsed and compared by token sequence.

### Set operators

`UNION`, `UNION ALL`, `INTERSECT`, and `EXCEPT` go on their own lines between supported `SELECT` queries. They can be chained, used in a derived table, and followed by a final `ORDER BY`:

```sql
SELECT Id
FROM A
UNION ALL
SELECT Id
FROM B
ORDER BY Id;
```

The JSON v2 `setOperator.*` group independently controls `breakBefore` (before `UNION`/`EXCEPT`/`INTERSECT`) and `breakAfter` (before the right branch, after `ALL` for `UNION ALL`), with `inherit`/`always`/`never` values. `keywordIndent` and `branchIndent` use the same indent object as `select.list.indent`. The rules work for chains and nested queries. For example, `{"version":2,"rules":{"setOperator.breakAfter":"never","setOperator.keywordIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false}}}`. A comment between a query and the operator is preserved; the adjacent gap is not rewritten, though other safe boundaries may change. Combining such an expression with a CTE or `OFFSET/FETCH` does not yet receive structural formatting.

### Window functions

For a function call directly in the `SELECT` list, an `OVER` clause with `PARTITION BY` and/or `ORDER BY` is split across lines. Partition and sort lists retain their order; empty `OVER()` becomes `OVER ()`:

```sql
SELECT
    row_number() OVER (
        PARTITION BY Category
        ORDER BY CreatedAt DESC
    ) AS rn
FROM T
```

The function arguments retain their original text. Simple `ROWS`/`RANGE` frames with `BETWEEN` bounds (unbounded, current row, or an integer offset) or one such bound are placed on a separate line after `ORDER BY`. Frame comments, complex bounds, named windows, and window functions embedded in more complex scalar expressions retain their original layout, though recognized keywords may change case.

### FROM source

Table names are supported, including `schema.table` and bracket-quoted parts, along with aliases with or without `AS`. A basic derived table containing a `SELECT` is formatted as an indented nested query:

```sql
SELECT d.Id
FROM (
    SELECT Id
    FROM dbo.Items
) AS d;
```

A derived table's column alias list (`AS d(Id)`) is not structurally formatted yet: its original layout is kept and only keyword casing may change.

### JOIN and APPLY

`INNER JOIN` (and short `JOIN`), `LEFT [OUTER] JOIN`, `RIGHT [OUTER] JOIN`, `FULL [OUTER] JOIN`, `CROSS JOIN`, `CROSS APPLY`, and `OUTER APPLY` are supported. Each join in a chain starts on a new line. Its `ON` condition gets its own indented line; basic comparisons and logical groups are formatted, while more complex expressions are kept as they are:

```sql
SELECT a.Id
FROM dbo.A a
INNER JOIN dbo.B b
    ON a.Id = b.Id
LEFT JOIN dbo.C c
    ON b.Id = c.Id;
```

The right side of `APPLY` may be a simple derived table. Join hints such as `HASH JOIN` and other unsupported forms keep their original layout. Tokens recognized by ScriptDom as keywords may still change case.

### Column layout

`SelectOptions.ColumnLayout` accepts `Auto` (the default) or `OnePerLine`. In `Auto`, the entire list stays on one line if it fits within `GeneralOptions.MaxLineWidth`; otherwise every column moves to an indented line. `OnePerLine` always puts each column on its own line. Commas remain after each column except the last:

```csharp
var options = new FormattingOptions(
    select: new SelectOptions(SelectColumnLayout.OnePerLine));
var result = new ScriptDomSqlFormatter().Format(
    "select Id,Name from Users", options, new FormatRequest());
System.Console.WriteLine(result.Text);
// SELECT
//     Id,
//     Name
// FROM Users
```

A line comment immediately after a comma stays with the preceding column. In this case, the list is forced to one column per line even with `Auto`. For example, `select Id, -- note\nName from T` becomes:

```sql
SELECT
    Id, -- note
    Name
FROM T
```

Multiple such comments in one list are supported. Spacing before `--` is normalized to one space and line endings follow `GeneralOptions.LineEnding`; the comment text itself is preserved by default. Adjacent comments after a comma and immediately before the next column also stay with that column:

```sql
SELECT
    Id, -- separator
    -- export field
    Name
FROM T
```

If a blank line separates the comments or the comma from a leading comment, or several block comments on one line make attachment ambiguous, the list retains its original layout; recognized keyword casing may still change. This rule does not apply to comments inside column expressions.

### Leading comments before clauses

One or more adjacent line or block comments immediately before `FROM`, `WHERE`, `GROUP BY`, `HAVING`, or `ORDER BY` stay on their own lines before that clause:

```sql
SELECT Id
FROM T
-- filter
WHERE
    Id = 1
```

A comment before `SELECT` also stays in place. Comments inside expressions and comments after code on the same line, apart from supported column-list commas, retain the clause's original layout for now.

### Block comments

A `/* comment */` after a comma in the column list stays with the preceding column, just like a line comment:

```sql
SELECT
    Id, /* label */
    Name
FROM T
```

A block comment before a clause, such as `/* filter */` before `WHERE`, is also retained during formatting. Multiline block-comment text, including its internal line endings, remains unchanged. In other positions the formatter retains the original layout instead of restructuring the construct.

## INSERT

`INSERT [INTO] table [(columns)] VALUES` with one or more rows and `INSERT [INTO] table [(columns)] SELECT` are supported. By default, target columns are normalized with comma-space separators, and each `VALUES` row gets its own line:

```sql
INSERT INTO dbo.T (Id, Name)
VALUES
    (1, 'a'),
    (2, 'b');
```

In `INSERT ... SELECT`, the nested query uses the supported `SELECT` rules and the inheritance choice `subquery.useSelectFormatting`. Column and value order is retained. A supported CTE before `INSERT` is formatted above the statement.

JSON v2 provides 38 `insert.*` rules. Boundaries accept `inherit` (default), `always`, and `never`; local indents use the `enabled`/`offset`/`onNewLineOnly`/`style`/`transparent` object described for `select.list.indent`.

| Group | Line boundaries | Indents |
|---|---|---|
| `insert.into.*` | `breakBefore`, `breakBeforeTable` | `keywordIndent`, `tableIndent` |
| `insert.columns.*` | `breakBeforeOpen`, `breakAfterOpen`, `breakBeforeClose` | `listIndent`, `braceIndent` |
| `insert.values.*` | `breakBeforeKeyword`, `breakAfterKeyword`, `breakAfterOpen`, `breakBeforeClose` | `keywordIndent`, `listIndent`, `braceIndent` |
| `insert.output.*` | `breakBefore`, `breakAfter` | `keywordIndent`, `listIndent` |
| `insert.source.*` | `breakBefore` | `indent` |

`insert.columns.spaceBeforeOpen`, `insert.columns.spaceWithin`, `insert.values.spaceAfterKeyword`, and `insert.values.spaceWithin` accept `inherit`/`insert`/`remove`. They only affect inline gaps; a specified newline takes precedence. The `columns`, `values`, and `output` groups each have independent `stackList` (`inherit`/`on`/`off`) and `stackMode` (`onePerLine`/`auto`). `onePerLine` separates items with newlines; `auto` keeps the list compact when its normalized text plus anchor indentation fits the right margin. Separate `insert.values.stackRows` and `stackRowsMode`, with the same values, control separators between `VALUES` rows independently of expressions within each row. These lists respect the shared `stackedList.commaPlacement` leading-comma setting. `output` rules affect the `OUTPUT` projection, including before `OUTPUT INTO`; destination columns in `OUTPUT INTO` are not part of the `INSERT` target-column list.

Keyword and brace indents are relative to the `INSERT` line, while item indents are relative to the opening-brace or `OUTPUT` line; `absolute` sets the level directly. With `onNewLineOnly:false`, indentation can also add spaces within a line. `insert.source.indent` shifts the complete query body when `SELECT` starts on a new line, retaining its internal layout; for `SELECT` on the header line with `onNewLineOnly:false`, spaces are added before it. Local indents are emitted as spaces.

The `SELECT` source has four one-line conditions: `insert.source.singleLine.any`, `whenFitsMargin` (Booleans), and `maxWords` and `maxCharacters` (threshold objects such as `{"enabled":true,"value":10}`). Any satisfied condition qualifies. `any` compacts regardless of width; `whenFitsMargin` includes indentation, a header on the same line, and the suffix. Thresholds require the word/character count to be strictly less than the configured value. Source compactness runs after its other rules; a query containing comments is not flattened.

For example, save this `.tsqlformatter.json` next to the SQL file and format it with the usual CLI command:

```json
{
  "version": 2,
  "rules": {
    "insert.columns.breakAfterOpen": "always",
    "insert.columns.breakBeforeClose": "always",
    "insert.columns.stackList": "on",
    "insert.columns.listIndent": {"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
    "insert.values.breakAfterKeyword": "always",
    "insert.values.braceIndent": {"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
    "insert.values.stackList": "off",
    "insert.values.stackRows": "on"
  }
}
```

The `insert.*` rules apply to a parsed `INSERT` with a named or variable table target and a `VALUES`/`SELECT` source, including statements in stored code. `INSERT ... EXEC` and `DEFAULT VALUES` retain their original layout. Comments and literals are not rewritten; gaps adjacent to comments are skipped, while other safe boundaries may change. Changes are reparsed and checked for the same tokens. Without explicit overrides, JSON v1 and the earlier output are retained.

## UPDATE

A basic `UPDATE` with ordinary `SET` assignments and optional `FROM` and `WHERE` is formatted clause by clause. By default, each assignment gets its own line; `FROM` supports the same simple tables and joins as `SELECT`:

```sql
UPDATE t
SET
    Name = 'x',
    Count = 2
FROM dbo.T t
WHERE
    t.Id = 1;
```

Assignment order is retained. A supported CTE before `UPDATE` is formatted above the statement. Compound assignments such as `+=` and `TOP` do not receive structural formatting by default; explicit `update.*` rules described below can change their safe AST boundaries and lists without rewriting expressions.

## DELETE

A simple `DELETE FROM table [WHERE ...]` and alias-targeted deletion with `FROM` and `JOIN` are supported. `FROM` and `WHERE` start on new lines, and the `WHERE` condition is indented:

```sql
DELETE t
FROM dbo.T t
JOIN dbo.U u
    ON t.Id = u.Id
WHERE
    u.Flag = 1;
```

`DELETE TOP (integer)` and a supported CTE before `DELETE` are formatted structurally. Other `TOP` expressions and comments inside the `DELETE` header retain their original layout by default; explicit `delete.*` rules can change other safe gaps. Recognized keywords may change case.

### Flexible UPDATE and DELETE settings (JSON v2)

There are 45 `update.*` rules and 41 `delete.*` rules. In the table, `p` means `update` or `delete`. Breaks accept `inherit` (default), `always`, `never`. Indents use an `enabled`/`offset`/`onNewLineOnly`/`style`/`transparent` object, like `select.list.indent`; they are disabled by default.

| Group | Break boundaries | Indents |
|---|---|---|
| `p.target.*` | `breakBefore` (before the target table) | `indent` |
| Additional `delete.target.*` | `breakBeforeFrom` (optional header FROM) | `fromKeywordIndent` |
| `update.set.*` | `breakBefore`, `breakAfter` | `keywordIndent`, `listIndent` |
| `p.from.*` | `breakBefore`, `breakAfter` | `keywordIndent`, `listIndent` |
| `p.join.*` | `breakBefore`, `breakAfter`, `onBreakBefore`, `onBreakAfter` | `keywordIndent`, `tableIndent`, `onKeywordIndent`, `onConditionIndent`, `nestedConditionIndent` |
| `p.where.*` | `breakBefore`, `breakAfter` | `keywordIndent`, `conditionIndent`, `nestedConditionIndent` |
| `p.output.*` | `breakBefore`, `breakAfter` | `keywordIndent`, `listIndent` |
| `p.option.*` | `breakBefore`, `breakAfter` (before the opening parenthesis) | `keywordIndent`, `hintsIndent` |

`update.set`, `p.from`, and `p.output` have independent `stackList` (`inherit`/`on`/`off`) and `stackMode` (`onePerLine`/`auto`) rules. `onePerLine` breaks before each subsequent item; `auto` keeps the list compact when the normalized clause text with its anchor indentation fits `general.maxLineLength`. The mode does not set the boundary before the first item: use `breakAfter`. Lists honor `stackedList.commaPlacement` and `spaceAfterLeadingComma`. `alignment.setAssignments` is retained for supported vertical simple assignments; horizontal SET (`off` or a fitting `auto`) removes alignment padding before `=`. Earlier structural alignment restrictions still apply.

`p.from.useSelectFormatting` is a Boolean switch (default `false`). When `true`, `select.from.*` and `select.join.*` replace local `p.from.*`/`p.join.*` rules; local overrides are ignored. Target, SET, WHERE, OUTPUT, and OPTION do not inherit SELECT. When `false`, UPDATE, DELETE, and SELECT are independent. This inheritance does not change rules inside subqueries; those still use `subquery.useSelectFormatting`.

`p.join` and `p.where` offer `wrapCondition` (`inherit`/`none`/`and`/`or`/`both`), `wrapBeforeOperator`, and `wrapAfterOperator` (`inherit`/`always`/`never`). The condition mode inserts a break before selected AND/OR operators and keeps the right operand inline unless that operator side is explicitly set. Nested parentheses and NOT are handled; AND within BETWEEN is not a Boolean-list boundary.

Target and clause keyword indents are relative to the UPDATE/DELETE line; SET/FROM/OUTPUT items to their keyword line, JOIN tables to the JOIN line, ON to the JOIN line, and ON conditions to the ON line. Nested operand indents use the ON/WHERE line, so they do not accumulate on repeated formatting. `option.hintsIndent` indents the parenthesis block and hints starting on a new line. With a disabled local indent, list stacking retains the first item's level. `offset` is measured in `indent.size` units, with negative resulting widths clamped to zero; `relative` and `anchor` use the anchor line, `absolute` sets a level from the start of the line, and `transparent:true` removes indentation. `onNewLineOnly:false` also adds spaces within a line. Local indentation uses spaces.

Save this in `.tsqlformatter.json`, then run `dotnet run --project src/TSqlFormatter.Cli -- query.sql`:

```json
{
  "version": 2,
  "rules": {
    "update.set.breakAfter": "never",
    "update.set.stackList": "off",
    "update.where.breakBefore": "always",
    "update.where.breakAfter": "always",
    "update.where.conditionIndent": {"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
    "delete.from.useSelectFormatting": true,
    "select.join.onBreakAfter": "always",
    "delete.output.breakAfter": "always",
    "delete.output.stackList": "on"
  }
}
```

For `UPDATE dbo.T SET a = 1, longer = 2 WHERE a = 1;`, the result is:

```sql
UPDATE dbo.T
SET a = 1, longer = 2
WHERE
    a = 1;
```

Rules apply to parsed UPDATE/DELETE statements, including stored code, TOP, variable table targets, JOIN/APPLY, and nested joins. `delete.target.*` controls the `DELETE [FROM] target` header, while `delete.from.*` controls the separate source FROM. `where.*` can change the boundary before `CURRENT OF` but does not rewrite the cursor. `output.*` controls the OUTPUT projection, including OUTPUT INTO and both OUTPUT clauses of one statement; INTO target columns are not part of that projection. OPTION retains hints and their order. Comments and literals are not rewritten; gaps adjacent to comments are skipped, while other safe boundaries may change. Edits are checked by reparsing and comparing tokens. By default a newline in a literal or quoted identifier prevents formatting of the script. Invalid SQL stays unchanged. Without new overrides, JSON v1 and earlier output are retained. Use VS/SSMS All settings or a configuration file.

## OUTPUT

By default, in supported `INSERT`, `UPDATE`, and `DELETE`, the `OUTPUT` clause starts on its own line. Its projection list uses comma-space separators; `OUTPUT ... INTO table [(columns)]` is also supported. The `insert.output.*`, `update.output.*`, and `delete.output.*` rules described above can override that layout:

```sql
DELETE FROM T
OUTPUT deleted.Id INTO dbo.Audit (Id)
WHERE
    Id = 1;
```

Original expressions and their order are retained. A comment between `OUTPUT` items or an unsupported `INTO` target prevents structural rewriting of the statement; explicit rules can change other safe gaps. Supported `MERGE` statements can also use `OUTPUT` or `OUTPUT ... INTO`.

## MERGE

A basic `MERGE` with named target and source tables is split into `MERGE INTO`, `USING`, `ON`, and `WHEN ... THEN` branches. `UPDATE SET`, `INSERT ... VALUES`, and `DELETE` actions are supported, along with optional `OUTPUT`. A terminating semicolon is required:

```sql
MERGE INTO dbo.Target AS t
USING dbo.Source AS s
ON t.Id = s.Id
WHEN MATCHED THEN
    UPDATE SET
        t.Name = s.Name
WHEN NOT MATCHED THEN
    INSERT (Id, Name)
    VALUES
        (s.Id, s.Name);
```

`WHEN NOT MATCHED BY SOURCE THEN DELETE` is also supported. Additional `AND` branch conditions, compound assignments, a CTE before `MERGE`, and sources unsupported by the structural builder retain their original layout by default; explicit header/source rules below can change safe gaps. Recognized keywords may still change case.

### MERGE header and source (JSON v2)

There are 50 `merge.*` rules for INTO, the target's WITH hints, USING, source joins, source VALUES, and the main ON. Breaks accept `inherit` (default), `always`, `never`. Indents use an `enabled`/`offset`/`onNewLineOnly`/`style`/`transparent` object, like `select.list.indent`, and are disabled by default.

| Group | Break boundaries | Indents |
|---|---|---|
| `merge.into.*` | `breakBefore`, `breakBeforeTable` | `keywordIndent`, `tableIndent` |
| `merge.hints.*` (target WITH) | `breakBefore`, `breakBeforeOpen`, `breakAfterOpen`, `breakBeforeClose` | `keywordIndent`, `braceIndent`, `listIndent` |
| `merge.using.*` | `breakBefore`, `breakAfter` | `keywordIndent` |
| `merge.join.*` (source) | `breakBefore`, `breakAfter`, `onBreakBefore`, `onBreakAfter` | `keywordIndent`, `tableIndent`, `onKeywordIndent`, `onConditionIndent`, `nestedConditionIndent` |
| `merge.on.*` (target/source matching) | `breakBefore`, `breakAfter` | `keywordIndent`, `conditionIndent`, `nestedConditionIndent` |
| `merge.values.*` (USING source) | `breakBeforeKeyword`, `breakAfterKeyword`, `breakAfterOpen`, `breakBeforeClose` | `keywordIndent`, `braceIndent`, `listIndent` |

`merge.into.breakBefore` only affects an existing INTO: the formatter does not add the optional keyword. `merge.using.breakAfter` sets a boundary before the table or opening parenthesis of the source. USING supports named/variable tables, subqueries, JOIN/APPLY, parenthesized joins, and VALUES derived tables. An inner SELECT retains its existing `subquery.*` policies; `merge.join.*` rules do not descend into it.

`merge.join.useSelectFormatting` is a Boolean switch, default `false`. When `true`, `select.join.*` settings replace local `merge.join.*` settings, which are ignored. This only affects source joins: USING, VALUES, the main `merge.on.*`, and subqueries remain independent. `merge.join` and `merge.on` offer `wrapCondition` (`inherit`/`none`/`and`/`or`/`both`), `wrapBeforeOperator`, and `wrapAfterOperator` (`inherit`/`always`/`never`). The condition mode breaks before selected AND/OR operators and keeps the right operand inline unless that side is overridden. Nested parentheses and NOT are handled; AND in BETWEEN is not broken as a Boolean operator.

`merge.hints.spaceBeforeOpen`, `merge.hints.spaceWithin`, `merge.values.spaceAfterKeyword`, and `merge.values.spaceWithin` accept `inherit`/`insert`/`remove` and only change inline gaps. Explicit line breaks take precedence. WITH hints retain their order, text, and nested parentheses, such as `INDEX(ix_a, ix_b)`; `hints.listIndent` applies to the first hint and subsequent hints already starting on a new line, but there is no separate vertical hint-list switch yet.

`merge.values.stackList` and `stackMode` control expressions within each row; `stackRows` and `stackRowsMode` control gaps between rows. Both lists offer `inherit`/`on`/`off` and `onePerLine`/`auto`. `auto` measures the prospective compact normalized form with configured parenthesis boundaries, spaces, and anchor indentation, and keeps the list compact when that form fits `general.maxLineLength`. Extra padding before managed commas does not change the decision; lists containing comments are conservatively treated as not fitting. Boundaries before the first item are set separately. Vertical output honors `stackedList.commaPlacement` and `spaceAfterLeadingComma`. Parentheses controlled by `values.breakAfterOpen`/`breakBeforeClose` belong to an individual VALUES row, not the outer derived-table wrapper. The source alias and its column list are not rewritten. VALUES in branch INSERT actions and inside subqueries are outside these rules.

INTO, target, WITH, hint parentheses, USING, JOIN, and main ON indents use the MERGE line; hints use the opening parenthesis line, JOIN tables use the JOIN line, join ON uses the JOIN line, and its condition/nested operands use that ON line. The main condition and its nested operands use the main ON line. The VALUES keyword and its row parentheses use the USING line; expressions use their row's opening parenthesis line. With a disabled local indent, list stacking retains the first item's level. `offset` is measured in `indent.size` units, with resulting widths clamped to zero. `relative`/`anchor` use the anchor line, `absolute` sets a level from the start of the line; `transparent:true` removes indentation, and `onNewLineOnly:false` also adds spaces within a line. Local indents use spaces and do not accumulate on repeated formatting.

Save this in `.tsqlformatter.json` and run `dotnet run --project src/TSqlFormatter.Cli -- query.sql`:

```json
{
  "version": 2,
  "rules": {
    "merge.into.breakBefore": "always",
    "merge.using.breakBefore": "always",
    "merge.on.breakBefore": "always",
    "merge.on.breakAfter": "always",
    "merge.on.conditionIndent": {"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
    "merge.values.breakAfterKeyword": "always",
    "merge.values.braceIndent": {"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
    "merge.values.stackRows": "on",
    "merge.values.stackList": "off"
  }
}
```

For a single-line `MERGE INTO dbo.T AS t USING (VALUES (1, 'x'), (2, 'y')) AS s(id, a) ON t.id = s.id WHEN MATCHED THEN DELETE;`, the result is:

```sql
MERGE
INTO dbo.T AS t
USING (VALUES
    (1, 'x'),
    (2, 'y')) AS s(id, a)
ON
    t.id = s.id WHEN MATCHED THEN DELETE;
```

In this example, the branch stays on the condition's line: header settings do not control WHEN/THEN or actions — use the separate branch rules below. Use the SC-18 rules below for OUTPUT/OPTION/TOP. Header/source settings also work with CTEs, TOP, additional branch conditions, and stored code, without changing expressions or action order. Comments and literals are not rewritten; gaps adjacent to comments are skipped, while other safe boundaries may change. Edits are checked by reparsing and comparing tokens. By default a newline in a literal or quoted identifier prevents formatting of the script. Invalid SQL stays unchanged. JSON v1 and earlier output without new overrides are retained. Use VS/SSMS All settings or a configuration file.

## MERGE branches (SC-17)

JSON v2 exposes 40 independent branch rules. Header rules `merge.into/using/on/join/values` remain separate: `merge.values` affects only the USING source, whereas `merge.insert.values` affects the INSERT action.

| Rule group | Key suffixes |
| --- | --- |
| `merge.when` | `keywordIndent, conditionIndent, nestedConditionIndent, breakBefore, breakAfter, wrapCondition, wrapBeforeOperator, wrapAfterOperator` |
| `merge.then` | `keywordIndent, actionIndent, breakBefore, breakAfter` |
| `merge.update.set` | `keywordIndent, listIndent, breakBefore, breakAfter, stackList, stackMode` |
| `merge.insert.columns` | `listIndent, braceIndent, breakBeforeOpen, breakAfterOpen, breakBeforeClose, spaceBeforeOpen, spaceWithin, stackList, stackMode` |
| `merge.insert.values` | `keywordIndent, listIndent, braceIndent, breakBeforeKeyword, breakAfterKeyword, breakAfterOpen, breakBeforeClose, spaceAfterKeyword, spaceWithin, stackList, stackMode` |

Breaks: `inherit/always/never`; spaces: `inherit/insert/remove`; lists: `inherit/on/off`, mode `onePerLine/auto`. `auto` compares the normalized compact token width of the list with MaxLineWidth, including anchor indentation and comma spacing; comments within a list disable automatic compaction. Global leading-comma settings apply. Conditions: `inherit/none/and/or/both`; the AND joining MATCHED to its extra condition is not controlled here, only logical operations inside that condition. `conditionIndent` indents MATCHED/NOT MATCHED following WHEN.

Indents use the common `enabled/offset/onNewLineOnly/style/transparent` object. Relative anchors are MERGE (WHEN), WHEN (THEN), THEN (action), the action (SET/INSERT), or the opening brace (items). Absolute indentation ignores the anchor; transparent indentation is zero.

`merge.update.useStatementFormatting` and `merge.insert.useStatementFormatting` (boolean, false by default) select `update.set.*` and `insert.columns/values.*` instead of local rules. INSERT inherits the single VALUES list rules, not standalone INSERT row layout.

Example `.tsqlformatter.json` used by CLI and adapters:

```json
{"version":2,"rules":{
  "merge.when.breakBefore":"always","merge.then.breakBefore":"always","merge.then.breakAfter":"always",
  "merge.then.actionIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
  "merge.update.set.stackList":"on","merge.insert.columns.stackList":"off","merge.insert.values.stackList":"off"
}}
```

UPDATE/INSERT/DELETE branch order, tokens, comments and literal contents are preserved. DELETE uses the shared THEN action indent. Without new overrides, including JSON v1, previous output is unchanged. Invalid SQL stays unchanged. By default this also applies to scripts containing multiline literals. Gaps adjacent to comments are skipped. OUTPUT/OPTION/TOP settings are described in the SC-18 section below. Use VS/SSMS All settings or a configuration file.

## TOP, OUTPUT and OPTION in MERGE (SC-18)

JSON v2 completes MERGE settings with these keys:

| Group | Suffixes |
| --- | --- |
| `merge.top` | `keywordIndent, percentIndent, breakBefore, breakBeforeOpen, breakAfterOpen, breakBeforeClose, breakBeforePercent, spaceAfterKeyword, spaceWithin` |
| `merge.output` | `keywordIndent, listIndent, breakBefore, breakAfter, stackList, stackMode` |
| `merge.option` | `keywordIndent, hintsIndent, breakBefore, breakAfter` |

Types and modes match the branch rules above. TOP and OUTPUT/OPTION indent from MERGE; PERCENT from TOP; OUTPUT items and hints from their keyword. `option.breakAfter` breaks before the opening parenthesis following OPTION; `hintsIndent` also applies to already-wrapped hints. OUTPUT and OUTPUT INTO share settings, but the destination table/columns are outside the output list. TOP edits only the outer expression parentheses, not nested parentheses; PERCENT is independent. Syntax rejected by the parser, such as MERGE TOP WITH TIES, stays unchanged.

Example configuration:

```json
{"version":2,"rules":{"merge.top.breakBefore":"always","merge.top.spaceWithin":"remove",
"merge.output.breakBefore":"always","merge.output.stackList":"on","merge.option.breakBefore":"always"}}
```

Defaults and v1 output remain unchanged. Comment/literal safety, reparsing and token checks apply as described above. New settings are available through IDE All settings and JSON.

## DECLARE: variables and cursors (SC-19)

JSON v2 exposes:

| Group | Key suffixes |
| --- | --- |
| `declare.variables` | `listIndent, tableIndent, breakAfter, breakBeforeTable, stackList, stackMode` |
| `declare.cursor` | `keywordIndent, forIndent, queryIndent, breakBefore, breakBeforeFor, breakBeforeQuery` |
| `declare.cursor.singleLine` | `any, whenFitsMargin, maxWords, maxCharacters` |

`breakAfter` breaks before the first variable following DECLARE (including table variables); `breakBeforeTable` controls TABLE. `stackList/stackMode` control variable lists: inherit/on/off and onePerLine/auto, including global leading commas. Vertical type alignment is preserved; compact lists remove extra alignment padding.

Indents use the common enabled/offset/onNewLineOnly/style/transparent object, anchored at DECLARE. `queryIndent` shifts every cursor SELECT line while preserving relative internal indentation. Inline OnNewLineOnly=true adds nothing; false adds local spaces.

Other breaks use inherit/always/never. Cursor compaction is enabled by any independent condition: `any` (boolean), `whenFitsMargin` (boolean), or `maxWords/maxCharacters` thresholds such as `{"enabled":true,"value":100}`. Thresholds are strict (less than the value); margin checks include the current line prefix and suffix. Comments prevent query compaction. Table-variable column structure is currently preserved.

Verified `.tsqlformatter.json` example:

```json
{"version":2,"rules":{"declare.variables.breakAfter":"always","declare.variables.stackList":"on",
"declare.variables.listIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
"declare.cursor.breakBeforeFor":"always","declare.cursor.breakBeforeQuery":"always"}}
```

Rules also apply inside stored code; variable order, values, cursor options and comments are preserved. Defaults/v1 retain previous behavior; invalid SQL and multiline literals are not rewritten. New keys are available through VS/SSMS All settings or JSON.

## Code, blocks and transactions (SC-20)

JSON v2 provides independent settings:

| Group | Key suffixes |
| --- | --- |
| `code` | `separateStatements, breakAfterBegin, breakBeforeEnd` |
| `code.block` | `bodyIndent, blankLinesAround, breakBeforeCatch` |
| `code.transaction` | `bodyIndent` |
| `code.if` | `keywordIndent, bodyIndent, conditionIndent, nestedConditionIndent, blankLinesAround, breakAfterCondition, breakBeforeElse, breakAfterElse, wrapCondition, wrapBeforeOperator, wrapAfterOperator` |
| `code.while` | `keywordIndent, bodyIndent, conditionIndent, nestedConditionIndent, blankLinesAround, breakAfterCondition, wrapCondition, wrapBeforeOperator, wrapAfterOperator` |

Breaks use inherit/always/never. `separateStatements` acts between sibling statements in a list, not inside expressions. `blankLinesAround` is boolean: false preserves existing blank lines; true adds at least one before/after the construct when a neighboring statement exists (not around ELSE/END/GO). Gaps adjacent to comments are skipped.

Indents use the common enabled/offset/onNewLineOnly/style/transparent type. `keywordIndent` positions BEGIN/END relative to IF/WHILE; `bodyIndent` shifts the entire body relative to BEGIN, or a single statement relative to IF/WHILE. Conditions anchor to IF/WHILE; conditionIndent retains an existing break after the keyword, but does not create one. OnNewLineOnly=false allows inline padding. Nested bodies are processed outermost first and may use different styles. Unconditional BEGIN/END and TRY/CATCH use `code.block.bodyIndent`; IF/WHILE blocks use their own settings. `breakBeforeCatch` controls BEGIN CATCH after END TRY. Boolean condition modes are inherit/none/and/or/both; BETWEEN and literal contents are preserved.

Transaction bodies are formatted only for lexically closed BEGIN TRANSACTION and COMMIT/ROLLBACK pairs in the same statement list. Nested pairs receive nested indents; unmatched pairs, transactions across branches and SAVE TRANSACTION are not interpreted as bodies. This is a layout rule, not execution or active-transaction-count analysis.

Verified configuration:

```json
{"version":2,"rules":{"code.separateStatements":"always","code.breakAfterBegin":"always","code.breakBeforeEnd":"always",
"code.if.breakAfterCondition":"always","code.if.bodyIndent":{"enabled":true,"offset":2,"onNewLineOnly":true,"style":"relative","transparent":false},
"code.while.bodyIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false}}}
```

Works in Core/CLI and via IDE configuration files; selection formatting preserves neighboring text. New rules are opt-in, with previous v1/default output retained. With Code rules enabled, a trailing TRY/CATCH semicolon is preserved (the legacy structural mode without these rules could omit it). Reparsing checks tokens; invalid SQL/multiline literals remain unchanged.

## Procedures, functions and views (SC-21)

JSON v2 settings apply to CREATE, ALTER and CREATE OR ALTER:

| Group | Key suffixes |
| --- | --- |
| `routine.parameters` | `listIndent, braceIndent, breakBeforeOpen, breakAfterOpen, breakBeforeClose, spaceBeforeOpen, spaceWithin, spaceWithinEmpty, stackList, stackMode` |
| `routine.with` | `keywordIndent, listIndent, breakBefore, breakAfter, stackList, stackMode` |
| `routine.returns` | `tableIndent, breakBefore, breakBeforeTable` |
| `routine.body` | `asIndent, keywordIndent, codeIndent, breakBeforeAs, breakBefore` |
| `view.columns` | `listIndent, braceIndent, breakBeforeOpen, breakAfterOpen, breakBeforeClose, spaceBeforeOpen, spaceWithin, stackList, stackMode` |
| `view.query` | `asIndent, queryIndent, breakBeforeAs, breakAfterAs` |
| `view.query.singleLine` | `any, whenFitsMargin, maxWords, maxCharacters` |

Breaks: inherit/always/never; spaces: inherit/insert/remove; lists: inherit/on/off with onePerLine/auto. Auto measures a compact list and does not compact lists containing comments. For unbraced procedure parameters, `parameters.breakAfterOpen` means a break before the first parameter. Empty function parentheses have independent `spaceWithinEmpty`; parameter rules do not alter commas inside decimal(p,s) or values. WITH applies only to module options, not CTEs/hints in the body.

All indents use the common enabled/offset/onNewLineOnly/style/transparent type. AS, parentheses and WITH anchor to the module start; parameters/options to the opening parenthesis/WITH. BEGIN/END anchor to AS, inner code to BEGIN, and bodies without BEGIN to AS. `returns.tableIndent` shifts TABLE and the function result definition from the module start, not scalar RETURNS types. For inline functions, `body.breakBefore` controls RETURN, preserving optional AS. CLR EXTERNAL NAME is not treated as a SQL body.

VIEW has independent parentheses/columns, AS, and whole SELECT indentation (from AS). Compaction uses the same independent boolean/threshold fields as cursors: strict thresholds, margin checks including prefix/suffix, and no compaction with comments. Parameter, option, column and expression order/values are preserved.

Verified example:

```json
{"version":2,"rules":{"routine.parameters.stackList":"on","routine.with.breakBefore":"always",
"routine.body.breakBeforeAs":"always","routine.body.breakBefore":"always",
"routine.body.codeIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
"view.columns.stackList":"off","view.query.singleLine.any":true}}
```

Works in Core/CLI and adapters through configuration files, including current-statement scope. Defaults/v1 retain previous output; invalid SQL, multiline literals and gaps adjacent to comments are not rewritten. New switches are available through IDE All settings.

## CREATE TABLE (SC-22)

JSON v2 supports 14 rules for regular table definitions:

| Group | Key suffixes |
| --- | --- |
| `createTable.columns` | `listIndent, braceIndent, breakBeforeOpen, breakAfterOpen, breakBeforeClose, spaceBeforeOpen, spaceWithin, stackList, stackMode` |
| `createTable.storage` | `listIndent, breakBefore, stackList, stackMode` |
| `createTable` | `blankLinesAround` |

Break, space, indent and list types/modes match the earlier sections. The list combines columns, table constraints, indexes and PERIOD FOR SYSTEM_TIME in source order. Outer-parenthesis rules do not affect decimal(p,s), CHECK, composite keys or computed-column expressions.

`storage.breakBefore/listIndent` affect ON, TEXTIMAGE_ON, FILESTREAM_ON and WITH; `storage.stackList/stackMode` affect WITH options, not commas inside PARTITIONS or SYSTEM_VERSIONING. The first WITH item remains next to the opening parenthesis unless the source already wraps it. Parentheses/storage keywords anchor to CREATE TABLE; items to the opening parenthesis/WITH. `blankLinesAround` is boolean: false preserves blank lines, true inserts them between a table and neighboring statements; it does not insert before END/GO or move comments.

Verified configuration:

```json
{"version":2,"rules":{"createTable.columns.breakBeforeOpen":"always","createTable.columns.breakAfterOpen":"always",
"createTable.columns.breakBeforeClose":"always","createTable.columns.stackList":"on",
"createTable.columns.listIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
"createTable.storage.breakBefore":"always","createTable.storage.stackList":"on"}}
```

Regular/computed columns, constraints, indexes, PERIOD, graph tables with definitions and nested CREATE TABLE statements are supported. CTAS/CLONE and definition-free forms (such as FILETABLE) are not rewritten by this policy. Unknown syntax is safely declined; tokens, order, comments and literals are preserved with parser validation. Defaults/v1 retain previous output; access is through Core/CLI and IDE All settings/JSON.

## Triggers (SC-23)

JSON v2 configures CREATE/ALTER/CREATE OR ALTER TRIGGER headers and SQL bodies:

| Group | Key suffixes |
| --- | --- |
| `trigger.on` | `keywordIndent, targetIndent, breakBefore, breakAfter` |
| `trigger.with` | `keywordIndent, listIndent, breakBefore, breakAfter, stackList, stackMode` |
| `trigger.events` | `keywordIndent, listIndent, breakBefore, breakAfter, stackList, stackMode` |
| `trigger.body` | `asIndent, keywordIndent, codeIndent, breakBeforeAs, breakAfterAs` |

Types are shared: breaks inherit/always/never, lists inherit/on/off with onePerLine/auto, indents enabled/offset/onNewLineOnly/style/transparent. ON/WITH/FOR/AFTER/INSTEAD OF and AS anchor to the trigger start; targets, options and events to their keyword. ALL SERVER and INSTEAD OF remain phrases. BEGIN/END anchor to AS; the entire inner body to BEGIN, or AS for unblocked bodies. Use Code settings for statement and BEGIN/END breaks inside the body.

DML targets, ON DATABASE, ON ALL SERVER and LOGON are supported. Event order, WITH APPEND, NOT FOR REPLICATION, EXECUTE AS values and body expressions are preserved. Option/event lists are independent, honor global comma settings, and auto does not compact comments. CLR trigger headers can be configured, but EXTERNAL NAME is not treated as a SQL body. Parser-unsupported syntax safely remains unchanged.

Verified example:

```json
{"version":2,"rules":{"trigger.on.breakBefore":"always","trigger.with.breakBefore":"always",
"trigger.events.breakBefore":"always","trigger.events.stackList":"on","trigger.body.breakBeforeAs":"always",
"trigger.body.breakAfterAs":"always","code.breakAfterBegin":"always","code.breakBeforeEnd":"always",
"trigger.body.codeIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false}}}
```

Core/CLI/IDE share the same configuration (through All settings or JSON in IDEs). New rules are opt-in; v1/default retain previous behavior. Tokens/comments are validated, gaps adjacent to comments are skipped, and multiline literals are not rewritten.

## EXECUTE and labels (SC-24)

JSON v2 adds:

| Group | Keys |
| --- | --- |
| `execute.parameters` | `listIndent, breakBefore, stackList, stackMode` |
| `labels` | `indent, breakAfter, blankLinesAround` |

EXEC/EXECUTE parameters use common indentation anchored to the statement start, inherit/always/never breaks and inherit/on/off lists with onePerLine/auto. Positional/named values, DEFAULT, OUTPUT, return codes, variable procedure names, sp_executesql and dynamic EXEC AT parameters are supported. SQL within strings is never formatted; literal commas are not parameter separators. Parameter-free executable strings are unaffected by this policy.

Label indentation uses enabled/offset/onNewLineOnly/style/transparent: relative anchors to the nearest BEGIN/END, or column zero outside a block; absolute anchors to column zero; transparent is zero indentation. The first label in a file is supported. `breakAfter` controls the gap before the next statement/block. `blankLinesAround` (boolean) adds at least one blank line before the label and after the immediately following statement/block when neighbors exist; false preserves original blank lines. Label names, GOTO and statement order remain unchanged; comments are not moved.

Verified configuration:

```json
{"version":2,"rules":{"execute.parameters.breakBefore":"always","execute.parameters.stackList":"on",
"execute.parameters.listIndent":{"enabled":true,"offset":1,"onNewLineOnly":true,"style":"relative","transparent":false},
"labels.breakAfter":"always","labels.blankLinesAround":true,
"labels.indent":{"enabled":true,"offset":0,"onNewLineOnly":true,"style":"absolute","transparent":false}}}
```

Without new overrides/v1 behavior is unchanged. Common token/reparse/idempotence checks and safe preservation of invalid SQL/multiline literals apply. Access is through Core/CLI and IDE All settings/JSON.

## Building a `Doc` from the AST

`SqlDocBuilder` creates a layout document from a parse result. With no additional builders, it preserves the entire source, including comments and `GO` separators:

```csharp
using System;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Layout;
using TSqlFormatter.Core.Parsing;

var parsed = new ScriptDomSqlParser().Parse("-- note\nSELECT 1;", SqlDialectVersion.Auto);
var document = new SqlDocBuilder().BuildDocument(parsed);
Console.Write(new DocRenderer().Render(document)); // unchanged source
```

When parsing fails, `BuildDocument` also returns the unchanged source. You can register custom `ISqlFragmentDocBuilder` implementations for specific AST node types; earlier builders take precedence. `SqlFragmentWalker` traverses ScriptDom nodes. `ScriptDomSqlFormatter`, rather than a bare `SqlDocBuilder`, installs the built-in structural rules for `SELECT`, `INSERT`, `UPDATE`, `DELETE`, and `MERGE`.

## Advanced formatting rules

### Layout and syntax normalization

Optional `layout.*` settings control conditional first-item wrapping, shared nested
list/block policies, compactness thresholds for DML, DDL, CASE, subqueries and parentheses,
function arguments, IN lists, type/value/comment alignment, long SET values and RESTORE
MOVE/TO. `textCase.globalVariable` controls global variable casing independently of local
variables. `spacing.comparisonOperators`, `spacing.beforeTypeParameters` and
`spacing.beforeSemicolon` control spacing. Blank-line counts accept 0–10; -1 disables
their separate normalization. Thresholds
use `enabled/value` and a strict “shorter than” comparison.

The `layout.parenthesesStyle=expandedToStatement` option
aligns multiline query clauses with the actual position of `SELECT`, including
after `RETURN`. Nested `JOIN` and `APPLY` clauses align with their own `FROM`.
A subquery must fit both the configured `layout.subqueryCompact` threshold
and the available line width after any preceding text. A subquery whose length equals
the threshold expands. An internal comment also prevents compaction.
The separate `layout.parenthesesCompact` threshold controls parenthesized expressions. A closing parenthesis
on its own line aligns with the opening parenthesis.

This expanded layout puts each of several
leading closing parentheses on its own line. Nested expressions are indented
relative to the opening parenthesis. A predicate starting with `NOT` keeps
its opening together, for example `(NOT EXISTS`. With space indentation, the
formatter expands tabs between tokens to the next indent stop and removes
spaces on blank lines. Literal text is preserved.

The `layout.normalizeCommentWhitespace` setting defaults to off.
When enabled, the formatter leaves one space in ordinary comments between the
leading dashes and the text, trims line ends and expands tabs when using space
indentation. It preserves ordinary spaces between words. SQL Prompt directives
and the regions they protect remain unchanged.

In an ordinary block comment, `/*text*/` becomes `/* text */`. If one delimiter
stands alone, the formatter puts the other on its own line too. It limits runs
of blank lines in such comments to two, including standalone delimiter lines.
It preserves manual separators and leaves groups of `--` comments as they are.

Set `spacing.beforeDot` and `spacing.afterDot` to `remove` to turn `t . code`
into `t.code`. The alignment and spacing options also control parameter names and
types across comments following a comma and spaces after `=` in default values. Tabs inside string
literals, including dynamic SQL, are preserved. CLI `--check` indicates whether
formatting would change the file again.

Casing for `TRY`, `CATCH`, `THROW` and built-in functions such as `CAST` follows
their syntactic role. These rules leave similarly named columns, schema-qualified
functions and dynamic SQL inside string literals intact.

Arithmetic spacing keeps a unary sign next to its operand, as in `-CASE`. The
expression `2 - -3` keeps the two minus signs separated. Parameter types
line up even when a declaration includes `AS`.

The `layout.listIndent` setting also applies after `SELECT TOP`
and `SELECT DISTINCT`. With leading commas enabled, the first comma stays on the same line as the opening
parenthesis of a subquery. If a comment follows the first comma, the list uses
trailing commas. A single space separates a comma from a trailing comment.
A single space also separates an operator from a trailing
`--` comment, as in `* -- weight`. With `layout.alignCommentGroups` enabled,
continuation lines line up with the first `--` of the group. When `/*` and
`*/` occupy separate lines, the closing marker determines the indentation
of the opening marker.

In multiline table definitions, a computed column's `AS` lines up with the other columns' data
types. In trigger bodies, `BEGIN` and `END` start in the same column. The words
`EXECUTE AS` stay together in module options.

Whole-document formatting can change code around a multiline string literal,
for example by changing `int` to `INT`. Reparsing verifies the exact literal text,
including spaces and line endings. This requires a `layout.listFirstItem` value
other than `inherit` and at least one of `syntax.removeOptionalBrackets`,
`syntax.addSemicolons` or `syntax.removeRedundantParentheses`. Selection and current-statement formatting leave documents
containing such literals unchanged. A multiline quoted identifier still prevents
formatting of the whole document.

On **Formatting → Global → Basics → SQL syntax**, enable **Remove optional square brackets**
(`syntax.removeOptionalBrackets`) and **Terminate statements with semicolons**
(`syntax.addSemicolons`). With both enabled, `USE [WorkDb]` becomes
`USE WorkDb;`. Reserved words, names containing spaces or an escaped `]` retain their
brackets; literals and comments remain intact. Terminators follow statement boundaries,
including block bodies, without terminating GO or a query inside an inline table-valued
function. Existing `;` are not duplicated. Both rules default to false and can be
enabled independently.
After bracket removal, the selected identifier and alias casing applies.

The same section includes two more optional settings, both off by default.

- **End SQL files with GO** (`syntax.addFinalGo`). Whole-file formatting of a
  `.sql` file in the editor, VS format on save and CLI file input use a final
  `GO` with one CRLF. A missing separator goes on its own line after the code
  and trailing comments. The added `GO` uses the profile’s line ending before it
  and a single CRLF after it. A comment following an existing `GO` stays in place.
  No duplicate separator is added.
  Empty files, comment-only files, protected script endings, selections, current
  statements, pasted text and standard input do not get a `GO`. The file BOM follows
  the `charset` policy described above. In the API, use `FormatRequest.ForFile(path)`
  for files and `new FormatRequest()` for query text. The preview shows file
  formatting. The parser does not support repeat counts such as `GO 2`.
  Standard formatting leaves the document unchanged on a parse error.
- **Remove redundant parentheses in DEFAULT and around ROW_NUMBER()**
  (`syntax.removeRedundantParentheses`). For example, `DEFAULT ((1))` becomes
  `DEFAULT 1`. The rule covers numeric and string literals, `HOST_NAME()`,
  `CONVERT(DATE, GETDATE())` and grouping around `ROW_NUMBER() OVER (...)` on the
  left of a multiplication. Parentheses enclosing comments stay in place.
  Reparsing checks the tokens and expression structure.

#### Comment between MATCHED and AND

In version 1.0.13, open
**Formatting → Data changes → MERGE → WHEN branches**.
Select **Inline as /* … */** for this conversion. In the JSON `rules` object this is
`"layout.mergeConditionComments": "inlineBlock"`.
Select **Keep as written** (`preserve`, the default) to disable the conversion.
This setting is independent of comment whitespace normalization.

Before formatting

```sql
WHEN MATCHED -- Existing item
AND -- Price changed
    trg.price <> src.price THEN
```

After formatting

```sql
WHEN MATCHED /* Existing item */ AND -- Price changed
    trg.price <> src.price THEN
```

For selection formatting, include the full header from `WHEN` through `AND`.
This applies only to one ordinary comment following `WHEN MATCHED` with
`AND` at the start of the next line. The width check includes the text
after `AND`. The preview explains skips due to width, an ambiguous group of
comments, a directive or an embedded `/*` or `*/` delimiter. SQL Prompt
protected regions remain intact.

#### Consecutive comments

In version 1.0.13, open **Global → Basics** and find
`layout.combineCommentGroups` and `layout.quoteCommentedStarProjection`.
Their default value is `false`.

The first setting combines three or more consecutive `--` comments into
one block. When a block is already present, the formatter wraps each line
comment in its own `/* … */` and keeps the existing block. A blank line can
separate paragraphs in one group. Include the whole group when formatting
a selection.

The second setting works with the first. It wraps a recognized commented
projection ending with an asterisk in backticks, for example
``/* `, p.price, p.*` */``. The asterisk stays in the text. The preview explains skips due to directives,
embedded delimiters and unsuitable content. Version 1.0.13 includes both settings.

#### Comment dividers and decoration

In version 1.0.13, open **Global → Basics** and find
**Normalize comment dividers and decoration** (`layout.normalizeCommentDecorations` in
`rules`). It defaults to off.

The formatter replaces dash dividers with `=` while keeping their width
and indentation. Recognized headings lose decorative dashes, so
`--- Price history ---` becomes `-- Price history`. In blocks, the rule
recognizes introductory lines with `**` and complete value legends with
`* number = explanation`. It keeps each line of explanation in order.
A lone comment such as `-- - discount` after SQL can become
`/* - discount */` when ScriptDom recognizes a negative identifier or
variable.

Directives, documentation blocks, nested delimiters and ambiguous text
stay as written. The preview shows the result and explains unrecognized
decoration. Include the whole comment when formatting a selection.

#### Nested REPLACE and protected regions

In version 1.0.13, open **Global → Basics** and find
**Nested REPLACE width**. Select
**Fit the configured width** (`"layout.nestedReplace": "fitWidth"` in
`rules`). Profiles without this key use `inherit`.

For a long chain of built-in REPLACE calls, the formatter places one
opening call per line. It picks an indent step from the profile's usual
step down to one space and preserves COLLATE, arguments and call order.
The rule supports nesting through the first argument with string values
as the second and third arguments. The preview explains when the chain
is too wide even with the smallest indent step.

Ordinary formatting preserves
`-- SQL Prompt formatting off/on` regions. To format a region explicitly,
select both directive lines of one region containing a REPLACE chain in
RETURN and open **SQL Formatter → Format Selected Protected Region**.
Review the comparison and click **Apply**. The command keeps both
directives and adds a single RETURN terminator if `syntax.addSemicolons`
is enabled. The editor records one undoable edit. Partial, nested or
unclosed regions require correcting the selection or the directive pair.

#### Comment alignment

The previews for `layout.alignListComments` and `layout.alignCommentGroups`
share a list example with a comment continuation. Enable either switch to compare its effect.
Either one aligns adjacent comments to the right of list items. Only the
second one aligns the continuation line. To see the effect of the first
switch, temporarily turn off the second in the preview.

Project files named `.tsqlformatter.json` inherit omitted settings from the active profile.
To turn off one inherited switch, explicitly set it to `false` in the
`rules` object, for example `"syntax.wrapWhileBodies": false`.

#### Validated syntax changes

**Formatting → Global → Basics → SQL syntax** offers 19 independent switches.
All default to off. Select a setting and toggle it to compare the preview. In JSON, set
the corresponding key in the `rules` object. Enabling any of these rules also
permits formatting around multiline literals under the `layout.listFirstItem`
condition described above.

| Key | Effect |
| --- | --- |
| `syntax.explicitAliases` | Adds `AS` to existing column and table aliases. Expanded layout uses one space on each side of `AS` when alias alignment is off. |
| `syntax.expressionAliases` | Rewrites `SELECT total = amount * 2` as `SELECT amount * 2 AS total`. Skips variable assignments and expressions with internal comments. |
| `syntax.keywordSpelling` | Changes `PROC`, `EXECUTE`, `OUT` and `TRAN` to `PROCEDURE`, `EXEC`, `OUTPUT` and `TRANSACTION` in the corresponding constructs. Expands date parts in known built-in calls, for example `DATEADD(dd, 1, @d)` → `DATEADD(DAY, 1, @d)`. |
| `syntax.standardComparisons` | Changes `!=`, `!>` and `!<` to `<>`, `<=` and `>=`. |
| `syntax.twoWordJoins` | Spells a plain `JOIN` as `INNER JOIN`. Omits `OUTER` after `LEFT`, `RIGHT` and `FULL`. Skips joins with algorithm hints. |
| `syntax.explicitTransactions` | Adds `TRANSACTION` to bare `COMMIT` and `ROLLBACK`. Preserves transaction names and the `WORK` form. |
| `syntax.parenthesizeTop` | Converts `TOP 2` to `TOP (2)` for integer constants. |
| `syntax.explicitTableHints` | Adds `WITH` to parenthesized table hints and separates hints with commas. Keeps every hint, including `NOLOCK`. |
| `syntax.simplifyGrouping` | Removes redundant parentheses in simple expressions and around `ON` conditions. Preserves operator precedence and parentheses enclosing comments. |
| `syntax.canonicalTypes` | Changes the explicit built-in types `INTEGER` and `TIMESTAMP` to `INT` and `ROWVERSION`. |
| `syntax.omitDeclarationAs` | Omits optional `AS` before a variable or parameter type. |
| `syntax.omitParameterParentheses` | Removes outer parentheses around procedure parameters. Function parameters keep theirs. |
| `syntax.explicitSortDirections` | When `ORDER BY` includes `DESC`, adds `ASC` to elements with no direction. Preserves their order. |
| `syntax.collapseEmptyBatches` | Collapses consecutive plain `GO` separators into one. Preserves comments and repeat counts. |
| `syntax.wrapModuleBodies` | Wraps a procedure or trigger body in one `BEGIN … END` block unless its first statement is already a block. Leaves the form of function bodies intact. |
| `syntax.wrapIfBranches` | Wraps individual `IF` and `ELSE` branches in blocks. Keeps `ELSE IF` chains. |
| `syntax.wrapWhileBodies` | Wraps a single `WHILE` body in a block. The statement following the loop stays outside it. |
| `syntax.flattenElseIf` | Replaces `ELSE BEGIN IF … END` with `ELSE IF …` when the block contains a single `IF` and each branch retains its original condition. |
| `syntax.separateThrow` | Adds a missing separator before `THROW` at a verified statement, block or batch boundary. |

For example, with `syntax.wrapIfBranches` and `syntax.separateThrow` enabled,
the formatter puts a conditional `THROW` inside a block. The separator follows
`BEGIN`, so the exception still depends on the condition.

```sql
IF @error_num > 0
BEGIN;
    THROW 50000, @error_msg, 1;
END;
```

With wrapping disabled, the separator rule leaves a lone `THROW` following a
condition, `ELSE` or loop header without inserting `;` before it. When removing a
redundant block, the formatter checks which `IF` owns each `ELSE`. Labels and
jumps retain their order.

The formatter reparses the result and compares expression structure, column and
argument order, aliases, joins and conditions. It discards this set of edits on
a mismatch. These checks run without a database connection. When the parser
cannot handle a client command such as `GO 2`, it may return a diagnostic
and leave the text unchanged.

The `syntax.addSemicolons` option attaches a separator before `WITH` to
the preceding statement and keeps a required separator before `THROW`.
When comments appear on both sides of `;`, the separator stays between them.
The formatter retains square brackets around `[catch]`, `[try]`, `[throw]` and
names mixing Latin and Cyrillic letters. Formatting preserves the exact name,
including lookalike letters from different alphabets.

`code.if.breakAfterElseIf=never` keeps `ELSE IF` on one line and every branch in the
chain at the original IF column. A genuinely nested IF in the body retains its indent.
Find this setting in the IF section of the Blocks and variables page; `inherit` uses
`code.if.breakAfterElse`, while `always` wraps IF. Formatting an expression or WHERE
selection does not terminate its enclosing statement outside the selection.

If your project requires UTF-8 with a BOM, set `charset = utf-8-bom` and
`end_of_line = crlf` in the `[*.sql]` section of `.editorconfig`.
With `charset = utf-8`, Visual Studio can remove the BOM on save.

The formatter preserves `-- SQL Prompt formatting off/on` regions. If the first SELECT
list item is protected, the formatter uses its position to indent
the other items. Object and user-defined type casing follows the applicable settings.
Casing cannot be resolved from database definitions.

`layout.functionParameters` independently
controls CREATE/ALTER FUNCTION parameters: `inherit` keeps the shared `routine.parameters`
rules, `always` wraps the list, `never` keeps it inline, `multiple` wraps multiple
parameters, and `ifLong` wraps when the entire header exceeds the line width or the
list contains comments. Procedure parameter rules are configured separately.
`layout.alignDdlConstraints` aligns the first modifier after a column data
type (such as NULL/NOT NULL/IDENTITY), independently of `layout.alignDdlTypes`. The new
rules default to `inherit`/`false`. Options are also available for wrapping function RETURNS
and view AS/query bodies. PERIOD, inline INDEX and derived table alias column lists
use separate matching bracket pairs; JOIN AND/OR indent from ON.

## Limitations

- The CLI writes only stdin or one file to stdout; directories and multiple files require `--write` or `--check`. Configuration discovery applies to files; custom settings flags are not implemented yet.
- Structural Doc formatting covers the documented SELECT, DML and stored-code forms. New Code, module, CREATE TABLE and trigger rules apply only to the documented AST boundaries when explicitly enabled; unsupported forms retain their original layout.
- The renderer accepts a prepared `Doc` tree; it does not parse SQL on its own.
