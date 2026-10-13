# 0015. Reading more formats safely

- Status: Proposed
- Plan tasks: 4.1 to 4.7

## Context

Phase 4 adds PDF, MOBI and AZW3, FictionBook, Markdown, plain text, comic archives (CBZ, CBR, CB7, CBT) and audio. Every one of these files is untrusted input from the books directory. Spec 9.2.4 and 9.2.5 require bounded parsing, archive bomb limits, no path traversal and sanitised HTML. A corrupt or hostile file must be recorded as a scan failure and must never stop a scan or the server. Libraries scanned by an earlier version already hold books whose metadata was read with less detail, and files with the new extensions were ignored.

## Decision

- **One reader per format behind the existing registry.** Each reader in `Opdsy.Server.Metadata` reads from the file stream and returns the same `BookMetadata` record, extended with contributor roles and sort names, subject codes and schemes, collections and story arcs with positions, reading progression, page counts, durations, chapters and accessibility. Nothing is extracted to disk and archive entry names are only compared, never used as paths, so traversal names are harmless.
- **Archive limits.** Comic archives are checked for entry count, total declared uncompressed size, per-entry size and compression ratio (for entries over 1 MB) before any entry is read, and every read is also capped at the smaller of the declared size and the ratio limit, so an archive that lies about sizes is cut short. EPUB keeps its phase 1 checks (unsafe entry names and oversized XML documents) and takes its entry count limit from the same setting. The limits are settings under `Opdsy:Formats` with safe defaults.
- **Time limit.** Each file is read under `Opdsy:Formats:ExtractionTimeout`. A file that runs over is recorded as a failure with a clear reason and the scan moves on.
- **Failures still list the file.** A file that cannot be read is recorded as a scan failure with its reason and listed under the title and author taken from its name and folder, as phase 1 does for EPUB files with missing metadata, so it can still be downloaded.
- **PDF.** Metadata comes from PdfPig (Info dictionary and XMP). The cover is the first page rendered in-process by PDFium through PDFtoImage, only for files up to `Opdsy:Formats:MaxPdfRenderMegabytes`.
- **MOBI and AZW3.** As decided in ADR 0005, a small reader of the PalmDB, MOBI and EXTH headers. `.mobi` is served as `application/x-mobipocket-ebook`, `.azw` and `.azw3` as `application/vnd.amazon.ebook`.
- **Comic media types.** `application/vnd.comicbook+zip` and `application/vnd.comicbook-rar` are the registered types. CB7 and CBT have none, so `application/x-cb7` and `application/x-cbt` are used. The cover is the page `ComicInfo.xml` marks as `FrontCover`, otherwise the first image in natural sort order. Comics are given a visual access mode.
- **Audiobooks.** All audio files in one folder, other than `.m4b`, form one audiobook, ordered by disc number, then track number, then natural file name order. An `.m4b` file is an audiobook of its own, with its chapters. Audiobooks are typed `http://schema.org/Audiobook`, carry a total duration and an auditory access mode, and list every track as an acquisition link in order.
- **Descriptions.** Following ADR 0004, HTML descriptions are cleaned with HtmlSanitizer before they are stored, and so are manual overrides. MOBI descriptions are treated as HTML too. Descriptions that are plain text by definition (PDF metadata, `ComicInfo.xml` summaries, audio tags and Markdown front matter) are HTML-encoded instead, so the feeds never carry markup that came from a file.
- **Rescanning after an upgrade.** Each file records the extraction version that read it. When the version in the code is higher, the next scan reads the file again even if it has not changed. Files with newly supported extensions are not in the database, so the next scan finds them as new files. No manual step is needed.
- **Container.** The server is published once for every platform, so the native PDFium, SkiaSharp and SQLite libraries for every runtime are in the output. The Dockerfile keeps only those for the image's architecture (`linux-x64` or `linux-arm64`), checks that all three are present and fails the build otherwise. The chiseled `noble-chiseled-extra` base already has every library PDFium needs; a cover render was confirmed in the arm64 image.

## Consequences

- The time limit stops waiting for a reader but cannot abort native PDFium code already running. The page size and file size limits keep a single render bounded, and the scan continues.
- Removing a track marks that file missing, as for any book. The audiobook's combined metadata, such as its duration, is recalculated only when a track in the folder is added, changed or moved.
- No `.m4b` fixture can be generated with the approved packages, so only the corrupt-file path of `.m4b` is tested; chapters are tested with MP3 files.
- An upgrade that raises the extraction version reads every book once more, which takes as long as a first scan.
- Audiobook reading order manifests (Readium audiobook manifests) are not served yet.
