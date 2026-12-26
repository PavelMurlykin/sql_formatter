# Settings validation — 1.0.2, 2026-12-26

The four standalone WinForms variants passed with English and Russian labels
in light and dark themes. The command-table tests check the default Shift+Alt+F
binding and the result grid submenu. See [release validation](../release/VALIDATION.md)
for checks inside SSMS.

## Restored editor features — 1.0.1, 2026-12-22

General, Formatting and Analysis are visible in the shared settings window again.
The smoke test checks the three localized tabs, all twelve formatting pages, profile
persistence, analysis rules, history, environment rules and palette-based colors.
The command-table tests verify the restored editor menu placements and that Settings
is the sole command in the final, separately ordered menu group.
All four RU/EN × light/dark standalone WinForms variants passed.
The installed-host menus and settings have not been retested for this build.

## Formatting-only settings validation — 1.0.1, 2026-12-21 (historical)

The public settings window has exactly two tabs, General and Formatting. General
contains the formatting shortcut, active profile, profile name, import/export and
Save. Formatting retains its twelve pages, search and SQL preview. The smoke
checks that analysis, history and environment controls are absent from this window,
that profile changes save and reload, and that all controls fit at normal and minimum sizes.

The analysis, history and environment controls are exercised separately in an
explicitly constructed internal test window. Its screenshots have the `retained-`
prefix; the public captures are `*-general.png` and `*-formatting.png`.
All four RU/EN × light/dark variants passed. Actual installed-host menus and
settings-window rendering have not been retested for 1.0.1.

## Settings layout validation — 2026-12-20

General and Analysis have auto-sized content in separate scroll viewports.
Save stays in a fixed footer on each tab. The window actions have a separate
layout row, and all settings action buttons share the same font and sizing.
Formatting fields wrap long labels and use a scrollable auto-sized content panel.

All four RU/EN × light/dark standalone WinForms smoke scenarios passed. The
layout regression checks the normal 1280 × 860 and minimum 1000 × 680 window
sizes. It verifies the complete bounds of Save at both ends of the scroll range,
its fixed position while scrolling, and the visibility of both environment rule
buttons and both dialog actions. It checks all twelve Formatting pages for label
height and horizontal bounds, and scrolls to the last field on every page.
It also verifies the tab order, analysis settings and Save on the Analysis tab,
environment sort order, INT/PREPROD selection, the color palette button, default
and custom colors, and saved/unsaved settings behavior.

Screenshots are in `artifacts/settings-ui/`. The test uses
the shared controls in an isolated WinForms window. Installed IDE and display
DPI checks for this revision remain pending.

## Stage 11 validation — 2026-11-13

Stage 11 release packages: VS **0.2.15** / SSMS **0.6.14**, **1728 tests**.
All four RU/EN × light/dark UI variants pass: TSV header/text defaults and edits,
table-name validation/localization, stale-error clearing, read-only statistics,
and shared transformation-preview layout at normal/minimum sizes. The first
SQL line and both action buttons remain visible. Native VS2022 also confirmed
IN/INSERT, one Undo, preview cancel and statistics; see
[stage 11 evidence](development/stage-11-validation.md). The new release pipeline
reran all four standalone variants; it did not repeat the native IDE check.
`release/` now contains stages 1–11; see [current delivery validation](../release/VALIDATION.md).

Current pipeline log: `artifacts/release-stage11-2026-11-13/build-release.log`;
implementation log: `artifacts/stage11/ui.log`; captures: `artifacts/settings-ui/*-tsv-*.png`.

## Stage 10 release snapshot — 2026-11-13

Stage 10 release packages: Visual Studio 0.2.14 / SSMS 0.6.13. The release pipeline
reran all four standalone UI variants on 2026-11-13. Release build has
zero warnings/errors and all 1669 solution tests pass. RU/EN × light/dark smoke
passes for the environment rules grid: add/remove, columns/labels, persistence,
reload, unsaved isolation and empty-rule validation. Existing analysis/history/
profiles/navigation/preview scenarios still pass.

