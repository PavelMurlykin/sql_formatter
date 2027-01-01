# Installing T-SQL Formatter

Version **1.0.13** includes four separate VSIX packages. Use the table below to select the installer for your IDE. For an upgrade from SSMS Quick SQL 1.0.11, back up your shortcuts and snippets before updating. [Upgrade instructions](../docs/user-manual.en.md#upgrading-quick-sql-from-1011) · [Verification results](VALIDATION.md)

In SSMS 20 or 22, open **SQL Formatter → Settings… → Quick SQL → Snippets**. Duplicate `ssf`, give it a unique shortcut, save and try it with **Tab** in a query. [Settings, shortcuts and JSON transfer](../docs/user-manual.en.md#quick-sql-settings).

After upgrading to **1.0.13** in SSMS 20 or 22, type `SELECT 1; SELECT 2;` and place the caret at the start of the line. Press **Ctrl+Alt+Shift+N**, then **Ctrl+Alt+Shift+B**. The caret should move to the second `SELECT` and back to the first. If **Previous Statement** stays unassigned in SSMS 20, restore the shortcut in Quick SQL settings. [SSMS instructions](../docs/user-manual.en.md#quick-sql-editor-commands).

After installing **1.0.13** in SSMS 20 or 22, connect to a database and type `EXEC dbo.GetClient` using an existing procedure name. Press **Tab** after the name and review the arguments. For `INSERT` and `UPDATE`, enable **Quick SQL → Enable data modification snippets**. See [SQL command generation and GROUP BY](../docs/user-manual.en.md#sql-command-generation-with-tab).

In **1.0.13**, type `SELECT * FROM dbo.Clients p JOIN dbo.Contracts c` in a connected SSMS 20 or 22 query tab and press **Tab** immediately after `c`. A sole trusted foreign key expands automatically. In the picker, choose a row and press Enter. Esc dismisses the window. See [JOIN settings and mapping examples](../docs/user-manual.en.md#join-conditions-with-tab).

In version 1.0.13 put the caret next to a SELECT star and press **Tab** to expand columns or **Shift+Tab** for [Column Picker](../docs/user-manual.en.md#star-expansion-and-column-picker). Supports CTEs, derived tables and table declarations in the same batch.

Expansion of physical table columns uses the shared SQL Server catalog. Press **Ctrl+Shift+D** in a connected query tab to force a refresh. Clear **Quick SQL → Read catalog for * and JOIN** to turn off catalog reads.

Version 1.0.13 includes 100 snippets, 8 categories and 45 aliases. Open SQL Formatter → Insert Snippet and search for `wrap`. The Data category in SSMS is disabled by default.

Version 1.0.13 for SSMS 20 and 22 expands built-in and custom shortcuts with Tab while offline. Try `ST250` for `SELECT TOP (250) * FROM ` or `SF` for a query with two fields. Tab and Shift+Tab switch fields and Esc ends editing. Expanding `*` or generating ON uses a separate connection to the current database catalog. See the [manual](../docs/user-manual.en.md#quick-sql-with-tab-in-ssms-20-and-22) for details and settings.

| IDE | File | Extension version |
| --- | --- | --- |
| Visual Studio 2022 17.14.x, x64 | `TSqlFormatter.VS2022.vsix` | 1.0.13 |
| Visual Studio 2026 18.x, x64 | `TSqlFormatter.VS2026.vsix` | 1.0.13 |
| SSMS 20.x, x86 | `TSqlFormatter.SSMS20.vsix` + `Install-SSMS20.ps1` | 1.0.13 |
| SSMS 22.x, x64 | `TSqlFormatter.SSMS22.vsix` | 1.0.13 |

The ready-made extensions do not require the .NET 10 SDK. They target .NET Framework 4.7.2 and bundle the formatting dependencies. Update a VS 2022 version earlier than 17.14 to the 17.14 branch.

## CLI for .NET 10

From the repository root, install the local build and check a file without writing it.

```powershell
dotnet tool install TSqlFormatter.Tool --tool-path artifacts/tool-1.0.13 --source release --version 1.0.13
.\artifacts\tool-1.0.13\tsqlformat.exe .\query.sql --check
```

## Visual Studio 2022 and 2026

Close the corresponding Visual Studio, double-click its VSIX, select the intended IDE instance, and complete installation. Restart the IDE. Commands are under **Extensions → SQL Formatter**; open a `.sql` file and select **Format Document**. SQL is never executed. One Ctrl+Z undoes the edit; save the file separately.

## SSMS 20

Close SSMS 20. Keep the VSIX and script in the same folder. Open PowerShell **as Administrator**, change to that folder, and run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SSMS20.ps1
```

For a custom SSMS location, pass the directory containing `Ssms.exe`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SSMS20.ps1 -IdeDirectory "D:\Apps\SSMS20\Common7\IDE"
```

The script checks the SSMS generation and package contents, installs into `Extensions\TSqlFormatter.Ssms20`, and backs up the previous installation under `%LOCALAPPDATA%\TSqlFormatter\SSMS20\Backups`. Managed backups left inside the IDE by the old installer are migrated there: SSMS could discover their `.pkgdef` files and load an old DLL. Unknown folders are not overwritten or moved. Use `-BackupDirectory` for another location outside the IDE directory. Replace the old script along with the VSIX. The standard VSIX Installer cannot install this legacy-shell package: the VSIX is the script's payload container.

Start SSMS 20, open a `.sql` file without connecting to a server, and select **SQL Formatter → Format Document**.

## SSMS 22

Close SSMS 22. Run the VSIX Installer supplied with your SSMS 22 installation, passing `TSqlFormatter.SSMS22.vsix`. Example for the standard location with `release` as the current folder:

```powershell
& "C:\Program Files\Microsoft SQL Server Management Studio 22\Release\Common7\IDE\VSIXInstaller.exe" (Join-Path $PWD 'TSqlFormatter.SSMS22.vsix')
```

Select the SSMS 22 instance in the installer, then restart it. Find the **SQL Formatter** menu; formatting and analysis are also available in the SQL editor context menu.

## New features and post-upgrade checks

Open a SQL query and press **Shift+Alt+F**. This default shortcut formats the selection or the whole document when nothing is selected. Change it in **SQL Formatter → Settings… → General**.

Run a query with Results to Grid enabled. Right-click the desired grid and choose **Save As → Excel, JSON or XML**. The entire focused grid is exported. [Type conversions and limits](../docs/user-manual.en.md#vs-and-ssms-saving-a-result-grid).

In Solution Explorer, right-click a single SQL file, folder or project. Select **Format this file**, **Format all files in this folder** or **Format all files in this project**. Folder and project commands format SQL recursively. Closed files are saved with their original Unicode encoding; open documents are edited with Undo support and require saving. The completion report lists successes and errors. See the [user manual](../docs/user-manual.en.md#vs-and-ssms-formatting-from-solution-explorer) for details.

The packages include completed stages 1–11: TSQL001–TSQL005 analysis, snippets,
rename, outline/navigation, SQL transformations, CRUD from CREATE TABLE and local
history, DEV/TEST/INT/PREPROD/PROD environments and dangerous-command checks.
Stage 11 adds clipboard TSV to IN, INSERT and numeric-cell statistics.
Settings… is separated from the other extension commands by a divider. Analysis settings are under **Settings… → Analysis**. History and environment settings are on **General**.

- Enable/disable analysis and individual rules, and choose their severities.
  Run **Analyze Document** explicitly. Supplied `analysis` fields in the nearest
  `.tsqlformatter.json` override per-user IDE defaults.
- History captures save and normal close, including untitled SQL and discarded
  edits. Defaults: enabled, 100 snapshots, 1000000 characters, no age limit.
  Limits: 1–10000 snapshots, 1–16777216 characters and 0–36500 days (0 means no age limit).
- Use **Save** (fixed below the scrollable General and Analysis settings) or **Save and close**. Closing without saving discards the settings
  draft. Formatting profiles do not change these settings. History is independent
  of format-on-save; disabling collection keeps existing files under
  `%USERPROFILE%\.tsqlformatter\history`.
- In the environments grid, add DEV/TEST/INT/PREPROD/PROD, substrings of available server/
  database names or the explicit document path/moniker. Click the color cell to select a color from the palette.
  Filled fields use AND and case-insensitive matching; at least one is required.
  Overlaps resolve as PROD > PREPROD > INT > TEST > DEV; the first row wins within the same kind.
  Without a match the label is UNKNOWN; paths are never substituted for servers.
- **Check Dangerous Commands** in the menu and editor context menu checks the
  whole document for DROP (TSQL006), TRUNCATE TABLE (TSQL007), UPDATE/DELETE without
  WHERE (TSQL004/TSQL005), independently of disabled normal analysis. The dialog
  shows a colored label, a separate PROD warning and navigation to a selected row.
  Parse errors mean an incomplete check. Tabs are not recolored and execution is
  not intercepted; dynamic SQL and WHERE truth are not evaluated. USE, three-part
  names and procedure calls do not change the captured context label.

Use a separate `.sql` file in a directory without project configuration. Analyze
`SELECT * FROM dbo.ReleaseSmoke;` and expect TSQL001. Save a unique comment, add
more text, then close without saving. Find both states with **Restore Closed Script**;
also check closing a new untitled SQL document. Restore opens text in a new document.
No SQL execution is needed. Server/database fields are optional; live connected
context capture was not tested. See the [validation report](VALIDATION.md)
for results by IDE.

To check stage 10, create a separate `stage10-prod.sql` with the following text;
**do not execute it**:

```sql
DROP TABLE dbo.Stage10Smoke;
TRUNCATE TABLE dbo.Stage10Smoke;
UPDATE dbo.Stage10Smoke SET A = 1;
DELETE FROM dbo.Stage10Smoke;
```

Add a temporary PROD rule with **Path / moniker contains** `stage10-prod.sql`
and color `#B71C1C`, then save settings. Invoke the check: expect PROD, its separate
warning and four findings on lines 1–4. Select DROP and **Go to**: the cursor should
move to line 1 and the source text should stay unchanged. Remove the temporary
rule and save afterwards. Normal CLI `--analyze` retains TSQL001–TSQL005; the new
command is available in the IDE.

### Stage 11: IN, INSERT and clipboard statistics

Copy cells as TSV (tabs between columns, newlines between records). Return to the
SQL editor. Commands are under **SQL Formatter** and in the editor context menu;
in Visual Studio open **Extensions** first. All rows are data by default;
headers must be enabled explicitly in each command's dialog.

- **Paste as IN (…)**: copy one column with rows `1`, `2`, `NULL`. In separate
  test SQL, place the caret after `SELECT 1 WHERE 1` and a space, then invoke the command.
  Expect `IN (1, 2, NULL)` in the preview. **Apply**, then one Undo should restore
  the original text. **Cancel** makes no SQL edit.
- **Generate INSERT**: copy the TSV below, enable **First row contains headers**
  and enter `dbo.Stage11_TestOnly`. Column names and `O'Brien` must be preserved
  with escaping, and NULL must remain SQL NULL. Without headers, INSERT omits
  the column list. Output replaces the selection or inserts at the caret, with one Undo.

```text
Id	Name
1	O'Brien
2	NULL
```

- **Selection Statistics (Clipboard)**: copy the TSV below, leave headers off
  and invoke the command. Expect 4 cells, 2 numeric, sum 3.5 and average 1.75.
  The source is the clipboard, not selected SQL; an open SQL document is not required.

```text
1	2.5
NULL	text
```

**Do not execute** this synthetic SQL; no table is needed for these checks.
Commands open no connection and leave the clipboard unchanged. Output uses
the active profile with project settings. The preview shows its first line and
accessible action buttons at minimum window size too. Changed text, document
or caret/selection rejects insertion.

Auto mode infers each column; mixed data and leading zeros stay text. Empty
cells become `N''`, unquoted NULL becomes SQL NULL, and `"NULL"` stays a string;
ISO dates use CONVERT. **All values as text, including NULL** disables inference.
Table names have 1–3 parts and support [brackets]. INSERT splits at 1000 rows.
Review target types, IDENTITY and constraints before using the SQL: schema
metadata is not read.

TSV limits: 1 Mi characters, 10000 rows including headers, 256 columns, 100000 cells.
Quoted tabs/newlines are supported; unequal rows, NUL and invalid quotes are
rejected. Statistics skips text, sums decimal values exactly and rounds the
average; unrepresentable values/sums are rejected. No COM ResultsGrid, HTML/CSV
or new CLI commands are used. Full typing rules and limits are in the
[manual](../docs/user-manual.en.md#vs-and-ssms-query-results-through-the-clipboard).
Package tests and installed IDE scenarios are listed separately in
[release validation](VALIDATION.md).

## Profiles

Choose a built-in style (for example **Standard**, **Compact** or **Expanded**) or customize
your own. Profiles can be exchanged as native JSON v1/v2 files.
The current build also imports and exports complete JSON v2 profiles containing
`materializedDefaults`. Use this build when opening profiles with that field.

Open **SQL Formatter → Settings… → General** (in Visual Studio open **Extensions** first), click **Import profile…**, select a file, check its name and click **Save**. Repeat for each profile. Select the active profile on General or Formatting. **Format Document** formats the selection, or the whole active `.sql` without a selection; it also appears in the editor context menu. On **General**, press the desired shortcut in its field and save it. The window follows the IDE UI language and theme.

On **Formatting**, the tree contains four bold groups and twelve pages at one child level. Edit details on the right; search narrows pages and their parameter sections.

Under **Formatting → Global → Basics → SQL syntax**, enable optional syntax
normalization rules such as final `GO` for complete files and removal of supported
redundant parentheses. **Single-line functions** contains independent options
for `CONCAT` and window functions. Optional comment rules control whitespace,
groups, dividers and decoration. Nested REPLACE can be fitted to the configured
line width. Select both directive lines of a supported protected RETURN and use
**Format Selected Protected Region** for a before/after comparison. The
[manual](../docs/user-manual.en.md) explains the individual rules and limits.

When importing settings created with a newer version, update the extension or
CLI to a compatible version. Saved settings are updated when you save or replace
the corresponding profile. If the project requires UTF-8
with a BOM, check for `charset = utf-8-bom` and `end_of_line = crlf` in the
`[*.sql]` section of `.editorconfig`. The CLI honors `charset` when writing UTF-8.

The nearest `.tsqlformatter.json` overrides the selected IDE profile. For project settings, export your settings as native JSON under that name beside your SQL files, backing up existing configuration first.

[Validation results](VALIDATION.md), [English manual](../docs/user-manual.en.md), [русская инструкция установки](README.ru.md). `release-manifest.json` records package and configuration SHA-256 values. The CLI package `TSqlFormatter.Tool.1.0.13.nupkg` requires the .NET 10 Runtime.
