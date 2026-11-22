# Web library

OPDSy Server 2.0 has a web library at `/library` where any signed-in user can browse the books they are allowed to read and read them in the browser. It is part of the same single page application as the [admin interface](admin.md), so there is nothing else to install. Reading positions are stored with the OPDS progression documents the OPDSy app uses, so a book started in the browser carries on in the app, and the other way round.

The web library is on by default. Turn it off for a headless server that only serves OPDS; see [turning it off](#turning-it-off).

## Signing in

Open `http://<server>:8080/library` and sign in with your user name and password. Administrators and readers can both sign in. The session cookie, HTTPS rules, lockout and rate limits are the same as for the admin interface; see [security](security.md#web-library). A disabled user cannot sign in, and disabling a user ends their sessions straight away. App passwords are for reading apps only and cannot be used to sign in to the web.

Readers see only the libraries they have access to, using the same rules as the OPDS catalogue. Administrators see every library and can switch between the library and `/admin` from the sidebar. The account menu in the top right shows who is signed in and lets you switch user or sign out. The admin interface and `/api/admin` stay administrator only.

Opening `/` takes you to `/library` when the web library is on, and to `/admin` when it is off.

## Pages

| Page        | Address                    | What it shows                                                                                                                                                                                                                                                                                   |
| ----------- | -------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Home        | `/library`                 | Shelves: continue reading, recently added and one shelf per library.                                                                                                                                                                                                                            |
| Browse      | `/library/browse`          | Every book you can read, opened from **All content** at the top of the sidebar's Libraries list, as a cover grid or a dense table, with search, filters (library, format, author, series, tag, language and read status) and sorting (title, author, date added, date published, series order). |
| Book        | `/library/books/{id}`      | Cover, metadata, description, files, read and download buttons, progress, the series with the books either side, and the collections the book is in.                                                                                                                                            |
| Reader      | `/library/books/{id}/read` | The reader for the book's format. See [readers](#readers).                                                                                                                                                                                                                                      |
| Series      | `/library/series/{id}`     | The books of a series in series order.                                                                                                                                                                                                                                                          |
| Author      | `/library/authors/{id}`    | An author's books, and their biography and photo when the server has them.                                                                                                                                                                                                                      |
| Collections | `/library/collections`     | The collections that hold at least one book you can read, and each collection in its curated order.                                                                                                                                                                                             |

Filters, sorting, search and the view are kept in the address, so a filtered list can be bookmarked or shared with someone who has the same access. Every page works with a keyboard, on a phone, in right-to-left languages and with the light and dark themes.

### Folders

When you open a library whose organisation mode is "leave files alone" (filesystem) or hybrid, the browse page shows the library's folders above the books, with how many books each folder holds. Opening a folder shows its subfolders and only the books inside it and its subfolders, and the path above the folders takes you back up. The folder is kept in the address as `folder`, so it can be bookmarked. Managed libraries do not show folders, because their folders follow the author and title, which the filters already cover. Changing library or clearing the filters leaves the folder.

### Bulk actions

In the table view, administrators can select books (one by one, or every book on the page) and:

- add them to a collection, or remove them from one. When there are more than 20 collections, type in **Find a collection** to narrow the list;
- export the selected books, or every book that matches the current filters, as a CSV file with their metadata.

The CSV export runs in the browser from the same API the page uses, so it never includes a book you could not see. Fields that start with `=`, `+`, `-` or `@` are prefixed with `'` so spreadsheets do not run them as formulas.

## Readers

All the readers work without plugins or extra downloads. Each saves your position about a second after you stop moving, and when you leave the page, and opens at the saved position next time.

| Format                          | Reader                                                                                                                                                                                                                                                                                                                                                                                       |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| EPUB                            | Chapter by chapter in a scrolling view, with the table of contents, font size and a light, dark or sepia theme. Book content is shown in a sandboxed frame where scripts cannot run, and it cannot load anything from outside the server.                                                                                                                                                    |
| CBZ, CBR, CB7 and paged formats | One or two pages at a time, fit to width or height, left to right or right to left. Use the arrow keys, Page Up and Page Down, Home and End, or swipe. A strip of page previews under the page jumps to any page and can be hidden. The next pages are loaded ahead. These use the same page endpoints as the OPDS 2.0 DiViNa manifest, so PDF and other books with page streaming work too. |
| PDF                             | Rendered by the server page by page and shown in the paged reader above, so PDF comics read like any other comic, with their own single or double page and fit settings. The open button shows the original file in the browser's viewer. If the server cannot render PDFs on its platform, the reader falls back to the browser's viewer with a page box.                                   |
| Audiobooks                      | The track list (discs and files as the server lists them), play and pause, back and forward 30 seconds, and speeds from 0.75 to 2 times. Media keys and the lock screen controls work through the Media Session API.                                                                                                                                                                         |

### Progress and the OPDSy app

The web library reads and writes the same reading progress as `GET` and `PUT /opds/v2/publications/{id}/progression` (see [conformance](conformance.md) and [ADR 0019](adr/0019-reading-progress.md)). Each save sends an OPDS progression document with:

| Format     | `progression`                                                                 | `locator`                                                                                                        |
| ---------- | ----------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------- |
| EPUB       | Spine position plus the fraction of the chapter, over the number of chapters. | `href` of the chapter, `locations.progression` within it, `locations.totalProgression` and `locations.position`. |
| Comics     | Page index over the number of pages; the last page counts as the end.         | None; a reference to the OPDS page address.                                                                      |
| PDF        | Page over the number of pages.                                                | A `#page=` reference.                                                                                            |
| Audiobooks | Seconds played over the total duration.                                       | `href` of the track, `locations.progression` within it, `totalProgression`, `position` and a `t=` fragment.      |

The server follows the usual OPDS progression rules: a save whose `modified` time is older than the stored one, for example from a device that was offline, is refused with `409` and the newer position is kept.

## API

The web library uses a read-only API under `/api/library`, with the session cookie. Every response is filtered by the signed-in user's library access in the same way as the OPDS catalogue: lists leave out books in other libraries, and opening one directly is answered with `403`, as in OPDS. Lists take `skip` and `take` (1 to 100, default 50) and return `{ total, skip, take, items }`.

| Method and path                                              | What it returns                                                                                                                                                                                                                                                                                                             |
| ------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GET /api/library/home`                                      | The home shelves.                                                                                                                                                                                                                                                                                                           |
| `GET /api/library/libraries`                                 | The libraries you can read, with their kind and organisation mode.                                                                                                                                                                                                                                                          |
| `GET /api/library/libraries/{id}/folders`                    | The subfolders of `path` (the library root when left out), each with its name, path and number of books. An unknown folder is answered with `404`.                                                                                                                                                                          |
| `GET /api/library/publications`                              | Books, filtered by `q`, `library`, `format`, `author`, `series`, `tag`, `language`, `status` (`unread`, `reading` or `read`), `collection` and `folder` (with `library`; the folder and its subfolders), sorted by `sort` (`title`, `author`, `added`, `published`, `series` or `relevance`) and `order` (`asc` or `desc`). |
| `GET /api/library/facets`                                    | Authors, series, tags, formats and languages with their counts, for the same filters.                                                                                                                                                                                                                                       |
| `GET /api/library/publications/{id}`                         | A book's metadata, files, formats, progress, series neighbours and collections.                                                                                                                                                                                                                                             |
| `GET /api/library/series/{id}`                               | A series and its books.                                                                                                                                                                                                                                                                                                     |
| `GET /api/library/authors/{id}`                              | An author and their books.                                                                                                                                                                                                                                                                                                  |
| `GET /api/library/collections`, `/collections/{id}`          | Collections and their books, in order.                                                                                                                                                                                                                                                                                      |
| `GET /api/library/publications/{id}/images/{rel}`            | The cover or thumbnail, with the same caching as OPDS.                                                                                                                                                                                                                                                                      |
| `GET /api/library/publications/{id}/files/{fileId}`          | Downloads a file.                                                                                                                                                                                                                                                                                                           |
| `GET /api/library/publications/{id}/files/{fileId}/inline`   | The original PDF, shown inline by the browser viewer.                                                                                                                                                                                                                                                                       |
| `GET /api/library/publications/{id}/pages`, `/pages/{index}` | The page list and pages of a paged book.                                                                                                                                                                                                                                                                                    |
| `GET /api/library/publications/{id}/audiobook`               | The tracks of an audiobook.                                                                                                                                                                                                                                                                                                 |
| `GET /api/library/publications/{id}/epub`                    | The spine, table of contents and reading direction of an EPUB.                                                                                                                                                                                                                                                              |
| `GET /api/library/publications/{id}/epub/{path}`             | One resource from inside the EPUB.                                                                                                                                                                                                                                                                                          |
| `GET` and `PUT /api/library/publications/{id}/progression`   | The reading progress, as an `application/opds-progression+json` document. `PUT` needs an antiforgery token.                                                                                                                                                                                                                 |

## Turning it off

Turn the web library off on the admin Settings screen, or set `Opdsy:WebLibrary:Enabled` (`Opdsy__WebLibrary__Enabled`) to `false`. When the configuration turns it off, the Settings screen cannot turn it back on. When it is off:

- `/library` and every `/api/library` endpoint answer `404`;
- readers cannot sign in to the web, and see a message that tells them to use a reading app; readers who are signed in lose their session on their next request;
- the admin interface and the OPDS catalogue work as before.

Turning it off saves very little memory. The web library is static files served from disk and API endpoints that hold no state, so nothing is loaded until someone uses it. The only memory it adds while in use is what any request adds: database pages, cover cache entries and the like, which the server reuses for OPDS too. Turn it off to keep the server's surface small, not to save memory.
