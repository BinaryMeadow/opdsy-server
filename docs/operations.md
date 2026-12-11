# Operations guide

This guide covers backups, moving data between servers, health checks, metrics, time zones and users in Docker, running several servers on one host, and making a release. Settings are listed in the [configuration reference](configuration.md); the [security model](security.md) explains who can reach each endpoint.

## Backups

The server backs up its SQLite database once a day while it runs. A backup is a single, consistent `.db` file written with SQLite's `VACUUM INTO`, so it can be taken while books are being scanned and readers are syncing progress. Backups are named `opdsy-<UTC time>.db`, for example `opdsy-20260301T020000Z.db`, and kept in `/config/backups`.

| Setting                  | Default           | Notes                                                                                                                                                                  |
| ------------------------ | ----------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:Backup:Enabled`   | `true`            | Turn scheduled backups off. Manual backups still work.                                                                                                                 |
| `Opdsy:Backup:Retention` | `7`               | How many backups to keep, from 1 to 365. Older ones are deleted after each backup. See also [deleting old backups automatically](#deleting-old-backups-automatically). |
| `Opdsy:Backup:Interval`  | `1.00:00:00`      | Time between backups, from one hour to 30 days.                                                                                                                        |
| `Opdsy:Backup:Directory` | `/config/backups` | Where backups are written. Use a different disk if you can.                                                                                                            |

The first scheduled backup runs one interval after the newest existing backup, or after start-up when there is none. Administrators can also take a backup at any time from **Backups and data** in the admin interface or with `POST /api/admin/backups`, and download or delete any backup from the same screen (`DELETE /api/admin/backups/{name}`).

### Deleting old backups automatically

`Opdsy:Backup:Retention` caps how many backups are kept. To also remove backups by age, choose a period under **Delete old backups** on **Backups and data**: one week, two weeks, one month, three months, six months or one year. It is off by default. The setting is stored in the database, so it survives restarts and is included in backups.

When a period is set, backups taken longer ago than that are deleted after each backup and once an hour, even when scheduled backups are turned off. Both limits apply: a backup is deleted when it is older than the period or falls outside the newest `Opdsy:Backup:Retention`. The newest backup is never deleted by age, so a server whose scheduled backups have stopped still keeps its last good copy. Only files named like a backup (`opdsy-<UTC time>.db`) in the backups folder are touched; anything else in the folder is left alone. If the new period would remove existing backups, the admin interface says how many and asks you to confirm, and they are deleted as soon as you save. The API equivalent is `PUT /api/admin/backups/retention` with `{ "maxAgeDays": 30 }`, from 1 to 3,650 days, or `{ "maxAgeDays": null }` to turn it off.

A backup holds the database only. Books are never changed by the server except by library organisation, and covers and pages in `/config/cache` are regenerated when needed. Keep a copy of `libraries.json` and `organisation/` from `/config` if you use them.

Copy backups off the host as well: a backup on the same disk as the database does not protect against losing the disk.

### Restoring a backup

Restore with the server stopped. The `restore` command checks that the file is an OPDSy database, keeps the current database as `opdsy.db.before-restore-<time>`, and copies the backup into place. The next start-up applies any newer database migrations, taking the usual pre-migration copy first.

With Docker Compose, from the repository folder:

```sh
docker compose -f deploy/docker-compose.yml stop opdsy-server
docker compose -f deploy/docker-compose.yml run --rm opdsy-server restore opdsy-20260301T020000Z.db
docker compose -f deploy/docker-compose.yml start opdsy-server
```

`restore` accepts a backup name from the backups folder or a path inside the container. To restore a file from elsewhere, copy it into `/config/backups` first, or mount it and pass its path. Without Docker, run the server binary with `restore <name or path>` and the same `Opdsy__ConfigDirectory` and `Opdsy__Backup__Directory` settings as the server.

The command exits with `0` on success, `1` when the backup is missing or not a valid OPDSy database, and `2` for wrong usage.

The quality gate (`verify.sh` and `verify.ps1`) takes a backup through the admin API while the server is running, restores it into a new config directory, starts a fresh server on it and runs the full conformance suite against that server.

## Export and import

An export is not a backup. A backup is a complete copy of the database for recovering this server; an export is a versioned zip archive holding only what scanning cannot rebuild, for moving to a new server or merging into another one. Download it from **Backups and data** or with `GET /api/admin/export`. It contains:

- `manifest.json`: the format name `opdsy-server-export`, the format version and the server version that wrote it.
- `configuration.json`: libraries added in the admin interface, library access rules and stored settings.
- `users.json`: users, roles, disabled state, library access and app passwords. Passwords and app passwords are stored only as the same PBKDF2 hashes the database holds; no password is ever written in clear.
- `metadata.json`: metadata edits and their history, keyed by library name and the book's path inside the library.
- `progress.json`: every user's reading position, keyed the same way.
- `favourites.json`: every user's favourites, keyed the same way. Older exports without this file still import.
- `annotations.json`: every user's highlights, notes and bookmarks, keyed the same way. Older exports without this file still import.

Treat an export like a backup: it contains password hashes, reading history and notes. Custom cover images are not included.

Import an archive from **Backups and data** or with `POST /api/admin/import` and the zip as the request body. Importing never overwrites: existing users, settings, access rules and edits are kept and only missing items are added, so importing the same archive twice changes nothing. Edits, reading positions, favourites and annotations for books the new server has not scanned yet are kept in `/config/transfer/pending.json` and applied when a scan finds the book.

An import is rejected as a whole, with a list of the problems, when:

- the archive is larger than 256 MB, an entry is larger than 128 MB or all entries add up to more than 512 MB;
- the archive holds anything other than the five expected files, or one of them twice, so absolute names and names with `..` are refused;
- the format name or version is not one this server reads;
- any file is not valid JSON or does not match the expected shape, for example a password that is not a supported password hash, a book path that is absolute or contains `..`, or more items than a server can hold.

Each export and import is written to the audit log.

### Reading progress for one user

`GET /api/admin/users/{id}/progress` returns one user's reading positions as JSON, with the title, library, path, position and time of each book. The **Users** screen has a download button for it.

## Health checks

| Endpoint            | Meaning                                                                                                                                             |
| ------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GET /health/live`  | `200` while the process runs. The image's `HEALTHCHECK` uses it.                                                                                    |
| `GET /health/ready` | `200` when the database answers and every configured library folder exists, otherwise `503`. The JSON body names each check and says what is wrong. |