All four variants also check the safety dialog's context label, configured RGB
and foreground contrast, independent PROD warning, ordered findings and navigation.
An unknown environment with a parse error shows an incomplete check. English dark
and Russian light safety captures were visually inspected during the 2026-11-12
implementation check; there are no UI changes in this packaging pass. See
[stage 10 evidence](development/stage-10-validation.md) for installed VS2022 results
and the limits of the other hosts/live connection context. The 2026-11-13
`release/` delivery now includes stage 10; see [release validation](../release/VALIDATION.md)
for the new packaging pass and current automated results.

Current log: `artifacts/release-2026-11-13/build-release.log`; implementation log:
`artifacts/stage10/ui.log`; captures: `artifacts/settings-ui/*-safety-prod.png`.

---

## Previous settings validation — 2026-10-31

Packages: Visual Studio 0.2.13 / SSMS 0.6.12. The Release pipeline passed with
zero warnings/errors and 1623 solution tests. All RU/EN × light/dark WinForms
scenarios passed, including analysis/history control binding, settings round trip,
project-independent saved drafts and unsaved-change isolation. Profile, shortcut,
search/detail and SQL preview checks continue to pass.

The four extracted VSIX libraries also passed analysis/history feature probes and
228 profile/SQL cases. This is separate from fresh installation in an IDE, which
was not repeated for these package versions. Previous installed-host checks of
the stage 3/9 implementation and their limits are linked from
[release validation](../release/VALIDATION.md).

Current log: `artifacts/release-2026-10-31/build-release.log`; screenshots:
`artifacts/settings-ui/`. Reproduce with `scripts/Build-Release.ps1 -SkipRestore`
after restoring dependencies, or `scripts/Verify-SettingsUi.ps1 -SkipRestore`.

---

## Historical settings validation — 2026-10-08

Packages: Visual Studio 0.2.12 / SSMS 0.6.11. Release build: zero warnings/errors;
1282 Core + 145 golden = 1427 tests. The standalone Windows settings scenarios
pass in ru/en × light/dark. New SQL syntax settings share the Basics page;
the tree retains four bold groups and twelve pages at one child level. New
syntax and IF examples use the shared token highlighter and localized labels.
The scenarios also cover profiles, drafts, save without closing, search/detail
sections, shortcut capture, numeric limits and SQL preview editing.

Screenshots: `artifacts/settings-ui/`; ru/light Formatting and en/dark details
were visually inspected. Pipeline log: `artifacts/profile-a-release-build.log`.
The four VSIX libraries passed 228 profile/SQL checks. Installing/running the
new adapters inside Visual Studio or SSMS was not part of this pass; see
[current release validation](../release/VALIDATION.md).

Run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Verify-SettingsUi.ps1 -SkipRestore`
after restore, or the full `scripts/Build-Release.ps1` pipeline.

---

The following records describe previous versions.

## Historical compact settings navigation — 2026-10-06

Current packages: Visual Studio 0.2.11 / SSMS 0.6.10. Release build has no warnings
or errors; 1248 Core and 145 golden tests pass. Both menu tables contain exactly
two commands and reuse formatting in the editor context menu.

The standalone Windows WinForms smoke runs in Russian and English with light
and dark palettes. It verifies four bold groups, twelve pages with one child
level, increased spacing, access to every field on combined pages and matching
right-pane sections during search. A matching automatic SQL example is checked
in both themes; color-only RichEdit events must not mark it as user-edited.
It also verifies General/Formatting tab order,
shared indent controls and the ten-space limit, profile switching and persistence,
save without closing, retained unsaved drafts, shortcut field capture,
SQL token highlighting, stale-output clearing, custom/invalid SQL and minimum size.
Screenshots of both tabs and a combined detail page for all four variants are
in `artifacts/settings-ui/`; the formatting and detail screenshots were inspected.
Full release pipeline log: `artifacts/compact-navigation-release.log`.

Run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Verify-SettingsUi.ps1 -SkipRestore`
after restore, or use the full `scripts/Build-Release.ps1` pipeline.
Installed-host behavior of this version remains unverified. See
[the current release validation](../release/VALIDATION.md) for the distinction,
package checks, logs and remaining VS 2022 host scenarios.

