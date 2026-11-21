# Admin interface

OPDSy Server has a web admin interface at `/admin` for setting up the server, managing libraries, users and metadata, and checking that everything is working. It is a single page application served by the server itself, so there is nothing else to install.

## Signing in

Open `http://<server>:8080/admin` in a browser. Only administrators can use the admin interface. Readers can sign in to the [web library](web-library.md) at `/library`, or use app passwords in their reading apps. Administrators switch between the two from the account menu.

The interface sends your password once, then uses a session cookie that lasts up to eight hours and is renewed while you use it. Credentials are refused over plain HTTP unless the request comes from a local network and `Opdsy:Security:AllowInsecureLocalHttp` is `true`. Use HTTPS, normally through a reverse proxy, for anything else. See [security](security.md#admin-interface).

## First run

When no administrator exists, every page leads to the set-up wizard:

1. **Administrator.** Choose a user name and a password of at least 12 characters. You are signed in straight away.
2. **Library.** Name your first library and pick its folder, relative to the books directory. Leave the folder empty to use the books directory itself.
3. **Organisation.** Choose how files are arranged: leave them alone, file new books with a folder template, or use rules. See [library organisation](library-organisation.md).
4. **Scan.** Start the first scan. The wizard ends on the dashboard, where the library shows its scanning progress.

If you created the first administrator with the `Opdsy:Setup` settings, sign in and open `/admin/setup` to run the remaining steps.

## Screens

| Screen       | What it is for                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| ------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Dashboard    | Every library with its state, publication count, missing and failed files and last scan, plus server health.                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| Libraries    | Every library with its state and publication count, and a link to add a new one. Reading apps use the single catalogue address shown in Settings.                                                                                                                                                                                                                                                                                                                                                                                                   |
| Library      | One library's settings and include and exclude patterns, access (who can read it, and whether anonymous access is allowed), a scan button and removal.                                                                                                                                                                                                                                                                                                                                                                                              |
| Organisation | The organisation mode, folder template, incoming folder and hybrid rules for each library, a preview of how the library would be arranged, and imports: plan an import, review the files, confirm it and undo it.                                                                                                                                                                                                                                                                                                                                   |
| Publications | Search the catalogue by title or author and open a publication to correct its metadata or cover. Every edit is kept in the history, and any earlier version can be restored. Restoring the extracted metadata removes all overrides.                                                                                                                                                                                                                                                                                                                |
| Scans        | Scan one library or all of them, see the scan history, and list files that are missing, not indexed (they failed to read) or out of date.                                                                                                                                                                                                                                                                                                                                                                                                           |
| Users        | Create users as administrators or readers, change roles and passwords, disable or delete accounts, and create or revoke app passwords. A new app password is shown once.                                                                                                                                                                                                                                                                                                                                                                            |
| Logs         | The most recent 1,000 server log messages, filtered by level, and the audit log of sign-ins and administrative changes.                                                                                                                                                                                                                                                                                                                                                                                                                             |
| Health       | Database, library folders, free disk space, version and uptime.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| Collections  | Create, rename, describe and delete collections, and add, remove and reorder their books.                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| Uploads      | Upload books into a managed library and see what was imported.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| Duplicates   | Exact and likely duplicates, with a delete button for copies in managed libraries.                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| Settings     | The server's catalogue address, `/opds/v2` and `/opds/v1.2`, with copy buttons and a QR code (the QR code holds the address only, never a user name or password); one address covers every library the account can open. Your theme (match the system, dark or light), accent colour and language; the server's update check; the web library on or off; and scanning: watching folders and how often to rescan in full. Other server settings that come from configuration are listed for reference; change them in the configuration and restart. |

Libraries defined in configuration (`Opdsy:Libraries`) are shown as read-only.

## Collections

A collection is a shelf you curate, such as "Staff picks" or "Book club", holding publications from any library in the order you choose. Readers see a "Collections" entry in the catalogue, a feed per collection in your order, and on each book the collections it belongs to. A reader only sees the books they are allowed to read, and a collection with none of them is hidden from that reader. The first book you can see provides the collection's cover. Names are unique, ignoring case, and at most 200 characters; a collection holds up to 10,000 books.

On the Collections screen, create a collection with a name and an optional description, open it to edit it, and reorder its books by dragging them or with the move up and move down buttons, which also work from the keyboard. Remove a book with its remove button. To add a book, open it on the Publications screen and use **Add to collection**, or select books in the [web library](web-library.md#bulk-actions) table view and add them all at once.

## Uploads

Upload book files into a **managed** library that has a template and an incoming directory. Each upload is checked, then imported into the library with the normal import, so it follows the template, never overwrites a file and can be undone from the import history. Filesystem and hybrid libraries never take uploads, because the server does not write to them.

Every file is checked before it is kept: the file name is reduced to a safe name, the format must be one the scanner reads, the content must match the format, the file must be no larger than `Opdsy:Uploads:MaxFileMegabytes` and the book must open with the scanner's usual limits. Up to `Opdsy:Uploads:MaxFiles` files can be sent at once. The result lists each file as imported (with its new path), pending (kept in the incoming directory, with the reason the import skipped it) or rejected (with the reason). Each file is written to the audit log.

On the Uploads screen, choose a managed library, then drop files on the drop area or choose them with the file picker. Each file shows its own progress, and the results link to the imports on the Organisation screen, where the batch can be reviewed or undone.

## Duplicates

Two lists help you find copies:

- **Exact** duplicates are files with identical content, found from the content hash every scan already keeps.
- **Likely** duplicates are books whose title and first author match once accents, case and punctuation are ignored, in any format, so an EPUB and a PDF of the same book are grouped.

The Duplicates screen has a tab for each list. Each group shows its files with their library, path, format and size; the delete button asks for confirmation and is turned off for a copy that cannot be deleted.

You can delete a copy from a managed library while another copy in its group still exists. Copies in filesystem and hybrid libraries are listed but cannot be deleted from the server. Every delete is written to the audit log and the library is rescanned. A deleted file cannot be restored from the server. Libraries added in the interface are stored in `libraries.json` in the config directory, and changes to them, including organisation settings, apply straight away without a restart.

## Online metadata

The server can look books up online and fill in what their files leave out. It is off until you turn it on: nothing is sent to any provider before you enable online metadata and at least one provider on the Metadata screen.

| Provider     | Used for                                                  | Key                                            | Terms and attribution                                                                                     |
| ------------ | --------------------------------------------------------- | ---------------------------------------------- | --------------------------------------------------------------------------------------------------------- |
| Open Library | Books, covers, author biographies and photos              | None                                           | [Open Library API](https://openlibrary.org/developers/api); credit Open Library and the Internet Archive. |
| Google Books | Books and descriptions                                    | Optional, for a higher quota                   | [Google Books API terms](https://developers.google.com/books/terms); show "Powered by Google".            |
| ComicVine    | Comics                                                    | Required, from a free ComicVine account        | [ComicVine API](https://comicvine.gamespot.com/api/); non-commercial use only, credit ComicVine.          |
| Apple Books  | Books and audiobooks                                      | None                                           | [iTunes Search API](https://performance-partners.apple.com/search-api); about 20 requests a minute.       |
| Audnexus     | Audiobooks by ASIN, series, author biographies and photos | None                                           | [Audnexus](https://github.com/laxamentumtech/audnexus); data comes from Audible.                          |
| Hardcover    | Books, series and tags                                    | Required, from your Hardcover account settings | [Hardcover API](https://docs.hardcover.app/api/getting-started/); credit Hardcover.                       |

By enabling a provider you accept its terms. The Metadata screen lists each provider's attribution and terms.

- **Finding a match.** On a publication, search the enabled providers. The server looks the book up by ISBN first, by ASIN for audiobooks, then by title and author, and you can type your own query or ISBN instead. Each result has a match score from 0 to 1 and a field-by-field comparison with the current values. Results that several providers agree on score higher.
- **Applying.** Choose the fields to take, and optionally the cover. Applying is one metadata edit: it is listed in the publication's history with the provider's name and can be rolled back like any other edit. Covers are checked and resized like covers from book files; a replaced cover is not part of the history.
- **Locking fields.** Lock a field to keep it as it is. Applying a result, a bulk job and automatic filling never change a locked field. You can still edit it yourself.
- **Preferences.** For each field, choose which provider to prefer, for example descriptions from Google Books and covers from Open Library. Bulk jobs and automatic filling use this order.
- **Bulk jobs.** Select up to 500 publications and fetch their metadata in the background, either filling only empty fields or preferring provider values over the ones from the files. Only results scoring at least the threshold are used. Progress is shown while the job runs; jobs are forgotten when the server restarts.
- **Automatic filling.** When it is on, books added by a scan are looked up in the background and only their empty, unlocked fields are filled, from results scoring at least the threshold (0.85 unless you change it, never below 0.5). It is off by default.
- **Authors.** Fetch an author's biography and photo from Open Library or Audnexus on the author's page. Refresh it again at any time.
- **Imports.** When reviewing a pending import in a managed library, each file can show its best online match and score, so you can spot a misnamed file before it is moved.

Answers are cached for `Opdsy:Metadata:CacheDuration`, so looking the same book up again does not ask the provider; clear the cache from the Metadata screen. Keys can also be set in configuration, which takes precedence. See [configuration](configuration.md#online-metadata) and [security](security.md#online-metadata).

## Updates

The server can tell you when a new version is released. It asks the release feed (`Opdsy:Updates:FeedUrl`) only when an administrator opens the interface or presses Check now, at most once a day unless asked, and sends nothing but the request itself. A notice then shows the new version, the `docker pull` command and a link to the release notes.

Turn the check off on the Settings screen, or for the whole server with `Opdsy:Updates:Enabled=false`. When it is off, the server makes no outbound request at all. See [configuration](configuration.md#admin-interface-and-updates).

## Appearance, language and accessibility

- The OPDSy icon at the top left always leads to the dashboard, also in right-to-left languages.
- Dark and light themes use the OPDSy app's design tokens. Accent colours are picked so text on them has a contrast ratio of at least 4.5:1; the light theme uses black and white for the strongest contrast.
- The interface is translated into the OPDSy app's languages. Text that has not been translated yet is shown in English (UK). Arabic, Persian, Hebrew and Urdu use right-to-left layouts.
- Every screen works with a keyboard alone: a skip link leads past the navigation, focus is always visible, and tables that scroll sideways on narrow screens can be scrolled with the arrow keys.
- Layouts work from 320 pixels wide.

## API reference

The interface uses the admin API under `/api/admin`. Its OpenAPI document is at `/openapi/v1.json`, with a reference page at `/scalar`, both for signed-in administrators only. Set `Opdsy:ApiReference=false` to turn them off.

## Manual checks still pending

These checks need a person and have not been done yet:

- Scanning the catalogue QR code in Settings with the OPDSy app adds the catalogue.
- Screen reader passes with VoiceOver on macOS and iOS and NVDA on Windows.