Neither endpoint needs an account, and neither reveals folder paths. A missing library folder makes the server not ready, for example when a network share is not mounted, but the OPDS catalogue keeps serving every other library and marks the missing one offline. Use `/health/ready` for load balancers and monitoring, and `/health/live` for restarting a stuck process.

## Metrics

Metrics are off by default. When enabled, the server exposes them in the Prometheus text format.

| Setting                 | Default    | Notes                                                                                                                                              |
| ----------------------- | ---------- | -------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:Metrics:Enabled` | `false`    | Turn the endpoint on. Restart the server after changing it.                                                                                        |
| `Opdsy:Metrics:Path`    | `/metrics` | Path of the endpoint. It cannot be under `/api`, `/opds`, `/admin`, `/health` or `/branding`.                                                      |
| `Opdsy:Metrics:Token`   | none       | Required when metrics are enabled: at least 16 characters without spaces. Set it as a secret, for example in `/run/secrets/Opdsy__Metrics__Token`. |

Scrapers send the token as a bearer token. The server refuses to start when metrics are enabled without a valid token. A Prometheus job looks like this:

```yaml
scrape_configs:
  - job_name: opdsy
    metrics_path: /metrics
    authorization:
      credentials_file: /etc/prometheus/opdsy-token
    static_configs:
      - targets: ["opdsy-server:8080"]
```

Keep the endpoint on your private network as well: do not route it through a public reverse proxy.

| Metric                                                                | Labels               | Meaning                                  |
| --------------------------------------------------------------------- | -------------------- | ---------------------------------------- |
| `opdsy_scans_total`                                                   | `library`, `outcome` | Scans that finished.                     |
| `opdsy_scan_files_total`                                              | `library`, `result`  | Files processed by scans.                |
| `opdsy_scan_duration_seconds`                                         | `library`, `outcome` | How long scans took.                     |
| `opdsy_library_publications`                                          | `library`            | Publications available.                  |
| `opdsy_library_files`                                                 | `library`            | Files known.                             |
| `opdsy_library_missing_files`                                         | `library`            | Files that have gone missing.            |
| `opdsy_cache_size_bytes`                                              | `cache`              | Bytes used by the cover and page caches. |
| `http_server_request_duration_seconds`, `http_server_active_requests` | ASP.NET Core labels  | HTTP requests, from ASP.NET Core.        |

Metric names are produced by the OpenTelemetry Prometheus exporter, which adds unit suffixes such as `_seconds` and `_bytes`.

## Time zone and container user

### Time zone

Set `TZ` to an IANA time zone such as `Europe/London`. Log timestamps are written in that time zone with the UTC offset, for example `2026-03-01T09:00:00.0000000+00:00`. Without `TZ` they are in UTC. Stored times, backup names and API responses always use UTC.

### Running as your own user

The image runs as the non-root user `1654` and has no shell, so it does not support the `PUID` and `PGID` variables many other images use. Use Compose's `user` option instead. The sample Compose file reads `OPDSY_UID` and `OPDSY_GID`:

```sh
OPDSY_UID=1000 OPDSY_GID=1000 docker compose -f deploy/docker-compose.yml up -d
```

Every file the server creates under `/config`, including backups, is then owned by that user and group. The folder you mount at `/config` must be writable by it: for a bind mount, `chown -R 1000:1000 ./config` before the first start. A named volume is created owned by `1654`, so with another user either keep the default or use a bind mount. The books folder only needs to be readable.

**Coming from `PUID` and `PGID`.** Replace

```yaml
environment:
  PUID: 1000
  PGID: 1000
