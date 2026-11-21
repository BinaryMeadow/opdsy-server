# 0021. Library organisation modes

- Status: Proposed
- Plan tasks: 10.1 to 10.5
- Amended: the incoming directory and its import endpoints were removed; books are added to managed libraries by upload (ADR 0026).

## Context

Spec 7.5 requires three organisation modes per library: filesystem (the directory tree as it is, read-only mounts allowed), managed (a hierarchy from a path template, with imports moved from an incoming directory) and hybrid (the directory tree with override rules). Changes must be previewable, files must never move without explicit confirmation, and every move must be journalled so it can be undone. Book metadata is untrusted input that must never steer a write outside the library. Library settings are read from configuration at start-up until the admin interface arrives in phase 11.

## Decision

- **Folders are an index, not the disk.** Each `LibraryFile` gets a `FolderPath` column (migration `LibraryOrganisation`, indexed with `LibraryId`). One resolver computes it from the mode: the natural directory in filesystem mode (the parent of an audiobook's track folder for grouped tracks), the template's folder segments in managed mode, and the first matching rule, otherwise the natural directory, in hybrid mode. All files of a publication share the publication's folder. Folders are recomputed for new or changed books after each scan batch, for every book at the end of a full scan, and for one book after a metadata edit. Only imports move files; books already in a managed library are never moved.
- **Templates.** Placeholders are `{author}`, `{series}`, `{title}`, `{year}`, `{language}` and `{format}`, mixed with literal text, at most 500 characters and 10 segments separated by `/`. A file template's last segment must contain `{title}`. Segments that expand to nothing are dropped. Every expanded segment is sanitised: NFC normalisation, path and Windows-forbidden characters replaced by `_`, control and format characters replaced by spaces, leading dots and trailing dots and spaces removed, Windows reserved device names prefixed with `_`, and truncation to 120 UTF-8 bytes on a text element boundary.
- **Hybrid rules.** A rule has a `Directory`, a `Field` and `Value` (author, series, title, year, language, format or tag, compared ignoring case) or both, and exactly one of `GroupBy` (a folder template) or `Flatten`. Rules are tried in order and the first match wins.
- **Preview equals result.** The organisation preview builds a candidate organisation from the request, validates it with the start-up validator and runs the same indexer computation that the scanner uses, without saving. Applying the same settings therefore yields the previewed folders.
- **Feeds.** `/opds/v2/folders` lists accessible libraries with folder counts, and `/opds/v2/libraries/{id}/folders/{**path}` is an acquisition feed whose first page leads with subfolder navigation entries carrying recursive counts. The same handlers serve OPDS 1.2 under `/opds/v1.2`, so counts match by construction, and a conformance check (`folders.tree`) compares the two trees.
- **Imports.** An import is a batch with a random GUID as its id (32 hexadecimal characters), stored under `{ConfigDirectory}/organisation/batches/{id}` as a plan (`plan.json`, written to a temporary file, flushed and renamed) and an append-only JSON Lines journal, each record flushed to disk. The plan records each source's length and modification time, its target and any skip reason, and its SHA-256 fingerprint must be quoted to confirm. Targets claim names ignoring case against the disk and the rest of the plan, adding a space and `(2)`, up to `(1000)`, so names are deterministic and nothing is overwritten. Each move writes a `move` intent, calls `File.Move` without overwrite and writes `moved`; it is skipped if the source changed or the target appeared, and every directory created and every final path is checked against the resolved library root. Undo reverses moved items in reverse order with the same checks and prunes empty directories. A batch's state is replayed from its journal, so torn final lines are ignored.
- **Recovery.** A hosted service registered before the scanner reads every batch at start-up. For a batch left running or undoing, each open intent is resolved from the disk: at neither path it is failed, at one path it is moved or reset, and at both paths the copy is compared byte for byte, keeping the complete one. The batch is then marked interrupted and can be confirmed again to resume or undone.
- **API.** The admin-only endpoints sit under `/api/admin/libraries/{id}` with the admin rate limit: `organisation/preview`, `imports`, `imports/{batchId}`, `imports/{batchId}/confirm` and `imports/{batchId}/undo`. Errors are Problem Details; previews, confirmations and undos are audited. One import operation runs per library at a time.

## Consequences

- Filesystem and hybrid libraries, and every library's existing books, stay safe on read-only mounts; the only writes to a library folder are confirmed imports.
- Folder feeds mix navigation and publications in one feed. OPDS 2.0 allows this; some OPDS 1.2 readers expect one or the other and may show only the books.
- A move across file systems is a copy then a delete, so an interruption can leave two copies; recovery keeps the complete one but cannot help if the disk itself is lost.
- Folder data lags a few seconds behind newly found books until the batch's index refresh.
- Changing a library's mode, template or rules needs a restart until the admin interface can edit library settings.
- Batch folders grow with every preview; there is no automatic clean-up yet, and deleting a batch folder makes that import impossible to undo.
