# OPDSy Server

A self-hosted, standards-conformant [OPDS](https://specs.opds.io/) catalogue server for your ebooks, comics and audiobooks. It speaks OPDS 2.0 first, with OPDS 1.2 for older readers, and works with any conformant client. [OPDSy](https://binarymeadow.com/apps/opdsy/) is the reference client.

> **Status:** release candidate for 1.0. Container images are not published yet, so Docker builds the image from this repository. See the [implementation plan](docs/implementation-plan.md) for progress and the [acceptance review](docs/acceptance/acceptance-1.0.md) for what has and has not been checked. The [manual tests](docs/acceptance/manual-tests.md) list checks a person can run to exercise every feature of 2.0.

## Goals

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
git clone https://github.com/BinaryMeadow/opdsy-server.git
cd opdsy-server
BOOKS_PATH=/path/to/books OPDSY_ALLOW_LOCAL_HTTP=true \
  docker compose -f deploy/docker-compose.yml up -d --build
```

The first build takes a few minutes. Then open `http://localhost:8080/admin`, create the administrator, add a library and start the first scan, and add `http://<server address>:8080/opds/v2` (OPDS 2.0) or `/opds/v1.2` (OPDS 1.2) to your reading app with an app password created under **App passwords** on your user's page (**Users**, then your user name). `OPDSY_ALLOW_LOCAL_HTTP=true` allows passwords over plain HTTP from local addresses only; use [HTTPS through a reverse proxy](docs/reverse-proxy.md) for anything else.

The [quick start](docs/quick-start.md) explains each step.

## Documentation

| Guide                                                         | What it covers                                                                |
| ------------------------------------------------------------- | ----------------------------------------------------------------------------- |
| [Quick start](docs/quick-start.md)                            | Running the server with Docker Compose and adding it to a reading app.        |
| [Configuration reference](docs/configuration.md)              | Every setting and environment variable.                                       |
| [Library organisation](docs/library-organisation.md)          | Filesystem, managed and hybrid modes, with examples.                          |
| [Reverse proxy and HTTPS](docs/reverse-proxy.md)              | Caddy with Docker Compose, other proxies and trusted proxy settings.          |
| [Reading apps](docs/clients.md)                               | Adding the server to OPDSy, KOReader, Thorium, Panels, Chunky and others.     |
| [Admin interface](docs/admin.md)                              | The set-up wizard and every screen.                                           |
| [Web library](docs/web-library.md)                            | Browsing and reading in the browser, progress sync and turning it off.        |
| [Operations](docs/operations.md)                              | Backups, restore, export and import, health checks, metrics and Docker users. |
| [Upgrading, rolling back and uninstalling](docs/upgrading.md) | Moving between versions and removing the server.                              |
| [Troubleshooting](docs/troubleshooting.md)                    | Permissions, network shares, sign-in failures and missing covers.             |
| [Security model](docs/security.md)                            | Accounts, authentication, library access and rate limits.                     |
| [Performance](docs/performance.md)                            | Load test method, results and memory settings.                                |
| [Conformance](docs/conformance.md)                            | The automated OPDS conformance suite.                                         |
| [Manual tests](docs/acceptance/manual-tests.md)               | Checks a person can run to exercise every feature, with the latest results.   |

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

## Licence

The source code is licensed under the [Apache License 2.0](LICENSE). The OPDSy name and brand assets are not; see [TRADEMARKS.md](TRADEMARKS.md).
