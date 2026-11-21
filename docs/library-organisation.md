# Library organisation

Every library has one organisation mode. The mode decides how the catalogue's **Folders** navigation is arranged, and whether OPDSy Server may ever move files. Set it per library with `Opdsy:Libraries:<n>:Mode`; the default is `Filesystem`.

| Mode         | Folders shown to readers                                                 | Files moved by the server                                         |
| ------------ | ------------------------------------------------------------------------ | ----------------------------------------------------------------- |
| `Filesystem` | The directory tree under the library folder, as it is on disk.           | Never. The library can be mounted read-only.                      |
| `Managed`    | A hierarchy built from each book's metadata with a path template.        | Only books imported from the incoming directory, on confirmation. |
| `Hybrid`     | The directory tree, with rules that regroup chosen directories or books. | Never. The library can be mounted read-only.                      |

Whatever the mode, books are found, read and identified the same way: scanning, metadata extraction, search, facets, the author, series, tag and language feeds, reading progress and downloads all behave identically. Only the folder feeds change. A book belongs to exactly one folder, and every file of a book, such as the tracks of an audiobook, shares it.

## Browsing folders

The root feed has a **Folders** entry, at `/opds/v2/folders` and `/opds/v1.2/folders`, listing each library the reader may open. Each library's tree starts at `/opds/v2/libraries/{id}/folders` and each folder is at `/opds/v2/libraries/{id}/folders/{path}`, with every path segment percent-encoded. The same tree is served as OPDS 1.2 Atom under `/opds/v1.2`.

A folder feed lists its subfolders first, as navigation entries on the first page only, then the books directly inside it, paged like any other acquisition feed. A subfolder's count includes every book below it, so the counts in OPDS 2.0 (`numberOfItems`) and OPDS 1.2 (`thr:count`) always add up, and both versions show the same folders and counts. Folders are sorted by name ignoring case. Empty folders are not shown: a folder exists only while it holds a book the reader may see. Unknown folders return `404`, and a folder in a library the reader may not open returns `403`, or `401` if they are not signed in.

Some reading apps expect a feed to hold either navigation or books, not both. Such apps may show only the books of a folder that also has subfolders; the subfolders are still reachable from apps that follow OPDS 2.0 or render mixed Atom feeds.

## Filesystem mode

The directory tree is published as it is. This is the default, and it suits a library you already keep in order, or one on a read-only share.

```yaml
environment:
  Opdsy__Libraries__0__Name: Books
  Opdsy__Libraries__0__Path: books
  Opdsy__Libraries__0__Mode: Filesystem
volumes:
  - /srv/books:/books:ro
```

With this tree:

```text
books/
  loose.epub
  Fantasy/
    Earthsea/
      a-wizard-of-earthsea.epub
  Audio/
    The Hobbit/
      01.mp3
      02.mp3
```

readers see the folders `Fantasy`, `Fantasy/Earthsea` and `Audio`, with `loose.epub` at the top of the library. A folder of audio tracks is one audiobook, so it appears as a book inside its parent folder (`Audio`) rather than as a folder of its own.

Nothing is ever written inside the library folder in this mode: covers, thumbnails, pages and the database live in the config directory. Moving or renaming a folder on disk moves its books in the catalogue at the next scan, and they keep their identity, metadata edits and reading progress.

## Managed mode

The catalogue is arranged by a path template filled from each book's metadata, whatever the folders on disk look like. The template's last segment names the book and must contain `{title}`; the segments before it are the folders.

```yaml
environment:
  Opdsy__Libraries__0__Name: Library
  Opdsy__Libraries__0__Path: library
  Opdsy__Libraries__0__Mode: Managed
  Opdsy__Libraries__0__Template: "{author}/{series}/{title}"
  Opdsy__Libraries__0__Incoming: incoming
```

