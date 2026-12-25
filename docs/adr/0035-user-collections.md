# 0035. Collections belong to users

- Status: Accepted
- Supersedes: [0025](0025-collections.md)

## Context

ADR 0025 made collections a shared list that only administrators could curate. The OPDSy app now lets every reader make their own collections, with a name, an optional description, an ordered list of books, a **Show on Home** switch and a place on the home screen. It syncs them through Google Drive and iCloud today. Readers who use OPDSy Server want them synced through the server too, in the same way as favourites (ADR 0031) and annotations (ADR 0032). One kind of collection is simpler for readers and for the code than two kinds, one shared and one personal.

## Decision

- **Every collection has an owner.** `Collections` gains `OwnerUserId` (deleting the user deletes their collections), a client-chosen `Uid`, `ShowOnHome`, `HomeOrder` and a `DeletedAt` tombstone. `CollectionItems` gains `AddedAt`. The integer id stays the key and is still used in feed URLs. Names no longer have to be unique across the server. The web library keeps names unique for each owner among their live collections, ignoring case. Names are at most 60 characters and descriptions at most 280, the same as the OPDSy app, in both the sync API and the web library.
- **Existing collections go to their creator.** The migration reads the first `collection.created` audit event for each collection. If there is none, or its user no longer exists, the collection goes to the first administrator, then to the first user. If the server has no users, the collections are deleted. Each collection gets a random `Uid`, and each item's `AddedAt` is the collection's creation time.
- **Sync API.** Under `/opds/v2/me/collections`, with the same Basic authentication as favourites:
  - `GET` lists all of the user's collections, including tombstones, with `ETag` and `Last-Modified`.
  - `PUT /{uuid}` creates or replaces the whole collection, including its ordered items. The newest `updatedAt` wins: an older write changes nothing and gets the stored copy back with `200`. A `uuid` that belongs to another user gets `409`.
  - `DELETE /{uuid}` leaves a tombstone, so that other devices learn of the delete. A later `PUT` with a newer `updatedAt` and no `deletedAt` brings the collection back.
  - The same routes are under `/api/library` for the web library.
- **Unknown books are dropped.** A `PUT` silently drops publication ids that do not exist or that the user cannot read, and drops repeated ids after the first. Positions are renumbered from 0 in the order sent. Rejecting the request instead would make one deleted book block the sync of the whole collection, and a different answer for "missing" and "forbidden" would tell the user which ids exist in libraries they cannot see. `GET` also leaves out items the user can no longer read. A later `PUT` from a device that cannot see those books removes them.
- **Feeds show the user's own collections.** The OPDS 2.0 and OPDS 1.2 collection feeds, `belongsTo.collection`, the root count and the web library list only the requesting user's live collections. Anonymous users see none. The access rules of ADR 0025 still apply: only publications the user may read are counted or listed, and a collection with no visible items is left out of the navigation feed.
- **The web library manages every user's own collections.** `/api/admin/collections` and the admin Collections screen are removed, with no alias. Under `/api/library/collections`, every signed-in user, reader or administrator, creates, edits and deletes their own collections, adds and removes books and chooses which collections show on Home. The web library does not reorder books or Home rows; it shows the order set through the sync API by the OPDSy app. Another user's collection answers `404`. Deleting leaves a tombstone, so the user's devices learn of the delete. The web library's picker on a book page lists **Favourites** first, as the app does.
- **No audit of collection changes.** Collections are personal, like favourites and annotations, so creating, changing and deleting them is not written to the audit log.

## Consequences

- Shared "Staff picks" shelves are gone, and there is no setting to turn collections off. An administrator who wants to share a shelf must now ask readers to make their own. If shared shelves come back, they will need a separate design.
- Readers see the collections they made in the OPDSy app in any OPDS client, as navigation feeds.
- Tombstones stay in the database. They are small and hold no items, so there is no clean-up job yet.
- Collection writes still bump the catalogue version (ADR 0024), so cached feeds refresh. The feed summary cache is shared between users, so the collection feed checks ownership before it uses the cache.
- The data transfer archive (ADR 0023) still does not carry collections.
