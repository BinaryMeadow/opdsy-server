# 0018. Audiobooks

- Status: Proposed
- Plan tasks: 7.1 to 7.4

## Context

Phase 7 serves audiobooks as Readium audiobook manifests, streams their tracks, offers a packaged audiobook and a five-minute sample (spec 7.1.10, 7.1.12, 7.3.3, 7.3.4, 7.3.6). Phase 4 already groups a folder of tracks into one publication and reads durations, tags and M4B chapters with ATL. Audiobooks can be several gigabytes and hundreds of tracks, the container's root filesystem is read-only, and a package download over a mobile connection must be resumable. ATL reads MP4 but cannot write it, and no approved package remuxes audio. The OPDSy app has no audiobook client code yet, so the existing OPDS 2.0 feed shape must stay as it is and new links must only be added.

## Decision

- **Manifest.** `/opds/v2/publications/{id}/audiobook` serves a Readium Web Publication Manifest with `conformsTo` the audiobook profile, typed `application/audiobook+json`, only when that type is acceptable, as the DiViNa manifest does. `readingOrder` has one item per available track, in the grouper's order, with `href`, `type`, `duration`, `title` and `bitrate` where known. `toc` lists M4B chapters as media fragments on their track (`#t=450.5`); without chapters it lists one entry per track, titled from its tag or "Track N". Missing and offline tracks and tracks without a duration are left out. The publication links the manifest as `alternate`. Readium publishes no audiobook-specific JSON schema, so tests and the conformance suite validate against the pinned Web Publication Manifest schema and check the profile rules by hand.
- **Tracks.** Track `href`s are the existing download URLs, so tracks reuse the download handler's per-library access check, media type, `ETag`, `Last-Modified`, range, `If-Range`, `416` and conditional request handling. No second streaming path exists.
- **Track metadata.** Each audio file stores its own title, bitrate and a CRC-32 checksum (`LibraryFiles.TrackTitle`, `Bitrate`, `Crc32`). Titles and bitrates are read during scanning; the extraction version is raised so existing audiobooks are read once more. The checksum is computed on the first full package request and kept only if the file's length and modified time are unchanged afterwards.
- **Package.** `/audiobook/package` serves `application/audiobook+zip` for books with two or more tracks: `manifest.json` with relative `href`s, then `audio/NNN-name` for each track, every entry stored. The layout is computed from the stored lengths alone, so `Content-Length`, ranges and `416` are known before any byte is read, and `HEAD`, `304` and range requests that skip the central directory never need checksums. The body is a read-only seekable stream over in-memory headers and file segments read with `RandomAccess`, so nothing is written to disk and memory stays small. ZIP64 records are added when the total size or any offset passes 4 GB or the entry count passes 65,535; the boundary logic is unit-tested with synthetic sizes rather than large files. The `ETag` is a hash of the manifest and each track's identity, length and checksum. If a track's length no longer matches, or its checksum cannot be computed because it changed, the request gets `503` Problem Details rather than a corrupt archive. The feed link is an open-access acquisition with `indirectAcquisition` listing the track types; it has no `size`, so feeds do not lay out every package.
- **Sample.** `/audiobook/sample` is an audiobook manifest of the first five minutes, linked with rel `http://opds-spec.org/acquisition/sample`. Tracks wholly inside the first five minutes keep their normal URLs. The track that crosses the mark is cut at an MP3 frame boundary by a small frame scanner (`Mp3Trimmer`, which keeps ID3v2 tags and drops trailing tags) and served from `/audiobook/sample/tracks/{index}` with ranges and validators. Books of five minutes or less offer the whole book. When the crossing track is not MP3, cutting it cleanly needs remuxing, which no approved package does, so the book has no sample link and the sample route returns `404`; this deferral is recorded in `docs/conformance.md`. Samples never record reading progress.
- **Missing tracks.** When a track of a multi-file audiobook goes missing, the scan recomputes the publication's duration and track list from the remaining tracks, and does so again when the track returns.
- **Access.** Every audiobook route checks per-library access in the same way as downloads: `403` without access and `401` for anonymous requests to a library without anonymous access.
- **Test fixtures.** A hand-built M4B (`ftyp`, `moov` with `mvhd`, one audio `trak`, a Nero `chpl` chapter list and iTunes tags, then `mdat`) of about 5 KB lets the tests and the sample library exercise real chapter mapping through ATL without a writer.

## Consequences

- Clients get exact package lengths and can resume, but the manifest inside the package is stored, although RPF suggests deflating it.
- The first full package download of a book reads every track once to compute checksums; later downloads only stream.
- M4B, M4A, OGG, FLAC, AAC and WAV books whose fifth minute falls inside such a track have no sample until a remuxer is approved.
- A single-file audiobook offers no package, because its file is already the download.
- Tracks beyond `Opdsy:Formats:MaxAudiobookTracks` have no duration and so are left out of the manifest.
- Phase 8 progression can address any position as a `readingOrder` `href` plus a `#t=` offset, which the manifest already uses for chapters.
