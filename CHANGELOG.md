# Changelog

The current local release is 1.0.11. The entries below describe locally built
packages and earlier previews.

## Quick SQL settings in SSMS 20 and 22 — 1.0.11

- Edit snippets, aliases and templates on the fourth settings tab. Review imports and reset the draft before saving. Existing Quick SQL switches and JOIN mappings carry over from General.
- Configure expansion on Tab or Space, case matching, column layout, JOIN confirmation, SQL generation and metadata cache lifetime and timeouts.
- Set shortcuts for 17 commands and check for conflicting assignments. Transfer Quick SQL settings and personal templates as JSON. [English manual](docs/user-manual.en.md#quick-sql-settings) · [Руководство](docs/user-manual.ru.md#настройки-быстрого-ввода).

## Quick SQL editor commands for SSMS 20 and 22 — 1.0.10

- Select a statement, move through batches and jump between paired constructs or INSERT columns and VALUES.
- Qualify objects and unambiguous SELECT columns using the current database. Changing the document, selection, caret or connection discards pending edits.
- Wrap selected text, create a user snippet and preview clipboard rows as IN, NOT IN, INSERT, VALUES or a local temporary table. All generated SQL stays in the editor for review.

## SQL command generation in SSMS 20 and 22 — 1.0.9

- Press Tab after a table name to generate INSERT or UPDATE. Enable data modification snippets first. UPDATE uses the full primary key or a zero-row filter.
- Expand EXEC with named arguments, Tab fields, defaults, OUTPUT and table variables. Load the visible procedure, view, function or trigger definition with ALTER.
- Expand GB from the SELECT list offline. The editable GROUP BY template handles ambiguous expressions.

## JOIN conditions in SSMS 20 and 22 — 1.0.8

- Press Tab after the new source or alias. Only a sole trusted and enabled foreign key inserts ON directly. Composite keys preserve pair order and use AND.
- Choose among relationships to earlier aliases, including both directions of a self-join. Filter by condition, constraint or source. Enter confirms, Esc cancels.
- Set per-user schema-qualified JOIN mappings and choose whether to include same-name, compatible-type matches. Rules and inferred matches require confirmation.

## SELECT star expansion in SSMS 20 and 22 — 1.0.7

- Expand `*` and `alias.*` across CTE chains, derived tables, inline VALUES and local table declarations. Preserve the outer alias, projected order and quoted output names.
- Use **Shift+Tab** at a star to choose fields, filter by source, toggle qualifiers and change the layout in Column Picker. Plain Tab uses the active formatting profile.
- Resolve named local projections offline. Read catalog fields only for physical stars. Skip unresolved projections and keep edits in one undo transaction.

## SQL Server metadata in SSMS 20 and 22 — 1.0.6

- Read schemas, object names, types, columns, index membership, key relationships and routine parameters asynchronously. Obtain visible module definitions on demand.
- Reuse the same catalog for column and JOIN expansion. Check access context and object versions on each lookup.
- Refresh the current database via **SQL Formatter → Refresh SQL Metadata** or **Ctrl+Shift+D**. Disabling **Read catalog for * and JOIN** cancels pending reads and clears the in-memory cache.

## Built-in SQL snippet library — 1.0.5

- Added 100 templates in eight categories with searchable shortcuts and aliases. The active formatting profile applies before field selection.
- Use `wrap` from Insert Snippet to surround a selection with BEGIN and END. Custom JSON supports `aliases`, `category`, `$selected$` and `$cursor$`.
- SSMS hides the Data category by default. Enable it under Quick SQL. Built-in UPDATE and DELETE templates use a false predicate.

## Quick SQL shortcuts and field navigation — 1.0.4

- SSMS 20 and 22 expand built-in and custom word shortcuts with Tab, including dynamic `ST250` for `SELECT TOP (250) * FROM `. Exact user shortcuts take priority.
- Move between edited snippet fields with Tab and Shift+Tab. Esc keeps the text and ends navigation. One Undo immediately after insertion restores the shortcut.
- Added `sf` and `scf` to the shared snippet picker.

## Quick SQL prototype for SSMS 20 and 22 — 1.0.3

- Type `SSF` and press Tab to insert `SELECT * FROM `. The snippet is also available in the shared snippet picker.
- Press Tab next to `*` or `alias.*` to list visible columns with their qualifiers, or immediately after a joined table or alias to generate `ON` from a unique foreign key relationship.
- Turn off catalog access or all Tab expansions under **Tools → Options → T-SQL Formatter (SSMS) → General → Quick SQL**.

## Result grid export and formatting shortcut — 1.0.2

- Added **Save As** to the result grid in SSMS and the Visual Studio SQL editor. Export the active grid to Excel, JSON or XML with type-aware conversion, progress, cancellation and a warning when the host may have truncated a value.
- Bound **Shift+Alt+F** to **Format Document** by default in the text editor. It formats the selection when present and the active SQL document otherwise.

## Restored editor features — 1.0.1, 2026-12-22

- Restored all editor commands and the Analysis, local history and environment settings.
- Placed Settings in a separate group at the bottom of the extension menu.

## Formatting interface — 1.0.1, 2026-12-21

- The IDE extension menu contains Format Document and Settings; the editor context menu contains Format Document.
- Settings contains General profile settings and Formatting. Solution Explorer formatting remains available.
- Other editor command definitions, implementations and settings are retained internally. Saving a formatting profile preserves hidden editor settings.

## Solution Explorer formatting — 2026-12-21

- Added separate context menu groups for formatting a selected SQL file or all SQL files recursively within a folder or project.
- Resolved configuration for each target, preserved closed-file encoding and applied open-document edits with Undo support.

## Settings layout, analysis and environments — 2026-12-20

- Unified the settings buttons and corrected the scrollable layouts and long option labels at normal and minimum window sizes.
- Moved SQL analysis defaults and rule severities to the separate **Analysis** tab.
- Added INT and PREPROD, sorted rules DEV/TEST/INT/PREPROD/PROD and introduced palette-based color selection.

## Complete native formatting profiles — 2026-12-20

- Added complete JSON v2 serialization with `materializedDefaults` to preserve
  inherited values and the original active layout overrides.
- Import, editing, saving, reset and export retain the complete rule catalog.

## Local reference data and public documentation — 2026-12-20

- Replaced reference-profile, dataset and external analyzer names with consistent
  public aliases throughout documentation, source paths and validation reports.
- Moved the reference configuration files and value mappings into the ignored
  local profile store. Public builds check packaged functionality and skip tests
  that require unavailable local reference files.
- Rebuilt all four IDE packages and the CLI, and repeated the full test suite,
  settings UI smoke and extracted-package verification with the local references.

## Settings window layout and documentation — 2026-12-20

- General settings scroll within their own viewport. **Save** remains visible
  below the settings, and the window's action buttons size to their labels.
- Added layout regression checks for the normal and minimum window sizes in
  Russian/English and light/dark, including scrolling to the environment rules
  and saving through the actual button.
- Reorganized the root README around installation, features, profiles, CLI,
  building and testing, and project structure. Updated both user manuals.

## ProfileA 1.0.0 local delivery — 2026-12-18

- Consolidated the four IDE installers and the CLI at version 1.0.0.
- Completed ProfileA comment normalization and nested REPLACE formatting, including
  the explicit **Format Selected Protected Region** command.
- Verified the DatasetA and DatasetB SQL corpora and the installed VS 2022 editor
  in the documented test profile. See the [release validation](release/VALIDATION.md).

## Single-line logging and window functions — 2026-12-15

- Built VS 2022 and 2026 **0.2.17**, SSMS 20 and 22 **0.6.16** and CLI
  **0.1.0-preview.10**. Upgrade before reimporting `ProfileA.json` or
  updating project settings. Saved profiles keep their current settings.
- Added independent controls for built-in `CONCAT` calls and window functions.
  ProfileA uses `errorLogging` for `CONCAT` with `ERROR_MESSAGE()` inside `CATCH`
  and keeps eligible window functions together with `OVER (...)`. Other profiles
  retain the general layout by default. Formatting directives still apply.
- Release checks now compare all four VSIX libraries with the CLI from the
  packaged tool, including 12 compact and expanded SQL examples. See the
  [verification results](release/VALIDATION.md).

## ProfileA and ExternalAnalyzer — 2026-12-13

- Updated VS 2022 and 2026 to **0.2.16**, SSMS 20 and 22 to **0.6.15**, and
  the .NET 10 CLI to **0.1.0-preview.9**. Upgrade before reimporting the
  JSON or updating a project configuration.
- ProfileA now uses a subquery threshold of 160 and keeps 120 for
  parentheses. It adds a final `GO` for complete files and removes redundant
  parentheses in supported defaults and window expressions.
- Fixed alignment for query clauses, lists, comments and DDL. Keep separate
  comment groups apart when normalizing statement terminators.
- Added ExternalAnalyzer verification, hint review checks, SQL 150 controls and
  byte comparisons between CLI and all four adapter builds.
  See [validation results](release/VALIDATION.md).

## Consolidated local delivery of stages 1–11 (stage 12) — 2026-11-13

- Updated all four `release/` installers: VS2022/VS2026 **0.2.15** and SSMS20/
  SSMS22 **0.6.14**, including stage 11 IN/INSERT/statistics and the preview fix.
  Repacked CLI preview.8 with current shared libraries; CLI behavior, the three
  native profiles and SSMS20 installer script are unchanged. Refreshed hashes.
- Added per-package stage 11 API probes in .NET Framework x86/x64 and **36**
  query-result/profile conversions, comparing output hashes across hosts.
  All **1728 tests**, four VSIX checks, **228** formatting-profile cases,
  analysis/history/environment probes, four UI variants, installer regression
  and packaged CLI smoke passed.
- Updated installation guides, RU/EN manuals and final technical/business docs;
  stage 12's local consolidation and the twelve-stage extension roadmap are complete.
  Exact rebuilt VSIX files were not freshly installed; earlier VS2022 stage 11
  validation used another build of the same version and is recorded separately.
  Packages remain unsigned local previews, without public/stable publication.

## Query results through the clipboard (stage 11 implementation) — 2026-11-13

- Added bounded TSV parsing, clipboard-to-IN and clipboard-to-INSERT, explicit
  headers and all-text mode. Column inference preserves mixed data/leading zeros;
  strings and identifiers are escaped, ISO dates use CONVERT, INSERT splits at
  1000 rows. Active profile/project settings format the output.
- Three RU/EN menu/context commands use previews and one Undo; stale documents,
  snapshots and caret/selections are rejected. Statistics reports numeric count,
  exact sum and decimal average without editing SQL or the clipboard. No direct
  ResultsGrid access, database connection, execution or new CLI commands.
- Fixed shared transformation-preview docking and off-screen actions, with
  regressions at normal/minimum window sizes in both languages/themes.
- All **1728 tests** pass, including **59 new scenarios**, plus four UI variants
  and four VSIX checks. Installed VS2022 verified IN, INSERT selection replacement,
  single Undo, preview cancel and statistics; other hosts were not run for stage 11.
- Source versions: VS **0.2.15** / SSMS **0.6.14**. `release/` remains the verified
  stages 1–10 delivery (VS 0.2.14 / SSMS 0.6.13); RU/EN manuals and roadmap updated.

## Local delivery of stages 1–10 — 2026-11-13

- Updated all four `release/` installers: VS2022/VS2026 **0.2.14** and
  SSMS20/SSMS22 **0.6.13**, including stage 10 environment rules and dangerous-
  command checks. Repacked CLI preview.8 with current shared libraries; its
  command-line behavior is unchanged. The native profiles and SSMS20 script
  remain unchanged; SHA-256 manifests were refreshed.
- Added stage 10 probes against each extracted VSIX (x86 for SSMS20, x64 for
  the others). All **1669 tests**, four VSIX checks, **228** profile cases,
  four environment/safety probes, four UI variants, installer regression and
  packaged CLI smoke passed.
- Updated installation guides, RU/EN manuals and release/roadmap status. Exact
  rebuilt packages were not freshly installed in this pass; previous installed
  VS2022 stage 10 evidence is dated separately. Live SSMS context remains unverified.

## Environments and dangerous commands (stage 10 implementation) — 2026-11-12

- Added per-user DEV/TEST/PROD rules in General settings: literal server/database/
  document substrings, custom RGB colors, AND matching, PROD > TEST > DEV overlap
  precedence and UNKNOWN without a match. Existing settings migrate to no rules.
- New **Check Dangerous Commands** menu/context command (0x0280) checks DROP,
  TRUNCATE TABLE and UPDATE/DELETE without WHERE independently of normal analysis.
  The read-only dialog shows environment/context, a separate PROD warning, original
  positions and navigation. Parse errors and stale snapshots are rejected.
- No execution interception, tab coloring or dynamic-SQL evaluation. SSMS context
  is best effort; history shares the current-document context reader.
- Added 46 unit/integration scenarios and extended all four RU/EN/theme UI variants.
  All 1669 solution tests and four VSIX checks pass. Installed VS2022 verified PROD,
  four findings, navigation and unchanged SQL; live database context was not tested.
- Source adapter versions are VS 0.2.14 / SSMS 0.6.13. The existing `release/` files
  still contain stages 1–9; stage 10 packaging awaits a later delivery.

## Local delivery of stages 1–9 — 2026-10-31

- Updated all four `release/` installers: VS2022/VS2026 **0.2.13** and
  SSMS20/SSMS22 **0.6.12**, including completed analysis settings and close-time
  history. The fixed SSMS20 installer migrates backups outside shell discovery paths.
- CLI **0.1.0-preview.8** includes the current formatter and analysis command.
  The three native JSON profiles retain their existing settings.
- Added extracted-package analysis/history probes to the release smoke and
  packaged CLI analysis verification. All 1623 tests, four VSIX checks, 228 profile
  cases, four language/theme UI variants and the installer regression pass.
- Refreshed RU/EN installation guides, manuals, package SHA-256 manifests and
  validation. Previous installed-host feature checks are identified separately;
  fresh installation of these exact versions was not repeated. Stages 10–11 and
  the final consolidated stage 12 remain planned.
- Distributable script/profile bytes are preserved across Git checkouts so their
  manifest checksums remain valid.

## Analysis settings and close-time history (unreleased) — 2026-10-31

- Completed stage 3 settings: enable analysis, select TSQL001–TSQL005 and override
  severities in the shared RU/EN General page. Save/Cancel preserves draft semantics;
  per-user settings stay independent of formatting profiles. Explicit project
  `analysis` fields override IDE defaults; disabled analysis reports its state.
- Completed stage 9 history: save and close snapshots include untitled SQL and
  discarded edits, independent of format-on-save. Count, character and age limits
  are configurable. Optional server/database/reason fields preserve legacy JSON
  compatibility; context capture never opens a connection or stores credentials.
- Fixed close-time background-IO draining to avoid waiting for its own task collection.
  Snapshot age comparisons preserve fractional UTC timestamps.
- SSMS20 upgrades now store backups outside the shell's package search paths and
  migrate managed legacy backups that could override the installed DLL. Menu resource
  revisions are refreshed for the expanded command set.
- Added 22 unit/integration scenarios and an installer regression covering migration,
  repeated upgrades, unsafe backup paths and unmanaged folders. All 1623 solution
  tests, four RU/EN/theme UI variants and four VSIX checks pass.
- Installed-host evidence and remaining validation limits are recorded in
  [stage 3 and 9 validation](docs/development/stages-3-9-validation.md).
  Existing `release/` packages remain unchanged; consolidated delivery is stage 12.

## Development branch fixes (unreleased) — 2026-10-30

- EXEC return-code capture emits a single BEGIN/END block so IF/ELSE and WHILE
  keep control of the call. SQL transformations validate their replacement and final
  document; VALUES-to-UNION preserves delimited column aliases.
- Rename rejects reserved SQL aliases and names above 128 characters, including
  the leading @ for variables; the dialog explains the restrictions in RU/EN.
- CRUD quotes identifiers and user-defined types when needed, maps unsuitable column
  names to valid unique parameters, bounds procedure names, and rejects invalid output.
- History uses unique filenames and create-new writes, retaining snapshots saved
  within one second and keeping legacy snapshots readable.
- Added 29 regression scenarios; all 1601 tests and four VSIX package checks pass.
  Stage 3 (analysis UI settings) and stage 9 (close-time
  snapshots, discarded edits and remaining retention/context options) are explicitly
  partially complete. Updated RU/EN manuals, README and development documentation.
- Versions and distributables in release/ are unchanged; consolidated packaging and
  installed-host validation remain outstanding.

## Editor history and restore — 2026-10-25

- Local snapshot store in Core (`TSqlFormatter.Core.History`): every saved SQL document
  gets a JSON snapshot under `%USERPROFILE%\.tsqlformatter\history` (newest-100 rotation,
  1M-character per-snapshot limit). Everything is strictly local.
- Both the Visual Studio and SSMS packages advise running-document-table save events and
  write snapshots on save (SSMS support is best-effort per ADR 0005). History can be fully
  disabled with the new **Keep editor history** option on the General settings pages.
- New command in both packages: **Restore Closed Script** — a filterable dialog with a
  content preview that opens the selected snapshot in a new document. Restoring documents
  discarded without saving is not supported.

## CRUD generation from CREATE TABLE — 2026-10-25

- Generation engine in Core (`TSqlFormatter.Core.Generation`): `TableDefinitionReader` parses the first
  `CREATE TABLE` (whole document or a selection scope) into a column model with types, nullability and
  identity flags; `CrudGenerator` produces SELECT, INSERT, UPDATE, DELETE templates and an
  `usp_<Table>_Upsert` procedure stub, formatted with the active profile. IDENTITY columns are excluded
  from writable parts; WHERE clauses carry `/* TODO: key */` placeholders; the procedure lives in its own
  batch after `GO`. No live database connection is used.
- New command in both the Visual Studio and SSMS packages (SQL Formatter menu): **Generate CRUD from
  CREATE TABLE** — background parse of a buffer snapshot, before/after preview, insertion right after
  the CREATE TABLE statement in one Undo transaction.

## SQL transformations with preview — 2026-10-25

- Transformation engine in Core (`TSqlFormatter.Core.Refactoring.SqlTransformer`): the statement under an
  offset is rebuilt from a modified AST (`Sql150ScriptGenerator`) and the whole document is formatted with
  the active profile. Three transformations: single-row INSERT → UPDATE with a WHERE stub, multi-row
  VALUES → `SELECT … UNION ALL SELECT …` with column aliases, and EXEC gaining
  `DECLARE @returnCode AS INT` with return-code capture.
- New commands in both the Visual Studio and SSMS packages (SQL Formatter menu): **Convert INSERT to
  UPDATE**, **Convert VALUES to UNION ALL** and **EXEC: Capture Return Code**. Each parses on a
  background snapshot, shows a before/after preview dialog and applies the formatted document in one
  Undo transaction; unsuitable statements produce a clear message.

## Script outline and go-to-declaration — 2026-10-25

- Navigation engine in Core (`TSqlFormatter.Core.Navigation`): `ScriptOutlineBuilder`
  produces a tree of batches, modules (procedure/function/view/trigger with full names),
  statements (including nested IF/WHILE/BEGIN…END), CTEs and variable declarations;
  `SymbolLocator` finds the nearest `DECLARE` above a variable reference within its batch.
- New commands in both the Visual Studio and SSMS packages: **Script Outline** (modeless
  tree window, double-click navigates, rebuilt per invocation over a background snapshot)
  and **Go To Declaration** for the `@variable` under the caret (menu and context menu).

## Rename for variables and aliases — 2026-10-25

- Rename engine in Core (`TSqlFormatter.Core.Refactoring`): local variables are scoped to
  their batch; table aliases are scoped to the declaring query specification, covering
  `alias.Column` qualifiers and correlated references while honoring shadowing by
  same-name aliases in nested queries. Name validation for both kinds.
- New **Rename Symbol** command in both the Visual Studio and SSMS packages (menu and
  editor context menu): parses on a background snapshot, prompts for the new name with
  validation, shows a position-by-position preview and applies all replacements in one
  Undo transaction. Quoted aliases and aliases outside query specifications are not
  supported.

## SQL snippets — 2026-10-25

- Snippet engine in Core (`TSqlFormatter.Core.Snippets`): JSON snippets with `$name$`
  parameters, five built-in templates (`proc`, `try`, `tran`, `select`, `insert`) and a
  user directory `%USERPROFILE%\.tsqlformatter\snippets` created on demand; user
  snippets override built-ins by shortcut or name, invalid files are skipped.
- New **Insert Snippet** command in both the Visual Studio and SSMS packages (menu and
  editor context menu): filterable picker, insertion at the caret or over the selection
  in one Undo transaction, first `$parameter$` selected; re-running the command cycles
  to the next parameter while the buffer is unchanged. Tab navigation is not implemented.
- Core now references Newtonsoft.Json for snippet JSON parsing; the VSIX payloads are
  unchanged because the assembly was already shipped.

## Static analysis: core, CLI `--analyze` and editor commands — 2026-10-25

- Static analysis engine in Core (`TSqlFormatter.Core.Analysis`): rules TSQL001–TSQL005
  (`SELECT *`, `INSERT` without a column list, `TOP` without `ORDER BY`, `UPDATE`/`DELETE`
  without `WHERE`), per-rule disable and severity overrides, positioned diagnostics.
- CLI `--analyze` mode for stdin, one file, and recursive directories with `--exclude`:
  findings are printed as `path(line,column): TSQL00x [severity] message`; exit codes
  0 — no findings, 1 — findings, 2 — errors.
- Optional `analysis` section (`disabled`, `severity`) in `.tsqlformatter.json`
  versions 1 and 2, discovered per file like the formatting settings.
- New editor commands in both the Visual Studio and SSMS packages: **Analyze Document**
  (Tools/SQL Formatter menu and the editor context menu) underlines the findings with
  squiggle markers and opens a modeless report window that navigates to a finding on
  double-click, plus **Clear Analysis Markers**. Analysis runs on a background snapshot
  and applies markers only when the buffer is unchanged.
- VSIX command tables of both adapters gained the two commands; package versions are
  unchanged until the next release build. Installed-host validation is still pending
  (see `release/VALIDATION.md`).

## ProfileA syntax and ELSE IF fixes — 2026-10-08

- Visual Studio VSIX 0.2.12 / SSMS VSIX 0.6.11 / CLI 0.1.0-preview.7.
- Optional bracket removal and AST-based statement terminators, enabled in the
  updated ProfileA profile. Required quotes, literals, comments, formatting
  directives and selection boundaries are retained. Existing terminators stay intact.
- ELSE IF chains keep the original IF column and can remain on one line;
  truly nested IF bodies retain their indentation.
- Added bilingual settings labels/examples, regression coverage and extracted
  installer checks. Saved profiles require reimporting the updated JSON.
- Updated Russian/English manuals and all four release packages.

## Compact formatting navigation — 2026-10-06

- Visual Studio VSIX 0.2.11 / SSMS VSIX 0.6.10.
- Four bold navigation groups with one level of twelve child pages and larger
  row spacing. All scalar settings remain in sections on the right.
- Search filters pages and their detail sections, keeps compound controls
  together and chooses a corresponding SQL example.
- Updated Russian/English manuals, UI smoke coverage and release packages.

## Editor commands and settings redesign — 2026-10-05

- Visual Studio VSIX 0.2.10 / SSMS VSIX 0.6.9.
- Resolve the active document frame on each invocation, retaining editor access
  after menu/tool-window focus changes and falling back to buffer persistence.
- Two menu entries: Format Document and Settings; the same formatting command
  is placed in the SQL editor context menu and supports a configurable shortcut.
- Format only selected tokens/SQL statements, or the active document with no
  selection. Outside text is retained, and each edit remains one Undo operation.
- Two-tab profile editor with synchronized profile selection, import/export,
  save without closing, grouped options, bounded numeric inputs, SQL highlighting,
  Russian/English localization and IDE theme colors. Removed auxiliary labels.
- Updated both user manuals and installation guides. New-package validation is
  recorded separately from historical installed-host smoke results.

## Four IDE generations and release directory — 2026-10-05

- Visual Studio VSIX 0.2.9: separate packages for VS 2022 17.14 x64 and VS 2026 18.x x64.
- SSMS VSIX 0.6.8: separate packages for SSMS 20 x86 and SSMS 22 x64. The SSMS 20
  adapter compiles against SDK 15 and includes a compatibility bridge for task
  error logging. Shared formatter, settings and commands remain the same.
- Added an SSMS 20 deployment script with host/package checks and update backups;
  the legacy shell cannot use the modern VSIX Installer.
- `Build-Release.ps1` produces four installers, three converted native profiles,
  CLI preview and SHA-256 manifest in root `release/`. The previous candidate
  script invokes the same process. AGENTS.md preserves the delivery rule.
- Release build, 1238 Core + 145 golden tests, four package checks, settings UI
  smoke, CLI package smoke and 180 extracted-package profile cases passed.
  Installed-host checks and their limits are recorded in `release/VALIDATION.md`.
- Updated Russian/English user manuals and distribution installation guides.

## SQL Prompt additional object audit — 2026-10-02

- Visual Studio VSIX 0.2.7 / SSMS VSIX 0.6.6: refined ProfileA profile for
  CREATE/ALTER FUNCTION parameters, column constraints and explicit function RETURNS /
  view AS/query layout. Saved user profiles require reimporting the updated JSON.
- Added optional function parameter wrapping and column constraint alignment with
  Russian/English editor labels; new options default to inherit/false.
- Corrected bracket matching for temporal PERIOD, inline INDEX and derived table
  alias columns; JOIN boolean operators indent from ON. Function parameters now
  participate in type/default alignment.
- Read-only 2026 Git audit: 222 files from Functions/Tables/Triggers/Types/Views,
  143 exact matches, 78 stable differences and one preserved multiline-token file.
  All parse/token/idempotence checks passed. Rechecked 441 procedures: 68 exact,
  369 stable differences and four preserved; no validation failures in all 663 files.
- Both manuals and audit documentation updated. Release build, 1195 Core + 145
  golden tests, settings UI smoke and VSIX package checks passed.

## SQL Prompt ProfileA profile — 2026-10-02

- Visual Studio VSIX 0.2.6 / SSMS VSIX 0.6.5: importable native ProfileA JSON v2
  mapped from the supplied SQL Prompt exports and 16 screenshots; width 160, four
  spaces, leading commas and shared nested layout policies.
- Added optional compactness thresholds, conditional list/function/IN wrapping,
  blank-line counts, declaration/comment alignment, long SET and RESTORE MOVE/TO
  controls, independent global-variable casing and comparison/type/semicolon spacing.
  All new settings have Russian and English editor labels.
- Token-based shared layout avoids accumulating indentation on repeated formatting.
  SQL Prompt off/on regions are preserved; built-in type casing no longer changes
  schemas of user-defined types.
- Read-only audit of 441 existing procedures changed in Git during 2026: 63 exact
  layout matches, 374 stable differences, four preserved multiline-token files;
  zero parse/token/idempotence failures. Identical SQL Prompt output is not claimed.
- Both user manuals, mapping notes and reproducible audit documentation updated.
  Release builds, 1181 Core + 145 golden tests and settings UI smoke passed.

## Human-readable formatting settings — 2026-10-01

- Visual Studio VSIX 0.2.5 / SSMS VSIX 0.6.4: separate top-level SQL Formatter
  menu with formatting settings and saved profiles commands.
- Resizable shared settings window with a Russian category tree, dynamic
  search, human-labeled controls for all 1339 scalar fields, and grouped
  compound rules. Technical IDs remain available for JSON/search.
- Editable contextual SQL examples and formatted results in the same window;
  explicit Format/Ctrl+Enter for custom SQL, project overlay, cancellation
  and stale-result suppression. Preview never changes an IDE document.
- Save named configuration snapshots and choose a persistent default from
  built-in/native/user profiles. Older profile arrays remain readable;
  OK commits the draft and Cancel discards it. Editing detaches the named
  default without modifying its saved snapshot.
- Bilingual manuals updated. Unit, menu-table and standalone WinForms smoke
  checks added; installed-host verification for these new package versions
  remains separate from the previous SC-27 smoke evidence.

## Local parity candidate (SC-27) — 2026-10-01

- All 977 SQL Complete inventory paths resolved: 969 configurable native
  mappings and 8 user-approved T-SQL exclusions; zero unresolved entries.
  This is capability coverage, not byte-identical SQL Complete output.
- Final executable mapping/evidence audit, 82 new golden cases for the two
  original native alternatives, v1 regression checks and a reproducible
  time/allocated-memory guard. 1143 Core + 145 golden tests pass.
- Visual Studio VSIX 0.2.4 / SSMS VSIX 0.6.3: full settings split into
  Settings/Profiles/Preview tabs, and native preview displays LF results
  correctly without changing configured formatter line endings.
- Narrow installed-package smoke passed on VS Community 2026 18.10.2 and
  SSMS 22.10.2 x64; SSMS remains experimental LIMITED SUPPORT. CLI remains
  0.1.0-preview.6. Both user manuals and support matrices updated.
- Local candidate build/package/installed-CLI checks passed. No stable
  release, package publication or signing decision is implied.

See the [parity audit](docs/sql-complete-parity-audit.md) for exact evidence,
native-profile differences and remaining runtime limitations.

## Local release candidate — 2026-09-29

- CLI tool `TSqlFormatter.Tool` `0.1.0-preview.6`: stdin, one-file stdout,
  multi-file/directory `--check` and `--write`, `--profile`, and per-file
  `.editorconfig`/`.tsqlformatter.json` resolution.
- Visual Studio VSIX `0.2.1`: Document, Selection, Statement, option pages,
  profile import/export, opt-in formatted paste, and opt-in format-on-save.
  Diagnostic probe menu commands were removed. The three primary commands,
  Undo, save, options casing, and two open files passed an installed-IDE smoke
  test in Visual Studio Community 2026 18.10.2.
- SSMS VSIX `0.6.0`: experimental Document, Selection, Statement, and General
  options. A limited smoke matrix passed in SSMS 22.10.1 x64; other 22.x
  versions are not certified.
- Core and Configuration: supported T-SQL formatting and strict configuration
  resolution remain shared by all adapters. The regular suite has 423 Core
  tests and 62 golden tests.

See the [release-candidate guide](docs/release-candidate.md),
[Visual Studio smoke matrix](docs/visual-studio-smoke.md), and
[SSMS compatibility boundary](docs/ssms22-compatibility.md) before use.
