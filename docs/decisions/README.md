# Decision records

Why the code is the way it is. Each file records one decision — its context, the options considered, what
was chosen and the consequences — so that months later the reasoning is still available without the
pull request, the issue thread or the session that produced it.

A record explains the *why*. What holds today — formats, limits, error behavior, guarantees — is written down
once in the [area document](../areas/README.md) of the record's area, and the record links to it.
`docs/ARCHITECTURE.md` describes how the parts fit together. When a decision changes the architecture,
`ARCHITECTURE.md` is updated as well and links the record.

## Rules

- One decision per file: `NNNN-short-title.md` (four digits, next free number), created from
  [`_template.md`](_template.md). In the index row and in a `Superseded by NNNN` status the number may be
  written as a link, `[NNNN](NNNN-short-title.md)`.
- **The record states the decision in one to three sentences and does not restate behavior.** Context,
  *Options considered* and *Consequences* carry the reasoning; the rules of the resulting behavior (values,
  formats, limits, error texts) belong in the area document and are linked from the record.
- The `Area:` field names the record's area as listed in [`docs/areas/README.md`](../areas/README.md), or `—`
  for a record about the process or about no area. Once areas are defined, every record needs the field. For a
  released record it is part of the content: it changes only through a new record. A released record without
  the field gets its area from an `## Area assignment` table (`| Record | Area |`) in a new record; the
  released record itself stays unedited.
- Written by the squad Lead (see [`.claude/agents/squad-lead.md`](../../.claude/agents/squad-lead.md));
  anyone may add one for a change made outside the squad.
- The squad's own process decisions are no records: they stand in [`process.md`](process.md), whose introduction
  says how they change.
- Committed together with the change it explains.
- **Released or not decides how a record changes.** A record is *released* once the commit that added it is
  contained in a release tag (`v*`; check with `git tag --contains <commit>`, the commit is
  `git log --diff-filter=A --format=%H -- <file>`). Until the first release nothing is released.
- A record that is **not yet released** is edited in place, in the pull request that changes the decision
  (status stays `Proposed` or `Accepted`). Its history is Git and the pull request; there is no
  `Superseded by` chain for it. A record that no longer applies is deleted (numbers are never reused, gaps are
  fine) together with its index row and every link to it.
- A **released** record is **append-only**: it is never rewritten. A changed decision gets a new record that
  names the old one under *Supersedes*, and the old record's status becomes `Superseded by NNNN` (the only
  edit allowed). `Superseded by` is therefore only ever set on a released record.
- A **wording-only edit** of a released record (an internal host name or path taken out) needs the Product
  Manager's approval and changes words inside lines only, no line added or removed; every commit that makes it
  carries a `Wording-only edit: <reason>` line in its message, and so does the pull request's description, which
  becomes the squash commit on `main` (without it every later check of the record fails there); `decision-check.py`
  reports it.
- A new record that **amends** a released record without superseding it names the older one under
  *Supersedes* and says there, in one sentence, what it amends. The older record is **not edited** — not even
  with a pointer; a reader of the older record finds the amendment through the index and the new record.
- **One record per decision that has lasting weight — not one per pull request, and not one per topic.** Not for
  routine changes: a record is needed when a choice between real alternatives was made that shapes the
  architecture or behavior, a trade-off or limitation was accepted, or a documented guarantee was touched.
  Before adding a record, look for an unreleased record of the same decision and extend it instead (a changed
  option, a new consequence); another decision on a topic that already has a record gets a record of its own,
  which links the other. A review finding that was deliberately not fixed, a follow-up split, or a dependency
  change gets its own record only if it touches a guarantee or the architecture; otherwise it belongs in the pull
  request description or the follow-up issue, or as a sentence in the record of the decision it concerns.
- **Size.** A record that an extension would take past `RECORD_MAX_WORDS` words or `RECORD_MAX_OPTIONS` options
  (`.squad/tools/squad_settings.py`) holds more than one decision and is split instead: one record per decision,
  each with its own context, options and consequences. An unreleased record keeps its number for one of them, the
  others take the next free numbers with their index rows, and every link to it points at the record of its
  decision; a released record is never split.
- `.squad/tools/decision-check.py` (also run by `config-check.py` and the CI job `decision-records`) checks the
  index, the links between records and that no released record was changed, and warns about an unreleased record past
  the size limits and an area document past `AREA_MAX_WORDS`, naming the split.

## Index

