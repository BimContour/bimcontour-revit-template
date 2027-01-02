# Model changes and review (v0.4)

`v0.4` extends the shared operation dispatcher with preview change sets, stale-preview
protection, edit-constraint preflight, a WPF review flow, redacted local history and Revit-hosted
test fixtures.

## Preview baseline, change set and stale rejection

An operation that supports review implements the optional preview capability (`IRevitPreviewOperation`
on the platform, `IOperationPreview` in Operations.Core). During a rollback preview the dispatcher
opens the transaction and then:

1. calls `CaptureBaseline` before executing the body — target identities (Revit `UniqueId`), the
   relevant before-values, parameter presence/editability and the allowed target set;
2. executes the body inside the transaction;
3. calls `DescribeChanges` while the proposed state is still visible and before rollback. The
   normalized `OperationChangeSet` contains `Changed`, `Added`, `Deleted` and `Skipped` rows with
   stable target id, display id, target type/name, before, proposed and reason, plus explicit
   `Coverage` (`complete` / `partial`) and `Limitations`;
4. rolls back, creates an opaque `OperationPreviewTicket` (operation id, canonical input
   fingerprint, active document key, preflight fingerprint, baseline state, expiry and preview id)
   and returns it with the result. MCP stores this ticket behind the single-use approval token;
   reviewed ribbon flows pass it to commit directly.

Before committing a request that carries a ticket, the dispatcher checks in order:

- the ticket belongs to the same operation, canonical typed input and active document key;
- the ticket has not expired (same TTL as the approval store, five minutes by default);
- the operation re-reads the live model and reports **every** stale target: intervening value
  changes (`value_changed`), deletion (`element_deleted`), replacement/target-set changes
  (`target_set_changed`), removed/added parameters or changed parameter editability;
- the preflight fingerprint still matches (ownership/pinned/group/design-option/parameter state did
  not change after review).

Any mismatch returns the stable error **`stale_preview`**, `executed: false`, no transaction and no
write. It carries only stable target ids and reason codes, not raw model values. An MCP approval token
is single-use and is consumed before the freshness check, so a stale token cannot be replayed:
the caller must run a fresh preview and review it. A reviewed ribbon flow refreshes the preview
automatically and requires the user to review the refreshed rows again.

`Interpretation`: `OperationChangeSet.Coverage = partial` is expected for the reference parameter
operation: direct text-parameter changes are enumerated, while geometry and dependent elements are
not analysed. UI and MCP surface this limitation instead of claiming complete impact coverage.

## Edit-constraint preflight

An operation can implement `IPreflightOperation` / `IRevitPreflightOperation`. The dispatcher calls
`Inspect` before opening a transaction for both preview and commit and publishes the per-target
`OperationPreflightReport` with stable reason codes. The reference operation checks:

| Check | Stable reason code |
|---|---|
| Active document is a linked model | `linked_document` |
| Missing element / unsupported 64-bit id on older Revit | `element_not_found` / `invalid_element_id` |
| Pinned element | `element_pinned` |
| Element belongs to a group | `element_in_group` |
| Element is owned by a design option | `design_option` |
| Workshared element is not owned by the current user (including NotOwned) | `not_owned` |
| Ownership cannot be determined | `ownership_unknown` |
| Parameter missing | `parameter_not_found` |
| Parameter is read-only | `parameter_read_only` |
| Parameter is not a string parameter | `parameter_not_text` |

[Parameter.UserModifiable](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API-MainReference/files/html/99e14a83-f976-2465-6464-ed3f8a159000.htm)
describes interactive editing. It does not determine API write access. For writable text parameters,
the rollback preview attempts Parameter.Set and reports rejected or failed writes as skipped.

The operation never calls ownership checkout/borrow, never unpins and never ungroups. The input
`conflictPolicy` selects behaviour when at least one target is blocked:

- **`abort` (default)** — return `preflight_blocked` before any transaction; nothing is changed.
- **`skip`** — proceed with ready targets only; blocked targets appear as `skipped` with their
  reason in the preview/change set and the typed result. A direct commit is allowed for this
  explicitly chosen policy (MCP writes still always require preview + approval).
- **`review`** — a preview is allowed and lists every blocked reason; blocked targets are never
  written. A non-MCP direct commit without a preview ticket returns
  `preflight_review_required`. Committing a reviewed ticket is the explicit acknowledgement; MCP
  always follows the strict preview/approval route. If constraints change after preview the ticket
  is rejected as `stale_preview` (`preflight_changed`).

