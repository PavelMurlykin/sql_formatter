# Installing T-SQL Formatter

Version 1.0.1, formatting-only IDE interface. Choose the package for your IDE:

| IDE | File | Extension version |
| --- | --- | --- |
| Visual Studio 2022 17.14.x, x64 | `TSqlFormatter.VS2022.vsix` | 1.0.1 |
| Visual Studio 2026 18.x, x64 | `TSqlFormatter.VS2026.vsix` | 1.0.1 |
| SSMS 20.x, x86 | `TSqlFormatter.SSMS20.vsix` + `Install-SSMS20.ps1` | 1.0.1 |
| SSMS 22.x, x64 | `TSqlFormatter.SSMS22.vsix` | 1.0.1 |

The ready-made extensions do not require the .NET 10 SDK. They target .NET Framework 4.7.2 and bundle the formatting dependencies. Update a VS 2022 version earlier than 17.14 to the 17.14 branch.

## CLI for .NET 10

From the repository root, install the local build and check a file without writing it.

```powershell
dotnet tool install TSqlFormatter.Tool --tool-path artifacts/tool-1.0.1 --source release --version 1.0.1
.\artifacts\tool-1.0.1\tsqlformat.exe .\query.sql --check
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

Select the SSMS 22 instance in the installer, then restart it. Find the **SQL Formatter** menu; Format Document is also available in the SQL editor context menu.

## New features and post-upgrade checks

In Solution Explorer, right-click a single SQL file, folder or project. Select **Format this file**, **Format all files in this folder** or **Format all files in this project**. Folder and project commands format SQL recursively. Closed files are saved with their original Unicode encoding; open documents are edited with Undo support and require saving. The completion report lists successes and errors. See the [user manual](../docs/user-manual.en.md#vs-and-ssms-formatting-from-solution-explorer) for details.

In the extension menu, use **Format Document** and **Settings…**. The SQL editor context menu contains **Format Document**. The settings window has two tabs, **General** (profile settings) and **Formatting**. Open a test SQL file, format it, and verify that Undo restores the original text.

The implementation and stored settings of the other editor tools are retained; their commands and controls are hidden in version 1.0.1. Local history continues according to its stored preference.

## Profiles

Choose a built-in style (for example **Standard**, **Compact** or **Expanded**) or customize
your own. Profiles can be exchanged as native JSON v1/v2 files.
The current build also imports and exports complete JSON v2 profiles containing
`materializedDefaults`. Use this build when opening profiles with that field.

Open **SQL Formatter → Settings… → General** (in Visual Studio open **Extensions** first), click **Import profile…**, select a file, check its name and click **Save**. Repeat for each profile. Select the active profile on either tab. **Format Document** formats the selection, or the whole active `.sql` without a selection; it also appears in the editor context menu. On **General**, press the desired shortcut in its field and save it. The window follows the IDE UI language and theme.

On **Formatting**, the tree contains four bold groups and twelve pages at one child level. Edit details on the right; search narrows pages and their parameter sections.

Under **Formatting → Global → Basics → SQL syntax**, enable optional syntax
normalization rules such as final `GO` for complete files and removal of supported
redundant parentheses. **Single-line functions** contains independent options
for `CONCAT` and window functions. Optional comment rules control whitespace,
groups, dividers and decoration. Nested REPLACE can be fitted to the configured
line width. Ordinary formatting preserves protected regions. The
[manual](../docs/user-manual.en.md) explains the individual rules and limits.

When importing settings created with a newer version, update the extension or
CLI to a compatible version. Saved settings are updated when you save or replace
the corresponding profile. If the project requires UTF-8
with a BOM, check for `charset = utf-8-bom` and `end_of_line = crlf` in the
`[*.sql]` section of `.editorconfig`. The CLI honors `charset` when writing UTF-8.

The nearest `.tsqlformatter.json` overrides the selected IDE profile. For project settings, export your settings as native JSON under that name beside your SQL files, backing up existing configuration first.

[Validation results](VALIDATION.md), [English manual](../docs/user-manual.en.md), [русская инструкция установки](README.ru.md). `release-manifest.json` records package and configuration SHA-256 values. The CLI package `TSqlFormatter.Tool.1.0.1.nupkg` requires the .NET 10 Runtime.
