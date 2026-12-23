# 0025. Collections

- Status: Superseded by [0035](0035-user-collections.md). The admin API described here, `/api/admin/collections`, has been removed; collections are managed in the web library.
- Plan tasks: 14.1

## Context

Spec 7.1 item 7 asks for `belongsTo` collections with a `position`. Until 2.0 the only collections came from book metadata (for example an EPUB `belongs-to-collection` that is not a series). Administrators also want to curate shelves of their own, such as "Staff picks" or "Book club", that cut across libraries, authors and series. The feature must stay inside the OPDS and Readium models (spec 2.1) and respect per-library access (spec 7.7).

## Decision

- **Two tables.** `Collections` holds a name (unique, case-insensitive, at most 200 characters), an optional description (at most 2,000 characters) and created and updated times. `CollectionItems` holds the publication id and a zero-based position, with the pair of collection and publication unique. Deleting a collection or a publication removes its items. A collection holds at most 10,000 items.
- **Admin API only.** Collections are created, renamed, filled, reordered and deleted under `/api/admin/collections`, with antiforgery and an audit event (`collection.created`, `collection.updated`, `collection.deleted`) for every change. Readers cannot create collections; personal shelves would need a user profile model that no OPDS draft defines.
- **Standard OPDS output.** The root navigation gains a "Collections" entry; `/opds/v2/collections` is a navigation feed and `/opds/v2/collections/{id}` a publications feed with the same paging and facets as other feeds, plus a "Collection order" sort that is the default. Each publication's `metadata.belongsTo.collection` lists its curated collections with their 1-based position and a link to the collection feed, after any collections from the book's metadata. OPDS 1.2 mirrors this with the same paths under `/opds/v1.2`, `related` links in entries, as series are exposed.
- **Access first.** Counts, entries and feeds include only publications in libraries the user may read. A collection with no visible items is left out of the navigation feed and its feed answers `404`, so a collection name never leaks across library permissions.
- **Cover.** The first visible item's cover stands for the collection; no separate image is stored.

## Consequences

- No new link relations or properties: clients that understand `belongsTo` and navigation feeds show collections without change, and the conformance suite validates the new feeds against the pinned schemas (`collections.feeds`).
- The description is kept for administrators but is not in OPDS output, because the OPDS 2.0 feed metadata has no description field.
- Collections are part of the database, so backups include them; the data transfer archive (ADR 0023) does not yet carry them.
- Feed summary caching (ADR 0024) sees collection changes through the catalogue version, so feeds refresh as soon as a collection changes.