| Placeholder  | Value                                                         |
| ------------ | ------------------------------------------------------------- |
| `{author}`   | The first author, or `Unknown author`.                        |
| `{series}`   | The series name, or nothing.                                  |
| `{title}`    | The title, or `Untitled`.                                     |
| `{year}`     | The year of publication, or nothing.                          |
| `{language}` | The language code, such as `en`, or nothing.                  |
| `{format}`   | The file extension in lower case, such as `epub`, or nothing. |

Placeholders can be mixed with text in one segment, for example `{author}/{year} {title}`. A segment that comes out empty is dropped, so a book with no series is filed under `Frank Herbert` rather than an empty folder. Manual metadata edits count, so correcting an author moves the book to the right folder straight away.

A template is checked at start-up and the server refuses to start if it is invalid. It must not be empty, must be at most 500 characters and 10 segments, must use `/` between segments, must not contain backslashes or control characters, must close every `{`, and may only use the placeholders above.

### Safe folder and file names

Metadata comes from untrusted files, so every value is made safe before it becomes part of a path:

- `/`, `\`, `:`, `*`, `?`, `"`, `<`, `>` and `|` become `_`, so a title such as `../../etc/passwd` stays one harmless name.
- Control and invisible formatting characters become spaces, and runs of spaces become one.
- Leading dots, and trailing dots and spaces, are removed, so no name is hidden, `.` or `..`.
- Windows reserved names (`CON`, `PRN`, `AUX`, `NUL`, `COM0` to `COM9` and `LPT0` to `LPT9`, with any extension) get a leading `_`.
- Text is normalised to Unicode NFC, so the same title always gives the same name, and names are cut to 120 bytes without splitting a character.

### Existing books

Books already in a managed library are never moved or renamed. They appear under their template folders as soon as they are scanned, wherever they are on disk.

### Importing from the incoming directory

`Opdsy:Libraries:<n>:Incoming` names a directory, relative to the books directory or absolute, where new books are dropped. It must be outside every library folder and must not overlap another library's incoming directory. Imports move books from there into the library folder, following the template, in three steps:

1. **Preview.** `POST /api/admin/libraries/{id}/imports` plans the import without touching any file. The response lists every file with its target path, or the reason it will be skipped, and a `fingerprint` of the plan. Hidden files and folders, symbolic links and unsupported formats are skipped. A folder of audio tracks moves as one audiobook folder. At most 10,000 files are planned at once.
2. **Confirm.** `POST /api/admin/libraries/{id}/imports/{batchId}/confirm` with `{ "fingerprint": "..." }` from the preview moves the files. A wrong or missing fingerprint gets `409` and nothing moves. A file that has changed or gone since the preview, or whose target has appeared, is skipped and stays where it is.
3. **Undo.** `POST /api/admin/libraries/{id}/imports/{batchId}/undo` moves every imported file back to where it was in the incoming directory and removes the folders the import left empty. A file that was edited after the import, or whose original path is now taken, is left in the library and reported.

`GET /api/admin/libraries/{id}/imports` lists batches, newest first, and `GET /api/admin/libraries/{id}/imports/{batchId}` shows one with the state of every file.

For example, with the template above, `incoming/dune.epub` by Frank Herbert in the series Dune Chronicles is planned as `Frank Herbert/Dune Chronicles/Dune.epub`.

**Collisions.** An existing file is never overwritten. If the target name is taken, on disk or by another book in the same import, the next free name is used: `Dune (2).epub`, `Dune (3).epub` and so on, in the order of the source paths, ignoring case. The same incoming files therefore always get the same names.

**The journal.** Each batch is stored in the config directory under `organisation/batches/{batchId}`: the plan, and a journal that records each move before it starts and again when it has finished. Each record is flushed to disk before the file is moved. If the server stops during an import or an undo, it reads the journal at the next start-up, works out where every unfinished file is, and marks the batch interrupted. Confirming an interrupted batch carries on with the files not yet moved; undoing it moves back the files that were. When a move between disks was cut short and the file exists in both places, the copy that is not complete is removed.

Imports are rescanned straight away, so the books appear in the catalogue within seconds.