Implementation follows the SDK command/culture/theme interfaces; see Microsoft's
[command naming guidance](https://devblogs.microsoft.com/visualstudio/improve-the-commands-in-your-extensions/)
and [keyboard customization](https://learn.microsoft.com/en-us/visualstudio/ide/identifying-and-customizing-keyboard-shortcuts-in-visual-studio).

---

The following is historical evidence for older versions and the former UI.

## Formatting settings UI redesign — 2026-10-01

Packages: Visual Studio 0.2.5 / SSMS 0.6.4. CLI formatting and JSON rule IDs
are unchanged. This work is separate from the completed SC-27 parity audit.

## Automated evidence

Debug and Release builds pass with no warnings. Both test configurations pass
1154 Core tests and 145 golden tests (1299 total); the separate shared-control
smoke also passes. The release-candidate pipeline verified both VSIX packages,
CLI packaging/install/stdin smoke and generated checksums in the Git-ignored
`artifacts/settings-ui-candidate-final/` directory. Native profile artifacts and
all 82 parity golden cases remain reproducible without regeneration.

- Catalog coverage tests visit all 1339 scalar fields in Russian and English,
  every category path, choice and dependency description. Missing vocabulary
  entries fail rather than fall back to technical camelCase labels.
- Search tests cover Russian multi-word category/name queries, case folding,
  technical-key aliases, no matches and grouped compound-rule members.
- Every distinct bundled SQL example parses and produces a Core preview.
- Profile tests cover legacy array migration, built-in/native/user defaults,
  case-insensitive selection, persistence, name collisions, replacement,
  independent drafts and rejection of malformed/unknown defaults.
- Both VSCT tables are checked for a top-level SQL Formatter menu and settings
  / profiles commands; both actual VSIX projects compile those menu resources.
- `scripts/Verify-SettingsUi.ps1` builds and runs the real shared controls in a
  separate WinForms host on Windows. It exercises initial tree/preview,
  compound numeric edits, dynamic filtering, custom SQL formatting, retained
  custom SQL after navigation, stale-output clearing, saving a profile,
  selecting/persisting its default, detaching it on edit, invalid SQL and
  minimum window sizing. It does not automate external IDE windows or persist
  user settings. Use `-RestoreSource C:\path\to\nuget-cache` offline.
- For visual inspection, launch
  `tests/TSqlFormatter.SettingsUiSmoke/bin/Release/net472/TSqlFormatter.SettingsUiSmoke.exe`
  after building it. No arguments opens an isolated draft; `--verify` runs
  automated checks and exits. This host is not an IDE persistence test.

## Remaining installed-host checks

The prior installed-package smoke applies only to VS 0.2.4 / SSMS 0.6.3;
it does not certify the redesigned window in the new packages. Windows
Computer Use launch approval timed out during this run; no visual result is
claimed from that attempt. Automated control checks and builds passed.

After updating the appropriate VSIX and restarting each IDE, check:

1. SQL Formatter is a separate menu in the main menu bar. Settings and saved
   profiles open the same owned, resizable modal window on the intended tab.
2. Search `EXEC вертикально`; change a choice and a compound indentation rule,
   inspect labels and layout at normal/minimum size and the host's display DPI.
3. Enter SQL, insert a newline with Enter, format with Ctrl+Enter, switch rules
   and restore the bundled example; no active IDE document should change.
4. Save a disposable named profile, select it by default and accept with OK.
   Reopen settings/restart IDE, confirm persistence and Document formatting.
5. Edit settings and profile selection, then Cancel; reopening must restore
   the previous applied state. Import/export native JSON; test overwrite
   confirmation separately from draft cancellation.
6. Confirm project overrides and document Undo retain their existing behavior.

Do not connect to a server or execute SQL for these checks. If SSMS opens a
Connect/authentication dialog, the user must dismiss it manually.
