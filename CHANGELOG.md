# Changelog

All notable changes to this project are documented in this file. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [2.15.1] - 2026-12-29

### Changed

- The book count on the Browse page now sits beside the page title in a solid badge, with thousands separators (for example 12,754 books), so it stays readable over the cover backdrop.

### Fixed

- A book that comes back as a changed file at a new path, for example after you edit it in Calibre, download it again or upload a new copy, now keeps its identity. The scan matches it to the missing book by its own identifier (such as an ISBN or UUID) and title or author, or by title, author and format when either copy has no identifier, and keeps the same OPDS id, download links, reading progress, favourites, highlights and collections. Before, the server made a new book and later deleted the old one with all its reader data, so phones showed the book twice in Continue Reading. A copy added while the original is still on disk stays a separate book, and a book that matches more than one missing book is left alone. The scan log reports these as "replaced".
- Books that have reading progress, favourites, highlights or collection entries are no longer deleted when their file goes missing, either by the scan after the grace period or by **Clear missing**. They are hidden until the file comes back, so it rejoins them. Deleting a book on purpose still removes it completely.
- A download link for a file the server has since renumbered now redirects (308) to the book's current file instead of returning 404.

Books that were deleted before this release cannot be recovered, and copies already in the library twice are not merged.

## [2.15.0] - 2026-12-27

### Added

