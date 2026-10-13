# 0020. OPDS 1.2 compatibility layer

- Status: Proposed
- Plan tasks: 9.1 to 9.6, decision D6

## Context

Phase 9 serves the catalogue as OPDS 1.2 Atom under `/opds/v1.2` for readers that do not speak OPDS 2.0, with OpenSearch 1.1, facets and OPDS-PSE 1.2 page streaming (spec 7.1.1, 7.1.4 to 7.1.6, 7.2.2 to 7.2.4, 9.6.1). Spec 9.6.1 requires both layers to be rendered from one shared publication model, and the OPDS 2.0 output must stay unchanged apart from additive `alternate` links. The OPDSy app parses Atom with fast-xml-parser, which keeps namespace prefixes in element names, and it reads PSE attributes by local name.

## Decision

- **One model, two renderers.** Every OPDS 2.0 feed and publication handler returns an `OpdsDocumentResult` holding the shared `OpdsFeed` or `OpdsPublication`. Routes under `/opds/v2` render it as JSON; the same handlers mapped under `/opds/v1.2`, marked with endpoint metadata, render it as Atom with `XmlWriter`. Paging, search, facets, counts, access control, rate limits and caching headers therefore match by construction.
- **Media types.** Navigation feeds (the root, libraries, authors, series, tags and languages lists) are `application/atom+xml;profile=opds-catalog;kind=navigation`; every other feed is `kind=acquisition`; standalone entries are `application/atom+xml;type=entry;profile=opds-catalog`. Content negotiation treats `application/xml` as matching any `+xml` type, as it already did for `+json`.
- **Namespaces.** Atom is the default namespace so unprefixed `feed`, `entry` and `link` work in parsers that keep prefixes. `dc` is bound to `http://purl.org/dc/terms/`, as in the OPDS 1.2 examples, with `opds`, `opensearch`, `thr` and `pse` prefixes. Characters that XML 1.0 forbids are dropped from text.
- **Entries.** Navigation links and root groups become entries whose first link is `rel="subsection"` with `thr:count` and a "N items" text summary. Publication entries carry `author` and `contributor`, `dc:identifier`, `dc:language`, `dc:publisher`, `dc:issued`, `category`, the sanitised description as `content type="html"`, `related` links to series and author feeds, acquisition links with `length` and `opds:indirectAcquisition`, `image` and `thumbnail` links and the progression link. Acquisitions marked `unavailable` in OPDS 2.0 are omitted, because OPDS 1.2 has no availability property.
- **Alternates.** Every 2.0 feed and publication document links its 1.2 equivalent with `rel="alternate"`, and every 1.2 feed and entry links back. Resource links (downloads, covers, pages, manifests, progression) stay under `/opds/v2` and are shared.
- **OpenSearch.** `/opds/v1.2/opensearch.xml` is served as `application/opensearchdescription+xml` with Url templates for the Atom acquisition type, plain `application/atom+xml` and `application/opds+json`. Feeds also carry a direct `{searchTerms}` search link, which several readers prefer. Paged feeds carry `first`, `previous`, `next` and `last` links with `opensearch:totalResults`, `itemsPerPage` and `startIndex`.
- **PSE.** Comic entries carry a `http://vaemendis.net/opds-pse/stream` link to `/opds/v1.2/publications/{id}/pse/{pageNumber}?maxWidth={maxWidth}` typed `image/jpeg`, with `pse:count` and, when the user has progress, `pse:lastRead` (numbered from 1) and `pse:lastReadDate` from the phase 8 progression. Pages are numbered from 0 and served by the phase 6 page service through a compatible path: JPEG, PNG and GIF pages are served as they are, other formats are transcoded once with SkiaSharp and cached under a separate `-c` key. Spreads are never split.
- **Undecodable pages.** SkiaSharp decodes WebP but not AVIF or JPEG XL, and no approved package does. Comics with such pages are flagged at scan time (`LibraryFile.HasUndecodablePages`, extraction version 3, so existing comics are read again once) and have no PSE link; their PSE route returns `404`. They remain available through DiViNa and downloads.
- **Validation.** `verify.sh` and `verify.ps1` dump every Atom document the conformance crawler fetches and validate them with jing against the RELAX NG schema in RFC 4287 Appendix B, as amended in ADR 0006.

## Consequences

- OPDS 1.2 and 2.0 cannot drift apart: a new feed or facet appears in both, and the conformance suite compares their counts.
- The PSE link type is always `image/jpeg`, the type PSE 1.2 expects, although a page may be served as PNG or GIF; the response `Content-Type` is always accurate.
- AVIF and JPEG XL comics cannot be read in PSE-only clients until a decoder is approved.
- KOReader and Thorium compatibility (milestone M3) is a manual check recorded in `docs/conformance.md`, not yet performed.
