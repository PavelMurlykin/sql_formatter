# Formatting requirements snapshot

`profile-values.tsv` is an immutable, deterministic audit snapshot containing
option identifiers, `PropertyValue` and `SubOptions` membership, and
Boolean/integer values. `coverage.tsv` assigns each path to an implementation stage
and an explicit status (`pending_semantics`, `covered`, or `not_applicable`).

The normalized `profile-values.tsv` has SHA-256
`51FC02E8E1AD6CB0487AA4B419BC543560DD2A4D93A7F73B03ED904581B66829`.
CI pins this digest so values cannot drift without an explicit review.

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

Regular CI tests validate the committed snapshot, ledger, and 20-category
`corpus.tsv`. Each corpus entry is a minimal T-SQL example for a formatting
category. Additional golden tests check specific formatting behavior.
