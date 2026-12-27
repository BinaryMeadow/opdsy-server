<div align="center">

<img src="branding/opdsy/logo.png" alt="OPDSy Server logo" width="120" height="120">

# OPDSy Server

**Your ebooks, comics, audiobooks and PDFs, served to every reading app.**

A self-hosted, standards-conformant [OPDS](https://specs.opds.io/) catalogue server with a web library, reading progress sync and optional online metadata, in a single Docker container.

[![Latest release](https://img.shields.io/badge/release-v2.9.0-4c9a2a)](https://github.com/BinaryMeadow/opdsy-server/releases/latest)
[![Downloads](../../raw/badges/downloads.svg)](https://github.com/BinaryMeadow/opdsy-server/pkgs/container/opdsy-server)
[![Container image](https://img.shields.io/badge/image-ghcr.io-2496ed?logo=docker&logoColor=white)](https://github.com/BinaryMeadow/opdsy-server/pkgs/container/opdsy-server)
[![Licence: Apache 2.0](https://img.shields.io/badge/licence-Apache%202.0-blue)](LICENSE)
[![OPDS 2.0](https://img.shields.io/badge/OPDS-2.0%20%7C%201.2-orange)](docs/conformance.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)

[Website](https://www.binarymeadow.com/apps/opdsy-server/) · [Screenshots](https://www.binarymeadow.com/apps/opdsy-server/#screenshots) · [Quick start](docs/quick-start.md) · [Documentation](#documentation) · [OPDSy for Android](https://play.google.com/store/apps/details?id=com.opdsy) · [OPDSy for iPhone](https://apps.apple.com/app/opdsy/id6827915459)

<a href="https://www.binarymeadow.com/apps/opdsy-server/"><img src="https://www.binarymeadow.com/screenshots/opdsy-server/01-web-library.jpg" alt="The OPDSy Server web library home page, with shelves for continue reading, recommendations and recently added books" width="860"></a>

</div>

## Why OPDSy Server

[OPDSy](https://www.binarymeadow.com/apps/opdsy/) is its reading app, available on [Android](https://play.google.com/store/apps/details?id=com.opdsy) and [iPhone and iPad](https://apps.apple.com/app/opdsy/id6827915459), and adds synced favourites, highlights, notes and bookmarks. The server speaks OPDS 2.0 first, with OPDS 1.2 for older readers, so it also works with any other OPDS app. More screenshots are on the [Binary Meadow website](https://www.binarymeadow.com/apps/opdsy-server/).

|                                   |                                                                                                                                                                             |
| --------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 📚 **Every format**               | EPUB, PDF, CBZ, CBR and CB7 comics, and audiobooks, in libraries of their own or mixed together.                                                                            |
| 🌐 **Web library**                | Browse and read in the browser, listen to audiobooks, and pick up where you left off in the OPDSy app.                                                                      |
| 🔎 **Metadata that fixes itself** | Optional matching against Open Library, Google Books, ComicVine, Apple Books, Audnexus and Hardcover, with **Fix match**, field locks and undo.                             |
| 🗂️ **Your folders, or managed**   | Keep your own folder structure, let the server file books by author and series, or regroup chosen folders with rules. Each library picks its own mode, so you can mix them. |
| 👨‍👩‍👧 **Made for a household**       | Accounts for everyone, including kids' accounts that only see the libraries you choose and can sign in without a password at home. App passwords for reading apps.          |
| 🔒 **Private by design**          | A single container with no external database, running as a non-root user. No telemetry, and online lookups are off until you turn them on.                                  |

## ✨ Features

### 📡 Catalogue and standards

- 📚 **Every common format**: EPUB, PDF, Kindle (MOBI, AZW and AZW3), FictionBook, Markdown and plain text, comic archives (CBZ, CBR, CB7 and CBT) and audio (MP3, M4A, M4B, OGG, Opus, FLAC, AAC and WAV). Libraries can hold one kind of content or mix them all
- 🌐 **OPDS 2.0 and OPDS 1.2**: every feed is served as OPDS 2.0 JSON at `/opds/v2` and as Atom at `/opds/v1.2`, so current and older reading apps both work. One address covers every library an account can open
- ✅ **Proven conformance**: strict conformance to OPDS 2.0, the Readium Web Publication Manifest, Authentication for OPDS 1.0 and OPDS Progression, checked by an automated [conformance suite](docs/conformance.md) that runs in the quality gate
- 🧭 **Rich navigation**: browse by library, folder, author, series, tag, collection and language, with feeds for recently added, currently reading, finished and favourites. Facets filter by format, language, series and read status, and feeds can be sorted by title, date added, series order and more
- 🔍 **Search**: free text, or a narrower title and author search, through a templated OPDS 2.0 search link and an OpenSearch description for OPDS 1.2 apps
- 🖼️ **Page streaming**: DiViNa manifests for OPDS 2.0 and OPDS Page Streaming for OPDS 1.2, so apps can read comics and PDFs page by page without downloading the whole file
- 🎧 **Audiobooks**: Readium audiobook manifests with chapters from M4B files or track titles, samples, and the whole audiobook as one package. A folder of audio files becomes a single audiobook, ordered by disc, track and file name
- 🔄 **Reading progress sync**: positions are stored as OPDS Progression documents, so a book started in the browser carries on in the OPDSy app and the other way round. A stale save from a device that was offline never overwrites a newer position. Favourites, highlights, notes and bookmarks sync with the OPDSy app too

### 📖 Web library and readers

- 🏠 **Web library**: every user can browse at `/library`, with home shelves for continue reading, recommended for you, recently added, each library and each collection you show on Home. Switch between a cover grid and a dense table, search, filter by library, format, author, series, tag, language and read status, and sort by title, author, dates, series order or rating. Filters live in the address, so a view can be bookmarked or shared. Turn it off for an OPDS-only server
- 📄 **EPUB and MOBI reader**: chapter by chapter with the table of contents, font size and light, dark or sepia themes. MOBI books are converted on the server and open in the same reader. Book content runs in a sandboxed frame where scripts cannot run
- 🦸 **Comic and PDF reader**: one or two pages at a time, fit to width or height, left to right or right to left, with a strip of page previews, keyboard and swipe controls, and the next pages loaded ahead. PDFs are rendered on the server, so PDF comics read like any other comic
- 🎵 **Audiobook player**: large artwork, the chapter or track list, a seek bar with time left, 30 second skips, speeds from 0.75 to 2 times, an LED-style spectrum analyser, and media key and lock screen controls
- 🗣️ **Read aloud**: the EPUB reader speaks each chapter, highlighting every word as it goes, with the browser's voices or natural voices generated on the server by the same Pocket TTS models as the OPDSy app. Voice packs are available for English, German, Spanish, Italian and Portuguese, and no book text leaves the server
- 📕 **Dictionary look-up**: select a word and press **Define** to see its meaning from an English dictionary (Open English WordNet) that an administrator downloads once. Every look-up is answered by your server
- 🖍️ **Highlights, notes and bookmarks**: highlight text in a choice of colours, attach notes and bookmark pages in EPUBs, and bookmark pages in comics and PDFs, all listed in one place and synced with the OPDSy app
- ⭐ **Ratings and recommendations**: star ratings from book files or online metadata, sorting by rating, and a **Recommended for you** shelf that suggests the next book in a series, more from an author you have finished, or highly rated books
- 📁 **Folders and favourites**: filesystem and hybrid libraries show their folders as covers with book counts, and searching finds folders by name at any depth as well as books. Favourite books and folders carry a heart, just like in the OPDSy app
- 🏷️ **Personal collections**: every user, reader or administrator, keeps their own private collections such as "Summer reading" or "Book club", shown as cards with the cover of their first book. Add or remove a book from its page with a picker that has undo, add a selection of books at once, and show any collection as a row on Home. Collections sync with the OPDSy app, keep the order set there, and appear as feeds in reading apps

### 🗂️ Library management

- 🗃️ **Three organisation modes**: keep your own folder structure (filesystem), let the server file books with a folder template and fallbacks (managed), or regroup chosen folders with rules (hybrid). Each library picks its own mode, and a preview shows how the library would be arranged before anything moves. See [library organisation](docs/library-organisation.md)
- 👀 **Automatic scanning**: library folders are watched and rescanned shortly after a change, with a scheduled full rescan from every hour to every week to catch anything missed. An unmounted share marks its library offline instead of emptying the catalogue, and a missing book keeps its identity and reading progress if it reappears within the grace period
- ⬆️ **Uploads**: drag books, comics, PDFs and audiobooks into any library from the browser. Every file is checked for a safe name, a supported format, matching content and size before it is filed, and an existing file is never overwritten
- 📥 **Incoming folder**: drop files into a library's incoming folder and the server files them into place with the library's template
- 👯 **Duplicate detection**: exact duplicates by content hash, likely duplicates by title and author across formats, and author names spelt several ways, which can be merged in one step as an edit that can be undone

### 🔎 Metadata

- 🌍 **Optional online metadata**: matching against Open Library, Google Books, ComicVine, Apple Books, Audnexus and Hardcover. It is off by default, and nothing is sent to any provider until you turn it on
- 🪄 **Fix match and suggestions**: look books up by ISBN, ASIN or title and author, compare each result field by field with a match score, and apply it in one click. Suggestion scans queue matches for review side by side, singly or in bulk
- 🤖 **Automatic matching**: optionally apply confident matches as soon as books are added, from 85% by default. Each book remembers which provider it was matched to, so it does not flip between sources on the next scan
- 🔒 **Field locks, history and undo**: every edit is kept in the publication's history and any earlier version can be restored. Locked fields are never changed by matching, and your edits survive rescans
- ✍️ **Write back to files**: optionally write corrected fields into EPUB, CBZ, FB2, PDF, M4B, M4A and MP3 files, so other apps see them too
- 👤 **Author details**: biographies and photos from Open Library or Audnexus on each author's page

### 👨‍👩‍👧 Users and security

- 👥 **Made for a household**: administrator and reader roles, per-library access, preset animal avatars, and reader accounts without a password, such as a child's account, that can only sign in from your local network
- 🔑 **App passwords**: up to 25 per user, one for each device, each revoked on its own without changing the main password
- 🛡️ **Hardened sign-in**: credentials are refused over plain HTTP unless you allow it for local addresses, with lockout after repeated failed sign-ins, rate limits, trusted reverse proxy settings and an audit log of sign-ins and administrative changes
- 🕵️ **Private by design**: no telemetry. Online lookups are off until you turn them on, and the update check can be turned off so the server makes no outbound requests at all

### 🛠️ Operations

- 🐳 **One container**: a single image for `linux/amd64` and `linux/arm64` with no external database, running as a non-root user
- 💾 **Automatic backups**: a consistent SQLite backup every day, with retention by count and optionally by age, on-demand backups and downloads from the admin interface, and a `restore` command
- 📦 **Export and import**: a versioned archive of users, settings, metadata edits, reading progress, favourites and annotations, for moving to a new server or merging into another. Imports never overwrite existing data
- 🧹 **Log retention**: security events and the server log are trimmed automatically, and the **Logs** page sets how long security events are kept (one week to ten years) and how many server log messages are kept (500 to 10,000). Both settings survive restarts and are included in backups
- ❤️ **Health checks and metrics**: liveness and readiness endpoints for monitoring, and optional Prometheus metrics protected by a token
- 🔔 **Update notifications**: the admin interface shows when a new version is out, with the `docker pull` command to upgrade and the release notes
- ♿ **Accessible and translated**: the interface comes in the OPDSy app's languages, including right-to-left layouts, and works with a keyboard alone and on screens from 320 pixels wide

## Quick start

You need Docker with the Compose plugin. On a trusted home network:

```sh
curl -fsSLO https://raw.githubusercontent.com/BinaryMeadow/opdsy-server/main/deploy/docker-compose.yml
BOOKS_PATH=/path/to/books OPDSY_ALLOW_LOCAL_HTTP=true docker compose pull
BOOKS_PATH=/path/to/books OPDSY_ALLOW_LOCAL_HTTP=true docker compose up -d
```

The image `ghcr.io/binarymeadow/opdsy-server` is built for `linux/amd64` and `linux/arm64`. Then open `http://localhost:8080/admin`, create the administrator, add a library and start the first scan, and add `http://<server address>:8080/opds/v2` (OPDS 2.0) or `/opds/v1.2` (OPDS 1.2) to your reading app with an app password created under **App passwords** on your user's page (**Users**, then your user name). `OPDSY_ALLOW_LOCAL_HTTP=true` allows passwords over plain HTTP from local addresses only; use [HTTPS through a reverse proxy](docs/reverse-proxy.md) for anything else.

The [quick start](docs/quick-start.md) explains each step, including building the image yourself.

## Documentation

| Guide                                                         | What it covers                                                                 |
| ------------------------------------------------------------- | ------------------------------------------------------------------------------ |
| [Quick start](docs/quick-start.md)                            | Running the server with Docker Compose and adding it to a reading app.         |
| [Configuration reference](docs/configuration.md)              | Every setting and environment variable.                                        |
| [Library organisation](docs/library-organisation.md)          | Filesystem, managed and hybrid modes, with examples.                           |
| [Reverse proxy and HTTPS](docs/reverse-proxy.md)              | Caddy with Docker Compose, other proxies and trusted proxy settings.           |
| [Reading apps](docs/clients.md)                               | Adding the server to OPDSy, or any other OPDS app.                             |
| [Endpoints for app developers](docs/api.md)                   | Authentication, feeds, query parameters, progress, favourites and annotations. |
| [Admin interface](docs/admin.md)                              | The set-up wizard and every screen.                                            |
| [Web library](docs/web-library.md)                            | Browsing and reading in the browser, progress sync and turning it off.         |
| [Operations](docs/operations.md)                              | Backups, restore, export and import, health checks, metrics and Docker users.  |
| [Upgrading, rolling back and uninstalling](docs/upgrading.md) | Moving between versions and removing the server.                               |
| [Troubleshooting](docs/troubleshooting.md)                    | Permissions, network shares, sign-in failures and missing covers.              |
| [Security model](docs/security.md)                            | Accounts, authentication, library access and rate limits.                      |
| [Performance](docs/performance.md)                            | Load test method, results and memory settings.                                 |
| [Conformance](docs/conformance.md)                            | The automated OPDS conformance suite.                                          |
| [Manual tests](docs/acceptance/manual-tests.md)               | Checks a person can run to exercise every feature, with the latest results.    |

The [specification](docs/specificationV2.md) and the [architecture decision records](docs/adr/README.md) explain how and why the server is built the way it is.

## Developing

Requirements: .NET SDK 10, Node.js 22.12 or later (for the admin interface and documentation tooling) and Docker (optional). Java is optional; without it the Atom schema validation step is skipped.

### Run locally

From the repository root, build the admin interface, point the server at writable configuration and books directories, then start it:

```sh
(cd web/admin && npm ci && npm run build)
mkdir -p "$HOME/.local/share/opdsy-server/config" "$HOME/Books"
Opdsy__ConfigDirectory="$HOME/.local/share/opdsy-server/config" \
Opdsy__BooksDirectory="$HOME/Books" \
Opdsy__Security__AllowInsecureLocalHttp=true \
  dotnet run --project src/Opdsy.Server.Host
```

Open `http://localhost:8080/admin` and complete the set-up wizard. The server listens on port 8080 by default; set `Opdsy__Port` to use another port. To check that it is ready, run `curl -fsS http://localhost:8080/health/ready`. Allowing HTTP credentials is suitable only on a trusted local network; use HTTPS for other access. Stop the server with Ctrl+C.

### Build and verify

```sh
npm ci                      # documentation linting tools
dotnet tool restore         # dotnet-ef
./verify.sh                 # the full local quality gate; run before every push
```

See [CONTRIBUTING.md](CONTRIBUTING.md) for the workflow and coding standards.

## Contributing

Bug reports, ideas and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first, follow the [code of conduct](CODE_OF_CONDUCT.md), and report security problems privately as described in [SECURITY.md](SECURITY.md).

## Licence

The source code is licensed under the [Apache License 2.0](LICENSE). The OPDSy name and brand assets are not; see [TRADEMARKS.md](TRADEMARKS.md).
