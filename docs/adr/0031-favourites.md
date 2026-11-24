# 0031. Favourites

- Status: Proposed

## Context

The OPDSy app keeps favourites on the device only, so a reader who uses the web library or a second device has to mark favourites again on every device. OPDS has no standard for favourites. Reading progress already syncs in both directions through OPDS Progression 1.0 (ADR 0019), and the Continue reading feed lists the books a user has started, so progress needs no extra endpoint.

## Decision

- **Storage.** A `Favourites` table keyed by `(UserId, PublicationId)` stores `AddedAt` as UTC ticks. Rows are deleted with their user or publication. Writes bump the progress part of the catalogue version, so feed caches keyed by user (ADR 0024) are refreshed.
- **Endpoints.** `PUT /opds/v2/publications/{id}/favourite` adds a favourite and `DELETE` removes it. Both are idempotent and return `204`. Anonymous requests get `401` with the usual challenge, publications the user cannot read get `403` and unknown publications get `404`, as for progression. The web library exposes the same handlers at `/api/library/publications/{id}/favourite`.
- **Feed.** `/opds/v2/favourites` and `/opds/v1.2/favourites` list the signed-in user's favourites, sorted by title or date added, with the usual facets. The root feed links to it from its navigation, not from a group, so clients that flatten groups do not mix favourites into their library view. Clients reconcile their favourites by reading this feed.
- **Progress.** No custom state endpoint. Clients read the Continue reading feed (`/opds/v2/reading`) to find started books and fetch each book's standard progression document for its position.
- **Web library.** Signed-in readers get a Favourites shelf on Home, a heart toggle on each book page and a `favourite=true` browse filter.
- **Transfer.** Exports include `favourites.json`, keyed by library and path like `progress.json`. Favourites for books not yet scanned wait in the pending transfer. Archives without the file still import.

## Consequences

- The favourite endpoints are specific to OPDSy Server. Other clients ignore them; the favourites feed is still an ordinary acquisition feed.
- A client showing progress for many books makes one progression request per started book. Personal libraries have few books in progress, so this stays small.
