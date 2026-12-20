# Native JSON configuration

Formatting settings can be imported and exported as native JSON v1/v2 files.
Use a compatible IDE extension or CLI version for the configuration keys you
select.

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
