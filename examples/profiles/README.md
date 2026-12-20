# Native JSON configuration

Formatting settings can be imported and exported as native JSON v1/v2 files.
Use a compatible IDE extension or CLI version for the configuration keys you
select.

## Local reference data

Reference profiles, derived mappings and source snapshots are stored locally in
`local/profiles/source/`, which is excluded from Git. Public reports and test
inputs use the aliases `ProfileA`, `ProfileB` and `ProfileC`. Set the local
identity mapping in `local/name-mapping.md` separately from the repository.
The original files are kept in `local/profiles/original/`.

The prepared complete import files are held locally in `local/profiles/final/`.
They use the full JSON v2 rule catalog and require a build that supports
`materializedDefaults`.

The test projects run normally without these files and report reference-dependent
tests as skipped. With the complete local reference set present, the same test
commands run all cases. To compare extracted packages with the local references,
run `scripts/Verify-ReleaseProfiles.ps1` after building the release. The optional
external analyzer integration uses `local/integration/Analyzer.ps1`.

## IDE

1. Open **SQL Formatter → Settings… → General**.
2. Select a built-in style, or click **Import profile…** to load your own JSON file.
3. Edit the formatting rules, choose a profile name, and click **Save**.
4. Use **Export profile…** to save the current settings to JSON.

## Project and CLI

Export the settings as `.tsqlformatter.json` in the SQL directory or a parent
project directory. Back up any existing configuration before replacing it.
The nearest JSON file overrides the supported `.editorconfig` properties and
the default formatting settings by field.

The CLI supports the built-in IDs `Default`, `Compact` and `Expanded` through
`--profile`. Project-specific settings are loaded from `.tsqlformatter.json`.

See the [English user manual](../../docs/user-manual.en.md#json-configuration)
and [Russian user manual](../../docs/user-manual.ru.md) for rule descriptions,
supported values and precedence. Installation instructions are available in
[English](../../release/README.en.md) and [Russian](../../release/README.ru.md).
