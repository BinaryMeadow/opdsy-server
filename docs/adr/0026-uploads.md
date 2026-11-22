# 0026. Uploads

- Status: Proposed
- Plan tasks: 14.2
- Amended: uploads now go to any library and are staged in a hidden `.opdsy-uploads` folder inside it; the incoming directory, import review and undo were removed. See [library organisation](../library-organisation.md#uploads).
- Amended: an optional incoming folder per library was reintroduced, in every mode. Its contents are filed automatically, with no review or undo, once they stop changing. See [incoming folder](../library-organisation.md#incoming-folder).

## Context

In 1.0 the only way to add a book was to copy it into a library or into a managed library's incoming directory by hand. Administrators asked to add books from the browser. An upload endpoint writes untrusted files to disk, so it must not widen the server's write surface (ADR 0021: filesystem and hybrid libraries are never written to), must bound memory and disk use on a Raspberry Pi, and must apply the same protections the scanner applies to book files.

## Decision

- **Managed libraries only.** `POST /api/admin/libraries/{id}/uploads` accepts uploads only for a managed library with a template and an incoming directory. Other libraries get `409` Problem Details; an unknown library gets `404`. Uploads never write into a library folder directly.
- **Through the import pipeline.** Each request gets its own folder in the incoming directory (`upload-{time}-{id}`). Every file is streamed to a hidden staging file, checked, then renamed to a free name in that folder. The accepted files are then imported at once with the existing planner, executor and journal (ADR 0021), restricted to exactly those files, so other books waiting in the incoming directory are left alone. The batch can be undone like any import, and the library is rescanned straight away.
- **Checks per file**, in this order: a safe name (only the last path segment, sanitised like template names, lower-case extension), a supported extension, the size limit while streaming (`Opdsy:Uploads:MaxFileMegabytes`, default 1,024), a content signature that matches the extension, and a full metadata extraction with the scanner's own limits (`Opdsy:Formats:*`: entry counts, entry sizes, compression ratio, time). A file that fails any check is deleted and reported. At most `Opdsy:Uploads:MaxFiles` (default 50) files are taken from one request; further files are rejected.
- **Per-file results.** The response lists every file as `Imported` (with its path in the library), `Pending` (accepted but left in the incoming directory because the import skipped it, with the reason) or `Rejected` (with the reason). Every file is audited as `upload.accepted` or `upload.rejected`, and the import as `organisation.import.confirmed`.
- **No new packages.** Multipart parsing uses ASP.NET Core's `MultipartReader`, so the request is never buffered in memory.

## Consequences

- An upload is never served before it has been read successfully once, and a hostile archive costs no more than it would during a scan.
- Hybrid libraries cannot take uploads. Administrators who want uploads use a managed library, or copy files in by hand.
- The request body limit is raised only for this endpoint, to the file limit times the file count; a reverse proxy in front of the server may need its own limit raised.
