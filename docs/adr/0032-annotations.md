# 0032. Highlights and notes

- Status: Proposed

## Context

The OPDSy app keeps highlights, notes and bookmarks on the device only, and the web library reader had none, so a reader who uses a second device or the browser loses them. OPDS has no annotation API. The W3C Web Annotation Data Model describes highlights and notes, and the Readium Annotations profile shows how to anchor them in a publication with an EPUB CFI and how to group them in an annotation set. Neither defines a sync protocol, so OPDSy Server adds a small one on top, in the same way as favourites (ADR 0031).

## Decision

- **Model.** Each annotation is a W3C Web Annotation, stored as a document with its user, publication, `created` and `modified`. Its `id` is a `urn:uuid:` that the client chooses, so a client can create one offline and sync it later. `target.scope` names the publication by its identifier, and `target.selector` holds a `FragmentSelector` (an EPUB CFI, or `page=N` for a PDF with an `SvgSelector` of rectangles), a `TextQuoteSelector` and a `ProgressionSelector`. A highlight or note has a `TextualBody` whose `value` is the note (empty for a plain highlight) and whose `color` is one of yellow, green, blue, pink or orange. Bookmarks use the `bookmarking` motivation with no body.
- **Limits.** A document may be at most 32 KB and a note at most 10,000 characters. Unknown properties are kept as they are, so clients can round-trip their own data.
- **Endpoints.** `GET /opds/v2/annotations` returns the signed-in user's annotations for every book they can read as an `AnnotationCollection`, with an `ETag` and `Last-Modified`. `GET /opds/v2/publications/{id}/annotations` returns one book's annotations as a Readium annotation set. `PUT /opds/v2/annotations/{uuid}` creates (`201`) or replaces (`200`) one, and `DELETE` removes it (`204`). A `PUT` older than the stored `modified` gets `409`, so the newest edit wins. The web library exposes the same handlers under `/api/library`.
- **Sync.** Clients read the collection, compare `modified` with their own copy, and push or pull the newer one. A client remembers the ids it last saw on the server, so an id missing from the server was deleted there, and an id it deleted while offline is deleted on the server unless the server copy was edited later.
- **Web library.** The EPUB reader lets a signed-in reader select text and press **Highlight**, choose a colour, add a note, and list, open and delete highlights from **Highlights and notes**. Highlights are painted with the CSS Custom Highlight API, so the sandboxed chapter frame still runs no scripts.
- **Transfer.** Exports include `annotations.json`, keyed by library and path like `progress.json`. Annotations for books not yet scanned wait in the pending transfer. Archives without the file still import.

## Consequences

- The sync endpoints are specific to OPDSy Server, but the documents are standard Web Annotations, so other clients can read and write them.
- A client downloads all of a user's annotations on each sync. Personal libraries hold few, and the `ETag` lets an unchanged collection return `304`.
- The web reader only anchors EPUB highlights. PDF highlights made in the app are kept and synced but not shown in the browser.
