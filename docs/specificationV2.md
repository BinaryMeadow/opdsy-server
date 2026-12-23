# OPDSy Server Specification V2

## 1. Purpose

OPDSy Server is a self-hosted catalogue and content server for personal libraries of e-books, comics and audiobooks. It publishes those libraries over OPDS so that the OPDSy app, and any other OPDS-compatible reader, can browse, search, stream and download them.

It is aimed at people who run their own hardware (home servers, NAS devices, Raspberry Pi class machines, VPSs) and expect a single container that is quick to install, light on resources and safe to expose to the internet.

This document supersedes the original draft, [`specification.md`](../specification.md). The build plan is in [`implementation-plan.md`](implementation-plan.md). It corrects the standards referenced in the original draft, removes duplication, makes requirements testable and fills the gaps found when comparing the draft against what the OPDSy app actually consumes.

### 1.1 Requirement keywords

- **Must**: required for the first release.
- **Should**: expected for the first release unless a documented reason prevents it.
- **Could**: desirable, may follow in a later release.

## 2. Product goals

1. Be a strictly conformant implementation of the current OPDS standards, with no server-specific quirks, so it can serve as a reference server for the OPDS ecosystem.
2. Let the OPDSy app move from server-specific heuristics to pure standards: the app adapts to this server, not the other way round (see section 6).
3. Work with any conformant third-party reader (for example KOReader, Thorium, Panels, Chunky, Moon+ Reader).
4. Install in minutes with Docker and run comfortably on low-power hardware.
5. Look and feel like part of the OPDSy family.
6. Be secure by default when exposed beyond the local network.

### 2.1 Guiding principle: standards first

The OPDSy app currently carries workarounds for servers that deviate from the standards (for example Komga answering 406 to its own advertised media type, Ubooquity rejecting Basic auth on page requests, progression endpoints inferred from URL shapes). OPDSy Server must not reproduce any of these behaviours, and must not rely on clients carrying them.

1. **Must** follow the standards listed in section 4 exactly. Where a standard is ambiguous, choose the strictest reasonable reading and record the decision in `docs/conformance.md`.
2. **Must not** use user-agent sniffing or client-specific responses.
3. **Must not** introduce proprietary link relations, media types or properties where a standard one exists. Any unavoidable extension must be namespaced under a URI the project controls, documented and optional for clients.
4. **Must** advertise every capability (search, authentication, page streaming, progression) through standard link relations, so clients discover features rather than guess them.
5. **Should** raise gaps or ambiguities found in the drafts with the OPDS community (opds-community/drafts) rather than inventing local solutions.

## 3. Scope

### 3.1 In scope

- OPDS 2.0 (JSON) as the primary catalogue format, with OPDS 1.2 (Atom) as a compatibility layer for third-party readers.
- Comic page streaming via Readium DiViNa manifests (OPDS 2.0) and OPDS-PSE 1.2 (OPDS 1.2).
- Audiobooks via Readium Audiobook manifests.
- Authentication via Authentication for OPDS 1.0.
- Reading progress sync via OPDS Progression 1.0.
- Library scanning, metadata extraction, cover generation and change detection.
- Configurable library organisation (filesystem, managed and hybrid modes).
- Multi-user accounts with per-library access control.
- A responsive web admin interface for setup, configuration and monitoring.
- Docker packaging, documentation, backup, restore and update guidance.
- Online metadata lookups from Open Library, Google Books, ComicVine, Apple Books, Audnexus and Hardcover (2.0), off by default (7.6.9).
- A web library for every signed-in user, with browsing and in-browser readers for EPUB, comics, PDF and audiobooks that share reading progress with OPDS clients (2.0), which an administrator can turn off (7.10).

### 3.2 Out of scope (first release)

- Aggregating or proxying remote OPDS catalogues.
- DRM, Readium LCP and paid content distribution.
- Horizontal scaling of one library across multiple replicas sharing a database.
- Native mobile development (lives in the OPDSy app repository).
- OPDS Distribution Lists (ODL), and the `borrow`, `buy` and `subscribe` acquisition types with `price`, `holds` and `copies` properties. These model lending and commerce, which a personal library does not have; every file is open access to authorised users. `sample`, `indirectAcquisition` and `availability` are in scope (7.1).

## 4. Standards baseline

OPDSy Server implements the following. Drafts are pinned to a specific commit of `opds-community/drafts`, recorded in `docs/conformance.md`, and reviewed each release.