<!-- project:begin index -->
| #    | Title | Status | Date |
| ---- | ----- | ------ | ---- |
| [0001](0001-storage-start-up-problems-end-the-service.md) | Storage start-up problems end the service | Accepted | 2026-12-09 |
| [0002](0002-invalid-observability-settings-skip-the-signal.md) | Invalid observability settings skip the signal | Accepted | 2026-12-09 |
| [0003](0003-web-host-exports-only-its-http-instrumentation.md) | The web host exports only its HTTP instrumentation | Accepted | 2026-12-09 |
| [0004](0004-session-list-cache-keyed-by-a-change-counter.md) | The session list is cached in HybridCache under a change counter | Accepted | 2026-12-09 |
| [0005](0005-cleared-live-positions-are-sent-as-null.md) | A cleared live positions snapshot is sent as null | Accepted | 2026-12-09 |
| [0006](0006-raw-packet-logging-only-in-the-container.md) | Raw packet logging runs only in the container | Accepted | 2026-12-09 |
| [0007](0007-packets-of-unsupported-game-versions-are-ignored.md) | Packets of unsupported game versions are ignored before session tracking | Accepted | 2026-12-09 |
| [0008](0008-time-trial-processor-removed.md) | Time trial sessions stay unrecorded and the time trial processor is removed | Accepted | 2026-12-09 |
| [0009](0009-sessions-on-unknown-tracks-are-not-recorded.md) | Sessions on unknown tracks are not recorded | Accepted | 2026-12-09 |
| [0010](0010-held-back-packets-are-released-by-the-next-session.md) | Packets held back after a session end are released by the next session | Accepted | 2026-12-09 |
| [0011](0011-the-session-code-stays-unpublished.md) | The session code of a stored session stays unpublished | Accepted | 2026-12-10 |
| [0012](0012-deleting-a-session-empties-its-championship-slots.md) | Deleting a session empties its championship slots in one transaction | Accepted | 2026-12-10 |
| [0013](0013-one-sprint-race-rule-for-every-session-endpoint.md) | One sprint race rule over the finished sessions for every session endpoint | Accepted | 2026-12-10 |
| [0014](0014-time-table-drops-the-fields-it-never-filled.md) | The session time table drops the fields it never filled | Accepted | 2026-12-10 |
| [0015](0015-the-newest-running-championship-receives-sessions.md) | The newest running championship of a game version receives its sessions | Accepted | 2026-12-10 |
| [0016](0016-championship-difficulty-is-the-sessions-ai-difficulty.md) | A championship track's difficulty is the AI difficulty of the session in each slot | Accepted | 2026-12-10 |
| [0017](0017-dialogs-have-no-address-of-their-own.md) | Dialogs have no address of their own | Accepted | 2026-12-10 |
| [0018](0018-session-filter-searches-the-loaded-page.md) | The session filter searches the loaded page | Accepted | 2026-12-10 |
| [0019](0019-the-demo-recording-is-timed-by-the-session-time.md) | The demo recording is timed by the session time | Accepted | 2026-12-10 |
| [0020](0020-the-demo-data-script-is-checked-by-running-it.md) | The demo data script is checked by running it | Accepted | 2026-12-10 |
| [0021](0021-track-shapes-are-stored-on-two-completed-laps.md) | A track shape is stored only after 90 % coverage and two completed laps | Accepted | 2026-12-11 |
| [0022](0022-a-learned-track-shape-can-be-deleted.md) | A learned track shape can be deleted through the API | Accepted | 2026-12-11 |
| [0023](0023-a-subscribing-client-receives-the-current-snapshot.md) | A subscribing client receives the current live positions snapshot from the hub | Accepted | 2026-12-11 |
| [0024](0024-live-positions-are-sent-per-connection.md) | Live positions are sent per connection, with at most one pending send each | Accepted | 2026-12-11 |
| [0025](0025-the-demo-data-script-fails-closed.md) | The demo data script fails instead of writing unchecked or incomplete data | Accepted | 2026-12-12 |
| [0026](0026-releases-publish-from-least-privilege-jobs.md) | Releases publish from least-privilege jobs behind the `release` environment | Accepted | 2026-12-16 |
| [0027](0027-the-live-view-resets-on-live-session-id-0.md) | The live view resets when the live session id is 0 | Accepted | 2026-12-17 |
| [0028](0028-a-failed-invalid-session-removal-is-retried.md) | A failed invalid-session removal is retried with the Participants packets | Accepted | 2026-12-21 |
| [0029](0029-a-sprint-shootout-marks-only-the-race-directly-after-it.md) | A sprint shootout marks only the race directly after it | Accepted | 2026-12-22 |
| [0030](0030-cross-origin-access-is-an-allow-list.md) | Cross-origin access is an allow-list that is empty by default | Accepted | 2026-12-22 |
| [0031](0031-web-pages-need-a-connection-token-for-live.md) | A web page needs a connection token to open the live hub | Accepted | 2026-12-24 |
| [0032](0032-accepted-host-names-are-an-opt-in-list.md) | The accepted host names are an opt-in list | Proposed | 2026-12-24 |
<!-- project:end index -->