**Uploads.** Books uploaded in the admin interface, or with `POST /api/admin/libraries/{id}/uploads`, are checked and placed in a new `upload-...` folder in the incoming directory, then imported straight away as one batch that holds only those files. Other books waiting in the incoming directory are not touched. A file the import skips stays in the upload folder and can be imported later with a normal import. Only managed libraries take uploads. See [the admin guide](admin.md#uploads).

## Hybrid mode

The directory tree is the base, and rules regroup parts of it. Like filesystem mode, no file is ever moved.

```yaml
environment:
  Opdsy__Libraries__0__Name: Mixed
  Opdsy__Libraries__0__Path: mixed
  Opdsy__Libraries__0__Mode: Hybrid
  Opdsy__Libraries__0__Rules__0__Directory: Comics
  Opdsy__Libraries__0__Rules__0__GroupBy: "{series}"
  Opdsy__Libraries__0__Rules__1__Directory: Imports
  Opdsy__Libraries__0__Rules__1__Flatten: "true"
  Opdsy__Libraries__0__Rules__2__Field: tag
  Opdsy__Libraries__0__Rules__2__Value: Science Fiction
  Opdsy__Libraries__0__Rules__2__GroupBy: "Science Fiction/{author}"
```

Each rule has:

| Setting     | Meaning                                                                                                                                                                   |
| ----------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Directory` | Applies the rule to books in this directory and everything below it, relative to the library folder.                                                                      |
| `Field`     | Applies the rule to books whose `author`, `series`, `title`, `year`, `language` or `format` equals `Value`, or which have the tag `Value` (`tag`). Matching ignores case. |
| `Value`     | The value `Field` must have.                                                                                                                                              |
| `GroupBy`   | A template of folders, using the managed-mode placeholders but without the `{title}` requirement. Books go under `Directory`, then these folders.                         |
| `Flatten`   | `true` puts every matching book directly in `Directory`, ignoring the folders below it.                                                                                   |

A rule needs a `Directory`, a `Field` or both, and exactly one of `GroupBy` or `Flatten`. Rules are tried in order and the first that applies wins; a book that no rule matches stays in its own directory. With the rules above:

| Book on disk                                 | Folder shown                  |
| -------------------------------------------- | ----------------------------- |
| `Comics/Marvel/x-men-001.cbz` (series X-Men) | `Comics/X-Men`                |
| `Comics/loose.cbz` (no series)               | `Comics`                      |
| `Imports/2024/05/dune.epub`                  | `Imports`                     |
| `Novels/hyperion.epub` (tag Science Fiction) | `Science Fiction/Dan Simmons` |
| `Novels/emma.epub`                           | `Novels`                      |

Order matters: `dune.epub` might be tagged Science Fiction, but the `Imports` rule comes first.

## Previewing a change

`POST /api/admin/libraries/{id}/organisation/preview` shows what a mode, template or set of rules would do to the library's books, without changing anything:

```json
{
  "mode": "Hybrid",
  "rules": [{ "directory": "Comics", "groupBy": "{series}" }]
}
```

The response gives the number of books, how many would change folder, the number of proposed folders, the 25 largest folders with their book counts, and the first 25 books with their current and proposed folders. `truncated` is `true` when there are more folders or books than that. An invalid template or rule gets `400` with the reason. The preview is computed by the same code that indexes folders after a scan, so applying the same settings gives exactly the previewed result. To apply it, change the library's settings and restart the server; the folders are recomputed by the scan at start-up.

## Effect on scanning and updates

- **Scanning** finds books the same way in every mode, honouring `Include` and `Exclude`. Folders are recomputed for every book at the end of each full scan, and for new or changed books after each batch, so a folder may lag a few seconds behind a newly found book.
- **Metadata** is extracted the same way in every mode. In managed and hybrid modes, a metadata edit moves the book to its new folder at once.
- **Search and facets** are unaffected by the mode.
- **Changing mode** takes effect at the next start-up, when the catalogue is rescanned. Books keep their identity, edits and reading progress.

The administrator endpoints above are also listed in the [security model](security.md#admin-api), and the settings in the [configuration reference](configuration.md#libraries).
