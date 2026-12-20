# Formatting requirements snapshot

The local `local/profiles/source/profile-values.tsv` is an immutable, deterministic audit snapshot containing
option identifiers, `PropertyValue` and `SubOptions` membership, and
Boolean/integer values. `coverage.tsv` assigns each path to an implementation stage
and an explicit status (`pending_semantics`, `covered`, or `not_applicable`).

The normalized `profile-values.tsv` has SHA-256
`512194DAB1AF81E18C2CABB7D6D8A7FD6395C1CF577FDFED73B97F10C68E5DFC`.
The local snapshot tests pin this digest so values cannot drift without an explicit review.

The two value columns contain reference values. `-` indicates an absent field.
In the coverage ledger, `NativeSetting`, `Evidence`, and `Semantics` are `-`
until the assigned stage establishes the meaning and implements and tests a
corresponding native option. Mark a setting as `covered` only when it influences
output for an applicable example. `not_applicable` requires evidence that the
corresponding T-SQL form is invalid and an explicit user decision. Its
`NativeSetting` remains `-`. The eight SC-12 `Subquery_OptionHints_*` paths have
this classification because `OPTION (...)` is invalid inside scalar or derived
subqueries and CTE definitions.

The inventory synchronization script checks source hashes, expected XML
structure and values, duplicate names, counts, and any mismatch in the snapshot
or coverage ledger. Its `-Write` mode initializes the files only when the ledger
does not yet exist.

Regular CI tests validate the public ledger and 20-category `corpus.tsv`. Each
corpus entry is a minimal T-SQL example for a formatting category. When the
complete local reference set is available, additional tests validate the
snapshot and its correspondence to the ledger. Golden tests check specific
formatting behavior.
