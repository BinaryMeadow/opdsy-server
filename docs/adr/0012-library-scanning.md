# 0012. Library scanning safety and file identity

- Status: Proposed
- Plan tasks: 1.1, 1.2, 1.3, 1.6 and 1.7

## Context

The scanner reads untrusted files from folders the server does not control. It must not read outside a library folder, must not be open to XML attacks, must keep a book's identity when the file moves, and must not empty the catalogue when a network share drops.

## Decision

- **Path guard.** Every path is decoded, normalised to NFC, made absolute and resolved through symbolic links to the final target before it is compared with the resolved library folder. The comparison is case-insensitive on Windows and macOS. Anything outside is refused. The scanner also skips symbolic links while walking, so a link cannot pull outside files into a library.
- **XML.** VersOne.Epub cannot be given reader settings, so the container and package documents are first read with a secure `XmlReader` (DTD processing prohibited, no resolver). A file that fails this check is not passed to VersOne.Epub; it is catalogued from its file name instead.
- **File identity.** A file is identified by its size and the SHA-256 of its full content, read as a stream. A partial hash was rejected because books with the same size and the same opening pages (for example series with shared front matter) would collide. To avoid rehashing on every scan, a file whose size and modified time are unchanged is not read again.
- **Unreachable libraries.** A missing library folder, or an empty one that previously held books, marks the library offline. Offline libraries never mark files missing or purge them.
- **Image cache.** Covers and thumbnails (256 and 512 pixels wide) are files under `<ConfigDirectory>/cache`, regenerated from the book if deleted, with least recently used eviction once the size limit is reached.

## Consequences

The first scan of a large library reads every byte once. An empty mount point that previously held books needs a manual check before the library comes back online: the operator has to restore the files, or remove the library from the settings. Changes made in the moment between a scan finishing and the watcher starting are picked up by the next reconciliation scan.
