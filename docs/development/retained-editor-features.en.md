# Retained editor features — development reference

These workflows describe version 1.0.0 and are retained for implementation and regression testing. Version 1.0.1 hides their commands and settings from the IDE interface. The feature implementations and stored settings remain in the application.

## VS and SSMS: static SQL analysis

**Analyze Document** is available for the active `.sql` tab, including its editor context menu. It analyzes a background snapshot, underlines findings and opens a modeless report with code, severity and location; double-click or Enter navigates to a finding. **Clear Analysis Markers** removes the markers and closes the report. Analysis runs only on command, does not modify SQL or files, and does not connect to a server.

**Settings… → Analysis** provides the analysis switch, checkboxes for the five rules `TSQL001`–`TSQL005`, and each rule's severity: Default, Info, Warning or Error. UPDATE/DELETE without WHERE default to Error; the other rules default to Warning. Use **Save** or **Save and close**; closing without saving discards edits. Disabled analysis explicitly reports that it is disabled and clears the previous report rather than claiming the SQL is issue-free.

These per-user IDE settings are separate from formatting profiles: switching, importing or exporting a profile does not change them. The nearest `.tsqlformatter.json` overrides explicitly supplied `analysis` fields over IDE defaults: `enabled` is the overall switch, `disabled` replaces the complete list of disabled rules, and `severity` overrides individual severities. Missing fields retain IDE defaults; `disabled: []` enables all rules. Example for configuration version 1 or 2:

```json
{"version":2,"analysis":{"enabled":true,"disabled":["TSQL003"],"severity":{"TSQL004":"warning"}}}
```

The CLI uses the same section but does not read IDE settings: without configuration it uses built-in defaults. `analysis.enabled: false` disables rules; syntax and configuration errors still return exit code 2 in the CLI. With editor analysis enabled, a parse error leaves no markers. Installed-host evidence and limitations are recorded in the [stage 3 and 9 validation](stages-3-9-validation.md).

## VS and SSMS: SQL snippets

**Insert Snippet** is available in the SQL Formatter menu and the editor context menu for the active `.sql` tab. The dialog filters by shortcut, name and description; Enter or double-click inserts the template at the caret (a nonempty selection is replaced). Insertion is one Undo transaction.

Template parameters are written as `$name$`: after insertion the first parameter is selected, and re-running the command jumps to the next parameter in a cycle while the text stays unchanged. Separate Tab navigation between parameters is not implemented yet.

Built-in snippets: `proc` (stored procedure template with TRY/CATCH), `try`, `tran` (transaction with rollback and a conditional commit), `select` (query with JOIN) and `insert`. Put your own snippets as JSON files into `%USERPROFILE%\.tsqlformatter\snippets` (the directory is created on demand): each file is an object or an array of objects with `name`, `shortcut` (optional, no whitespace), `description` and `body` fields. A user snippet with the same shortcut or name replaces the built-in one; changes are picked up on the next command invocation without restarting the IDE; invalid files are skipped.

```json
{
  "name": "Audit query",
  "shortcut": "audit",
  "description": "Last audit rows",
  "body": "SELECT TOP (100) $columns$\nFROM dbo.Audit\nORDER BY Id DESC;"
}
```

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

SSMS integration remains experimental. Tested generations, close scenarios and context limitations are listed in the [stage 3 and 9 validation](stages-3-9-validation.md).

## VS and SSMS: environments and dangerous commands

Stage 10 is included in the ready-made `release/` packages dated 2026-12-21:
VS VSIX 1.0.0 / SSMS 1.0.0. Install the package matching your IDE generation
and restart the IDE; these features do not require a source build. Package
contents and actual checks are recorded in [release validation](../../release/VALIDATION.md).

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
[stage 10 validation](stage-10-validation.md).

## VS and SSMS: query results through the clipboard

Stage 11 is included in the ready-made `release/` packages dated 2026-12-21:
**VS 1.0.0 / SSMS 1.0.0**, stages 1–11. Install the VSIX for your IDE generation
and restart the IDE; use the bundled installer script for SSMS20. A source build
is unnecessary. [Package validation](../../release/VALIDATION.md) is separate from
[the VS2022 implementation check](stage-11-validation.md).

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
(28–29 significant digits). With no numbers, sum is 0 and average is undefined.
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

## Explicit formatting of protected regions

Ordinary formatting preserves
`-- SQL Prompt formatting off/on` regions. To format a region explicitly,
select both directive lines of one region containing a REPLACE chain in
RETURN and open **SQL Formatter → Format Selected Protected Region**.
Review the comparison and click **Apply**. The command keeps both
directives and adds a single RETURN terminator if `syntax.addSemicolons`
is enabled. The editor records one undoable edit. Partial, nested or
unclosed regions require correcting the selection or the directive pair.
