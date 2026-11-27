# Library organisation

Every library has one organisation mode. The mode decides how the catalogue's **Folders** navigation is arranged, and whether OPDSy Server may ever move files. Set it per library with `Opdsy:Libraries:<n>:Mode`; the default is `Filesystem`.

| Mode         | Folders shown to readers                                                 | Files moved by the server                    |
| ------------ | ------------------------------------------------------------------------ | -------------------------------------------- |
| `Filesystem` | The directory tree under the library folder, as it is on disk.           | Never. The library can be mounted read-only. |
| `Managed`    | A hierarchy built from each book's metadata with a path template.        | Only books uploaded in the admin interface.  |
| `Hybrid`     | The directory tree, with rules that regroup chosen directories or books. | Never. The library can be mounted read-only. |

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

### Fallback templates

A managed library can have up to 10 fallback templates, tried in order when the main template cannot be filled completely. A template is complete when every placeholder in it has a value for the book. The first complete one is used; if none is complete, the last fallback is used. Without fallbacks, empty segments are simply dropped as described above.

```yaml
environment:
  Opdsy__Libraries__0__Template: "{author}/{series}/{title}"
  Opdsy__Libraries__0__FallbackTemplates__0: "{author}/{title}"
  Opdsy__Libraries__0__FallbackTemplates__1: "Unsorted/{title}"
```

With these settings a book with an author and a series is filed under `Frank Herbert/Dune Chronicles`, a book with an author but no series under `Frank Herbert`, and a book with no author under `Unsorted`. Each fallback follows the same rules as the main template, and its last segment must contain `{title}`. In the admin interface, fallbacks are added under the folder template in the Organisation section of the library's page with **Add fallback**.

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

### Incoming folder

An incoming folder is the easiest way to add many books at once, or to add them from another machine over a network share. It is an ordinary folder outside the library: you copy books into it, and OPDSy Server moves them into the library for you. You do not need to name or arrange the files yourself.

Set it per library with `Opdsy:Libraries:<n>:Incoming`, or in the admin interface under **Libraries**, **Incoming folder**. The path is relative to the books directory, or absolute. It works in every mode, and the folder is created if it does not exist.

```yaml
environment:
  Opdsy__Libraries__0__Incoming: /incoming
volumes:
  - ./incoming:/incoming
```

How it works:

1. Every 30 seconds by default (`Opdsy:Scanning:IncomingInterval`, or **Incoming folder check** on the Settings screen) the server looks at the folder, including its subfolders.
2. It waits until nothing in the folder has changed between two checks, so a large copy is never moved half way through.
3. Each book is then filed exactly like an upload: by the folder template and its fallbacks in a managed library, or by `{author}/{title}` in any other library. A folder of audio tracks moves as one audiobook. Existing files are never overwritten.
4. Emptied subfolders are removed and the library is rescanned, so the books appear within a minute.

Files that cannot be filed, such as unsupported formats or files the library does not hold, stay in the folder. **Upload content** lists them with the reason, and **Check now** files the folder straight away without waiting. Hidden files and folders, whose names start with `.`, are ignored, so a copy tool's temporary files are left alone.

The incoming folder must be outside every library folder and must not overlap another library's incoming folder; the server refuses to start otherwise. Moves are journalled in the same way as uploads, described below.

### Uploads

Books uploaded in the admin interface, or with `POST /api/admin/libraries/{id}/uploads`, can go to any library, whatever its mode. Each file is checked first: it must be a supported format that the library holds, given its type or include patterns, and its contents must match its extension. The accepted files are placed in a hidden `.opdsy-uploads` folder inside the library folder, which the scanner ignores, and then moved into the library in one step. A managed library files them with its template. Any other library files them as `{author}/{title}`, so the tracks of an audiobook stay together in one folder. Hidden files, symbolic links and unsupported formats are skipped.

For example, with the template above, an uploaded `dune.epub` by Frank Herbert in the series Dune Chronicles is filed as `Frank Herbert/Dune Chronicles/Dune.epub`.

**Collisions.** An existing file is never overwritten. If the target name is taken, on disk or by another book in the same upload, the next free name is used: `Dune (2).epub`, `Dune (3).epub` and so on, in the order of the source paths, ignoring case. A file whose contents are identical to the book already at the target, or to another file in the same upload, is skipped instead, so uploading the same book twice does not create a `(2)` copy.

**The journal.** Each upload is stored in the config directory under `organisation/batches/{batchId}` while it runs: the plan, and a journal that records each move before it starts and again when it has finished. Each record is flushed to disk before the file is moved. When the upload finishes, the batch and the staging folder are removed. If the server stops part way through, it reads the journal at the next start-up, works out where every unfinished file is, and marks the batch interrupted. When a move between disks was cut short and the file exists in both places, the copy that is not complete is removed. Files that were not moved stay in the `.opdsy-uploads` folder and can be uploaded again.

Uploaded books are rescanned straight away, so they appear in the catalogue within seconds. See [the admin guide](admin.md#uploads).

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

The response gives the number of books, how many would change folder, the number of proposed folders, the 25 largest folders with their book counts, and the first 25 books with their current and proposed folders. `truncated` is `true` when there are more folders or books than that. An invalid template or rule gets `400` with the reason. The preview is computed by the same code that indexes folders after a scan, so applying the same settings gives exactly the previewed result. To apply it, save the library's settings. They apply straight away, and the folders are recomputed by the scan that follows.

## Effect on scanning and updates

- **Scanning** finds books the same way in every mode, honouring `Include` and `Exclude`. Folders are recomputed for every book at the end of each full scan, and for new or changed books after each batch, so a folder may lag a few seconds behind a newly found book.
- **Metadata** is extracted the same way in every mode. In managed and hybrid modes, a metadata edit moves the book to its new folder at once.
- **Search and facets** are unaffected by the mode.
- **Changing mode** takes effect at the next start-up, when the catalogue is rescanned. Books keep their identity, edits and reading progress.

The administrator endpoints above are also listed in the [security model](security.md#admin-api), and the settings in the [configuration reference](configuration.md#libraries).
