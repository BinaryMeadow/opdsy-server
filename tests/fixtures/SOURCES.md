# Test fixtures

Every test fixture is generated in code at test time. No book, image or archive files are committed to this
repository.

The generators live in `tests/Opdsy.Server.Testing`:

| Generator        | Produces                                                                                                                                                                                                                |
| ---------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `EpubBuilder`    | Valid EPUB 2 and EPUB 3 packages with configurable metadata, contributors, series, collections, covers and raw package documents (including books with missing metadata)                                                |
| `HostileEpubs`   | Hostile and broken inputs: external entities in the package document and container, entity expansion, malformed and truncated zip archives, path traversal entry names, missing container                               |
| `TestImages`     | PNG and JPEG cover images of any size, drawn with SkiaSharp                                                                                                                                                             |
| `PdfBuilder`     | PDF documents with an Info dictionary, optional XMP packet and any number of drawn pages                                                                                                                                |
| `ComicBuilder`   | CBZ, CBR (stored RAR 4), CB7 and CBT comic archives with numbered PNG pages and optional `ComicInfo.xml`                                                                                                                |
| `MobiBuilder`    | MOBI, AZW and AZW3 files: PalmDB with a MOBI header, EXTH metadata records and a JPEG cover record                                                                                                                      |
| `TextBooks`      | FictionBook 2 documents with annotation and embedded cover, Markdown with YAML front matter and Project Gutenberg style plain text                                                                                      |
| `AudioBuilder`   | MP3 audio built from silent MPEG frames, tagged with ATL.NET (tags, front cover artwork and chapters)                                                                                                                   |
| `HostileFormats` | Hostile inputs for the new formats: HTML with script injection, zip bombs, archives with too many entries, path traversal entry names, external entities in `ComicInfo.xml` and FB2, random garbage and truncated files |

## Committed fixtures

None.

Any file added under `tests/fixtures` must be listed here as a bullet in the form `` - `relative/path` ``
followed by its source and licence. `verify.sh` and `verify.ps1` fail when a file under `tests/fixtures` is
not listed.
