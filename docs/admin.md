# Admin interface

OPDSy Server has a web admin interface at `/admin` for setting up the server, managing libraries, users and metadata, and checking that everything is working. It is a single page application served by the server itself, so there is nothing else to install.

## Signing in

Open `http://<server>:8080/admin` in a browser. Only administrators can use the admin interface. Readers can sign in to the [web library](web-library.md) at `/library`, or use app passwords in their reading apps. Administrators switch between the two from the sidebar.

The account menu in the top right shows who is signed in. Use it to switch user (sign out and go straight to the sign-in page) or to sign out.

The interface sends your password once, then uses a session cookie that lasts up to eight hours and is renewed while you use it. Tick **Remember me** to stay signed in on that device for 30 days, including after the browser is closed; leave it off on shared computers. Credentials are refused over plain HTTP unless the request comes from a local network and `Opdsy:Security:AllowInsecureLocalHttp` is `true`. Use HTTPS, normally through a reverse proxy, for anything else. See [security](security.md#admin-interface).

## First run

When no administrator exists, every page leads to the set-up wizard:

1. **Administrator.** Choose a user name and a password of at least 12 characters, and optionally a display name to show in the header instead of the user name. You are signed in straight away.
2. **Library.** Name your first library and pick its folder, relative to the books directory. Leave the folder empty to use the books directory itself.
3. **Organisation.** Choose how files are arranged: leave them alone, file new books with a folder template, or use rules. See [library organisation](library-organisation.md).
4. **Scan.** Start the first scan. The wizard ends on the dashboard, where the library shows its scanning progress.

If you created the first administrator with the `Opdsy:Setup` settings, sign in and open `/admin/setup` to run the remaining steps.

## Screens

| Screen         | What it is for                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| -------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Dashboard      | Every library with its state, publication count, missing and failed files and last scan, plus server health.                                                                                                                                                                                                                                                                                                                                                                                                           |
| Libraries      | Every library with its state and publication count, and a link to add a new one. Reading apps use the single catalogue address shown in Settings. Move a library earlier or later to set the order it appears in everywhere: the web library, its navigation and home shelves, and the OPDS catalogue.                                                                                                                                                                                                                 |
| Library        | One library's settings, its type (mixed, books, comics, audiobooks or PDFs), its include and exclude patterns, access (who can read it, and whether anonymous access is allowed), its organisation mode, folder template, fallbacks and hybrid rules with a preview of how the library would be arranged, a scan button and removal. When the library is offline, the page says why: the folder does not exist inside the server, the server cannot read it, or it is empty.                                           |
| Publications   | Search the catalogue by title or author, filter by library and status (has a metadata suggestion, edited, not edited or unavailable), and sort by title, author, recently added or recently updated. Open a publication to correct its metadata or cover. The edit form shows the current values; only fields you change are saved as edits, and the rest keep following the file. Every edit is kept in the history, and any earlier version can be restored. Restoring the extracted metadata removes all overrides. |
| Scans          | Scan one library or all of them, see the scan history, and list files that are missing, not indexed (they failed to read) or out of date. Missing files can be removed from the catalogue one at a time or all at once, instead of waiting for the grace period.                                                                                                                                                                                                                                                       |
| Users          | Create users as administrators or readers, change display names, avatars, roles and passwords, disable or delete accounts, and create or revoke app passwords. Readers, such as a child's account, can sign in without a password from your local network. Pick one of 12 preset animal avatars, or keep the initial; it shows in the header and the users list. A new app password is shown once.                                                                                                                     |
| Logs           | The most recent 1,000 server log messages, filtered by level, and the audit log of sign-ins and administrative changes.                                                                                                                                                                                                                                                                                                                                                                                                |
| Health         | Database, library folders, free disk space, version and uptime.                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| Collections    | Create, rename, describe and delete collections, and add, remove and reorder their books. Add books one at a time, a selection, or every book that matches a search, author or series filter.                                                                                                                                                                                                                                                                                                                          |
| Upload content | Drag books, comics, PDFs and audiobooks into any library and see where each file was filed, and check the library's incoming folder.                                                                                                                                                                                                                                                                                                                                                                                   |
| Metadata       | Turn online metadata and its providers on or off, scan libraries for metadata suggestions and apply or dismiss them.                                                                                                                                                                                                                                                                                                                                                                                                   |
| Duplicates     | Exact and likely duplicates, with a delete button for copies in managed libraries.                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| Settings       | The server's catalogue address, `/opds/v2` and `/opds/v1.2`, with copy buttons; one address covers every library the account can open. Your accent colour and language; the server's update check; the web library on or off; the dictionary readers use to look up words; and scanning: watching folders and how often to rescan in full. Other server settings that come from configuration are listed for reference; change them in the configuration and restart.                                                  |
| About          | What OPDSy Server does and its version; the organisation modes compared, with advice on choosing one; the ways to add books; folder templates and fallbacks; hybrid rule examples; reading app addresses; users and access; how books are found; online metadata; and where your data lives. The library page links here. Settings that need more explanation have an info button beside their label.                                                                                                                  |

Libraries defined in configuration (`Opdsy:Libraries`) are shown as read-only.

## Collections

A collection is a shelf you curate, such as "Staff picks" or "Book club", holding publications from any library in the order you choose. Readers see a "Collections" entry in the catalogue, a feed per collection in your order, and on each book the collections it belongs to. A reader only sees the books they are allowed to read, and a collection with none of them is hidden from that reader. The first book you can see provides the collection's cover. Names are unique, ignoring case, and at most 200 characters; a collection holds up to 10,000 books.

On the Collections screen, create a collection with a name and an optional description, open it to edit it, and reorder its books by dragging them or with the move up and move down buttons, which also work from the keyboard. Remove a book with its remove button. To add a book, open it on the Publications screen and use **Add to collection**, or select books in the [web library](web-library.md#bulk-actions) table view and add them all at once. Both pickers show 20 collections at a time; when you have more, type in **Find a collection** to narrow the list.

The **Add books** card on a collection's page finds books by title or author, by author alone or by series. Add one book with its **Add** button, tick several (across pages if you like) and use **Add selected**, or use **Add all matching books** to add every book that matches the filters, not just the current page. Books already in the collection are skipped, and the result tells you how many were added. A collection holds up to 10,000 books.

## Uploads

Upload files into any library. Each file is checked, then moved into the library folder: a managed library files it with its template, and any other library files it as `{author}/{title}`. An existing file is never overwritten. Only formats that the library holds are accepted, so an EPUB cannot be uploaded into an audiobook library.

Every file is checked before it is kept: the file name is reduced to a safe name, the format must be one the scanner reads, the content must match the format, the file must be no larger than `Opdsy:Uploads:MaxFileMegabytes` and the book must open with the scanner's usual limits. The Uploads page sends files one at a time, so `Opdsy:Uploads:MaxFiles` limits only scripts that send several files in one request. The result lists each file as imported (with its new path) or rejected (with the reason). Each file is written to the audit log.

On the Upload content screen, choose a library, then drop one or more files on the drop area or choose them with the file picker. The screen lists the formats the library accepts. Each file shows its own progress and where it was filed, and the results link to the library's publications.

Below the drop area, the **Incoming folder** card shows the library's incoming folder, if it has one: when books were last filed from it, files still being copied, and files it could not file with the reason. **Check now** files the folder straight away. Set the folder on the library page. See [incoming folder](library-organisation.md#incoming-folder).

## Duplicates

Three lists help you find copies:

- **Exact** duplicates are files with identical content, found from the content hash every scan already keeps.
- **Likely** duplicates are books whose title and first author match once accents, case and punctuation are ignored, in any format, so an EPUB and a PDF of the same book are grouped. Audiobooks are only grouped with other audiobooks, so an audiobook and the e-book it was read from are not listed. Books titled only with an issue number, such as `01` or `Issue 4`, are only grouped with books in the same folder, so numbered comics in different series folders are not listed.
- **Authors** are author names that match once accents, case, punctuation and word order are ignored, such as "Mortimer, Ian" and "Ian Mortimer".

The Duplicates screen has a tab for each list. Each group shows its files with their library, path, format and size; the delete button asks for confirmation and is turned off for a copy that cannot be deleted.

You can delete a copy from a managed library while another copy in its group still exists. Copies in filesystem and hybrid libraries are listed but cannot be deleted from the server. Every delete is written to the audit log and the library is rescanned. A deleted file cannot be restored from the server.

On the Authors tab, each group lists every spelling with its number of books, and the spelling used by the most books is selected as **Most used**. Choose the name to keep and select **Use**. Every book with another spelling is changed to that name as a metadata edit, so the fix survives rescans and can be undone from the book's history. Nothing is changed in the book files. Libraries added in the interface are stored in `libraries.json` in the config directory, and changes to them, including organisation settings, apply straight away without a restart.

## Deleting books

Open a book on the Publications screen and select **Delete book** at the bottom of the page. After you confirm, the server deletes the book's files from disk, removes folders left empty (or holding only NAS clutter such as `@eaDir`, `#recycle` or `.DS_Store`), and removes the book with everyone's reading progress, highlights, notes and bookmarks for it. The button is turned off when any of the book's files are in a filesystem or hybrid library, because the server only changes files in managed libraries. Every delete is written to the audit log and the library is rescanned. A deleted book cannot be restored from the server.

## Dictionary

Readers can select a word in an EPUB and press **Define** to see what it means. This needs a dictionary on the server. Under **Settings** > **Dictionary**, press **Download** to fetch the English dictionary (Open English WordNet 2025, 7.2 MB, CC BY 4.0). The server downloads it once from `https://www.binarymeadow.com/dictionaries/`, checks its size and SHA-256 digest and every file inside it before saving it in `dictionaries/` in the configuration folder. After that every lookup is answered by this server and nothing about what is being read is sent anywhere. **Remove** deletes it, and **Define** disappears from the reader. Both are written to the audit log.

## Natural voices

Under **Settings** > **Natural voices** an administrator downloads the language packs and voices used by OPDSy's natural speech, the same Pocket TTS models and voices as the OPDSy app. Packs are available for English, German, Spanish, Italian and Portuguese, about 200 MB each, and download in the background with a progress bar. Once a pack is installed, its voices (under 1 MB each) can be downloaded one at a time; the named voices from the app are listed first, and **Show all voices** lists every speaker. **Default voice** picks the voice readers hear unless they choose another. Everything comes from the BinaryMeadow `opdsy-voices` releases on GitHub, is checked against a size and SHA-256 digest built into the server, and is stored in `voices/` in the configuration folder. Removing a pack also removes its voices. Every change is written to the audit log. Once a voice is installed, **Read aloud** in the web EPUB reader uses it by default, and readers can pick another natural voice or one of their device's voices. Speech is generated on this server, so the first sentence takes a moment while the model loads (about 1 GB of memory while loaded, rising to about 2.5 GB while speaking, and freed after 10 minutes without use). One reader is served at a time; others wait their turn.

## Online metadata

The server can look books up online and fill in what their files leave out. It is off until you turn it on: nothing is sent to any provider before you enable online metadata and at least one provider on the Metadata screen.

| Provider     | Used for                                                  | Key                                            | Terms and attribution                                                                                     |
| ------------ | --------------------------------------------------------- | ---------------------------------------------- | --------------------------------------------------------------------------------------------------------- |
| Open Library | Books, covers, ratings, author biographies and photos     | None                                           | [Open Library API](https://openlibrary.org/developers/api); credit Open Library and the Internet Archive. |
| Google Books | Books, descriptions and ratings                           | Optional, for a higher quota                   | [Google Books API terms](https://developers.google.com/books/terms); show "Powered by Google".            |
| ComicVine    | Comics                                                    | Required, from a free ComicVine account        | [ComicVine API](https://comicvine.gamespot.com/api/); non-commercial use only, credit ComicVine.          |
| Apple Books  | Books, audiobooks and ratings                             | None                                           | [iTunes Search API](https://performance-partners.apple.com/search-api); about 20 requests a minute.       |
| Audnexus     | Audiobooks by ASIN, series, author biographies and photos | None                                           | [Audnexus](https://github.com/laxamentumtech/audnexus); data comes from Audible.                          |
| Hardcover    | Books, series, tags and ratings                           | Required, from your Hardcover account settings | [Hardcover API](https://docs.hardcover.app/api/getting-started/); credit Hardcover.                       |

By enabling a provider you accept its terms. The Metadata screen lists each provider's attribution and terms.

To add an API key, turn on online metadata on the Metadata screen, paste the key into the provider's API key field and choose **Save key**. Once a provider is on, **Test connection** checks the key. You can replace or remove a saved key; only its last four characters are shown. A key set in the server configuration (`Opdsy__Metadata__Providers__ComicVine__ApiKey` and so on) takes priority and can only be changed there.

- **Finding a match.** On a publication, search the enabled providers. The server looks the book up by ISBN first, by ASIN for audiobooks, then by title and author, and you can type your own query or ISBN instead. Each result has a match score from 0 to 1 and a field-by-field comparison with the current values. Results that several providers agree on score higher.
- **Applying.** Choose the fields to take, and optionally the cover. Applying is one metadata edit: it is listed in the publication's history with the provider's name and can be rolled back like any other edit. Covers are checked and resized like covers from book files; a replaced cover is not part of the history.
- **Ratings.** A rating is a value from 0 to 5 with an optional count and source. Scans read it from an EPUB's Calibre rating or a comic's ComicInfo `CommunityRating`, providers fill it in, and you can edit it on the publication like any other field. A suggestion scan, including the check of new books, adds a missing rating straight away when the match scores at least the automatic filling threshold, taking it from the first provider in the rating's preference order that agrees with the match. Other fields still wait for your review. Books whose suggestion was already applied are checked again until they have a rating. A rating you edited or locked is never replaced. Ratings from few votes are shown with their count and count for less in the web library's recommendations.
- **Locking fields.** Lock a field to keep it as it is. Applying a result, a bulk job and automatic filling never change a locked field. You can still edit it yourself.
- **Source priority.** On the Metadata screen, put the providers in the order you trust them with the up and down buttons. When several providers find the same book, the suggestion comes from the one highest in the list, results with equal scores are listed in that order, and author details are looked up in that order. **Use the default order** goes back to the built-in order. `GET` and `PUT /api/admin/metadata/settings` gain `priority` (send an empty list to reset) and `priorityCustomised`.
- **Preferences.** For each field, choose which provider to prefer, for example descriptions from Google Books and covers from Open Library. Bulk jobs and automatic filling use this order. Once you set a source priority, fields without their own preference follow it instead of the built-in order.
- **Bulk jobs.** Select up to 500 publications and fetch their metadata in the background, either filling only empty fields or preferring provider values over the ones from the files. Only results scoring at least the threshold are used. Progress is shown while the job runs; jobs are forgotten when the server restarts.
- **Automatic filling.** When it is on, books added by a scan are looked up in the background and only their empty, unlocked fields are filled, from results scoring at least the threshold (0.85 unless you change it, never below 0.5). It is off by default.
- **Editing from the web library.** Administrators see **Edit** on a book's page in the web library, which opens the book's publication screen here.
- **Language.** Results in the book's language, or in `Opdsy:Metadata:DefaultLanguage` when the book has none, rank above translations with the same title. Other languages are still shown, lower down.
- **Fix match in the web library.** Administrators see **Fix match** on a book's page in the web library. It searches the enabled providers straight away, using the book's ISBN, ASIN or title and author, and you can search again with your own words. Each result shows its cover, title, authors, year, provider and match score; **Use this match** applies every changed, unlocked field and the cover as one edit that can be rolled back. Result covers are fetched through the server (`GET /api/admin/publications/{id}/metadata/cover`), which only serves covers of results from your last search, so your browser never contacts the provider.
- **Checking new books.** When **Check new books when they are added** is on (the default), the books a scan adds, whether found by a scan, uploaded or filed from an incoming folder, are checked for suggestions in the background. When automatic filling is also on, the check runs after it, so it only suggests what filling left out.
- **Suggestions.** On the Metadata screen, scan one library or all of them. Each publication is looked up and, when a result scores at least 0.5, a suggestion is kept with its confidence level. Empty fields are suggested from the result, and titles, authors and series are also suggested when they differ. Locked fields are left out, and a cover is suggested when the book has none. Review each suggestion side by side, with the current and suggested covers shown together, and apply it in one click, or dismiss it. Untick the fields you do not want, or choose **Edit values** to change the suggested text, authors, date, series or tags before applying; only the ticked fields are applied; a dismissed suggestion stays hidden until a different match is found. Apply all suggestions above a confidence level at once (up to 500 at a time).
- **Where suggestions go.** "Update OPDSy only" stores the change as a metadata edit and leaves your files untouched; this is the default. "Also write to the file" writes the fields into the book file as well (EPUB, CBZ, FB2, PDF, M4B, M4A and MP3), so other apps see them too. Covers and other formats, such as MOBI and CBR, are stored by OPDSy only. See [security](security.md#writing-metadata-into-files).
- **Authors.** Fetch an author's biography and photo from Open Library or Audnexus on the author's page. Refresh it again at any time.

Answers are cached for `Opdsy:Metadata:CacheDuration`, so looking the same book up again does not ask the provider; clear the cache from the Metadata screen. Keys can also be set in configuration, which takes precedence. See [configuration](configuration.md#online-metadata) and [security](security.md#online-metadata).

## Updates

The server can tell you when a new version is released. It asks the release feed (`Opdsy:Updates:FeedUrl`, by default the public tag list of the `ghcr.io/binarymeadow/opdsy-server` image) only when an administrator opens the interface or presses Check now, at most once a day unless asked, and sends nothing but the request itself. The newest plain version tag, such as `2.1.0`, counts as the latest release. A notice then shows the new version and the `docker pull` command, plus a link to the release notes when the feed provides one.

Turn the check off on the Settings screen, or for the whole server with `Opdsy:Updates:Enabled=false`. When it is off, the server makes no outbound request at all. See [configuration](configuration.md#admin-interface-and-updates).

## Appearance, language and accessibility

- The OPDSy icon at the top left always leads to the dashboard, also in right-to-left languages.
- The interface uses the OPDSy app's dark theme and design tokens. Accent colours are picked so text on them has a contrast ratio of at least 4.5:1.
- The interface is translated into the OPDSy app's languages. Text that has not been translated yet is shown in English (UK). Arabic, Persian, Hebrew and Urdu use right-to-left layouts.
- Every screen works with a keyboard alone: a skip link leads past the navigation, focus is always visible, and tables that scroll sideways on narrow screens can be scrolled with the arrow keys.
- Layouts work from 320 pixels wide.
- **Moving backgrounds** under **Settings** > **Appearance** turns the drifting cover background in the web library on or off for each area: **Home**, **Browsing a library** and **Book pages**. Home and browsing show a random cover from the page; a book's page shows its own cover. It is saved for each browser, and is still when the system asks for reduced motion.
- **Books per page** under **Settings** > **Appearance** sets how many books the web library shows on each page: 24, 48, 96, 144 or 192 (48 by default). It applies to browsing and to author, series and collection pages, and is saved for each browser. Readers change it with **Per page** in the web library's browse toolbar.

## API reference

The interface uses the admin API under `/api/admin`. Its OpenAPI document is at `/openapi/v1.json`, with a reference page at `/scalar`, both for signed-in administrators only. Set `Opdsy:ApiReference=false` to turn them off.

## Manual checks still pending

These checks need a person and have not been done yet:

- Screen reader passes with VoiceOver on macOS and iOS and NVDA on Windows.
