# Endpoints for app developers

This page is for people building reading apps or tools against OPDSy Server. It lists the public endpoints, how to authenticate, the query parameters feeds accept, and how reading progress, favourites, annotations and collections are synchronised. To add the server to an existing app, see [reading apps](clients.md) instead.

The OPDS catalogue, progression, favourites, annotations and collections are the stable public interface. Everything else is described at the end of this page.

## Base addresses

| Catalogue      | Address                      | Format                                                                                   |
| -------------- | ---------------------------- | ---------------------------------------------------------------------------------------- |
| OPDS 2.0       | `https://<server>/opds/v2`   | `application/opds+json` feeds and `application/opds-publication+json` publications.      |
| OPDS 1.2       | `https://<server>/opds/v1.2` | Atom feeds (`application/atom+xml;profile=opds-catalog`), OpenSearch and Page Streaming. |
| Authentication | `https://<server>/opds/auth` | `application/opds-authentication+json`, no account needed.                               |

Catalogue endpoints answer `GET` and `HEAD`. Follow the links in each feed rather than building addresses yourself: the paths below are stable, but links carry the right query parameters, and per library addresses are only reachable through them.

Errors are returned as Problem Details (`application/problem+json`) on OPDS 2.0 and on every write endpoint.

## Authentication

Requests use HTTP Basic authentication with a user name and password. Ask users for an **app password**, created per device on their user page in the admin interface, so a lost device can be revoked without changing anything else.