```

with

```yaml
user: "1000:1000"
```

and make sure the existing `/config` folder is owned by that user. Nothing else changes.

## Several servers on one host

Each server needs its own host port and its own `/config` volume; never share a `/config` between two servers, because each owns its database. Books folders can be shared read-only. [`deploy/docker-compose.multi.yml`](../deploy/docker-compose.multi.yml) runs two servers, `opdsy-family` on port 8080 and `opdsy-comics` on port 8081:

```sh
FAMILY_BOOKS_PATH=/srv/books COMICS_BOOKS_PATH=/srv/comics \
  docker compose -f deploy/docker-compose.multi.yml up -d
```

Each server has its own accounts, settings, backups and metrics. Behind a reverse proxy, give each its own host name, for example `books.example.com` and `comics.example.com`, rather than a path prefix.

## Releases

Container images are built, scanned and published by the `docker-latest.yml` workflow on every push to `main` that changes the server, and every pull request runs the `ci.yml` workflow (see [ADR 0034](adr/0034-public-repository-checks.md)). [`build/release.sh`](../build/release.sh) is still available to build and publish a release from your own machine.

### Making a release

You need the .NET SDK, Node.js, Docker with the buildx plugin and an engine that can build `linux/amd64` and `linux/arm64`, and the GitHub CLI signed in with the `write:packages` scope (`gh auth refresh -h github.com -s write:packages,read:packages`).

1. Merge the changes for the release into `main`, check it out and pull: `git switch main && git pull`.
2. Choose the version with [Semantic Versioning](https://semver.org/): a new major version for breaking changes, minor for new features, patch for fixes only. Add `-rc.1` for a pre-release.
3. In `CHANGELOG.md`, rename `## [Unreleased]` to `## [1.4.0] - <date>` and add a new empty `## [Unreleased]` above it.
4. Commit the changelog and push it: `git commit -am "chore(release): 1.4.0" && git push`.
5. Run the quality gate: `./verify.sh`.
6. Build everything without publishing, and check the output in `artifacts/release/1.4.0/`: `build/release.sh 1.4.0 --dry-run`.
7. Sign Docker in to the registry: `gh auth token | docker login ghcr.io -u <your GitHub user> --password-stdin`.
8. Publish the image and push the tag: `build/release.sh 1.4.0 --publish`.
9. Run the `gh release create` command the script prints last. It creates the GitHub release with the notes, archives, SBOM, provenance and checksums. Servers learn about new versions from this release, so do not skip it.
10. Check the result: `docker buildx imagetools inspect ghcr.io/binarymeadow/opdsy-server:1.4.0` lists both platforms, and the release appears under the repository's **Releases**.