Preflight is a prediction, not a transaction guarantee: a commit can still be rejected by Revit
(for example ownership changed after preflight or a Revit failure). The dispatcher then reports the
actual `committed: false`, `rolledBack: true` and `commit_failed`, and history records
`rolled_back`, never a committed outcome. A verification failure after a successful commit reports
`verify_failed` with `committed: true` and history `verification_failed`.

## WPF review

`OperationReviewWindow` in the shared Ui project is a modeless, Fluent-themed review of the
normalized change set. It is reusable by any operation:

- summary counts for changed / added / deleted / skipped rows and a prominent incomplete-coverage
  warning with the operation's limitations; unsupported coverage is stated explicitly;
- a table with kind, display id, target, before, proposed and reason; raw values live only in the
  in-memory review (and an explicit user export);
- **Locate in Revit** verifies the active document key and stable `UniqueId` before selecting and
  showing the existing element; deleted/replaced/other-document rows are refused;
- **Export…** writes CSV or JSON through `OperationChangeSetExporter` (CSV quotes commas/quotes/newlines);
- **Recompute** after exclusions, only when the operation implements the optional excludable
  capability. The reference operation unions excluded stable ids into `excludedUniqueIds` and runs
  a fresh rollback preview; excluded targets disappear from the recomputed change set and a new
  ticket is issued;
- **Reject**, the window close button and the inherited hide-on-close behavior never call commit:
  the preview transaction was already rolled back, so the model remains unchanged. Only explicit
  **Approve** calls the dispatcher commit with the current ticket;
- if the commit reports `stale_preview`, the flow runs a fresh preview and shows its rows with a
  warning; nothing is committed and the user must explicitly approve again. Cancellation in the
  shared progress window rolls back and keeps the review open with a clear status.

The reference command uses `RevitTaskExecutor.Post` for locate, recompute and commit so Revit API
calls after the ribbon click execute in valid external-event contexts. The reference input dialog
lets the user choose `abort`, `skip` or `review`.

## Local operation history and redaction

Every shared-dispatch result (ribbon, tests and MCP) writes one redacted JSONL record to
`%PUBLIC%\Documents\<Brand>\Host\operations\operations-YYYY-MM-DD.jsonl` by default:

- `Id`, UTC timestamp, operation id, source (`ribbon` / `mcp` / `test`);
- outcome: `completed` (read-only), `previewed`, `committed`, `partially_committed`, `rolled_back`,
  `verification_failed`, `cancelled`, `refused`, `failed`, `unknown`;
- executed / committed / rolled-back / partial flags, error code;
- changed / added / deleted / skipped counts and whether the diff was known;
- verification status, duration, preview id and approval state (only `issued` / `consumed` / etc.);
- SHA-256 hashes of the document key and canonical input.

The default record contains **no raw input, output, parameter before/proposed values, token,
document path or error message**. A token is represented only by its approval state/preview id in
history and by a short fingerprint in the separate MCP audit log. MCP timeouts after execution
started append an `unknown` record with `outcome_unknown`; they are never retried automatically.
The history file is fail-open: I/O errors never change an operation result.

Retention is **30 days by default**; daily files older than the retention window are deleted on
append/prune. The history window shows the newest 200 records (the file reader supports up to 2000).
Corrupt JSONL lines are skipped independently. Plugins can host the shared operation history view;
the window contains no raw values.

## Revit-hosted fixtures and live verification

`tests/BimContour.Revit.Sample.Tests/Fixtures` provides:

- `TemporaryRevitDocument` — creates a throwaway project document, wraps actions in a transaction
  that rolls back on failure, and always closes without saving on dispose;
- `RevitElementBuilder` — deterministic levels, walls, comments/value edits, pinning and grouping;
- `RevitAssertions` — existence, absence and stored parameter value assertions with readable errors.

`OperationModelChangeTests` uses those fixtures in a running Revit test host for rollback preview,
read-back commit, intervening edit/deletion/document-switch stale rejection, pinned preflight
policies, rollback after a simulated post-preflight failure, and two open documents with MCP-source
approval. The tests never save a model; cleanup runs after failures.

Use `pwsh -File ./tooling/test-revit-live.ps1 -Revit <year>` on a licensed Windows runner. The manual
GitHub workflow `.github/workflows/revit-live.yml` runs that script on a self-hosted runner labelled
`windows, revit`. The script clearly prints `SKIPPED live Revit ...` when the requested executable
is absent. Interactive host/ribbon/WPF/hot-reload checks and the exact record format are listed in
[V0.4-LIVE-CHECKLIST.md](V0.4-LIVE-CHECKLIST.md). Core/build results must be reported separately
from live results; compile success is not live evidence.
