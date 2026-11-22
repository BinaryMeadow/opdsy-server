# 0027. Duplicate detection

- Status: Proposed
- Plan tasks: 14.3

## Context

Large personal libraries collect copies of the same book: the same file in two libraries, or the same title in EPUB and PDF. Administrators want to find them and remove unwanted copies. Hashing must stay cheap on a Raspberry Pi, and removing files must not widen the server's write surface (ADR 0021).

## Decision

- **Reuse the scan hash.** Every library file already has a SHA-256 content hash, computed by the scanner with a 128 KB pooled buffer and recomputed only when the file's size or modification time changes (spec 7.6 item 2). Exact duplicates are files that are not missing and share that hash. No new column or migration is needed.
- **Likely duplicates** are available publications whose title and first author match after normalisation: Unicode decomposition with accents removed, lower case, and every run of characters that are not letters or digits turned into one space. Format is ignored, so an EPUB and a PDF of the same book match. Groups in which every publication has the same files are left out, because they are already exact duplicates. The heuristic is computed on request from the catalogue, not stored.
- **Admin API.** `GET /api/admin/duplicates?kind=exact|likely` lists groups with every file's library, path, size, media type, hash, publication and whether it can be deleted. Exact groups are ordered by file size, largest first; likely groups by their key.
- **Deleting a copy.** `DELETE /api/admin/duplicates/files/{fileId}` deletes one file, but only from a managed library, and only while another copy in its group still exists on disk. Deletes are serialised, so two requests can never remove both copies. Every delete is audited as `duplicate.deleted` with the path, size and hash. The file's catalogue record is removed straight away (and its publication too if it has no other files), so the copy does not linger in the list or show as missing, and the library is rescanned. Filesystem and hybrid libraries are reported but never written to.

## Consequences

- Finding duplicates costs one grouped query on an indexed column for exact matches and one pass over the publication list for likely ones; nothing is hashed again.
- The likely heuristic misses books whose titles differ in more than punctuation or accents, and may group different editions; administrators decide what to delete.
- A deleted file cannot be restored from the server. The delete endpoint is intended for exact copies and for formats an administrator no longer wants.
