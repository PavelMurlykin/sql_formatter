# Project delivery rules

- Save distributable installers in the repository-root `release/` directory. Keep private reference profiles and mappings only in the ignored `local/` directory. Keep build intermediates and diagnostic logs in `artifacts/` or the usual `bin/` and `obj/` directories.
- When preparing a release, include separate packages for the supported Visual Studio and SSMS generations, installation instructions, and verification results. Use public aliases for private reference data in documentation and reports. Run local profile checks when the complete local set is available. Never claim installed-host validation from a successful build alone.
- Keep the Russian and English user manuals consistent with shipped behavior.