- Every user, reader or administrator, can now manage their own collections in the web library. The Collections page creates, edits and deletes collections, shows each one as a card with the cover of its first book, and shows each one on Home or hides it. A collection's page sorts by your order (as set in the OPDSy app), recently added or title, and removes selected books. The **Collections** button on a book page opens a picker, with Favourites first as in the OPDSy app, to add or remove the book, create a collection with it, and undo the last change. Home shows a row for each collection you show on Home. Changes sync to the OPDSy app ([#45](https://github.com/BinaryMeadow/opdsy-server/issues/45)).
- The **Logs** page has a retention setting on each card, with a note on where the data is kept. **Delete old security events** sets how long security events are kept in the database, from one week to ten years, and deletes older events straight away after asking you to confirm how many will go. **Messages to keep** sets how many server log messages are kept in memory, from 500 to 10,000. Both settings are stored in the database, so they survive restarts and are included in backups, and each change is audited as `audit.retention-changed` or `logs.retention-changed`. See [operations: log retention](docs/operations.md#log-retention).

### Changed

- **Breaking:** the admin Collections screen and `/api/admin/collections` are removed, with no alias. Collections are managed in the web library under `/library/collections`, and the old `/collections` address redirects there. Tools that used the admin API should use `/opds/v2/me/collections` instead.

- Collection names are now at most 60 characters and descriptions at most 280, in the sync API and the web library, to match the OPDSy app. Each user's collection names are unique, ignoring case, in the web library. Collection changes are no longer written to the audit log.

- Searching a folder library in the web library now matches folder names at any depth below the current folder, not just books, and shows each matching folder with its location. Book results are unchanged, and the search box reads "Search folders, titles, authors". See [web library](docs/web-library.md).

- Every server now trims its logs by default, including servers upgraded from earlier versions with no setting saved. Security events older than 365 days (or `Opdsy:Housekeeping:AuditRetention`, if set) are deleted by the daily housekeeping, which first runs five minutes after start-up, and the in-memory server log keeps the newest 1,000 messages. Neither setting offers "keep forever".

- Updated dependencies to their latest minor and patch releases. Server: HtmlSanitizer 11.0.103, Markdig 1.8.0, Scalar.AspNetCore 3.6.0, OpenTelemetry 1.22.0 (with the Prometheus exporter 1.22.0-beta.1), and Microsoft.AspNetCore.OpenApi 10.0.16 to match Entity Framework Core 10.0.16. Build and test tooling: xunit.v3 4.0.4, Microsoft.AspNetCore.Mvc.Testing 10.0.16, and for the web interface Vite 8.4.6, React Router 8.5.5, TanStack Query 5.108.11, i18next 27.2.17, react-i18next 18.0.5, Zustand 5.1.1, Playwright 1.66.1, ESLint 10.17.0, typescript-eslint 8.77.0, Stylelint 18.3.0, Prettier 3.10.3, jsdom 31.3.0 and markdownlint-cli2 0.25.0. `npm audit fix` also moves a development-only copy of semver past GHSA-rfgr-cjwv-66j6. Major upgrades (.NET 11 packages, PDFtoImage 6, ATL 8, TypeScript 7 and fallow 4) are left for a later release.

### Security

- YamlDotNet is updated from 18.1.0 to 18.1.2, which fixes GHSA-r5w3-c3gf-w53h (recursive node hashing on a crafted YAML document could exhaust the stack). Restores no longer fail the NuGet audit with NU1903.

## [2.14.0] - 2026-12-18

### Added

- Collections sync with the OPDSy app. Apps read a user's collections from `GET /opds/v2/me/collections` and save each one, with its name, description, Show on Home setting, home order and ordered books, with `PUT /opds/v2/me/collections/{uuid}`. The newest change wins, and deletes are kept as tombstones so that every device learns of them. See [the API guide](docs/api.md#collections) and ADR 0035.
- The web library's comic and page-by-page PDF reader has a clean reading view. Tap or click the centre of the page to hide the top menu, page previews and page slider, and tap the centre again to bring them back. Taps on the left and right of the page still turn pages. On computers, the new **Hide controls** toolbar button also enters the clean view, and Escape leaves it. The reader always opens with the controls shown.

### Changed

- Collections now belong to users instead of being shared by the whole server. Each user sees only their own collections in the catalogue, the web library and the admin interface, and any user can have them. When you upgrade, each existing collection moves to the administrator who created it, or to the first administrator if the creator is unknown, and becomes private to that administrator. Other users no longer see it.

## [2.13.10] - 2026-12-14

### Changed

- The web library's audiobook player has a new layout to match the book page. The cover sits on the left and the audio visualiser moves to the right, above a "Now playing, chapter N of M" line, the chapter title in a serif face and the book's title and author. The visualiser shows a faint baseline while paused. New **Previous chapter** and **Next chapter** buttons sit either side of the 30 second skip buttons; they are disabled on the first and last chapters, keep playback playing or paused, and are hidden for books with a single chapter or track.
- Server voices make speech faster, most of all on servers with few cores or a container CPU limit. The engine now uses one thread per available CPU, up to four, instead of always at least two, and its idle threads no longer keep the CPU busy while they wait. It also turns each batch of generated sound into audio on a second thread while it works out the next batch, as the OPDSy app does, instead of doing the two steps in turn.

## [2.13.6] - 2026-12-13

### Fixed

- On the web library's book page, applying a match with **Fix match** no longer breaks the action dock. The "Match applied" confirmation used to sit inside the dock and push **Delete book** onto a line of its own; it now shows below the dock. On narrow screens the **More** menu also opens above the book details instead of behind them, so its items can be clicked.
- Read aloud with a server voice no longer goes quiet for long stretches on slower servers. Moving to the next part of the text used to cancel the request that was already preparing it and ask for it again from the start, so on a server that takes longer to make the speech than to play it, read aloud said a few words and then stopped for a long time. The reader now keeps the prepared part and plays it as soon as it is ready.
- On the web library's book page, a long credit such as a Standard Ebooks contributors list no longer squeezes its label into broken pieces like "Cont/ribut/ors". Labels stay on one line and the long value wraps instead.
- On phones, the web library's book page no longer scrolls a few pixels sideways. The row of book details under the header now fits inside the page.

### Security

- The container image now has glibc 2.39-0ubuntu8.13, which fixes CVE-2026-136270 (privilege escalation through the `OUTPUT_CHARSET` environment variable in `AT_SECURE` programs). The .NET base image still ships the older version, so the image build now cuts the same Ubuntu chisel slices from the current Ubuntu archive and adds the .NET runtime from Microsoft's image. The image stays chiseled, with no shell or package manager, and its chisel manifest and dpkg status list the patched packages so scanners report them correctly. The GCC runtime libraries also move to 14.2.0-4ubuntu2~24.04.2.

## [2.13.0] - 2026-12-12

### Added

- The web library's book page has **Download all** for audiobooks with two or more tracks, which downloads every track as one zipped audiobook package, the same package OPDS offers. `GET /api/library/publications/{id}/audiobook/package` serves it with the web library's usual sign-in and library access rules, and `GET /api/library/publications/{id}` returns an `audiobookPackage` flag.

### Changed

- The web library's book page has a new editorial layout. The title is set in a serif face beside a book jacket cover, with the series, authors, rating and formats above and below it. The details sit in a row under the header, the description has a drop cap and the credits, files and collections sit in a side column. The series is a numbered shelf with the current book marked. Books with more than four files, such as long audiobooks, show a short summary with **Show all N files**, which opens a panel with a filter (a bottom sheet on phones), so the file list no longer pushes the rest of the page down.
- The web library's book page has a new action dock in place of the row of buttons. A large **Read** or **Resume** button shows your progress in a ring, and favourite, mark as read or unread, the other formats and the admin actions sit beside it with new icons. The favourite heart fills with the accent colour and pops when you tap it, and a highlight slides between actions as you hover or tab. On narrow screens the read button takes its own row and the admin actions move into a **More** menu. Animations are reduced when the system asks for less motion.
- Releases are built and published by GitHub Actions. `build/release.sh <version> --tag` checks the release and pushes the tag, and the new Release workflow checks that CI passed on the tagged commit, builds the archives and the image, publishes the image with signed GitHub artifact attestations and creates the GitHub release. `--publish` is gone; `--dry-run` still builds everything locally.
- `build/release.sh` checks that Docker has at least 15 GB free before it builds the image, and stops with the commands that free space if not. Change the threshold with `OPDSY_RELEASE_MIN_FREE_GB`. A dry run also removes older dry-run images.
- Container images for `linux/amd64` and `linux/arm64` are built on native runners in parallel and then merged, instead of emulating Arm64, so the latest image is published much sooner after a push to `main`.

## [2.12.0] - 2026-12-11

### Added

- In the web library, a folder whose books (including those in subfolders) you have all finished shows a **Read** badge in the accent colour, on folder covers, in the compact folder list and on the Home Favourites shelf. `/api/library/libraries/{id}/folders` and `/api/library/home` return a `read` flag for each folder.
- **Backups and data** has a **Delete old backups** setting that removes backups older than a chosen period (one week to one year, off by default). It runs after each backup and once an hour, works alongside `Opdsy:Backup:Retention`, and never deletes the newest backup.
- The web library's author, series and tag filters are no longer capped at 50: **Show more** keeps loading the next 50, with or without a search term, and **Show fewer** collapses the list. `GET /api/library/facets/{kind}` takes `skip` and `take`, and `term` is now optional.

### Security

- Patched two System.Text.Json advisories (GHSA-jhxf-6qff-p2jg and GHSA-mr7c-36pq-2g89) by pinning System.Text.Json 11.0.1 and updating Entity Framework Core to 10.0.16.
- Resolved the CodeQL code scanning alerts: voice pack extraction is guarded against zip slip, paths that must stay relative use `Path.Join`, and disposal, null dereference, empty catch and LINQ findings are fixed. Generated Entity Framework migrations are excluded from analysis.
- Updated minimatch to 11.0.10 in the admin interface's development tooling. It does not ship in the server image.

### Changed

- The web library's home page shows **Recommended for you** below **Favourites**, or below **Continue reading** when you have no favourites.
- The web library labels finished books, and the reading status filter option, **Read** instead of **Finished**.
- The web library's audiobook player shows the artwork and the controls in two equal columns. Its chapter or track list moved into a drawer opened from the list button in the top bar, like the contents in the book reader.
- The README has a fuller features section, and no longer claims a light theme.

## [2.11.0] - 2026-12-07

### Added

- A **Version** page in the admin interface's Server section shows the running version, whether an update is available, the `docker pull` command to upgrade, the update check settings (moved from Settings) and the release notes for the running version.
- The dashboard has its own Version card above Health with the running version and, when there is one, the newer version, linking to the Version page.
- Pages now load with a riffling book animation, the same one the OPDSy app uses, instead of grey placeholder bars.
- An [endpoint reference](docs/api.md) for app developers: authentication, every OPDS feed and its query parameters, publication resources, and how reading progress, favourites and annotations sync.

### Security

- Fixed a regular expression in the web library's annotation locator parser that could take exponential time on a crafted highlight position (CodeQL `js/redos`).
- Updated the build and development tooling to clear all 18 open dependency alerts: undici 8.14.0 (via jsdom), fast-uri 3.1.9 (via stylelint), minimatch 11.0.9 (via eslint 10.16.0 and typescript-eslint 8.74.0), markdown-it 15.0.3 (via markdownlint-cli2 0.24.2) and fallow 3.51.0. None of these ship in the server image.
- The Docker image now builds the admin interface with Node.js 26.13.1 LTS instead of 22.22.0, which had missed several security releases.

### Changed

- The version number moved off the Health page and the health status in the header; it is on the Version page, the dashboard and About.
- Dependabot now also checks the admin interface's npm packages, and no longer proposes major .NET SDK updates, so the server stays on .NET 10 LTS.
- The README shows the total container image downloads, updated daily by a workflow.
- Pull requests run the full quality gate (`verify.sh`) on GitHub Actions, CodeQL analyses the code once the repository is public, published images are scanned with Trivy, and `main` is protected by a ruleset that requires the checks to pass. See [ADR 0034](docs/adr/0034-public-repository-checks.md).

### Fixed

- Opening a library in the web library no longer briefly shows its number (such as **1**) as the active filter before its name loads.
- Copy buttons (OPDS addresses, user name, app passwords and the upgrade command) now work when the admin interface is opened over plain HTTP on a local address, where browsers do not offer the clipboard API.

## [2.10.1] - 2026-11-29

### Added

- **Use other sources when a provider is busy**, a metadata setting that is on by default. When a provider is still waiting out its rate limit, suggestion scans and automatic matching use the other enabled providers instead of waiting. Your source priority still decides which result wins, and the busy provider is waited for if nothing else finds a match.
- Publications remember which provider and result their applied match came from, shown as "Matched to" on the publication's Metadata card. Later scans check that provider first and prefer the same result, so books keep their source between scans.

### Changed

- Suggestion scans check four books at once when the new setting is on, so large libraries finish much sooner.

## [2.10.0] - 2026-11-29

### Fixed

- A scan that stops part way through walking a library, for example because a directory was moved or renamed during the scan, no longer marks the files it did not reach as missing. Previously those books could be removed and added back with new IDs, losing their reading progress. A directory that disappears during a scan is now skipped instead of stopping the walk.

## [2.9.12] - 2026-11-28

### Added

- Administrators can delete a book from its page in the web library with the red **Delete book** button. It asks for confirmation first, and is disabled for books in filesystem or hybrid libraries.
- Book pages show the number of pages. EPUBs with a print page list show the real count, which OPDS clients also receive. Other EPUBs and MOBI books show an estimate based on the number of words, such as "About 320". Ebooks are read again on the next scan.

## [2.9.11] - 2026-11-28

### Fixed

- EPUBs that do not declare a cover now use the image on their first page, or an image named `cover`, when that page is just a picture. Small, landscape and placeholder images are still ignored. Ebooks are read again on the next scan.

## [2.9.10] - 2026-11-28

### Fixed

- Removing missing files is turned off while a library scan is running, with a message on the **Scans** screen saying which library is being scanned, instead of waiting 30 seconds for the database and failing with an error. The API answers `409` `Scan running`.
- When the database stays busy for longer than 30 seconds, requests now answer `503` `Database busy` with `Retry-After` and a message to try again, instead of a general server error.
- Book contributors are cleaned up further. A name that contains the book title, such as `Adams, Robert - Horseclans 04 - A Cat of Silvery Hue`, keeps only the author. A Calibre role suffix such as `(nrt)` or `(ed)` sets the narrator or editor role. `epubsplit`, `Pages` credits and placeholders such as `producer`, `authors_sort` and `[UL]` are ignored. Ebooks are read again on the next scan.

## [2.9.9] - 2026-11-27

### Fixed

- When a book has no author in its metadata, the file name no longer gives it an author taken from a series, such as `Paratwa 2` in `Paratwa 2 - Ash Ock.epub`, and an author from the file name written surname first, such as `Cornwell, Bernard`, is put in reading order like any other.
- Credits for ebook producers and distributors (Smashwords, eBook Architects), web addresses and email addresses, such as `toepub.com` or a stock image credit, are no longer listed as contributors. Ebooks are read again on the next scan to apply this.

## [2.9.8] - 2026-11-27

### Fixed

- EPUB and Kindle books whose cover is a Calibre generated placeholder, or a picture of a page of text, are now treated as having no cover, so online metadata can fill in a real one. Ebooks are read again on the next scan to apply this.
- EPUB books with a malformed, incomplete or missing table of contents, duplicate manifest entries or missing content files are read properly instead of failing with "The EPUB could not be read." and taking their title and author from the file name.
- Authors are tidied when books are scanned: names written surname first, such as `Lackey, Mercedes`, are put in reading order (the original is kept as the sort name), lists separated by semicolons become separate authors, and credits for the software that made the file (Calibre, Jutoh, Sigil, epubmerge and others) and placeholder names such as `Unknown` are dropped. Names that differ only in capital letters, such as `Seanan Mcguire` and `Seanan McGuire`, now resolve to the same author. Ebooks are read again on the next scan to apply this.
- Uploading a book that is byte for byte identical to one already in the library, or to another file in the same upload, now skips it instead of filing a `(2)` copy.
- The audiobook player keeps tall covers inside the square artwork area, so the cover is no longer clipped under the header and the playback controls stay visible on smaller screens.

### Changed

- The README, quick start and upgrading guide now use the published container image, `ghcr.io/binarymeadow/opdsy-server`, instead of building it from the repository.

## [2.9.0] - 2026-11-27

### Added

- Match books automatically: a new setting on the Metadata screen that applies suggestion matches at or above a chosen score (85% by default) straight away, instead of waiting for review. Fields you edited or locked are never changed, weaker matches stay as suggestions, and the next scan clears pending suggestions that now qualify. Books added by a scan are checked the same way.

### Fixed

- Apple Books no longer suggests the audiobook edition of an ebook, and edition labels such as "(Unabridged)" and "(Abridged)" are removed from titles from every provider.

## [2.8.1] - 2026-11-26

### Changed

- Suggestion scans, including the check of new books, now add a missing rating straight away when the match scores at least the automatic filling threshold, instead of asking you to approve it. The rating comes from the first agreeing provider that has one, in the rating's preference order. Other fields still wait for review, edited or locked ratings are left alone, and the scan reports how many ratings it added. Books whose suggestion was already applied are checked again until they have a rating.

## [2.8.0] - 2026-11-26

### Added

- **Ratings.** Books now have a rating from 0 to 5, with the number of ratings and where it came from. Scans read Calibre ratings from EPUB files and `CommunityRating` from comics, and online metadata fills ratings in from Google Books, Open Library, Hardcover and Apple Books. Administrators can edit, lock and roll back a rating like any other field. The web library shows ratings as stars on covers and book pages and can sort by rating.
- **Recommended for you** on the web library home page: up to 6 books you have not started, each with a reason (next in a series you read, more from an author you finished, or highly rated). It shows at most one book per series and two per author, rotates daily, and gives ratings from few votes less weight. Turn it off in **Settings** > **Appearance** > **Recommendations**.

## [2.7.10] - 2026-11-26

### Added

- **Books per page** in the web library: pick 24, 48, 96, 144 or 192 books per page from the browse toolbar or **Settings** > **Appearance**. The choice is saved for each browser and also applies to author, series and collection pages. Series pages now have a pager, and the web library API accepts `take` up to 200.
- The web library home page now has a moving cover background, picked at random from its shelves. **Moving backgrounds** in **Settings** > **Appearance** now has a separate toggle for **Home**, **Browsing a library** and **Book pages**. A browser that had moving backgrounds turned off keeps them off everywhere.

### Fixed

- The web library browse toolbar's sort menu, sort order button, page size menu and **Filters** button are now see-through like the search box and filters, instead of solid.
- **Likely duplicates** no longer lists an audiobook with the e-book of the same title, such as an MP3 audiobook and a MOBI of the same book. Audiobooks are now only grouped with other audiobooks.

## [2.7.6] - 2026-11-25

### Fixed

- The web reader's Contents panel no longer lists internal file names such as `part0001.html` for books without a table of contents. Each section is now labelled "Chapter N", matching the reader's footer.

## [2.7.5] - 2026-11-24

### Added

- Administrators can delete a book from its publication page. The server deletes the book's files from disk, removes folders left empty (or holding only NAS clutter such as `@eaDir` or `.DS_Store`), and removes the book with its reading progress, highlights, notes and bookmarks. Deletion is only offered for books whose files are all in managed libraries, and is recorded in the audit log.
- The sign-in page has a Remember me option. When ticked, the session lasts 30 days on that device and survives browser restarts. Otherwise it ends when the browser closes or after 8 hours without use, as before.
- The web library opens `.azw` books in the reader, in the same way as `.mobi` books.

## [2.7.4] - 2026-11-24

### Fixed

- Empty folders were left behind in an incoming folder on Synology NAS drives. Synology keeps hidden `@eaDir` folders next to files copied from a Mac, so folders never looked empty, and the `@SynoEAStream` files inside them filled the "waiting" list as unsupported files. The incoming folder now ignores `@eaDir`, `#recycle`, `#snapshot`, `Thumbs.db`, `desktop.ini` and dot files, and removes folders that hold nothing else.
- Books added or renamed in an incoming folder while a filing pass was running could be left there indefinitely, because the server treated them as already checked. They are now filed on the next check, and **Check now** always runs a fresh pass.

## [2.7.3] - 2026-11-24

### Fixed

- Highlights, notes and bookmarks made in the OPDSy app could stop syncing to the server. The app's HTTP cache kept an old annotation list, the server answered `304 Not Modified`, and the app never sent its own annotations. Annotation reads now always return `200` with `Cache-Control: no-store` and no `ETag` or `Last-Modified`, so clients always get the current list.
- The **Highlight** button in the web library EPUB reader did nothing when the server was opened over plain HTTP on a network address, such as `http://192.168.1.28:8095`, in any browser. Browsers only provide `crypto.randomUUID` on HTTPS or `localhost`, so creating the highlight failed. The reader now falls back to `crypto.getRandomValues`.

## [2.7.0] - 2026-11-24

### Added

- `GET /opds/v2/finished` (and `/opds/v1.2/finished`) lists the signed-in user's finished publications, most recently read first. The OPDSy app reads it to sync read status, so books finished or marked read on the server show as read in the app.
- `DELETE /opds/v2/publications/{id}/progression` clears the signed-in user's progress for a publication and returns `204`, so OPDS clients can mark a book unread.
- The web library comic and PDF readers can bookmark a page. The bookmark button marks or unmarks the page you are on, and **Bookmarks** lists them and opens one at its page. Page bookmarks are stored as Web Annotations with an RFC 3778 `page=N` fragment, the same as the OPDSy app, so bookmarks made in either show in both.

### Fixed

- Bookmarks made on comics and PDFs in the OPDSy app now show in the web library.
- The **Highlight** button in the web library EPUB reader did nothing in Safari and other WebKit browsers, because WebKit sends no events from a book frame that has scripts turned off. The book frame now allows scripts so selection works, while the book's own scripts are still blocked by `script-src 'none'` in the content security policy.
- Titles, series, authors, tags, collections and folders now sort in natural order, so `1, 2, 10, 11` instead of `1, 10, 11, 2`. Sorting ignores case and compares runs of digits by value, in OPDS feeds, the web library and folder covers.

## [2.6.0] - 2026-11-24

### Changed

- Favourite folders on the web library Home Favourites shelf are now full folder covers, showing the cover of the first book in the folder and how many books it holds, instead of small chips. `/api/library/home` returns a `cover` for each favourite folder.

### Fixed

- EPUB and MOBI reading positions now match the OPDSy app. The web reader weighted every chapter equally, while the app weights chapters by size, so a position saved on one could open several chapters away on the other. The EPUB spine from `/api/library/publications/{id}/epub` now includes each chapter's `size` (for MOBI, measured the same way as the app), and the web reader uses it for `totalProgression`. Saved positions are also rounded up instead of to the nearest value, so they never fall back onto the previous page.

## [2.5.0] - 2026-11-24

### Added

- Folders can be favourited. `PUT` and `DELETE /opds/v2/favourites/folders/{library}/{path}` add and remove one, folder favourites appear in the Favourites feed and on the web library Favourites shelf, and the web library has a favourite button on each folder. Data exports include them in `folder-favourites.json`.
- The Duplicates screen has an **Authors** tab that finds the same author written in different ways, such as "Mortimer, Ian" and "Ian Mortimer", and suggests the spelling used by the most books. Choosing a name updates every book that uses another spelling, as a metadata edit that survives rescans and can be undone.
- Web library covers now show the same badges as the OPDSy app: a book, comic, audiobook or folder icon in the top left, and an accent heart in the bottom right on favourite books and folders. `/api/library/publications`, the Home shelves and `/api/library/libraries/{id}/folders` return a `favourite` flag for each item.
- The web library EPUB reader can bookmark a page. The bookmark button marks or unmarks the page you are on, and **Highlights, notes and bookmarks** lists bookmarks with your highlights and opens one at its place. Bookmarks sync with the OPDSy app as Web Annotations with the `bookmarking` motivation.

### Fixed

- Likely duplicates no longer list numbered comic issues from different series. Books titled only with an issue number, such as `01` or `Issue 4`, are only grouped with books in the same folder.

## [2.4.0] - 2026-11-24

### Added

- Favourites are stored on the server for each user. `PUT` and `DELETE /opds/v2/publications/{id}/favourite` add and remove one, and a **Favourites** feed at `/opds/v2/favourites` (and `/opds/v1.2/favourites`) lists them. The root feed links to it for signed-in users.
- The web library has a **Favourites** shelf on Home, a favourite button on each book page and a Favourites filter when browsing.
- Highlights and notes are stored on the server for each user as W3C Web Annotations. `GET /opds/v2/annotations` lists them, `GET /opds/v2/publications/{id}/annotations` returns one book's set, and `PUT` and `DELETE /opds/v2/annotations/{uuid}` save and remove one. The newest edit wins.
- The web library EPUB reader can highlight text in five colours, add a note to a highlight, and list and delete highlights from **Highlights and notes**. Highlights made in the OPDSy app appear in the browser and the other way round.
- Data exports include favourites in `favourites.json` and highlights and notes in `annotations.json`. Older exports without them still import.

## [2.3.0] - 2026-11-23

### Added

- MOBI books can be read in the web library. The server converts the book into chapters at its page breaks, with its pictures, internal links and table of contents, and shows it in the EPUB reader with the same themes, font size and Read aloud. When a book has both an EPUB and a MOBI, the EPUB is opened. DRM protected MOBI files and Kindle KF8 (AZW3) books still need to be downloaded.
- Metadata suggestions have a tick box for each field, so you can apply only some of them, and an **Edit values** button to change the suggested values before applying. `POST /api/admin/metadata/suggestions/{id}/apply` accepts optional `values` for the chosen fields.
- The Metadata screen has a **Source priority** list to order the online providers. When several providers find the same book, the suggestion comes from the highest one; results with equal scores, author lookups and fields without their own preference follow the same order.

### Fixed

- Books with several authors in one name, such as "J.K. Rowling, Mary GrandPré" or "Terry Pratchett & Neil Gaiman", now list each author separately, and spellings of the same name such as "J. K. Rowling" and "J.K. Rowling" are merged into one author. Names written surname first, such as "Rowling, J. K.", are kept whole. Existing books are re-read on the next scan; manual edits and applied metadata are kept.

## [2.2.1] - 2026-11-23

### Fixed

- Files named with a number before the title, such as `01 - Dog Man.cbz`, no longer get the number as their author. In a managed library this put each book in its own folder named `01`, `02` and so on. Existing books are re-read on the next scan so the number authors are removed; manual edits and applied metadata are kept.

## [2.2.0] - 2026-11-23

### Added

- Fix match results and metadata suggestions link to the book's page on the provider's site, so you can check it is the same book before using it.
- Libraries have a **Skip metadata matching for files in sub-folders** option (`SkipSubfolderMatching`). Use it when each sub-folder is a series with files named 1, 2, 3: those files are left out of online metadata suggestions and likely duplicates. Fix match and exact duplicates still work.
- Libraries have a **Leave out of the OPDS Authors list** option (`ExcludeFromAuthors`). Authors who only have books in that library no longer appear under Authors in OPDS, and an author's feed leaves those books out when the author has others. The books are still found through Folders, the library feed, series and search.

### Fixed

- Adding an author to a book could make online matching worse. Open Library and Hardcover searches that include the author now fall back to the title alone when they find nothing with that title. Apple Books and Google Books titles lose retail wording such as "From the Creator of…" (and "A Graphic Novel" alongside it), and a series marker such as "(Dog Man #5)" becomes the series and its number, so matches score as they should and applying one no longer sets the long retail title. Subtitles that only repeat the title or advertise the author are dropped.
- Hardcover search results now include the book's position in its series.
- Once metadata from an online provider has been applied to a book, by a suggestion, Fix match or auto-fill, suggestion scans leave the book alone. Other providers no longer offer slightly different suggestions for it after every scan. Use Fix match to change it again.

## [2.1.0] - 2026-11-23

### Added

- Libraries show live scan progress while scanning: a progress bar, files processed out of the total, and an estimated time remaining.
- The metadata suggestions page shows how many suggestions match the current filters.
- The Scanning card in Settings has an **Incoming folder check** setting, from every 10 seconds to every hour, that overrides `Opdsy:Scanning:IncomingInterval` without a restart. `GET` and `PUT /api/admin/settings` gain `incomingInterval` and `incomingDefault`.

### Changed

- Web library backdrops use the full-size cover on every page. Browse and folder pages used to show a 256 or 512 px thumbnail, so they looked softer than book pages. The thumbnail now shows first and the full cover fades in once it loads. Book detail responses include a new `preview` field with the thumbnail URL.

### Fixed

- The server no longer accumulates data over time. Scans remove authors, series and tags no longer used by any book and keep the newest 100 scans of each library. A daily housekeeping task removes audit events older than `Opdsy:Housekeeping:AuditRetention` (a year by default), photos of removed authors and covers of removed books. Only the newest three pre-upgrade database copies are kept.
- The update notice always said the release feed could not be reached, because the GitHub release API is not public. It now reads the version tags of the public container image instead.
- Some Open Library covers did not show when fixing a match, because Open Library serves them through `archive.org`, which was blocked.
- Books whose embedded title is a placeholder such as "Untitled" or "Unknown" now use the title from the filename. Existing books are re-read on the next start-up scan; manual edits are kept.
- A metadata suggestion that was applied, fully or for some fields only, no longer reappears as pending after the next suggestion scan.
- Suggestions for books whose files are all missing are hidden.

## [2.0.12] - 2026-11-23

### Added

- Book pages in the web library have **Mark as read** and **Mark as unread** buttons, matching the OPDSy app. Marking a book unread clears its reading progress through a new `DELETE /api/library/publications/{id}/progression` endpoint.

### Changed

- The cover and thumbnail cache limit (`Opdsy__Cache__SizeLimitMegabytes`) defaults to 4096 MB instead of 1024 MB, so larger libraries keep all their covers cached.
- On the book page in the web library, Collections sits under Details, so a long list of files no longer pushes it down the page.

### Fixed

- Folder names are no longer used as authors. A book without an embedded author now only takes one from an "Author - Title" filename, so folders such as series or "Single Issue" no longer appear in the OPDS and web Authors lists. The next scan re-reads every book once to remove the old entries; manual metadata edits are kept.
- Browsing large PDF comic libraries is much faster. PDF covers are now saved as JPEG instead of lossless PNG, which makes each cover about six times smaller and scanning about four times faster. Previously the covers overflowed the cover cache, so thumbnails were evicted and each card rendered its PDF again. On a 1,409 comic test library, the first load of 60 cards went from 10.6 seconds to 54 milliseconds.
- Card thumbnails for covers stored as PNG with an unused alpha channel are now JPEG, which makes them several times smaller and speeds up browsing large comic libraries. Existing thumbnails are re-encoded in the background shortly after start-up, and a regenerated cover now records its new format so it keeps loading.

## [2.0.8] - 2026-11-22

### Changed

- Browsing a "leave files alone" or hybrid library in the web library shows its folders as covers with a folder badge, using the first book in each folder as the cover, and lists only the books stored directly in the current folder instead of every book in its subfolders. Searching or filtering still covers the folder and its subfolders.

### Fixed

- Reading and listening progress in the web library is saved again when the server is opened over plain HTTP on a local network address, such as `http://192.168.1.10:8080`. The browser does not offer `crypto.randomUUID` on these addresses, so the reader could not create its device id and never saved a position.

## [2.0.4] - 2026-11-22

### Added

- Audiobooks split into several `.m4b` files are now one book. `.m4b` files in one folder that share an album tag and each have a different track or disc number are joined in part order, both when scanning and when importing. Existing `.m4b` files are read again on the next scan so books already in a library are joined too.
- Administrators see an **Edit** button on a book's page in the web library that opens the book's publication screen in the admin area.
- Long book descriptions in the web library are shortened to a few lines with a **Read more** button to show the rest.
- Metadata suggestions show the book's current cover next to the suggested one, fetched through the server with `GET /api/admin/metadata/suggestions/{id}/cover`.
- Applying a suggestion shows that it is still working, and warns that writing to audiobooks with many tracks can take a few minutes.
- `Opdsy:Metadata:DefaultLanguage` (default `en`) sets the language preferred when looking up books that have no language of their own.
- A book's Files section in the web library shows each file's path inside its library.
- The EPUB reader can read a book aloud. Press the speaker button for a bar with play, pause, stop, playback speed and voice; it starts from the first line on screen, highlights each word as it is spoken, scrolls to follow and carries on into the next chapter. It uses the voices built into the browser and device, so nothing is downloaded and no text leaves the device. Speed and voice are saved per browser.
- Administrators can download natural voices under **Settings** > **Natural voices**: the Pocket TTS language packs (English, German, Spanish, Italian and Portuguese) and voices used by the OPDSy app, from the BinaryMeadow `opdsy-voices` releases, each checked against a size and SHA-256 digest built into the server. Packs download in the background with progress, voices are added one at a time, and a **Default voice** can be chosen. The API gains `GET /api/admin/voices`, `POST` and `DELETE /api/admin/voices/{packId}`, `POST` and `DELETE /api/admin/voices/{packId}/{voiceId}` and `PUT /api/admin/voices/default`, and the audit log records `voice.pack-installed`, `voice.pack-removed`, `voice.installed`, `voice.removed` and `voice.default-changed`.
- **Read aloud** in the EPUB reader can use the natural voices. They are generated on the server with the same Pocket TTS models as the OPDSy app, so they sound the same, and the administrator's default voice is used unless the reader picks another natural voice or a device voice. The next sentence is prepared while the current one plays, words are highlighted as they are spoken, and the speed can be changed without restarting. The API gains `GET` and `POST /api/library/speech`, and the interface's content security policy allows `blob:` media.
- Readers can look up words in EPUBs. Select a word, or a phrase of up to four words, and press **Define** for its meanings, examples and similar words. Lookups work out inflected forms such as "running" or "mice". An administrator downloads the English dictionary (Open English WordNet 2025, CC BY 4.0, 7.2 MB) once under **Settings** > **Dictionary**; it is stored in the configuration folder and every lookup is answered by this server. The API gains `GET /api/admin/dictionaries`, `POST` and `DELETE /api/admin/dictionaries/{id}`, `GET /api/library/dictionary` and `GET /api/library/dictionary/define`, and the audit log records `dictionary.installed` and `dictionary.removed`.

- The web library shows a softly blurred cover behind the page that drifts as you scroll. When browsing a library a random book from the list is used, and a book's own page uses its cover. Turn it off with **Moving backgrounds** under **Settings** > **Appearance**; the choice is saved per browser.
- The web library home shows a small panel at the bottom of the sidebar with links to the OPDSy apps for Android and iPhone.
- The **App passwords** card on a user's page explains what app passwords are for and gives step by step instructions, with copy buttons for the OPDS 2.0 and 1.2 addresses and the user name to enter in a reading app.
- Users can have an avatar. Administrators pick one of 12 preset animals on the user page, or keep the initial, and it shows in the account menu and the users list.
- Info buttons beside settings that need more explanation (library folder, type, patterns, incoming folder, folder template, access, role, scanning, web library, update checks, online metadata, app password names) open a short explanation.
- **Fix match** on a book's page in the web library lets administrators search the online catalogues for one book, see each result with its cover, provider and match score, and apply it in one click. Result covers are served through the server by `GET /api/admin/publications/{id}/metadata/cover`, which only returns covers from the last search.
- New books are checked for metadata suggestions after the scan that adds them, whether they were found by a scan, uploaded or filed from an incoming folder. Turn it off with **Check new books when they are added** on the Metadata screen (`metadata.suggestions.check-new`). When automatic filling is on, the check runs after it.
- Collections scale to large libraries. A collection's **Add books** card filters by author and series as well as title, lets you tick books across pages and **Add selected**, and has **Add all matching books**, which adds every match on the server (`POST /api/admin/collections/{id}/items/matching`). The collection pickers on the book page and in the web library bulk bar now load 20 collections at a time with a **Find a collection** search, instead of only the first 100. `GET /api/admin/publications` also takes `author` and `series`.
- The admin Publications list can be filtered by status (has a metadata suggestion, edited, not edited or unavailable) and sorted by title, author, recently added or recently updated, all on the server and kept in the address. Books with a pending metadata suggestion show a **Suggestion** badge linking to the Metadata screen. The API takes `status` and `sort` on `GET /api/admin/publications`.
- A new **About** screen in the admin console explains the organisation modes side by side, which one to choose, the three ways to add books, folder templates with fallbacks, and hybrid rule examples. The Organisation screen links to it.
- Libraries can have an incoming folder again, now in every mode and with no review step. Copy books into it and they are filed into the library by the folder template (or `{author}/{title}`) once the copy has finished, then added to the catalogue. Files that cannot be filed stay in the folder and are listed with the reason on **Upload content**, which also has **Check now**. Set it on the library page or with `Opdsy:Libraries:<n>:Incoming`; `Opdsy:Scanning:IncomingInterval` sets how often it is checked. The API gains `GET /api/admin/libraries/{id}/incoming` and `POST /api/admin/libraries/{id}/incoming/check`.
- Managed libraries can have up to 10 fallback folder templates, tried in order when a book is missing a value the main template needs, for example `{author}/{title}` when there is no series. Add them on the Organisation screen or with `Opdsy:Libraries:<n>:FallbackTemplates`.
- API keys for ComicVine, Hardcover and Google Books can be entered, replaced, removed and tested on the Metadata screen, instead of only through server configuration.
- Reader accounts can have no password, for example for a child. They sign in from the local network with an empty password, in the web library or an OPDS client. Administrators can remove a reader's password from the user's page or set one again. The API gains `DELETE /api/admin/users/{id}/password`.
- Database backups can be deleted from **Backups and data** (`DELETE /api/admin/backups/{name}`, audited as `backup.deleted`). The screen also explains how a backup differs from an export.
- Missing files can be removed from the catalogue on Scans > Files needing attention, one at a time or all at once, instead of waiting for the grace period. Publications left with no files are removed too. The API gains `DELETE /api/admin/files/{id}` and `DELETE /api/admin/files/missing`, both audited as `files.missing-cleared`.
- The web library sidebar has an **All content** entry above your libraries that opens every book you can read.
- Libraries can be put in order from the admin Libraries screen. The order is used in the web library, its navigation and home shelves, and the OPDS catalogue. The API gains `PUT /api/admin/libraries/order`.
- The web library shows the folders of libraries that leave files alone (and hybrid libraries), with breadcrumbs and book counts, and can filter a library to a folder. The API gains `GET /api/library/libraries/{id}/folders` and a `folder` filter.
- A new Metadata screen scans your libraries against online catalogues and suggests better metadata with a confidence level. Apply a suggestion in one click, or all of them above a chosen confidence, either to OPDSy only (files untouched) or written into the book file as well (EPUB, CBZ, FB2, PDF, M4B, M4A and MP3). Online metadata and its providers are also turned on and off here.
- Collections can be filled from their admin page with a new Add books search, and an empty collection now opens in the web library and OPDS feeds instead of reporting that it does not exist.
- The admin Publications list keeps its page, search and library filter in the address, so going back from a publication returns to the same page. Pagers on long lists gain First and Last buttons.
- Each library type (books, comics, audiobooks, PDFs and mixed) has its own icon, shown in the web library navigation, on the admin Libraries screen and on cover placeholders.
- Long lists in the admin console are now split into pages: scan history, metadata edit history, server logs, the audit log, and users.
- The web library's book page shows the cover as a soft backdrop behind the details, drifting slower than the page and fading out as you scroll.
- Progress sync accepts Readium locator documents from the OPDSy app, so pages read in the app resume in the web reader and in OPDS 1.2 page streaming.
- The web audiobook player resumes a position saved by the OPDSy app, matching the track whether the app reached it through OPDS 1.2 or 2.0.
- Solution structure, analyser configuration and central package management.
- Host with `/health/live`, structured JSON logging and Problem Details errors.
- Configuration from `appsettings.json`, environment variables and `/run/secrets`, validated at start-up.
- SQLite database in WAL mode with migrations on start-up and an automatic pre-migration copy.
- Container image on the .NET chiseled base, running as a non-root user.
- Conformance suite skeleton with pinned OPDS and Readium schemas.
- Local quality gate (`verify.sh`, `verify.ps1`).
- Library scanning of EPUB files, with a file watcher, scheduled reconciliation scans and scans that resume after a restart.
- EPUB metadata extraction (title, authors, language, publisher, description, identifiers, subjects, series, publication date and cover), with title and author taken from the file name and folder when metadata is missing.
- Moved and renamed books keep their identity; missing books are marked unavailable and removed after a grace period; unreachable libraries are marked offline.
- Cover and thumbnail cache with a size limit.
- Manual metadata overrides kept separately from extracted metadata.
- Fixture register check in the quality gate.
- OPDS 2.0 catalogue at `/opds/v2`: root feed, paginated library feeds, navigation feeds for authors, series, tags and languages, and a publication document for every book with cover and thumbnail images.
- Book downloads with the correct media type and size, range requests, `ETag`, `Last-Modified` and `304` responses.
- Content negotiation on every OPDS route, with `Vary: Accept` and `406` Problem Details.
- Settings `Opdsy:Opds:PageSize` and `Opdsy:Opds:Title`.
- OPDS 2.0 conformance checks, including a crawler that validates every reachable feed and publication against the pinned schemas.
- Sample library generator (`build/sample-library.cs`) used by the quality gate.
- User accounts with `admin` and `reader` roles and PBKDF2 password hashes. No default credentials: the first administrator is created with `POST /api/setup`, which works only once, or from the `Opdsy:Setup:AdminUser` and `Opdsy:Setup:AdminPassword` settings or secrets.
- HTTP Basic authentication on every OPDS route, advertised by an Authentication for OPDS document at `/opds/auth`. `401` responses carry the document, a `Link` header and a `WWW-Authenticate: Basic` challenge, and root feeds link to the document. Credentials in query strings, paths or URL user information never authenticate.
- Per-library access control, with anonymous access off by default and available per library. Feeds, counts, navigation, publication documents and downloads show only permitted libraries; denied requests get `403` Problem Details.
- Credentials are refused over plain HTTP unless `Opdsy:Security:AllowInsecureLocalHttp` allows them from local networks. `X-Forwarded-*` headers are honoured only from `Opdsy:Security:TrustedProxies`.
- Lockout after repeated failed sign-ins per account and per address, and rate limits for setup and admin requests, with `429` Problem Details and `Retry-After`. Search and page streaming policies are defined for later endpoints.
- Audit log of sign-ins, setup and administrative changes, in the database and the server log. The quality gate fails if the server log contains credentials.
- Revocable per-device app passwords.
- Admin API under `/api/admin` for users, app passwords, library access and the audit log.
- Authentication conformance checks. The quality gate now runs the server in Production with a generated administrator password.
- PDF metadata (Info dictionary and XMP), page counts and first-page covers rendered with PDFium.
- MOBI, AZW and AZW3, FictionBook (FB2), Markdown with YAML front matter and plain text books.
- Comic archives (CBZ, CBR, CB7, CBT) with `ComicInfo.xml` metadata, page counts and covers, protected by entry count, size, per-entry and compression ratio limits.
- Audiobooks from MP3, M4A, M4B, OGG, FLAC, AAC and WAV files, with tags, artwork, durations and chapters. A folder of tracks becomes one audiobook ordered by disc, track number and file name.
- Richer publication metadata: contributor roles and sort names, subject codes and schemes, series and collections with positions, reading progression, page counts and durations.
- Accessibility metadata from EPUB files, and inferred access modes for comics and audiobooks.
- Settings under `Opdsy:Formats` for archive limits, cover and metadata sizes, the PDF render limit, the audiobook track limit and the per-file extraction timeout.
- Format conformance check (`opds2.formats`) and a sample library with one publication of every supported format.
- Full-text search at `/opds/v2/search`, advertised in every feed by a templated `search` link (`query`, `title`, `author`, `language`). It uses an SQLite FTS5 index that ignores accents, finds Chinese, Japanese and Korean text inside longer titles, treats every word as a prefix and never interprets user input as query syntax. The index follows every scan, move, purge and metadata override, and is built automatically for existing libraries on upgrade. Search is rate limited per user.
- Facets for format, language, series, read status and sort order on library, author, tag, language, series, recently added and search feeds, with `numberOfItems` on every link and the active facet marked `rel="self"`. Facets combine with each other, with search and with paging.
- A "Recently added" shelf in the root feed's `groups`, and a full recently added feed at `/opds/v2/recent`.
- Storage for per-user reading progress, used by the read status facet and filled by progression sync in a later release.
- Conformance checks for search (`opds2.search`), facets (`opds2.facets`) and groups (`opds2.groups`).
- Comic page streaming at `/opds/v2/publications/{id}/pages/{index}` (numbered from 0) for CBZ, CBR, CB7, CBT and PDF. Pages are read one entry at a time without extracting the archive; solid RAR and 7z archives are read once in order and their pages kept in a size-capped cache. PDF pages are rendered with PDFium. Page dimensions are read from image headers and stored with a page index in the database.
- A DiViNa manifest (`application/divina+json`) for every comic, linked from feeds and publication documents as `alternate`, with one `readingOrder` item per page carrying `href`, `type`, `width` and `height`.
- `maxWidth` resizing of pages to one of ten fixed widths, preserving aspect ratio, with resized pages cached. Pages carry `ETag`, `Last-Modified` and `Cache-Control`, answer conditional and range requests, and are rate limited per user.
- A comic sample: a DiViNa manifest of the first 10 pages, linked with rel `http://opds-spec.org/acquisition/sample`. It never records reading progress.
- Settings `Opdsy:Pages:CacheSizeLimitMegabytes`, `Opdsy:Pages:PdfDpi`, `Opdsy:Pages:PdfMaxWidth` and `Opdsy:Formats:MaxPageMegabytes`.
- Conformance checks for DiViNa manifests (`divina.manifest`), pages (`divina.pages`) and samples (`divina.sample`).
- A Readium audiobook manifest (`application/audiobook+json`) at `/opds/v2/publications/{id}/audiobook` for every audiobook, linked as `alternate`, with one `readingOrder` item per track carrying `href`, `type`, `duration`, `title` and `bitrate` where known, and a `toc` built from M4B chapters (as `#t=` media fragments) or track titles.
- Track streaming through the existing download route, with the audio media type, range requests, `ETag`, `Last-Modified` and conditional requests.
- Packaged audiobooks (`application/audiobook+zip`) for books of two or more tracks, built on the fly with stored entries and an embedded `manifest.json`, described by `indirectAcquisition`, resumable with range requests and using ZIP64 when an audiobook passes 4 GB or 65,535 entries. Nothing is written to disk.
- An audiobook sample of the first five minutes, linked with rel `http://opds-spec.org/acquisition/sample`. A track that crosses the five-minute mark is cut at an MP3 frame boundary; books whose crossing track is not MP3 have no sample yet.
- Per-track titles, bitrates and cached CRC-32 checksums for audiobook files (migration `AudiobookTracks`).
- Conformance checks for audiobook manifests (`audiobook.manifest`), tracks (`audiobook.tracks`), packages (`audiobook.package`) and samples (`audiobook.sample`), and an M4B audiobook with chapters in the sample library.
- OPDS Progression at `/opds/v2/publications/{id}/progression`: `GET` returns the signed-in user's last progression document and `PUT` stores one, validated against the OPDS Progression draft, with `400` `progression-invalid-payload`, `403` `progression-incorrect-user` and `409` `progression-date` Problem Details. Older writes are rejected, equal timestamps are accepted, and dates more than `Opdsy:Opds:ProgressionClockSkew` (10 minutes) in the future are refused (migration `ReadingProgression`).
- A progression link, with `properties.authenticate`, on every publication in feeds, groups and publication documents.
- A "Continue reading" root group and a paginated `/opds/v2/reading` feed of the signed-in user's unfinished publications, most recently read first.
- A page number derived from each progression document for comics and other paged publications, from a page reference or from `progression`, stored for OPDS-PSE.
- Conformance checks for progression (`progression.round-trip`, `progression.invalid`, `progression.stale`), structured metadata (`opds2.metadata`) and accessibility metadata (`opds2.accessibility`), a crawler check that every publication links progression, and a mapping of every spec 4.2 row to its checks in `docs/conformance.md`.
- An OPDS 1.2 Atom catalogue under `/opds/v1.2`, rendered from the same model as OPDS 2.0: navigation and acquisition feeds, entries with Dublin Core metadata, `related` links, acquisition, cover, thumbnail and progression links, and an authentication document link.
- OPDS 1.2 pagination links with OpenSearch totals, an OpenSearch 1.1 description at `/opds/v1.2/opensearch.xml` served as `application/opensearchdescription+xml`, and facets with `opds:facetGroup`, `opds:activeFacet` and `thr:count` matching the OPDS 2.0 counts.
- OPDS-PSE 1.2 page streaming at `/opds/v1.2/publications/{id}/pse/{pageNumber}` with `pse:count`, `pse:lastRead` and `pse:lastReadDate` from the stored progression. WebP pages are transcoded once to JPEG or PNG and cached; comics with AVIF or JPEG XL pages have no PSE link (migration `AddUndecodablePagesFlag`).
- Conformance checks for OPDS 1.2 (`opds12.crawl`, `opds12.pagination`, `opds12.opensearch`, `opds12.facets`, `opds12.pse`), an `--atom-dump` option, a WebP comic in the sample library, and a verify step that validates every crawled Atom document with jing against the RFC 4287 RELAX NG schema, skipped when Java is not installed.
- Library organisation modes, set per library with `Opdsy:Libraries:<n>:Mode`: `Filesystem` (the default, the directory tree as it is, safe on read-only mounts), `Managed` (a hierarchy from a path template such as `{author}/{series}/{title}`, with safe folder names) and `Hybrid` (the directory tree with rules per directory or metadata field).
- Folder navigation at `/opds/v2/folders` and `/opds/v1.2/folders`, with a feed per folder showing subfolders with recursive counts and the books inside, and a "Folders" entry in the root feed (migration `LibraryOrganisation`).
- An organisation preview at `/api/admin/libraries/{id}/organisation/preview` showing the folders a mode, template or rule set would produce.
- A guide to library organisation (`docs/library-organisation.md`) and a conformance check comparing the OPDS 2.0 and OPDS 1.2 folder trees (`folders.tree`).
- A web admin interface at `/admin` (React, served by the server) with a set-up wizard, dashboard, libraries with OPDS 2.0 and OPDS 1.2 addresses, copy buttons and QR codes, organisation and imports, publications with metadata and cover edits, scans and files needing attention, users and app passwords, logs and audit, health and settings. It has dark and light themes and accent colours from the OPDSy app, the app's languages with right-to-left layouts, and works from 320 pixels wide with a keyboard alone. See `docs/admin.md`.
- Session sign-in for administrators at `/api/session` with an `HttpOnly`, `SameSite=Strict` cookie, and antiforgery tokens from `/api/antiforgery` required on every state-changing API request.
- Security headers and a content security policy on every response, with a strict policy for `/admin`.
- Admin API endpoints for libraries (stored in `libraries.json` and applied without a restart), scans and their history, files that are missing, not indexed or out of date, publications, metadata edits with history and rollback, covers, health, settings, server logs, user changes and the update notice.
- An OpenAPI document at `/openapi/v1.json` and an API reference at `/scalar` for administrators, which `Opdsy:ApiReference` turns off.
- An optional update notice that checks the release feed at most once a day, configured under `Opdsy:Updates` and turned off without any outbound request.
- The quality gate lints, tests and builds the admin interface and runs its Playwright end to end and axe accessibility tests, and the container image builds the interface.
- ADR 0022 for the admin interface architecture.
- Daily database backups with `VACUUM INTO`, checked and kept for seven runs by default (`Opdsy:Backup`), manual backups and downloads in the admin interface, and a `restore` command that keeps the previous database.
- Versioned export and import archive with administration settings, users with password hashes only, metadata edits and reading progress, validated strictly before anything is written; per-user reading progress download.
- "Backups and data" screen in the admin interface.
- `/health/ready`, checking the database and every library folder.
- Optional Prometheus metrics for requests, scans, libraries and caches, off by default and protected by a bearer token (`Opdsy:Metrics`).
- Log timestamps in the `TZ` time zone with their offset, and `user` in the Compose file from `OPDSY_UID` and `OPDSY_GID`.
- Sample Compose file for two instances on one host.
- Local release script (`build/release.sh`) with a dry run, self-contained builds for Linux, macOS and Windows, SBOM, release notes and checksums, and generated third-party notices.
- Operations guide and ADR 0023 for backups, data transfer, readiness and metrics.
- Load test tool (`build/load-test.cs`) and a 50,000 publication performance run (`build/perf.sh`, `build/sample-library.cs --bulk`), replacing k6 (ADR 0007), with results in `docs/performance.md`.
- Feed summary cache: the ordered ids and facets of each feed are kept until the catalogue changes (ADR 0024).
- The image cache index is built in the background at start-up instead of on the first cover request.
- Quick start, reverse proxy, reading apps, upgrading and troubleshooting guides, a Caddy Compose example, and the documentation checklist and 1.0 acceptance review under `docs/acceptance`.
- Collections (2.0): administrators curate ordered collections of publications under `/api/admin/collections`. OPDS 2.0 and 1.2 show a "Collections" entry in the root feed, a feed per collection with a "Collection order" sort, and `belongsTo.collection` with `position` on each publication, filtered by library access (ADR 0025). New `Collections` migration.
- Uploads (2.0): `POST /api/admin/libraries/{id}/uploads` takes books as `multipart/form-data` into any library, checks each file's name, format, content signature, size, readability and that the library holds that format, then moves the accepted files into place with collision-safe names, journalled moves and recovery at start-up. Managed libraries use their template; other libraries use `{author}/{title}`. New settings `Opdsy:Uploads:MaxFileMegabytes` and `Opdsy:Uploads:MaxFiles` (ADR 0026).
- Duplicate detection (2.0): `GET /api/admin/duplicates` lists exact duplicates by content hash and likely duplicates by normalised title and first author in any format; `DELETE /api/admin/duplicates/files/{fileId}` deletes a copy from a managed library while another copy remains (ADR 0027).
- Online metadata (2.0): administrators can look publications up with Open Library, Google Books, ComicVine, Apple Books, Audnexus and Hardcover, compare scored candidates field by field and apply chosen fields and covers as a metadata edit that can be rolled back. Off by default; only HTTPS to each provider's own hosts, with throttling, retries, size limits and a cache. Adds field locks, per-field provider preferences, bulk jobs of up to 500 publications, optional automatic filling of empty fields after scans, and author biographies and photos, under `/api/admin/metadata`, `/api/admin/publications/{id}/metadata` and `/api/admin/contributors`. New settings `Opdsy:Metadata:AllowOnline`, `Opdsy:Metadata:RequestTimeout`, `Opdsy:Metadata:CacheDuration` and `Opdsy:Metadata:Providers:{provider}:ApiKey`, and a new `OnlineMetadata` migration (ADR 0028).
- Conformance check `collections.feeds`.
- Web library (2.0): every signed-in user, reader or administrator, can browse the books they have access to at `/library`, with home shelves, search, filters, sorting, a cover grid and a table view, and pages for books, series, authors and collections. It uses a new read-only API under `/api/library`, filtered by library access like OPDS (ADR 0029).
- Web readers (2.0): EPUB (chapter by chapter, with contents, font size and themes), comics and other paged books (one or two pages, fit, right to left, keys and swipes), PDF (the browser's viewer) and audiobooks (tracks, speed, skip, Media Session). Positions are saved as OPDS progression documents, so they stay in step with the OPDSy app. EPUB resources are served from inside the archive with a sandbox content security policy (ADR 0030).
- Readers can sign in to the web with the session cookie; `/admin` and `/api/admin` stay administrator only.
- Bulk actions in the web library table for administrators: add to or remove from a collection, and export the selection or every filtered book as CSV.
- Headless mode: turn the web library off with `Opdsy:WebLibrary:Enabled` or on the Settings screen. When off, `/library` and `/api/library` answer `404` and readers cannot sign in to the web.
- Scanning settings on the Settings screen: turn the folder watcher on or off and choose how often to rescan in full (every hour to weekly, or never). Changes apply at once without a restart and are audited.
- Library type: each library can be mixed, books, comics, audiobooks or PDFs. A typed library imports only matching formats unless include patterns are set, and the web library shows an icon for each type. Adds `kind` to the library API and configuration, and a `LibraryKind` migration.
- Optional display names for users, set in the set-up wizard or on the user screen and returned by `/api/session`. Adds a `UserDisplayName` migration.
- An account menu in the top right of the admin interface and web library, with the signed-in user, switch user and sign out.
- Admin screens for collections (create, edit, delete, reorder by dragging or with buttons), Upload content (choose any library, drag in several files at once, with the accepted formats and progress per file) and duplicates (exact and likely tabs, delete with confirmation), and "Add to collection" on the publication screen.

### Changed

- Images built from `main` are versioned `major.minor.patch` (starting at `2.0.0`) instead of `1.0.0-ci.<run>`, and are also tagged with that version. The major and minor numbers come from `build/version.txt`; the patch number goes up with every commit.
- The web library's first home shelf starts below the account button on wide screens instead of beside it.
- Organisation settings and their preview are now part of each library's page, saved with the rest of its settings, instead of a separate Organisation screen. Old `/admin/organisation` links open the library's page.
- An offline library now says why on its page and in the log: its folder does not exist inside the server, the server cannot read it (including when a parent folder blocks access), or it is empty.
- A run of failed sign-ins now locks the account only for the address the attempts came from, so someone elsewhere can no longer lock the owner out of the admin screen or their reading apps. App passwords keep working while an account is locked; the limit of 20 failures per address is unchanged.
- Faster serving: the cover and page cache no longer re-sorts on every write or touches the disk on every hit, comic pages need one database query and stream from the cache, EPUB resources reuse the checked book layout, OPDS feeds no longer scan four tables on every request, recently spoken sentences are kept so replays are instant, and the web interface's scripts and styles and the OPDS 1.2 feeds are compressed with Brotli or gzip. Signed in API responses are not compressed.
- The web interface loads each reader and admin screen only when it is opened.
- Only complete translations are picked from the browser language or offered in the language menu, so readers no longer get a mostly English page laid out for another language.
- Accessibility: the reader's light and sepia themes have their own accent and error colours, faint and violet text in the dark theme has more contrast, arrow keys in the reader's drop down menus change the option rather than the page, the contents and definition panels move focus in and give it back when closed, reduced motion is respected everywhere, focus moves to the page heading after navigation, and the book table's select all box shows a part selected state.
- Buttons, dropdowns, search boxes and chips have slightly rounded corners that match the icon boxes, instead of fully round ends.
- On a book's page in the web library, the top of the cover now lines up with the title on wide screens, however long the description is.
- The About page also covers reading apps and their addresses, users and access, how books are found, online metadata and your data, and shows how long the server has been running.
- The browse page shows its filters in a bar above the results instead of a side panel, so the books use the full width. Each filter, including read status, is a menu that shows the chosen value. The author, series and tag menus have a search box that looks through the whole library, not only the most common values, using the new `GET /api/library/facets/{kind}`.

- Home shelves scroll with back and forward arrows beside See all, like Plex, and no longer show a scrollbar. Touch and trackpad scrolling still work.

- The web audiobook player is redesigned to use the whole page. Wide screens show large artwork beside a console with the chapter, a seek bar with time left, larger controls and the chapter list. A 90s-style spectrum analyser spans the console, with LED bars that rise and fall with the audio from accent to amber to red, and peak caps that hold and fall. It stays still when reduced motion is requested. The playing chapter is marked in the list.
- The web library sign-in explains that readers with no password leave the password blank, and that this works only on the home network.
- Messages beside form buttons are now consistently green for success and red for failure, including the copy button and the update check.

- The sign-in and set-up screens show only the central panel, without the header bar across the top of the page.
- The web PDF reader shows server-rendered pages in the paged reader, with page turning, single or double pages and fit to width or height, instead of the browser's own viewer, which stays available through the open button and as a fallback.
- The web paged reader, for comics and PDFs, shows a strip of page previews under the page, as in the OPDSy app. Select a preview to jump to that page; the strip follows the current page, pairs pages in double page mode and can be hidden.
- The admin interface and web library use the dark theme only; the theme choice is no longer shown in Settings.
- On wide screens the web library content runs the full height of the window beside the navigation.
- The web library header no longer has its own search box; each library's page has one.
- The web book page shows the title beside the cover, the tags under the description and the details, files and collections in cards, with contributors of the same role on one row.
- The web library home page no longer shows a welcome heading.
- The web library sidebar lists each library you can open instead of a single Browse entry.
- The dashboard's libraries card shows libraries as plain rows instead of nested boxes.
- The web EPUB reader offers a Black background, matching the OPDSy app.
- The admin interface shows one catalogue address for the whole server in Settings instead of an address per library, so reading apps connect once and new libraries appear automatically. Per-library feeds still work.
- The read status facet counts a publication as read when its stored progression is 1 and as reading when it has any other stored progression.
- The sample library's non-fiction EPUB books carry EPUB accessibility metadata.
- The cover cache ignores the new `cache/pages` folder, and cache temporary files are removed only once they are ten minutes old, so a write in progress is never deleted.
- The sample library's comics have larger pages and its CBR is solid, and `opds2.formats` no longer treats sample links as acquisitions.
- The conformance crawler and the catalogue crawl test no longer follow links inside `facets`, which `opds2.facets` covers.
- The sample library's MP3 audiobook is now six minutes long, so its sample is cut, and `opds2.formats` treats audiobook packages as audiobooks.
- Book descriptions are sanitised with HtmlSanitizer before they are stored, and plain text descriptions are HTML-encoded.
- Books are read again once after an upgrade that improves metadata extraction, and files with newly supported extensions are picked up by the next scan.
- The container image keeps only the native libraries for its own architecture.
- Request logs record the matched route pattern instead of the requested path and query string, and ASP.NET Core diagnostics that log raw URLs are switched off, so credentials sent in a URL are never logged.
- OPDS 2.0 feeds and publication documents link their OPDS 1.2 equivalent with `rel="alternate"`; nothing else in the OPDS 2.0 output changes.
- Comics are read again once after the upgrade so pages that cannot be decoded are flagged, and the sample library now has 73 publications.
- The root feed has a "Folders" navigation entry, and the quality gate waits for the folder index before running the conformance suite.
- Requests to `/api/admin` have their own rate limit per administrator, `Opdsy:Security:AdminPermitsPerMinute` (600 by default), so the admin interface is not held to the sign-in limit.
- Metadata overrides keep an edit history (migration `MetadataEditHistory`).
- The quality gate keeps its working files under `artifacts/verify-work` instead of the system temporary folder.
- Facet "All" counts reuse the feed total when the facet is not filtered, read status counts start from the user's progress rows, and a page's files are loaded by publication id.
- The container image uses workstation garbage collection with `DOTNET_GCConserveMemory=7`, which lowers resident memory with a large library.
- The organisation preview returns the number of proposed folders, the 25 largest folders and the first 25 books, instead of every folder and up to 1,000 books.
- The build uses .NET SDK 10.0.404 (runtime 10.0.15), and the build scripts' ILCompiler moves from 10.0.1 to 10.0.15, which fixes GHSA-p3jp-9v83-76w9.

### Removed

- The QR code under **Connect a reading app** in Settings. No reading app could use it, OPDSy included; copy the address instead.
- The **Export selected** and **Export all results** CSV buttons in the web library table view.
- The incoming directory of managed libraries (`Opdsy:Libraries:<n>:Incoming`), the import endpoints under `/api/admin/libraries/{id}/imports` with their preview, confirm, undo and online match review, and the imports panel on the Organisation screen. Uploads replace them.
- The temporary Development-only access to the OPDS catalogue and the `503` response in other environments.

### Fixed

- Open Library descriptions and author biographies are read as Markdown, so links and emphasis show as formatting instead of raw `[text](url)` syntax.
- On wide screens, audiobooks with chapters or several tracks show the visualiser under the cover and give the chapter list the full height of the right-hand column, instead of squeezing the visualiser above the title.
- Online metadata results in the book's language are ranked above translations with the same title, so an English audiobook no longer matches a French or German edition first. Titles are compared without "(Unabridged)" or ": A Novel".
- Formatting such as `<b>` in descriptions from audiobook tags, Hardcover, ComicInfo and other plain-text sources is kept as formatting instead of being shown as text, and the metadata edit form shows descriptions as plain text. Descriptions already stored are corrected by a rescan or by applying the metadata again.
- The Create app password button now lines up with the Name box instead of the hint text below it.

- A successful request with an app password no longer clears a lock on the account, so password guessing cannot resume early.
- A deleted library leaves the OPDS feeds and the web library straight away, instead of after a restart.
- The set-up wizard and sign-in page explain that HTTPS is required, instead of showing a generic error.
- The incoming folder card counts only new files as still being copied, not files already left in the folder with a reason.
- The dashboard welcome uses the user's display name.
- The Hybrid organisation mode is described correctly: it never moves files and does not use the folder template.
- Uptime is measured from when the server starts, not from the first visit to the System page.
- The Logs page loads the last 1,000 entries, the full size of the log buffer.
- Log entry times are recorded in UTC.
- Taking a backup is recorded in the audit log as `backup.created`.
- Browse shows a Try again button when results fail to load.
- The EPUB reader shows an error with a Try again button when a chapter fails to load, instead of a blank page.
- The EPUB reader no longer triggers Content Security Policy errors when a book opens.
- Series, author and collection pages that cannot be loaded no longer keep the heading "Loading book".
- Natural voice accents no longer include stray values such as "None" or "M/A".
- Audiobooks resume from the saved position after the page is reloaded.
- The avatar picker fits narrow screens without overflowing.
- The Get the app and Open the original PDF links no longer say they open in a new tab.
- Links inside an EPUB chapter are handled by the reader when the chapter is in a frame.
- Author pages in the web library show the author's photo and biography.
- Library filters keep the selected library even when it has no matching books, and show readable format names instead of media types.
- The system media controls' next and previous buttons move between chapters when an audiobook has more than one.
- An upload that is larger than the server accepts gets a clear "too large" message instead of a server error.
- OPDS cover links include a version, so reading apps show a replaced cover instead of a cached one.
- Writing authors to an EPUB replaces an author whose creator entry lists more than one role, instead of adding a second author. Such a creator is now read as an author.
- The duplicates list shows each file's format.
- Deleting a collection from its own page shows "Collection deleted." and no longer requests the deleted collection again.
- Metadata providers that do not take an API key show a link to their terms of use.
- The metadata scan status says "1 suggestion" instead of "1 suggestions".
- The remove button on a collection's books names the book being removed.
- The EPUB reader only opens `http:`, `https:` and `mailto:` links from book content.
- The audiobook visualiser closes its audio context when the player closes.
- The system media controls' play and pause buttons no longer toggle, so pressing play while audio is playing keeps it playing.
- Saved reader settings are checked before use, and the app still starts in English if a translation file fails to load.
- Book pages in the web library show a replaced cover straight away instead of the browser's cached old one.
- The publication edit form now shows the book's current values instead of empty fields. Only the fields you change are saved as edits.
- Deleting a duplicate now removes it from the duplicates list straight away, and the deleted copy no longer appears under Files needing attention as missing.
- Metadata suggestions now find the series for Open Library books whose series is only linked from the work, such as Blood of the Mantis in Shadows of the Apt. Series written with words, like "book four" or "Book Two", are split into a name and position.
- The bulk actions bar in the web library no longer floats over the results whilst scrolling. It only stays pinned while books are selected.
- When a track of a multi-file audiobook goes missing, the audiobook's duration and track list are recomputed, and again when the track comes back.
- The coverage gate no longer counts a file twice when test projects report it against different source roots.
- Scans no longer slow down as the library grows: each batch tracked every earlier scan entity through the scan's library, so 5,000 books took 554 s and now take 78 s.
- The image cache no longer sorts its whole index on every write while under its size limit.
