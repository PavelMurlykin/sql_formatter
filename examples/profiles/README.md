# Native import profiles

Use the JSON files in [release/](../../release/) with the corresponding
[installers](../../release/README.en.md). The release builder copies the native
profiles from this directory. A development profile can contain new keys that
an earlier VSIX or CLI does not recognize.

`ProfileA.json` is a native v2 profile derived from the supplied SQL Prompt
exports and settings screenshots. It uses width 160, four spaces, leading
commas and compact thresholds of 120 for parentheses and 160 for subqueries.
The source build enables 19 additional syntax switches and comment whitespace
normalization. See the [user manual](../../docs/user-manual.en.md) for the
individual controls. Existing saved profiles keep their settings. Import the
JSON on the Profiles page and save a separate copy to compare it with your
current profile. Explicit project settings take precedence.

For the original mapping and examples see the [mapping notes](../../docs/sql-prompt-profile-a-profile.md)
and [corpus audit](../../docs/sql-prompt-profile-a-additional-validation.md).

### Checking the development profile

After building the Release CLI, run the following command on Windows with
PowerShell 7.3 or later and the VS 2022 ExternalAnalyzer adapter available.

```powershell
pwsh -NoProfile -File tests/ProfileAProfile.Tests.ps1
```

The test uses copies of SQL fixtures. It checks the full profile, each of
the 20 individual switches disabled in turn, and four combinations of
comment alignment. The combined ExternalAnalyzer report includes intentional
warnings for the negative controls. The test only succeeds if those warnings
match the expected rule IDs and counts and the full profile has no errors or
warnings. Pass `-VsExtension` to select the adapter directory when several
installations exist.

### SQL Complete profiles

`ProfileB.json` and `ProfileC.json` are working JSON v2 profiles
prepared from the supplied SQL Complete exports. Each contains 573 native rules; install
Visual Studio 0.2.8 or SSMS 0.6.7 before importing. Import each file on Profiles, save it
under its name, and optionally select it as the default. Project configuration takes
precedence. Both choose width 120, four spaces and CRLF because the exports do not include
these general editor settings. New relativeSpaces/absoluteSpaces offsets are literal
spaces; legacy offsets retain their indent-level units. Both source exports select trailing commas; ProfileB uses vertical SELECT columns and ProfileC
automatic list layout. The mapping preserves source values and explicitly
marks unverified numeric modes/Style as native approximations. This does not certify
SQL Complete output parity or add a generic XML importer. See the
[working mapping](sql-complete-working-mapping.tsv) and
[project audit and generation commands](../../docs/sql-complete-working-profiles.md).

The following SC-26 artifacts remain historical native alternatives; their immutable
source snapshot and coverage ledger are unchanged by the working-profile exporter.

`ReadableVertical.json` and `CompactQueries.json` are original formatter presets, **not conversions of ProfileB or ProfileC** and not promises of identical output. ReadableVertical uses width 100, vertical lists, supported alignment and explicit module boundaries. CompactQueries uses width 120, inline lists and margin-based query compactness; it does not flatten all procedural code. Both retain the Core's safe-layout limitations. Import either file on the IDE's All settings page or copy it to a project's `.tsqlformatter.json` after checking/backing up any existing file. CLI discovers that configuration normally; preset names are not new `--profile` IDs.

The XML profiles are user-supplied requirements references. They are not distributed here. Their normalized, hash-checked snapshot records the union of all 977 scalar paths (577 groups), including the 5 fields absent from ProfileB. Numeric XML modes and Style values have no verified control-output oracle; the SC-26 alternative export therefore takes the explicit fallback instead of shipping a speculative XML converter. That alternative exporter does not interpret numeric modes. This is a technical decision, not a determination of third-party licensing rights.

`sql-complete-correspondence.tsv` gives **one row per original path**, its original type and exact ProfileB/ProfileC values, coverage status, native setting, effective value of each native alternative, explicit decision, test evidence and documented native semantics. Older mappings may include a member or `:kind:default` metadata. For compound rules a whole native object is shown when the ledger maps to its root; it is not an interpretation of XML Style. `native_alternative_not_xml_conversion` always means “choose/configure the native equivalent yourself”, not “the original value was converted”. Only the 8 already user-approved Subquery OptionHints paths are excluded. All 969 applicable correspondences remain implemented and editable.

From the repository root, with PowerShell 7 and dependencies restored:

```powershell
pwsh -NoProfile -File scripts/Export-NativeProfileAlternatives.ps1
```

The default command checks reproducibility and writes nothing. `-Write` regenerates only these three generated artifacts from the immutable snapshot, coverage ledger and native preset definitions. Neither command reads XML, executes SQL, modifies the snapshot/ledger, nor publishes anything. Tests verify every report row, JSON round trips and both native alternatives over all 20 categories. SC-27 adds 82 golden cases, performance checks and narrow installed-IDE checks; see the [final audit](../../docs/sql-complete-parity-audit.md) for evidence and limitations. Unspecified boundaries/indents retain defaults: these presets do not universally flatten or stack every SQL form.