| Answer | Meaning                                                                                                                                                                                                                                                                                             |
| ------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `401`  | No or wrong credentials. Includes `WWW-Authenticate: Basic realm="OPDSy Server", charset="UTF-8"` and `Link: </opds/auth>; rel="http://opds-spec.org/auth/document"`, so apps that support [Authentication for OPDS](https://drafts.opds.io/authentication-for-opds-1.0) can show a sign-in screen. |
| `403`  | The user cannot open this library or publication, or the request came over plain HTTP when that is not allowed (`HTTPS required`).                                                                                                                                                                  |
| `429`  | Too many failed sign-ins or requests. Wait for the number of seconds in `Retry-After`.                                                                                                                                                                                                              |

Plain HTTP is refused unless the administrator sets `Opdsy:Security:AllowInsecureLocalHttp` and the app is on the local network. Support HTTPS. Lockout thresholds and rate limits are listed in the [security model](security.md#failed-sign-ins-and-rate-limits).

## Feeds

Every feed below is served under both `/opds/v2` and `/opds/v1.2`.

### Navigation feeds

| Path           | Contents                                       |
| -------------- | ---------------------------------------------- |
| `/`            | The start feed, with links to everything else. |
| `/libraries`   | Libraries the user can open.                   |
| `/folders`     | Folder browsing, starting from each library.   |
| `/authors`     | Authors and other contributors.                |
| `/series`      | Series.                                        |
| `/tags`        | Tags and genres.                               |
| `/collections` | The user's own collections.                    |
| `/languages`   | Languages.                                     |

### Acquisition feeds

| Path                             | Contents                                         |
| -------------------------------- | ------------------------------------------------ |
| `/libraries/{id}`                | Every publication in one library.                |
| `/libraries/{id}/folders/{path}` | One folder in a library. `path` may contain `/`. |
| `/contributors/{id}`             | Publications by one contributor.                 |
| `/series/{id}`                   | One series, in series order.                     |
| `/tags/{id}`                     | Publications with one tag.                       |
| `/collections/{id}`              | One collection, in collection order.             |
| `/languages/{code}`              | Publications in one language, for example `en`.  |
| `/recent`                        | Recently added.                                  |
| `/reading`                       | Started but not finished by this user.           |
| `/finished`                      | Finished by this user.                           |
| `/favourites`                    | This user's favourite publications and folders.  |
| `/search`                        | Search results. See [search](#search).           |

### Query parameters

| Parameter         | Values                                                                 | Notes                                                                       |
| ----------------- | ---------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| `page`            | Positive whole number, from `1`.                                       | Pages hold 50 entries unless the administrator changes it.                  |
| `after`, `before` | Positive whole number.                                                 | Cursor paging used by the feeds' `next` and `previous` links. Not together. |
| `format`          | A format name from the feed's facets.                                  | Facet filter.                                                               |
| `language`        | A language code.                                                       | Facet filter.                                                               |
| `series`          | A series id.                                                           | Facet filter.                                                               |
| `status`          | `unread`, `reading` or `read`.                                         | Facet filter for this user's reading state.                                 |
| `sort`            | `title`, `added`, `position`, `relevance`, `lastread` or `collection`. | Only the orders a feed offers in its facets are accepted.                   |

Invalid values are answered with `400`. Facet links in each feed list the values that apply to it, so read them from the feed rather than hard coding them.

### Search

`GET /search` accepts `query` for free text, or `title` and `author` for a narrower search, together with the facet and paging parameters above. Each value may be up to 256 characters and 32 terms; longer values get `400`. Search is rate limited per user.

OPDS 1.2 apps find search through the OpenSearch description at `/opds/v1.2/opensearch.xml`. OPDS 2.0 feeds carry a templated `search` link.

## Publications

### OPDS 2.0

| Path                                                 | Answer                                                                      |
| ---------------------------------------------------- | --------------------------------------------------------------------------- |
| `/publications/{id}`                                 | The publication, `application/opds-publication+json`.                       |
| `/publications/{id}/files/{fileId}`                  | Download one file. Supports `Range` requests.                               |
| `/publications/{id}/images/{rel}`                    | `cover`, `thumbnail-256` or `thumbnail-512`.                                |
| `/publications/{id}/divina`                          | DiViNa manifest for comics, `application/divina+json`.                      |
| `/publications/{id}/divina/sample`                   | A short DiViNa sample.                                                      |
| `/publications/{id}/pages/{index}`                   | One comic page, from `0`. Optional `maxWidth` scales it down. Rate limited. |
| `/publications/{id}/audiobook`                       | Readium audiobook manifest, `application/audiobook+json`.                   |
| `/publications/{id}/audiobook/sample`                | A sample audiobook manifest.                                                |
| `/publications/{id}/audiobook/sample/tracks/{index}` | One sample track.                                                           |
| `/publications/{id}/audiobook/package`               | The whole audiobook, `application/audiobook+zip`.                           |

Which of these a publication offers depends on its format. The publication's links say which are available.

### OPDS 1.2

| Path                                  | Answer                                                                                                              |
| ------------------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| `/publications/{id}`                  | The Atom entry for one publication.                                                                                 |
| `/publications/{id}/pse/{pageNumber}` | One comic page for [OPDS Page Streaming](https://anansi-project.github.io/docs/opds-pse/intro). Accepts `maxWidth`. |

Downloads, covers and thumbnails in Atom entries link to the same files as OPDS 2.0.

## Reading progress

Progress follows [OPDS Progression](https://github.com/opds-community/drafts/discussions/67) at `/opds/v2/publications/{id}/progression`, with the media type `application/opds-progression+json`. The design is in [ADR 0019](adr/0019-reading-progress.md).

| Method   | Answer                                                                              |
| -------- | ----------------------------------------------------------------------------------- |
| `GET`    | `200` with the stored progression, or `200` with an empty body when none is stored. |
| `PUT`    | `201` the first time, `200` after that.                                             |
| `DELETE` | Forgets the progression.                                                            |

Two body formats are accepted. The OPDS Progression draft format:

```json
{
  "modified": "2026-03-01T09:30:00Z",
  "device": {
    "id": "urn:uuid:2b6f0cc9-0b6c-4f3a-9a3e-6d1c0e9d8a11",
    "name": "Phone"
  },
  "progression": 0.25,
  "title": "Chapter 2",
  "references": ["OEBPS/ch2.xhtml"]
}
```

Or a Readium locator, used when the body has a `locator` and no top level `progression`:

```json
{
  "modified": "2026-03-01T09:30:00Z",
  "device": { "id": "phone-1", "name": "Phone" },
  "locator": {
    "href": "OEBPS/ch2.xhtml",
    "type": "application/xhtml+xml",
    "locations": { "progression": 0, "totalProgression": 0.25 }
  }
}
```

Rules:

- `modified` (an RFC 3339 date with a time zone) and `device` with `id` and `name` are required. In the draft format `device.id` must be an absolute URI.
- The progress, `progression` or `locator.locations.totalProgression`, must be between `0` and `1`. `1` marks the publication as finished.
- `references` is optional, with at most 32 URI references. `title` is optional.
- A `modified` older than the stored one gets `409` with the problem type `progression-date`, so a stale device cannot overwrite newer progress. An equal date is accepted.
- A `modified` more than 10 minutes in the future gets `400`.
- Bodies are limited to 16 KiB.

## Favourites

Favourites are per user and idempotent. Each call answers `204`.

| Method and path                                       | Effect                                 |
| ----------------------------------------------------- | -------------------------------------- |
| `PUT /opds/v2/publications/{id}/favourite`            | Adds a publication.                    |
| `DELETE /opds/v2/publications/{id}/favourite`         | Removes it.                            |
| `PUT /opds/v2/favourites/folders/{library}/{path}`    | Adds a folder. `path` may contain `/`. |
| `DELETE /opds/v2/favourites/folders/{library}/{path}` | Removes it.                            |

The `/favourites` feed lists them. The design is in [ADR 0031](adr/0031-favourites.md).

## Highlights, notes and bookmarks

Annotations are [W3C Web Annotations](https://www.w3.org/TR/annotation-model/) under `/opds/v2`. The design is in [ADR 0032](adr/0032-annotations.md).

| Method and path                      | Answer                                                                                                             |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------------ |
| `GET /annotations`                   | Every annotation the user has, as an annotation collection. Supports `ETag` and `Last-Modified` for cheap polling. |
| `PUT /annotations/{uuid}`            | `201` when created, `200` when replaced, `409` when the stored copy is newer.                                      |
| `DELETE /annotations/{uuid}`         | `204`.                                                                                                             |
| `GET /publications/{id}/annotations` | The annotations for one publication, as a Readium annotation set (`application/rd-annotations+json`).              |

`PUT` accepts `application/ld+json` or `application/json`:

```json
{
  "@context": "http://www.w3.org/ns/anno.jsonld",
  "id": "urn:uuid:7d0f3c1e-5a4b-4c2d-9e8f-1a2b3c4d5e6f",
  "type": "Annotation",
  "motivation": "commenting",
  "created": "2026-03-01T09:30:00Z",
  "modified": "2026-03-01T09:35:00Z",
  "target": {
    "source": "chapter1.xhtml",
    "scope": "urn:uuid:00000000-0000-0000-0000-000000000001",
    "selector": [
      {
        "type": "FragmentSelector",
        "conformsTo": "http://www.idpf.org/epub/linking/cfi/epub-cfi.html",
        "value": "epubcfi(/6/4!/4/2,/1:0,/1:4)"
      },
      { "type": "TextQuoteSelector", "exact": "Gold" }
    ]
  },
  "body": { "type": "TextualBody", "value": "A note", "color": "yellow" }
}
```

Rules:

- The app chooses the id, a `urn:uuid:` followed by the same UUID as in the address.
- `target.scope` is the publication's identifier, the `identifier` in its OPDS 2.0 metadata. An unknown scope gets `400`; a publication the user cannot open gets `403`.
- Use `highlighting` or `commenting` for highlights and notes, and `bookmarking` for bookmarks.
- Colours are `yellow`, `green`, `blue`, `pink` or `orange`.
- Documents are limited to 32 KB and notes to 10,000 characters.

## Collections

Each user has their own collections, and the `/collections` feeds list only the signed-in user's collections. Apps sync them under `/opds/v2/me/collections`, with the same account as the catalogue. The design is in [ADR 0035](adr/0035-user-collections.md).

| Method and path                         | Answer                                                                                                                                                       |
| --------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `GET /opds/v2/me/collections`           | `200` with all of the user's collections, deleted ones included. Supports `ETag` with `If-None-Match`, and `Last-Modified`.                                  |
| `PUT /opds/v2/me/collections/{uuid}`    | `201` when created, `200` when replaced or when the stored copy is newer. The body of both is the stored collection. `409` when another user has the `uuid`. |
| `DELETE /opds/v2/me/collections/{uuid}` | `204`, also when the collection is unknown or already deleted.                                                                                               |

`GET` answers:

```json
{
  "collections": [
    {
      "id": "6f1c2a8e-3b4d-4e5f-8a9b-0c1d2e3f4a5b",
      "name": "Weekend",
      "description": null,
      "showOnHome": true,
      "homeOrder": 0,
      "updatedAt": "2026-03-01T09:35:00.123+00:00",
      "deletedAt": null,
      "items": [
        {
          "publicationId": 12,
          "position": 0,
          "addedAt": "2026-03-01T09:30:00+00:00"
        }
      ]
    }
  ]
}
```

`PUT` sends one collection in the same shape, as `application/json`. `id` and `deletedAt` may be left out.

Rules:

- The app chooses the `uuid`. `publicationId` is the number in the publication's OPDS 2.0 `self` link, `/opds/v2/publications/{id}`.
- The newest `updatedAt` wins. When the stored `updatedAt` is newer than the one sent, nothing changes and the answer is the stored collection. When they are equal, the write is applied. `updatedAt` is required and may be at most 10 minutes ahead of the server clock.
- `name` is required unless `deletedAt` is set, and is at most 60 characters. `description` is at most 280 characters. These match the OPDSy app and the web library. Names do not have to be unique here, but the web library keeps each user's names unique, ignoring case.
- Items are sorted by `position`, then by their order in the array, and renumbered from 0. Unknown publication ids, publications the user cannot read and repeated ids are dropped without an error, so check the answer for what was stored. `addedAt` is optional.
- `GET` leaves out items the user can no longer read.
- `DELETE`, or a `PUT` with `deletedAt`, keeps a tombstone with no items so that other devices learn of the delete. A later `PUT` with a newer `updatedAt` and no `deletedAt` restores the collection.
- Times are returned in UTC with their full precision. A body is at most 1 MiB and holds at most 10,000 items.

## Health and metrics

| Path                | Answer                                                                                                       |
| ------------------- | ------------------------------------------------------------------------------------------------------------ |
| `GET /health/live`  | `200` while the process runs. No account needed.                                                             |
| `GET /health/ready` | `200` when the database and library folders are available, otherwise `503`. No account needed.               |
| `GET /metrics`      | Prometheus metrics. Off by default; needs a `Bearer` token when on. See [operations](operations.md#metrics). |

## Other endpoints

- **Admin API.** `/api/admin` is described in OpenAPI at `/openapi/v1.json`, with a browsable reference at `/scalar`. Both need an administrator, so sign in to the admin interface first. It is meant for the admin interface and for scripts run by administrators.
- **Web library API.** `/api/library`, `/api/session` and `/api/antiforgery` serve the built-in [web library](web-library.md). They use a session cookie and antiforgery tokens, are not in OpenAPI and may change in any release. Do not build on them; use the OPDS endpoints instead.
- **Set-up.** `/api/setup` is used once, by the set-up wizard.

## Testing against a server

```sh
curl -u 'reader:app-password' -H 'Accept: application/opds+json' https://<server>/opds/v2/
curl -u 'reader:app-password' https://<server>/opds/v2/publications/1/progression
```

The [conformance suite](conformance.md) checks these endpoints against the OPDS specifications on every build.
