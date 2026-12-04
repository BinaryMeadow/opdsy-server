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

## Features

- Strict conformance to OPDS 2.0, the Readium Web Publication Manifest, Authentication for OPDS 1.0 and OPDS Progression, proven by an automated [conformance suite](docs/conformance.md).
- Filesystem, managed and hybrid library organisation.
- Curated collections, uploads into any library, an incoming folder that files new books by template, and duplicate detection.
- Optional online metadata from Open Library, Google Books, ComicVine, Apple Books, Audnexus and Hardcover, off by default, with suggestions, **Fix match**, field locks and undo.
- A web library where every user can browse and read in the browser (EPUB, comics, PDF and audiobooks), with progress shared with the OPDSy app, or turned off for an OPDS-only server.
- Read aloud in the EPUB reader with the browser's voices or natural voices generated on the server by the same Pocket TTS models as the OPDSy app, and word look-up from an English dictionary stored on the server. An administrator downloads the voices and dictionary once, and no book text leaves the server.
- Users with roles, per-library access, app passwords for reading apps, reader accounts without a password for the local network, and lockout after repeated failed sign-ins.
- A single container with no external database, running as a non-root user.
- No telemetry.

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
