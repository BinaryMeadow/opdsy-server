# 0019. Reading progress

- Status: Proposed
- Plan tasks: 8.1 to 8.6

## Context

Phase 8 records reading progress with the OPDS Progression draft (spec 7.4), adds a "Continue reading" shelf and makes the read status facet reflect real progress. The draft defines a JSON document with `modified`, `device`, `progression`, an optional `title` and optional `references`, a link with rel `http://opds-spec.org/progression`, `GET` and `PUT` on that link, and error types for invalid payloads (`400`), the wrong user (`403`), locking (`403`) and stale dates (`409`). It leaves open what happens with equal timestamps and with device clocks that run fast, and it has no notion of finished books or page numbers. Phase 5 already created a `ReadingProgress` table, keyed by user and publication, which the read status facet reads, and a root group provider abstraction used by "Recently added". The OPDSy app was written against Komga's proprietary `/progression` endpoint and is not changed in this phase.

## Decision

- **Storage.** The existing `ReadingProgress` row keeps the compacted document as sent, plus `Progression`, a derived `Page`, an `IsFinished` flag and `Modified` stored as UTC ticks so it compares as an integer. The migration converts existing text timestamps to ticks and derives `IsFinished`, and converts back on downgrade. The index on `(UserId, Progression)` becomes `(UserId, IsFinished, UpdatedAt)` for the facet and the shelf.
- **Validation.** Requests are validated in code against the structure of the pinned draft schema, never by fetching a schema at run time. The conformance suite and tests validate server output against the pinned schema itself. Bodies over 16 KiB, nested more than 32 deep, with duplicate members or with more than 32 references are rejected. Unknown members are kept, so clients can round-trip extensions.
- **Status codes.** `GET` with no stored document returns `200` with an empty body, as the draft says. `PUT` returns `201` with the stored document the first time and `200` after. Anonymous requests get `401` with the usual challenge; publications the user cannot read get `403` `progression-incorrect-user`; unknown publications get `404`. `progression-locked` is never sent.
- **Ordering and clock skew.** A write whose `modified` is older than the stored one gets `409` `progression-date` and changes nothing. An equal `modified` is accepted and replaces the stored document, so a client that retries after a lost response succeeds. A `modified` more than `Opdsy:Opds:ProgressionClockSkew` (10 minutes by default) ahead of the server clock gets `400` `progression-invalid-payload`, so one device with a fast clock cannot lock out every other device.
- **Concurrency.** The first write is an `INSERT ... ON CONFLICT DO NOTHING`; later writes are a single conditional `UPDATE ... WHERE Modified <= @modified`. Each is atomic in SQLite, so racing writes cannot interleave and the newest `modified` always wins without an explicit transaction.
- **Finished books.** A book is finished when its stored `progression` is 1. Reaching the last page by a reference does not count, because a reader may still be on it.
- **Pages.** For paged publications the page is taken first from a reference to one of the publication's own page URLs (`/publications/{id}/pages/{index}`) or a `#page=N` fragment, otherwise from `progression` (page 1 at 0, the last page at 1, `floor(progression * pages) + 1` between). The page count is the publication's `numberOfPages`, or the largest page index of its files. The derived page is stored for OPDS-PSE `pse:lastRead` in phase 9. Audiobook track and time positions are not derived yet.
- **Shelf.** "Continue reading" is a root group provider listing up to 10 unfinished publications, most recently updated first, with a `self` link to a paginated `/opds/v2/reading` feed. It is only offered to signed-in users.
- **Links.** Every publication, in feeds, groups and publication documents, gains a progression link with `properties.authenticate` pointing at the authentication document. The change is additive. Samples, pages and downloads never record progress (spec 7.1.12).
- **Logging.** Writes are logged at `Debug` with publication and user ids and the outcome only. Progression bodies, which can contain device names and titles, are never logged.

## Consequences

- Clients that follow the draft work unchanged. The OPDSy app does not yet: it looks for a Cantook rel, sends Komga locator documents without `progression` and with a non-URI `device.id`, treats `409` as success and never reads progression back. Those are app-side changes.
- Two devices with clocks more than a few minutes apart may see `409` until the slower clock passes the stored time; the error tells the client to `GET` and reconcile.
- The read status facet and the shelf cost one indexed lookup per request for signed-in users.
- Locking, audiobook positions and Komga-style locators are deferred.