| Standard                                                                                           | Status                | Role                                                              | Requirement                                            |
| -------------------------------------------------------------------------------------------------- | --------------------- | ----------------------------------------------------------------- | ------------------------------------------------------ |
| [OPDS 2.0](https://specs.opds.io/opds-2.0)                                                         | Published             | Primary catalogue format                                          | **Must**, full                                         |
| [Readium Web Publication Manifest](https://readium.org/webpub-manifest/)                           | Published             | Publication model and metadata                                    | **Must**                                               |
| [Readium DiViNa profile](https://readium.org/webpub-manifest/profiles/divina)                      | Published             | Comic page streaming on OPDS 2.0                                  | **Must**                                               |
| [Readium Audiobook profile](https://readium.org/webpub-manifest/profiles/audiobook)                | Published             | Audiobook streaming on OPDS 2.0                                   | **Must**                                               |
| [Authentication for OPDS 1.0](https://drafts.opds.io/authentication-for-opds-1.0)                  | Draft                 | Auth discovery, 401 responses                                     | **Must** (Basic); **Could** (OAuth 2.0 password grant) |
| [OPDS Progression 1.0](https://github.com/opds-community/drafts/blob/main/opds-progression-1.0.md) | Draft                 | Reading progress sync                                             | **Must**                                               |
| [OPDS User Profile 1.0](https://drafts.opds.io/opds-user-profile-1.0)                              | Draft                 | Signed-in user details                                            | **Could**                                              |
| [OPDS 1.2](https://specs.opds.io/opds-1.2)                                                         | Published, historical | Compatibility catalogue for third-party readers                   | **Must**                                               |
| [OPDS-PSE 1.2](https://anansi-project.github.io/docs/opds-pse/specs/v1.2)                          | Unofficial extension  | Comic page streaming on OPDS 1.2                                  | **Must**                                               |
| OpenSearch 1.1                                                                                     | Published             | Search on OPDS 1.2                                                | **Must**                                               |
| RFC 9110 (HTTP semantics)                                                                          | Published             | Content negotiation, conditional and range requests               | **Must**                                               |
| RFC 9457 (Problem Details)                                                                         | Published             | Error bodies (supersedes RFC 7807 cited by the Progression draft) | **Must**                                               |
| RFC 7617 (Basic auth), RFC 6570 (URI templates), RFC 8288 (Web Linking)                            | Published             | Auth, search templates, `Link` headers                            | **Must**                                               |

### 4.1 Conformance

1. **Must** validate every OPDS 2.0 feed, publication, authentication and progression document against the official JSON Schemas in CI.
2. **Must** ship a conformance test suite in the repository that exercises every requirement in this section against a running server. The suite is designed to be reused by the OPDSy app as an integration fixture.
3. **Must** publish `docs/conformance.md` listing each standard, the pinned version, any optional features not implemented and every interpretation of an ambiguous clause.
4. **Must** treat a conformance regression as a release blocker.

### 4.2 Coverage of gaps in existing servers

A review of the seven servers the OPDSy app supports today (Ubooquity, Komga, Kavita, Calibre-Web, BookOrbit, Grimmory and LazyLibrarian) found the gaps below. OPDSy Server must close every one; each row is a conformance suite test.

| Gap in existing servers                                                                  | Servers affected                     | Requirement           |
| ---------------------------------------------------------------------------------------- | ------------------------------------ | --------------------- |
| No OPDS 2.0 at all                                                                       | All except Komga                     | 7.1.1                 |
| No navigation, publications or groups collections                                        | All except Komga                     | 7.1.2, 7.1.3          |
| Cover and thumbnail links without `width` and `height`                                   | All                                  | 7.1.8                 |
| No facets, or facets without `numberOfItems`                                             | All                                  | 7.1.6                 |
| Incomplete pagination links or totals                                                    | All                                  | 7.1.4                 |
| Metadata as plain text (no `sortAs`, contributor objects, series `position`, `duration`) | All (Komga partial)                  | 7.1.7                 |
| Only plain `acquisition`; no `open-access`, `sample` or `indirectAcquisition`            | All                                  | 7.1.9, 7.1.10, 7.1.12 |
| No acquisition `properties` such as `availability`                                       | All                                  | 7.1.11                |
| No DiViNa manifest, or one that answers 406 to its own media type                        | All (Komga broken, Grimmory stubbed) | 7.2.1, 7.1.14         |
| No Readium Audiobook manifest; audiobooks are plain downloads                            | All                                  | 7.3.3, 7.3.4          |
| No accessibility metadata                                                                | All                                  | 7.1.17                |
| No Authentication for OPDS document, plain-text 401 bodies, API keys in URLs             | All except Komga's 2.0 catalogue     | 7.1.15, 7.7.4, 7.7.9  |
| No OPDS Progression; progress is proprietary, out of band or reused from PSE             | All                                  | 7.4                   |
| OPDS-PSE missing, or older than 1.2 (no `lastReadDate`, image types not restricted)      | Varies by server                     | 7.2.2                 |
| OpenSearch served with the wrong content type                                            | Calibre-Web, LazyLibrarian           | 7.1.5                 |
| No range requests or ETags on downloads, or `no-store` caching                           | Komga, BookOrbit, Grimmory           | 7.3.6, 7.1.18, 9.1.4  |

Deliberately not implemented: `borrow`, `buy`, `subscribe`, `price`, `holds` and `copies` (see 3.2).

## 5. Technology stack

These are decisions, not suggestions. Changes require updating this section.

### 5.1 Server

| Concern                   | Choice                                                                                                                | Notes                                                                                                                                                                                                      |
| ------------------------- | --------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Language                  | C# 14                                                                                                                 | Nullable reference types enabled, warnings as errors.                                                                                                                                                      |
| Runtime                   | .NET 10 (LTS)                                                                                                         | Track the current LTS release.                                                                                                                                                                             |
| Web framework             | ASP.NET Core Minimal APIs on Kestrel                                                                                  | Endpoint groups per area: `/opds/v1.2`, `/opds/v2`, `/api/admin`, `/health`.                                                                                                                               |
| Database                  | SQLite via EF Core 10                                                                                                 | Single file under `/config`. WAL mode enabled. EF Core migrations applied on start-up.                                                                                                                     |
| Search                    | SQLite FTS5                                                                                                           | Title, author, series, tags, publisher, description.                                                                                                                                                       |
| OPDS 1.2 output           | `System.Xml` (`XmlWriter`)                                                                                            | Hand-built Atom with OPDS, PSE and OpenSearch namespaces.                                                                                                                                                  |
| OPDS 2.0 output           | `System.Text.Json` with source generators                                                                             | Readium Web Publication Manifest models.                                                                                                                                                                   |
| EPUB metadata             | VersOne.Epub                                                                                                          | OPF metadata, covers, accessibility metadata.                                                                                                                                                              |
| Comic archives            | SharpCompress                                                                                                         | CBZ, CBR, CB7, CBT. `ComicInfo.xml` parsed when present.                                                                                                                                                   |
| PDF                       | PdfPig (metadata), PDFtoImage/PDFium (cover render)                                                                   |                                                                                                                                                                                                            |
| Audio metadata            | ATL.NET                                                                                                               | Tags, embedded artwork, M4B/M4A chapters, multi-file audiobook directories.                                                                                                                                |
| FB2                       | `System.Xml`                                                                                                          | Secure parser settings (see 9.2).                                                                                                                                                                          |
| Markdown                  | Markdig + YamlDotNet                                                                                                  | Front matter for title and author.                                                                                                                                                                         |
| Images                    | SkiaSharp                                                                                                             | Cover thumbnails and resizing (MIT licensed).                                                                                                                                                              |
| File watching             | `FileSystemWatcher` plus scheduled reconciliation scan                                                                | Watchers are unreliable on network shares and some bind mounts, so the scan is the source of truth.                                                                                                        |
| Background work           | `BackgroundService` + `System.Threading.Channels`                                                                     | Scan, metadata and thumbnail queues. No external job server.                                                                                                                                               |
| Authentication            | HTTP Basic over HTTPS for OPDS, advertised via Authentication for OPDS; cookie auth with antiforgery for the admin UI | Passwords hashed with ASP.NET Core Identity `PasswordHasher` (PBKDF2).                                                                                                                                     |
| Errors                    | ASP.NET Core `AddProblemDetails`                                                                                      | RFC 9457 bodies for every non-401 error.                                                                                                                                                                   |
| Schema validation (tests) | NJsonSchema (MIT)                                                                                                     | Validates output against the official OPDS and Readium schemas. JsonSchema.Net was rejected: its compiled packages are under the Open Source Maintenance Fee EULA, which charges revenue-generating users. |
| Rate limiting             | `Microsoft.AspNetCore.RateLimiting`                                                                                   |                                                                                                                                                                                                            |
| Health checks             | `Microsoft.Extensions.Diagnostics.HealthChecks`                                                                       |                                                                                                                                                                                                            |
| Logging                   | Serilog                                                                                                               | Structured JSON to console, optional rolling file.                                                                                                                                                         |
| Metrics and tracing       | OpenTelemetry                                                                                                         | Optional Prometheus scrape endpoint.                                                                                                                                                                       |
| Admin API docs            | `Microsoft.AspNetCore.OpenApi` + Scalar                                                                               | Admin API only, not OPDS.                                                                                                                                                                                  |

### 5.2 Admin web interface

| Concern              | Choice                              | Notes                                                                  |
| -------------------- | ----------------------------------- | ---------------------------------------------------------------------- |
| Language             | TypeScript (strict)                 |                                                                        |
| UI library           | React 19                            | Same major version as the OPDSy app.                                   |
| Build tool           | Vite                                | Output served as static files by ASP.NET Core from the same container. |
| Data fetching        | TanStack Query 5                    | Matches the app.                                                       |
| Client state         | Zustand 5                           | Matches the app.                                                       |
| Internationalisation | i18next + react-i18next             | Reuse the app's locale set and RTL handling.                           |
| Styling              | CSS Modules + CSS custom properties | Tokens ported from the app's `src/theme` palette.                      |
| Routing              | React Router                        |                                                                        |

### 5.3 Quality and delivery

| Concern                | Choice                                                                                                                                                                                                                                      |
| ---------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Server tests           | xUnit, `WebApplicationFactory`, Verify (feed snapshot tests)                                                                                                                                                                                |
| Feed validation        | OPDS 2.0 JSON Schemas and Atom schema validation in CI                                                                                                                                                                                      |
| UI tests               | Vitest + Testing Library; Playwright for end-to-end and axe accessibility checks                                                                                                                                                            |
| Linting and formatting | `dotnet format` and built-in .NET analysers; ESLint (flat config) with typescript-eslint, React, hooks, jsx-a11y, TanStack Query and i18next plugins; Prettier; Stylelint; markdownlint-cli2 and lychee for docs; fallow (see 9.9 and 9.10) |
| CI/CD                  | While private (13.2): a local `verify` script is the quality gate and no GitHub Actions workflows run. Once public: GitHub Actions for build, test, CodeQL and Trivy image scan. Dependabot throughout.                                     |
| Container              | Multi-stage Dockerfile, `mcr.microsoft.com/dotnet/aspnet:10.0` chiseled runtime, non-root user, `linux/amd64` and `linux/arm64`                                                                                                             |
| Registry               | GitHub Container Registry (`ghcr.io/binarymeadow/opdsy-server`)                                                                                                                                                                             |
| Versioning             | Semantic versioning, Git tags, generated release notes                                                                                                                                                                                      |

## 6. OPDSy app alignment

Because the server is standards-first, the OPDSy app should treat it as a plain conformant OPDS server, not as another special case. The changes below are tracked in the OPDSy app repository and are prerequisites for the acceptance criteria in section 12.

| #   | App change                                                                                                                        | Replaces today's behaviour                                                             |
| --- | --------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------- |
| A1  | Prefer OPDS 2.0 when a catalogue offers it, using `alternate` links between 1.2 and 2.0 to switch.                                | Komga preset points users at 1.2 because its 2.0 catalogue is thinner.                 |
| A2  | Discover authentication from the Authentication for OPDS document returned with a 401, and show the server's own labels and logo. | Fixed username and password form with per-server hints.                                |
| A3  | Sync progress through the `http://opds-spec.org/progression` link when present, for any server.                                   | Progress sync gated on `kind === 'komga'` and endpoints derived from Komga URL shapes. |
| A4  | Stream comics from DiViNa manifests using an exact `Accept: application/divina+json`.                                             | Wildcard `Accept` fallback added for Komga's 406.                                      |
| A5  | Play audiobooks from Readium Audiobook manifests, including chapters from the `toc`.                                              | Audiobook detection from file lists and embedded M4B chapters only.                    |
| A6  | Render errors from Problem Details bodies.                                                                                        | Status-code-only error messages.                                                       |
| A7  | Use standard pagination metadata (`numberOfItems`, `itemsPerPage`, `currentPage`) to show totals and jump to pages.               | Per-server paging helpers (for example `ubooquityPaging.ts`).                          |
| A8  | Detect capabilities from links, not from `ServerKind`. Add an "OPDSy Server" preset that relies only on standard behaviour.       | Server-kind presets drive feature flags.                                               |
| A9  | Run the server's conformance suite (section 4.1) in the app's integration tests.                                                  | No shared test fixture.                                                                |
| A10 | Build the home screen from a single feed's `groups`, and browse with facets (showing `numberOfItems`).                            | One request per shelf; no faceted filtering.                                           |
| A11 | Use image `width` and `height` to reserve layout space, and pick the smallest thumbnail that fits.                                | Cover sizes unknown until downloaded.                                                  |
| A12 | Show series position, contributor roles and links, and sort by `sortAs`.                                                          | Series and authors parsed from plain text.                                             |
| A13 | Show accessibility metadata on the publication screen.                                                                            | Not shown.                                                                             |
| A14 | Honour `availability` (grey out unavailable items) and offer `sample` links as a preview.                                         | Not supported.                                                                         |
| A15 | Use `indirectAcquisition` to know what a packaged download contains before fetching it.                                           | Container contents guessed from file extension.                                        |

Existing workarounds for third-party servers stay in the app for those servers only; none may be required for OPDSy Server.

## 7. Functional requirements

### 7.1 OPDS catalogues

1. **Must** serve every library as OPDS 2.0 (`application/opds+json`) under `/opds/v2`, and as OPDS 1.2 Atom under `/opds/v1.2`. Equivalent feeds must link to each other with `rel="alternate"`.
2. **Must** implement every OPDS 2.0 collection role: `navigation`, `publications`, `images`, `facets` and `groups`. The root feed uses `groups` for shelves ("Continue reading", "Recently added") and `navigation` for "Libraries", "Authors", "Series", "Tags" and "Languages".
3. **Must** serve each publication as a standalone `application/opds-publication+json` document reachable from its `self` link.
4. **Must** paginate with `first`, `previous`, `next` and `last` links and include `numberOfItems`, `itemsPerPage` and `currentPage` metadata. OPDS 1.2 feeds carry the same four links plus `opensearch:totalResults`, `opensearch:itemsPerPage` and `opensearch:startIndex`. Page size configurable, default 50.
5. **Must** expose search as a templated `search` link (RFC 6570, `type="application/opds+json"`) in OPDS 2.0 and an OpenSearch 1.1 description served with `Content-Type: application/opensearchdescription+xml` in OPDS 1.2. Search must accept at least `query`, `title`, `author` and `language` template variables.
6. **Must** provide facets for format, language, series, read status and sort order, with `numberOfItems` on every facet link, the active facet marked with `rel="self"`, and OPDS 1.2 equivalents (`opds:facetGroup`, `opds:activeFacet`, `thr:count`).
7. **Must** populate Readium metadata wherever the source provides it: `identifier`, `title`, `sortAs`, `subtitle`, `author` and other contributor roles (each a contributor object with `name`, `sortAs` and a link to that contributor's feed), `language`, `publisher`, `published`, `modified`, `description`, `subject` (with `scheme` and `code` where known), `belongsTo` series and collections with `position`, `numberOfPages`, `duration` and `readingProgression`. OPDS 1.2 entries carry the Dublin Core equivalents and `link rel="related"` to series and author feeds.
8. **Must** provide a full-size cover and at least two thumbnail sizes (for example 256 px and 512 px wide) in the `images` collection, each with `type`, `width` and `height`.
9. **Must** use `http://opds-spec.org/acquisition/open-access` for downloads of the user's own files, with an accurate media type (see 7.3) and `length`.
10. **Must** use `indirectAcquisition` when a download is a container for another format, for example a multi-file audiobook delivered as a packaged Readium audiobook (`application/audiobook+zip`) containing `audio/mpeg` tracks.
11. **Must** set `properties.availability` on every acquisition link: `available` normally, `unavailable` (with `until` omitted) for publications whose files are temporarily missing during the grace period in 7.6.3.
12. **Should** offer a `http://opds-spec.org/acquisition/sample` link for comics and audiobooks, serving a preview (first 10 pages, or first 5 minutes) without counting towards progress.
13. **Must** include `modified` (2.0) and `updated` (1.2) timestamps on every feed and publication. Push notifications are out of scope.
14. **Must** perform content negotiation per RFC 9110 (including `q` values and wildcards). An explicitly requested media type that the server advertises must always be honoured.
15. **Must** return 401 responses with an Authentication for OPDS document (`application/opds-authentication+json`) in the body and a `Link` header with `rel="http://opds-spec.org/auth/document"`, as well as a `WWW-Authenticate: Basic` challenge. The root feed of every catalogue (1.2 and 2.0) must also link to the document so clients can discover it before a 401.
16. **Must** return all other errors (400, 403, 404, 406, 409, 429, 5xx) as RFC 9457 Problem Details.
17. **Must** expose schema.org accessibility metadata (`accessibility.conformsTo`, `accessMode`, `accessModeSufficient`, `feature`, `hazard`, `summary`) taken from EPUB files when present, and derive what can be inferred for other formats (for example `accessMode: auditory` for audiobooks, `visual` for comics).
18. **Must** apply HTTP caching to every resource: `ETag` and `Last-Modified` with 304 responses (see 9.1.4), `Cache-Control: private` on authenticated responses, and never `no-store` on downloads, pages or covers.

### 7.2 Comic page streaming

1. **Must** link each comic in OPDS 2.0 feeds to a Readium DiViNa manifest (`application/divina+json`) whose `readingOrder` lists one image per page with `type`, `width` and `height`, and serve it when that exact type is requested.
2. **Must** implement OPDS-PSE 1.2 on OPDS 1.2 feeds: a `http://vaemendis.net/opds-pse/stream` link with `{pageNumber}` and `{maxWidth}`, `pse:count`, `pse:lastRead` and `pse:lastReadDate`. Pages are numbered from 0; `lastRead` is numbered from 1, as the extension defines.
3. **Must** return PSE pages only as `image/jpeg`, `image/png` or `image/gif`, as PSE 1.2 requires, transcoding other formats (for example WebP, AVIF, JPEG XL). DiViNa manifests may serve the original format.
4. **Must not** split double-page spreads (PSE 1.2 leaves this to clients).
5. **Must** stream individual pages from CBZ, CBR, CB7, CBT and PDF without extracting the full archive to disk.
6. **Should** resize pages server-side when `maxWidth` is supplied, preserving aspect ratio.
7. **Must** accept the same credentials on manifests, pages and downloads as on feeds.

### 7.3 Supported formats

| Category | Extensions                                                       | Media type advertised                                                                                      |
| -------- | ---------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------- |
| E-book   | `.epub`                                                          | `application/epub+zip`                                                                                     |
| E-book   | `.pdf`                                                           | `application/pdf`                                                                                          |
| E-book   | `.mobi`, `.azw`, `.azw3`                                         | `application/x-mobipocket-ebook` / `application/vnd.amazon.ebook`                                          |
| E-book   | `.fb2`                                                           | `application/x-fictionbook+xml`                                                                            |
| Text     | `.md`, `.markdown`, `.txt`                                       | `text/markdown`, `text/plain`                                                                              |
| Comic    | `.cbz`, `.cbr`, `.cb7`, `.cbt`                                   | `application/vnd.comicbook+zip`, `application/vnd.comicbook-rar`, `application/x-cb7`, `application/x-cbt` |
| Audio    | `.m4b`, `.m4a`, `.mp3`, `.ogg`, `.opus`, `.flac`, `.aac`, `.wav` | Matching `audio/*` type                                                                                    |

1. **Must** extract title, authors, series, series index, language, description, publisher, publication date, tags and cover where the format provides them.
2. **Must** treat a directory of audio files as a single audiobook, ordered by track number then natural filename sort.
3. **Must** expose each audiobook as a Readium Audiobook manifest (`application/audiobook+json`) with a `readingOrder` of tracks (each with `duration`) and a `toc` built from M4B chapters or track titles.
4. **Must** offer multi-file audiobooks as a single download in the Readium packaged audiobook format (`application/audiobook+zip`), built on the fly without staging the whole archive on disk.
5. **Must** fall back to filename and directory parsing when embedded metadata is missing.
6. **Must** support HTTP range requests (206 Partial Content) for all downloads so audio can be streamed and large downloads resumed.
7. **Should** let markdown files declare title and author in YAML front matter.

### 7.4 Reading progress sync

1. **Must** implement OPDS Progression 1.0 per user per publication: `GET` returns the last-known Progression Document (`application/opds-progression+json`) or an empty payload; `PUT` stores one and returns 200 or 201.
2. **Must** advertise the endpoint on every publication, in both OPDS 2.0 and 1.2, with `rel="http://opds-spec.org/progression"` and an `authenticate` property pointing to the authentication document.
3. **Must** reject a `PUT` whose `modified` is older than the stored value with 409 and Problem Details type `https://registry.opds.io/error#progression-date`, and use the other error types the draft defines for 400 and 403.
4. **Must** store `references` as sent, and derive a page number from `progression` (or a page reference) for `pse:lastRead` on comics.
5. **Must** use stored progress to build the "Continue reading" group.
6. **Must not** implement Komga's Readium locator progression format or any other non-standard progression API.

### 7.5 Library organisation

Each library has one organisation mode.

1. **Must** support **filesystem mode**: the directory tree under the library root is published as-is for navigation, as Ubooquity does. Files are never moved or renamed. The library may be mounted read-only.
2. **Must** support **managed mode**: the administrator defines a path template (for example `{author}/{series}/{title}`), and the server presents the catalogue by that hierarchy using extracted metadata. Uploaded files are moved into the template structure.
3. **Must** support **hybrid mode**: the directory tree is used as the base, with administrator rules that override grouping for selected directories or metadata fields (for example "group everything under `/Comics` by series", "ignore directory names under `/Imports`").
4. **Must** allow per-library configuration of roots, include and exclude glob patterns, path templates and override rules in the admin UI, without code changes.
5. **Must** preview the effect of a template or rule change before it is applied, and must never move files without an explicit confirmation.
6. **Must** write a journal of every file move in managed mode so it can be undone.
7. **Must** document how each mode affects navigation, search, metadata extraction and updates.
8. **Should** let administrators upload book files into a managed library from the admin interface. Uploads are checked like scanned files and placed with the managed import, and are refused for filesystem and hybrid libraries.

### 7.6 Scanning and change detection

1. **Must** detect added, changed, moved and deleted files using filesystem events plus a scheduled reconciliation scan (default every 6 hours, configurable). In 2.0 an administrator **should** be able to turn the watcher off and change the reconciliation interval (15 minutes to 30 days, or never) in the admin interface, taking effect without a restart.
2. **Must** identify files by content hash and size so a moved or renamed file keeps its metadata, progress and identifiers.
3. **Must** hide publications whose files have disappeared from navigation and acquisition feeds (their publication documents stay reachable, marked `unavailable` per 7.1.11), and purge them after a configurable grace period (default 7 days), so a temporarily unmounted drive does not wipe reading progress.
4. **Must** run scans in the background without blocking feed requests, and must publish catalogue changes atomically per batch.
5. **Must** allow an administrator to trigger a full rescan or a rescan of one library.
6. **Must** keep metadata edits made in the admin UI separate from extracted metadata, so a rescan never overwrites manual edits.
7. **Should** keep a history of metadata edits per publication with the ability to roll back to an earlier version. File contents are not versioned.
8. **Should** report exact duplicates (same content hash) and likely duplicates (same normalised title and first author, in any format), and let an administrator delete a chosen copy from a managed library.
9. **Should** let an administrator look publications up with the documented APIs of known metadata providers (no scraping), compare scored candidates field by field and apply chosen fields as a reversible metadata edit that never changes a locked field. Lookups **must** be off until an administrator enables them and a provider, **must** reach only that provider's HTTPS hosts, and **must** never return or log API keys. Optional automatic filling, also off by default, fills only empty fields.

### 7.7 Users and access control

1. **Must** require creation of an administrator account during first-run setup. There are no default credentials.
2. **Must** support multiple users with roles `admin` and `reader`.
3. **Must** allow each library to be restricted to selected users.
4. **Must** authenticate OPDS clients with HTTP Basic (username and password) advertised through the Authentication for OPDS document. Password-only or shared-password schemes are not supported.
5. **Must** keep anonymous access disabled by default; an administrator may enable it per library.
6. **Should** support per-device app passwords that can be revoked without changing the main password.
7. **Could** add the OAuth 2.0 resource owner password grant (`http://opds-spec.org/auth/oauth/password`) so clients can hold revocable tokens instead of passwords.
8. **Must** lock out or slow down repeated failed logins per account and per IP address.
9. **Must not** accept credentials in URL paths or query strings (as some servers do with API keys).

### 7.8 Admin interface

1. **Must** provide a first-run setup wizard: create admin, add first library, choose organisation mode, start initial scan.
2. **Must** provide screens for libraries, users, scan status and history, server settings, logs and system health.
3. **Must** show the OPDS URLs (1.2 and 2.0) for each library with a copy button and a QR code for adding the server to the OPDSy app.
4. **Must** allow editing publication metadata and covers.
5. **Must** check GitHub Releases for a newer version and show an "update available" notice with the exact upgrade command. The server must not attempt to replace its own container.
6. **Must** be fully responsive from 320 px wide upwards.
7. **Should** expose each user's own collections of publications across libraries in OPDS through a navigation feed, a feed per collection and `belongsTo.collection` (7.1 item 7), filtered by library access. Collections are managed in the web library (7.10 item 7) and the OPDSy app, not in the admin interface.

### 7.9 Data export and import

1. **Must** export configuration, users (with hashed passwords only), metadata edits and reading progress to a single versioned archive.
2. **Must** import that archive into a fresh installation.
3. **Should** export reading progress per user as JSON.

### 7.10 Web library (2.0)

1. **Should** let every signed-in user, administrator or reader, browse the libraries they can access in the browser: home shelves (continue reading, recently added, per library), a searchable list with filters, sorting and paging, and pages for a publication, a series, an author and a collection. Access **must** follow 7.7 item 3 exactly as the OPDS catalogue does.
2. **Must** keep the admin interface and admin API for administrators only, and reuse its session cookie, antiforgery, HTTPS rules, lockout and rate limits. App passwords **must not** start a web session.
3. **Should** provide in-browser readers without new dependencies: EPUB chapter by chapter, comics and other paged books from the page streaming endpoints, PDF from the same page endpoints with the browser's own viewer as a fallback and audiobooks with HTML5 audio.
4. **Must** store reading positions from the web readers as OPDS Progression documents in the same store as 7.4, so the web and OPDS clients resume from the same place.
5. **Must** serve EPUB content only from inside the book's archive, safe against path traversal and archive bombs, with a content security policy and a sandboxed frame that stop the book's scripts and any request to another origin.
6. **Must** let an administrator turn the web library off, in configuration (`Opdsy:WebLibrary:Enabled`) or in the admin interface. When off, its pages and API answer 404 and readers cannot sign in to the web; the admin interface and OPDS are unaffected.
7. **Should** let every signed-in user, administrator or reader, create, edit, delete and reorder their own private collections in the web library, add or remove publications from a book page or a selection, and show chosen collections as Home rows. Names are limited to 60 characters and descriptions to 280, matching the OPDSy app.

## 8. Design requirements

1. **Must** use the OPDSy app's design tokens: dark-first palette (`bg #0B0B0F`, `surface #15151D`, `surfaceAlt #1E1E2A`, `border #2A2A38`, `text #F5F5FA`, `textMuted #9A9AB0`), default accent `#7C5CFF` and the same accent presets.
2. **Must** derive foreground colours on the accent using the app's contrast rule (choose black or white by measured WCAG contrast).
3. **Must** match the app's typography, spacing scale, corner radii, iconography and component patterns (cards, sheets, toasts, empty states).
4. **Must** use the OPDSy logo and brand assets for favicon, header and OPDS feed icon, loaded from `branding/` (see 13.1.10).
5. **Should** offer the same light theme option as the app.
6. **Must** reuse interaction patterns from the app: loading skeletons, pull-to-refresh equivalent (manual refresh), confirmation before destructive actions.
7. **Must** show the OPDSy app icon in the top left corner of every admin UI screen, including the setup wizard, sign-in and error pages:
   - It stays visible whilst scrolling (fixed or sticky header) and at every breakpoint down to 320 px; it must never be collapsed into a menu.
   - It stays in the top left in right-to-left locales too, as a fixed brand anchor.
   - It links to the dashboard (or to the sign-in page when signed out), has the accessible name "OPDSy home" and a touch target of at least 44 by 44 px.
   - It uses the same icon asset as the OPDSy app, served as SVG with a PNG fallback.

## 9. Non-functional requirements

### 9.1 Performance

Reference hardware: Raspberry Pi 5 (4 GB) and a 4-core x86 machine, both with SSD storage.

1. **Must** return a 50-item feed page in under 300 ms p95 on the Pi for a 50,000-publication library, and under 100 ms on x86.
2. **Must** return search results in under 500 ms p95 on the Pi for the same library.
3. **Must** idle under 150 MB resident memory.
4. **Must** support ETag and `Last-Modified` with `304 Not Modified` responses, and `If-Range` with range requests, on feeds, manifests, covers, pages and downloads.
5. **Must** cache generated thumbnails on disk under `/config/cache`, with a configurable size limit.
6. **Must** throttle background scanning so feed latency targets hold during a scan.

### 9.2 Security

1. **Must** serve all authenticated traffic over HTTPS in production. TLS may terminate at a reverse proxy (Caddy, Traefik or nginx); the server must honour configured `X-Forwarded-*` headers from trusted proxies only.
2. **Must** refuse HTTP Basic authentication over plain HTTP unless the administrator explicitly allows it for local networks.
3. **Must** prevent path traversal: every file served must resolve inside a configured library root.
4. **Must** disable DTD processing and external entities for all XML parsing (EPUB, FB2, ComicInfo, OPF).
5. **Must** cap archive entry count, uncompressed size and compression ratio to defeat archive bombs.
6. **Must** rate limit authentication, search and page streaming endpoints separately.
7. **Must** send security headers for the admin UI (Content-Security-Policy, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors 'none'`) and use `SameSite=Strict`, `HttpOnly`, `Secure` cookies.
8. **Must** read secrets from environment variables or Docker secrets, never from committed files.
9. **Must** never include stack traces or internal paths in responses.
10. **Must** run as a non-root user in the container.
11. **Must** log authentication events and administrative changes to an audit log.

### 9.3 Reliability

1. **Must** survive restarts mid-scan without corrupting the database; scans resume or restart cleanly.
2. **Must** stay available, serving existing catalogue data, when a library root is temporarily unavailable.
3. **Must** take an automatic daily SQLite backup with configurable retention (default 7).
4. **Must** document restore steps and test them in CI.

### 9.4 Accessibility

1. **Must** meet WCAG 2.2 AA in the admin UI, verified by automated axe checks and manual keyboard and screen reader testing.
2. **Must** provide a skip link, visible focus states and labelled controls.

### 9.5 Internationalisation

1. **Must** support the same locales as the OPDSy app in the admin UI, including right-to-left layouts.
2. **Must** preserve publication language metadata and expose it in feeds and language facets.
3. **Must** store and serve all text as UTF-8 and handle non-Latin filenames.

### 9.6 Compatibility

1. **Must** pass an interoperability test run against: OPDSy app (Android), KOReader, Thorium Reader, Panels (iOS) and Chunky (iOS).
2. **Must not** add client-specific behaviour or user-agent sniffing. Where a third-party client deviates from a standard, record it in `docs/conformance.md` and report it upstream; do not work around it in the server.
3. **Must** keep OPDS URLs stable across releases; breaking changes require a new versioned path.

### 9.7 Maintainability

1. **Must** separate OPDS feed generation, library scanning, metadata extraction, authentication and administration into distinct projects or modules with clear interfaces.
2. **Must** cover feed output with snapshot tests and schema validation.
3. **Must** keep documentation in the repository in step with features; a feature is not done until it is documented.

### 9.8 Observability

1. **Must** expose `/health/live` and `/health/ready` (database reachable, library roots mounted).
2. **Must** emit structured logs with request IDs.
3. **Should** expose Prometheus metrics: request rate and latency, scan duration, library size, cache size.
4. **Must** show stale, missing and unindexed publications in the admin UI.

### 9.9 Code hygiene

These rules apply to every contribution, internal or external, and are enforced in CI wherever a tool can check them.

**General**

1. **Must** keep a single source of style: `.editorconfig` for C#, Prettier for TypeScript, CSS and Markdown. CI fails on any formatting difference.
2. **Must** keep code self-explanatory through naming and small units. Comments are only for non-obvious reasons, chiefly a reference to the standard clause or `docs/conformance.md` entry that explains a behaviour. Commented-out code is not allowed.
3. **Must** not merge `TODO` or `FIXME` markers without a linked issue number.
4. **Must** remove dead code, unused dependencies, unused exports and unused files in the same pull request that makes them unused.
5. **Must** avoid duplication between the OPDS 1.2 and 2.0 layers: both are rendered from one shared publication model.
6. **Must** keep functions short and focused: cyclomatic complexity of 15 or less per method or function, enforced by analysers and fallow.
7. **Must** use Conventional Commits for commit messages and pull request titles, which also drive the generated release notes.
8. **Should** keep pull requests under about 400 changed lines, excluding generated code and fixtures, and limit each to a single concern.
9. **Must** record significant technical decisions as architecture decision records in `docs/adr/`, numbered and never rewritten (superseded instead).
10. **Must** never hand-edit generated code (EF Core migrations after review, JSON source generation output, OpenAPI documents); generated code is excluded from coverage and style rules.

**C# and .NET**

11. **Must** build with nullable reference types, `TreatWarningsAsErrors`, `AnalysisLevel` `latest-recommended` and code style enforced on build (`EnforceCodeStyleInBuild`).
12. **Must** use central package management (`Directory.Packages.props`) with lock files, restored in locked mode in CI.
13. **Must** make types `internal` and `sealed` by default, use records for DTOs and file-scoped namespaces, and keep one top-level type per file.
14. **Must** be asynchronous end to end with a `CancellationToken` passed through; `.Result`, `.Wait()` and `async void` are not allowed.
15. **Must** use constructor dependency injection; no service locator, no mutable static state.
16. **Must** obtain time through `TimeProvider` and randomness through an injected source, so tests are deterministic.
17. **Must** use structured logging message templates (no string interpolation in log calls) and never log secrets, credentials or full file system paths from users' libraries above debug level.
18. **Must** not swallow exceptions or use them for control flow; mapping to Problem Details happens in one place.

**TypeScript and React**

19. **Must** use TypeScript strict mode with typescript-eslint `strict-type-checked`; `any`, `@ts-ignore` and unexplained non-null assertions are errors.
20. **Must** enforce React hooks rules and jsx-a11y lint rules.
21. **Must** run fallow in CI to catch dead code, unused or unlisted dependencies, duplication, circular dependencies and complexity hotspots.
22. **Must** commit `package-lock.json` and install with `npm ci`.

**Tests**

23. **Must** reach at least 80% line coverage on the Opds, Auth and Library projects, and must not reduce coverage on any project in a pull request.
24. **Must** write deterministic tests: no sleeps, no real network, no dependence on test order; time through a fake `TimeProvider`.
25. **Must** name tests by behaviour (for example `Put_WithOlderModified_Returns409`) and keep one behaviour per test.
26. **Must** accompany every bug fix with a test that fails without the fix.

**Dependencies**

27. **Must** justify every new dependency in the pull request (why it is needed, licence, maintenance, known vulnerabilities) and prefer the .NET base class library or ASP.NET Core built-ins where they suffice.
28. **Must** keep dependencies current with grouped weekly Dependabot updates, merged once CI passes.

### 9.10 Linting and static analysis

Every lint and analyser run treats warnings as errors (`--max-warnings 0` for ESLint, `TreatWarningsAsErrors` for .NET). Suppressions must be scoped to a single line or member, carry a written reason, and are reviewed like code.

**TypeScript compiler (`tsconfig.json`)**

1. **Must** enable `strict`, `noUncheckedIndexedAccess`, `exactOptionalPropertyTypes`, `noImplicitOverride`, `noImplicitReturns`, `noFallthroughCasesInSwitch`, `noUnusedLocals`, `noUnusedParameters` and `verbatimModuleSyntax`.
2. **Must** run `tsc --noEmit` in CI as a separate step from the build.

**ESLint (flat config, `eslint.config.ts`)**

3. **Must** extend, in this order: `@eslint/js` recommended, typescript-eslint `strictTypeChecked` and `stylisticTypeChecked` (with `projectService`), eslint-plugin-react `recommended` and `jsx-runtime`, eslint-plugin-react-hooks `recommended`, eslint-plugin-jsx-a11y `strict`, `@tanstack/eslint-plugin-query` `recommended`, eslint-plugin-react-refresh, `@eslint-community/eslint-plugin-eslint-comments` `recommended`, and `eslint-config-prettier` last so formatting is left to Prettier.
4. **Must** set `linterOptions.reportUnusedDisableDirectives` to `error`.
5. **Must** configure these rules as errors:

| Area                 | Rules                                                                                                                                                                                                                                      |
| -------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Correctness          | `eqeqeq`, `no-console`, `no-var`, `prefer-const`, `curly` (`all`), `no-implicit-coercion`, `@typescript-eslint/switch-exhaustiveness-check`                                                                                                |
| Types                | `@typescript-eslint/no-explicit-any`, `no-non-null-assertion`, `ban-ts-comment` (`ts-expect-error` only, with a description), `consistent-type-imports`, `consistent-type-definitions` (`interface`), `explicit-module-boundary-types`     |
| Promises             | `@typescript-eslint/no-floating-promises`, `no-misused-promises`, `await-thenable`, `return-await` (`in-try-catch`)                                                                                                                        |
| Complexity           | `complexity` (15), `max-depth` (4), `max-params` (4), `no-nested-ternary`, `max-lines` (300 per file, excluding blank lines and comments)                                                                                                  |
| Naming               | `@typescript-eslint/naming-convention`: PascalCase for components, types and interfaces; camelCase for functions and variables; hooks start with `use`; UPPER_CASE allowed only for module-level constants                                 |
| React                | `react/no-danger`, `react/no-array-index-key`, `react/jsx-no-useless-fragment`, `react/self-closing-comp`, `react/forbid-dom-props` (`style`, so styling stays in CSS Modules), `react/jsx-no-target-blank`, `react-hooks/exhaustive-deps` |
| Accessibility        | all `jsx-a11y` strict rules, with `jsx-a11y/no-autofocus` and `jsx-a11y/anchor-is-valid` explicitly enabled                                                                                                                                |
| Internationalisation | `i18next/no-literal-string` (`mode: jsx-only`), so every visible string goes through translations (9.5)                                                                                                                                    |
| Suppressions         | `@eslint-community/eslint-comments/require-description`, `no-unlimited-disable`, `no-unused-disable`                                                                                                                                       |

6. **Must** apply eslint-plugin-vitest `recommended` to unit tests and eslint-plugin-playwright `recommended` to end-to-end tests, allowing test-only relaxations (for example non-null assertions) in those files only.

**Prettier**

7. **Must** use one shared configuration for TypeScript, JSON, CSS, YAML and Markdown: `printWidth` 100, `singleQuote` true, `trailingComma` `all`, `semi` true, `endOfLine` `lf`. CI runs `prettier --check`.

**Stylelint (CSS Modules)**

8. **Must** use `stylelint-config-standard` and `stylelint-config-css-modules`, with `declaration-no-important`, `selector-max-id` 0, `color-no-hex` and `color-named: never` outside the design tokens file, so colours always come from tokens (section 8).

**Markdown**

9. **Must** lint `docs/` and root Markdown files with markdownlint-cli2 and check links with lychee, because documentation is a deliverable (section 11).

**.NET analysers (`.editorconfig` and `Directory.Build.props`)**

10. **Must** set `AnalysisLevel` to `latest-recommended`, `EnforceCodeStyleInBuild` true and `GenerateDocumentationFile` true (with CS1591 suppressed), so IDE rules run in CI.
11. **Must** raise these to errors:

| Area        | Rules                                                                                                                                                                                                                             |
| ----------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Style       | `IDE0005` unused usings, `IDE0161` file-scoped namespaces, `IDE0040` explicit accessibility, `IDE0044` readonly fields, `IDE0052` and `IDE0051` unused private members, `IDE0060` unused parameters, `IDE0090` target-typed `new` |
| Async       | `CA2016` forward `CancellationToken`, `CA1849` call async methods in async code, `CA2012` use `ValueTask` correctly; `CA2007` disabled (ASP.NET Core has no synchronisation context)                                              |
| Logging     | `CA2254` constant log templates, `CA1848` source-generated `LoggerMessage` for hot paths                                                                                                                                          |
| Complexity  | `CA1502` with a threshold of 15 configured in `CodeMetricsConfig.txt`, `CA1506` excessive class coupling                                                                                                                          |
| Security    | `CA3075` and `CA3077` insecure XML processing, `CA2100` SQL built from input, `CA5350` and `CA5351` weak cryptography, `CA5394` insecure randomness, `CA3003` file path injection                                                 |
| Reliability | `CA2000` dispose objects, `CA1031` catching general exceptions (allowed only at the Problem Details boundary), `CA1062` validate public arguments                                                                                 |

12. **Must not** add third-party analyser packages without the justification required by 9.9.27; built-in analysers come first.

**Running locally**

13. **Must** provide single commands that match CI: `dotnet format --verify-no-changes` and `dotnet build` for the server, `npm run lint` (ESLint, Stylelint, Prettier check, `tsc --noEmit`) for the admin UI, and `npm run lint:docs` for Markdown.
14. **Should** offer an optional pre-commit hook that runs the same commands on staged files; CI remains the gate.

## 10. Deployment

1. **Must** publish a multi-architecture image (`amd64`, `arm64`) to GHCR for every release, tagged with the version, the minor version and `latest`.
2. **Must** use these container paths:
   - `/config`: database, settings, cache, backups (read-write, persistent).
   - `/books` (or any number of extra mounts): library roots, read-only recommended for filesystem mode.
3. **Must** run as the UID and GID set with Docker's `user` option (for example `user: "1000:1000"` in Compose), so files under `/config` belong to the host user, and **must** honour `TZ`. `PUID` and `PGID` are not supported: the chiseled image has no shell to switch user at start-up, and running as the requested user from the outset is more secure. The documentation must show the equivalent `user` setting for people moving from images that use `PUID` and `PGID`.
4. **Must** provide a `docker-compose.yml` example and a reverse proxy example (Caddy) with HTTPS.
5. **Must** listen on a single configurable port (default 8080).
6. **Must** support running several independent instances on one host (different ports and `/config` volumes).
7. **Should** offer a plain `dotnet` self-contained build for users who do not run Docker (Windows, macOS, Linux).

## 11. Documentation

The repository **must** contain:

1. Quick start (Docker Compose, under 5 minutes).
2. Configuration reference for every setting and environment variable.
3. Library organisation guide covering filesystem, managed and hybrid modes with examples.
4. Reverse proxy and HTTPS guide.
5. Adding the server to OPDSy and other readers.
6. Upgrade, rollback, backup, restore and uninstall procedures.
7. Troubleshooting guide (permissions, file watching on network shares, auth failures, missing covers).

## 12. Acceptance criteria

The first release is complete when:

1. A fresh install via Docker Compose reaches the setup wizard, and the wizard produces a working library.
2. With the app changes in section 6 in place, the OPDSy app can add the server via the QR code, sign in through the authentication document, browse, search, download every supported format, stream comics from DiViNa manifests and play an audiobook from its manifest with chapter navigation, using no server-specific code paths.
3. Progress saved in the OPDSy app through OPDS Progression appears in "Continue reading" and in `pse:lastRead`, and a stale write is rejected with 409.
4. KOReader, Thorium, Panels and Chunky can browse and download from the same server.
5. All three organisation modes work, and a managed-mode move can be previewed and undone.
6. Adding, renaming, moving and deleting files is reflected in feeds after the next event or scan, without losing progress for moved files.
7. Unauthenticated and unauthorised requests are rejected for protected libraries, with an authentication document on every 401.
8. Performance targets in 9.1 are met on the reference hardware.
9. The conformance suite (4.1) passes, and every OPDS 2.0, authentication and progression document passes schema validation in CI.
10. Admin UI passes automated axe checks with no serious or critical issues.
11. Backup, restore, export and import round-trip successfully.
12. All documentation in section 11 exists.

## 13. Repository

- Organisation and repository: `BinaryMeadow/opdsy-server` (the original draft spelled this "BinaryMeadown", assumed to be a typo given the binarymeadow.com domain).
- Container image: `ghcr.io/binarymeadow/opdsy-server`.

### 13.1 Public, open-source project

The repository is public and the server is intended for anyone to self-host, with any conformant OPDS client, not only OPDSy.

1. **Must** release the code under the Apache License 2.0, with `LICENSE` and `NOTICE` files in the repository root. Apache 2.0 is permissive, includes an explicit patent grant, and (section 6) grants no rights to the licensor's trade marks, which supports 13.1.10.
2. **Must** include `README.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md` (private vulnerability reporting through GitHub security advisories), issue and pull request templates, and a `CHANGELOG.md`.
3. **Must** keep every dependency licence compatible with the project licence, and ship a third-party notices file in the image and release artefacts.
4. **Must** use only redistributable test fixtures (public domain or openly licensed books, comics and audio, for example Standard Ebooks, Project Gutenberg and LibriVox) and record their sources and licences.
5. **Must** never commit secrets, private paths or personal libraries; CI must run secret scanning and push protection.
6. **Must** protect the default branch: pull requests only, required status checks (build, tests, conformance, CodeQL) and signed release tags.
7. **Must** publish container images with an SBOM and build provenance attestation.
8. **Must not** send telemetry. The only outbound calls are the optional GitHub Releases update check (7.8.5), which administrators can disable, and online metadata lookups (7.6.9), which are off until an administrator enables them.
9. **Must** describe the server in neutral terms in user documentation: OPDSy is the reference client, but setup guides cover other readers equally (see 11.5).
10. **Must** reserve the OPDSy and BinaryMeadow names, logos and icons for official builds:
    - Brand assets live only in `branding/`, are excluded from the Apache 2.0 licence, and carry an all rights reserved notice.
    - `TRADEMARKS.md` states that forks and redistributions must remove or replace the brand assets and must not use the OPDSy name for their builds, images or services; descriptive references (for example "compatible with the OPDSy app") remain allowed.
    - The build reads every brand asset from `branding/` only, and must still build and run with a neutral placeholder set (`branding/placeholder/`) so forks can rebrand without code changes.
    - Only images published from `BinaryMeadow/opdsy-server` may use the brand assets; CI on forks builds with the placeholder set by default.

### 13.2 Private phase

The repository starts private and becomes public later. GitHub Actions minutes are limited while it is private, so:

1. **Must not** run builds, tests, container builds or scans in GitHub Actions while the repository is private. No workflow files are added until it goes public.
2. **Must** provide a single local script (`./verify.sh`, with `verify.ps1` for Windows) that runs every check CI would run: formatting, analysers, build, tests with coverage gates, linting, the conformance suite against a local server, and documentation linting. It is run before every push, optionally through a `pre-push` Git hook.
3. **Must** build and publish release images from a maintainer machine with `docker buildx` while private, using the same Dockerfile CI will use later.
4. **Should** keep Dependabot version updates enabled (they do not use Actions minutes), scheduled monthly and grouped.
5. **Must**, on going public, add the GitHub Actions workflows that mirror `verify.sh`, enable secret scanning with push protection and branch rulesets with required checks (13.1.5, 13.1.6), and publish images from CI with SBOM and provenance (13.1.7).

## 14. Open questions

1. Resolved: Apache 2.0 (13.1.1), with branding reserved (13.1.10).
2. Resolved: a web library with lightweight in-browser readers is part of 2.0 (7.10, ADRs 0029 and 0030).
3. Resolved: online metadata lookups are part of 2.0 (7.6.9, ADR 0028).
4. Whether MOBI/AZW3 files should be converted to EPUB on the fly for clients that cannot open them.
5. How to handle changes to the Authentication for OPDS and OPDS Progression drafts after release (proposed: support the pinned version plus the latest for one release cycle).
6. Whether to contribute the conformance suite to the OPDS community as a shared server test kit.

## 15. Changes from the original draft

- Adopted a standards-first principle (2.1): the server conforms strictly to the current OPDS standards and the OPDSy app adapts to it (section 6), instead of the server mirroring workarounds the app carries for other servers.
- Replaced "OPDSY 2.0" with a pinned standards baseline (section 4): OPDS 2.0 as primary, OPDS 1.2 and OPDS-PSE 1.2 for compatibility, plus Readium DiViNa and Audiobook profiles, Authentication for OPDS 1.0 and OPDS Progression 1.0.
- Corrected OPDS-PSE: it is the Page Streaming Extension for comics, not an authentication standard.
- Replaced the Komga-style Readium locator progression with OPDS Progression 1.0, and dropped password-only Basic auth and wildcard `Accept` fallbacks, which existed only to accommodate non-conformant servers.
- Added a conformance suite and `docs/conformance.md` as release gates.
- Added the full list of formats the OPDSy app opens (including markdown, FB2, MOBI, CB7, CBT and multi-file audiobooks), OpenSearch and range requests.
- Replaced the open-ended stack description with concrete technology decisions.
- Made performance, accessibility and security requirements measurable.
- Clarified "versioning and rollback": metadata edits and managed-mode file moves are versioned and reversible; file contents are not.
- Clarified "update button": the admin UI notifies and gives instructions, it does not self-update the container.
- Clarified "scaling multiple instances": independent instances are supported; replicas sharing one library database are out of scope.
- Moved "content syndication and aggregation" out of scope for the first release.
- Kept from the original: markdown handling, caching and conditional requests, data export and import, internationalisation, backup and recovery, all of which had been dropped or weakened in the previous V2 draft.
- Removed duplicated requirements and the "as per OPDSY 2.0 standards" phrasing, which referred to rules those standards do not define (rate limiting, backups, logging).
- Added section 4.2, mapping every OPDS 2.0 gap found in the servers the app supports today to the requirement that closes it: image dimensions, facet counts, full pagination, rich metadata, `indirectAcquisition`, `availability`, `sample`, packaged audiobooks, mandatory accessibility metadata, auth document discovery from root feeds, correct OpenSearch content type and download caching.
- Added app changes A10 to A15 so OPDSy uses those features.
- Added section 13.1: the repository is public and open source, so it needs an OSI licence, community health files, redistributable test fixtures, supply-chain attestations, no telemetry and client-neutral documentation.
- Decided the licence (Apache 2.0) and reserved the OPDSy branding for official builds (13.1.1, 13.1.10).
- Replaced `PUID`/`PGID` with Docker's `user` option, because the chiseled image cannot switch user at start-up (10.3).
- Added section 9.9, code hygiene: style, comments, complexity, commits, decision records, C# and TypeScript rules, test quality and dependency rules.
- Added section 9.10, linting and static analysis: TypeScript compiler options, ESLint presets and rules, Prettier, Stylelint, Markdown linting and .NET analyser rules, all with warnings as errors.
- Added section 13.2, private phase: no GitHub Actions while the repository is private; a local `verify.sh` script is the quality gate and release images are built locally.
- Replaced JsonSchema.Net with NJsonSchema for schema validation, because JsonSchema.Net binaries now carry a maintenance fee EULA (5.1).
- The OPDS JSON Schemas are fetched by pinned commit with hash verification, not committed, because their repositories carry no licence (4.1, 13.1).
- Added 2.0 requirements for curated collections (7.8 item 7), uploads into managed libraries (7.5 item 8) and duplicate detection (7.6 item 8).
- Moved online metadata enrichment into scope for 2.0 as opt-in lookups from six provider APIs, with field locks, reversible applies and no outbound request by default (7.6.9, 13.1.8).
- Moved a browser reader into scope for 2.0 as the web library (7.10): browsing and readers for every signed-in user, progress shared through OPDS Progression, a sandboxed EPUB reader and a switch to turn it off; added admin control of the scan watcher and reconciliation interval (7.6 item 1).