Publishing also moves `latest` to the release. The next push to `main` that triggers the [latest image](#latest-image) workflow moves it on again.

### What the release script does

`build/release.sh <version>`:

1. checks that the version is a semantic version and computes the image tags: the version, `major.minor` and `latest` (pre-releases get only the version tag);
2. takes the release notes from the `## [1.4.0]` section of `CHANGELOG.md` (a dry run falls back to `[Unreleased]`);
3. builds the admin interface and the server, checks `THIRD-PARTY-NOTICES.md` is current and writes an SPDX 2.3 SBOM;
4. builds self-contained servers for Linux (x64 and Arm64), macOS (x64 and Arm64) and Windows (x64), each with the licence, notices and trade mark files, and starts the one for the current machine to check it becomes ready;
5. checks that Docker has enough free disk space, then builds the container image with `docker buildx`;
6. writes `SHA256SUMS` and an in-toto provenance statement for the artefacts;
7. cleans up old images and, after publishing, the BuildKit cache.

Everything goes to `artifacts/release/<version>/`.

**Branding.** Builds use the placeholder branding unless the script runs in a clone whose `origin` is `github.com/BinaryMeadow/opdsy-server`. Asking for `--branding opdsy` anywhere else stops the script, and placeholder builds are checked by hash to contain no OPDSy brand files. See [`TRADEMARKS.md`](../TRADEMARKS.md).

**Dry run.** `--dry-run` is the default. It builds every artefact and loads the image locally as `opdsy-server-dry-run:<tag>`, and never pushes an image or creates a tag.

**Publishing.** `--publish` works only from the official repository with a clean working tree and a `CHANGELOG.md` section for the version. It pushes a multi-platform image (`linux/amd64` and `linux/arm64`) to `ghcr.io/binarymeadow/opdsy-server` with buildx SBOM and provenance attestations, then creates and pushes an annotated `v<version>` tag and prints the `gh release create` command that uploads the artefacts. It refuses to publish with a buildx too old to create attestations. Tags and images are not signed yet.

**Disk space.** Before it builds the image, the script runs a small `alpine` container and reads the free space of its root file system, which is on Docker's data disk. This works the same with colima, Docker Desktop and Docker on Linux. If less than 15 GB is free, the script stops before it builds anything and prints the commands that free space. Change the threshold with `OPDSY_RELEASE_MIN_FREE_GB` (for example `OPDSY_RELEASE_MIN_FREE_GB=25 build/release.sh 1.4.0 --publish`). If the space cannot be measured, the script prints a warning and continues. `--skip-image` skips the check. A multi-platform publish from a Mac emulates `linux/amd64` and can use several GB of cache, so a colima VM with the default disk fills up after a few releases. To give it a bigger disk, run `colima stop && colima start --disk 80`.

**Clean-up.** The script only removes images that belong to OPDSy Server: `opdsy-server-dry-run` tags, and untagged images with the `org.opencontainers.image.source` label of this repository. Other images, containers and volumes are not touched.

- After a dry run, it keeps the image it has just loaded and removes all other `opdsy-server-dry-run` tags and old untagged OPDSy Server images.
- After a successful publish, it removes all `opdsy-server-dry-run` images and old untagged OPDSy Server images, then prunes the BuildKit cache of the current builder down to 5 GB (`docker buildx prune --max-used-space`). The most recently used cache, such as the base image layers, stays, so the next release is still fast. Change the size with `OPDSY_RELEASE_KEEP_CACHE_GB`. The cache is shared by every build on that builder, so this can also trim cache from other projects.

If an image cannot be removed, for example because a container uses it, the script prints a warning and carries on.

`THIRD-PARTY-NOTICES.md` is generated from the server's dependency manifest and the admin interface's lock file with `dotnet run build/third-party-notices.cs`. The quality gate fails when it is out of date, so run the command after changing a package.

### Choosing the version number

Versions follow [Semantic Versioning](https://semver.org/). Decide the bump from the commits since the last tag (`git log --oneline --no-merges <last tag>..HEAD`), not from habit:

| Commits since the last release include                       | Bump  | What to do before tagging                                                                                  |
| ------------------------------------------------------------ | ----- | ---------------------------------------------------------------------------------------------------------- |
| A breaking change (`BREAKING CHANGE:` footer or `feat!:`)    | Major | Set `build/version.txt` to the next major, such as `3.0`, and commit it.                                   |
| Any `feat:` commit, or an **Added** section in the CHANGELOG | Minor | Set `build/version.txt` to the next minor, such as `2.9`, and commit it, so the patch number returns to 0. |
| Only `fix:`, `docs:`, `refactor:`, `chore:` and similar      | Patch | Leave `build/version.txt` alone; the patch number is the commit count since it last changed.               |

The tag, the GitHub release, the CHANGELOG heading and the image version must all match. Commit the `build/version.txt` change in the same push as the release, then work out the version the image will get (`base.<commits since build/version.txt changed>`) before tagging.

### Latest image

Between releases, the [`Docker latest`](../.github/workflows/docker-latest.yml) workflow builds the image for `linux/amd64` and `linux/arm64` with the OPDSy branding, SBOM and provenance attestations, and pushes it to `ghcr.io/binarymeadow/opdsy-server` as `latest`, its version and `sha-<commit>`. It runs on every push to `main` that changes the server, the admin interface, the Dockerfile or the dependencies, and can be started by hand from the Actions tab. Its version is `major.minor.patch`: the major and minor numbers come from [`build/version.txt`](../build/version.txt), and the patch number is the count of commits since that file last changed, so it goes up with every push and returns to 0 when you change the file (for example from `2.0` to `2.1`). Choose versions for `build/release.sh` above the latest built one, or the update check will not offer them. It creates no git tag or release, and runs only in the official repository. The package's **Manage Actions access** setting must give this repository the **Write** role.
