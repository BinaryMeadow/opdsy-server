# 0013. OPDS 2.0 catalogue design

- Status: Proposed
- Plan tasks: 2.1 to 2.7

## Context

Phase 2 serves the catalogue as OPDS 2.0 before user authentication exists (phase 3). Feeds must page through libraries of 50,000 publications quickly, every link must be followable by clients and by the conformance crawler, and the catalogue must not be exposed anonymously on a real deployment in the meantime.

## Decision

- **Module boundary.** `Opdsy.Server.Opds` holds the Readium and OPDS models, feed building and the `/opds/v2` endpoint group. It reads the catalogue through `Opdsy.Server.Data` and reaches files and cached images through two narrow ports, `IPublicationFileResolver` and `ICoverImageSource`, which the host implements with the library path guard and the cover store. The module boundary map is unchanged.
- **Access gate.** A single endpoint filter on the group asks `IOpdsAccessGate` whether the request may proceed. Until phase 3 the gate is open only in the Development environment; elsewhere every OPDS route answers `503` Problem Details. `401` was rejected for now because it requires a `WWW-Authenticate` challenge and an Authentication for OPDS document, which arrive with phase 3. Phase 3 replaces the gate registration. Superseded by [ADR 0014](0014-authentication-and-access.md): the gate and the Development bypass have been removed.
- **Pagination.** Pages are numbered for `currentPage`, `last` and random access, and walked by keyset (`after` and `before` anchors on the sort key and id) so that `next` and `previous` stay fast and stable at any depth. A request with a page number but no usable anchor falls back to an offset; the last page is read from the tail. Page size defaults to 50 with a maximum of 500.
- **URLs.** Every `href` is absolute, built from the request scheme, host and path base. Forwarded headers are handled with the reverse proxy work in phase 3.
- **Caching.** Feeds and publication documents carry a strong `ETag` computed from the serialised body and a `Last-Modified` from the newest catalogue change, with `Cache-Control: private, no-cache` and `Vary: Accept`. Downloads use the file's content hash as the `ETag`. Nothing is sent with `no-store`.
- **Snapshot tests.** Representative feeds are compared with committed `*.verified.json` snapshots by a small helper in the test project. Verify.XunitV3 was the planned tool, but version 33 requires each consuming project to declare a sponsorship or licence property, which is the maintainer's decision; the helper keeps the same file naming so a later switch is mechanical.

## Consequences

Until phase 3 the server serves no catalogue outside Development, so a production container shows `503` on `/opds/v2`. Keyset anchors in links are publication or entity ids; if the anchor has gone, the page is still served by offset. Absolute URLs are wrong behind a proxy that rewrites the host until forwarded headers are honoured.
