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

## Log retention

The **Logs** page shows two kinds of record, and each card has its own retention setting. Both settings are stored in the database `Settings` table, so they survive restarts and are included in backups, and every change is written to the audit log.

| Card            | Where it is kept                                                                       | Setting                        | Default                                                         | Choices                                                |
| --------------- | -------------------------------------------------------------------------------------- | ------------------------------ | --------------------------------------------------------------- | ------------------------------------------------------ |
| Security events | The `AuditEvents` table in the database. Kept across restarts and included in backups. | **Delete old security events** | 365 days, or `Opdsy:Housekeeping:AuditRetention` when it is set | 1 week, 2 weeks, 1, 3 or 6 months, 1, 2, 5 or 10 years |
| Server log      | Memory only. Cleared when the server restarts and never written to disk or backups.    | **Messages to keep**           | 1,000 messages                                                  | 500, 1,000, 2,000, 5,000 or 10,000 messages            |

There is no "keep forever" choice. A server with nothing saved, including one upgraded from an earlier version, uses the defaults: housekeeping deletes security events older than 365 days five minutes after start-up and then once a day, and the server log keeps the newest 1,000 messages.

If a new age would remove existing security events, the admin interface says how many and asks you to confirm, and they are deleted as soon as you save. A smaller server log drops its oldest messages straight away. The API equivalents are `PUT /api/admin/audit/retention` with `{ "maxAgeDays": 30 }` (7 to 3,650, or `null` for the default) and `PUT /api/admin/logs/retention` with `{ "capacity": 2000 }` (100 to 10,000, or `null` for the default). The server log on the **Logs** page is a short diagnostic view; for a lasting record of server messages, use your container or service logs, which follow your Docker or system log settings.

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

Releases are built and published by GitHub Actions. Pushing a `v<version>` tag starts the [`Release`](../.github/workflows/release.yml) workflow, which checks that CI passed on the tagged commit, builds the release archives and the container image, publishes the image to `ghcr.io/binarymeadow/opdsy-server` and creates the GitHub release. Between releases, the [`Docker latest`](#latest-image) workflow publishes `latest` on every push to `main` that changes the server, and every pull request runs the `ci.yml` workflow (see [ADR 0034](adr/0034-public-repository-checks.md)). [`build/release.sh`](../build/release.sh) checks and tags a release, and can build everything locally as a dry run.

### Making a release

You need Git and push access to the repository. A local dry run also needs the .NET SDK, Node.js and Docker with the buildx plugin.

1. Merge the changes for the release into `main`, check it out and pull: `git switch main && git pull`.
2. Choose the version with [Semantic Versioning](https://semver.org/) (see [Choosing the version number](#choosing-the-version-number)). Add `-rc.1` for a pre-release.
3. In `CHANGELOG.md`, rename `## [Unreleased]` to `## [1.4.0] - <date>` and add a new empty `## [Unreleased]` above it. For a major or minor release, change `build/version.txt` in the same commit.
4. Commit the changes and push them: `git commit -am "chore(release): 1.4.0" && git push`. Wait for the `CI` run of that commit to pass; the release relies on it instead of running the quality gate again.
5. Optionally, build everything without publishing and check the output in `artifacts/release/1.4.0/`: `build/release.sh 1.4.0 --dry-run`.
6. Check the release and push the tag: `build/release.sh 1.4.0 --tag`.
7. Follow the `Release` workflow in the repository's **Actions** tab, or with `gh run watch`. It usually takes 5 to 10 minutes, most of it building the release archives.
8. Check the result: `docker buildx imagetools inspect ghcr.io/binarymeadow/opdsy-server:1.4.0` lists both platforms, `gh attestation verify oci://ghcr.io/binarymeadow/opdsy-server:1.4.0 --repo BinaryMeadow/opdsy-server` passes, and the release appears under the repository's **Releases**. Servers learn about new versions from this release.

If you prefer not to use the script, `build/release.sh 1.4.0 --check` runs the same checks, and `git tag -a v1.4.0 -m "OPDSy Server 1.4.0" && git push origin v1.4.0` pushes the tag. The workflow checks everything again, so a tag that does not match publishes nothing.

Publishing also moves `latest` to the release. The next push to `main` that triggers the [latest image](#latest-image) workflow moves it on again. The release commit itself can trigger that workflow too, so both may push the same version tags from the same commit; whichever finishes last owns them, and both images are built from identical sources and attested.

### What the release workflow does

The workflow runs only in the official repository. Its jobs are:

1. **validate**: reads the version from the tag and runs `build/release.sh <version> --check`, which stops the release unless `build/version.txt` gives the same `major.minor`, the patch number equals the commits since `build/version.txt` last changed (not checked for pre-releases), `CHANGELOG.md` has a `## [<version>]` section and the tagged commit is on `main`. It then checks that the `verify` check of the `CI` workflow passed on the tagged commit, waiting up to 35 minutes while it is still running, and stops the release if it is missing, failed or cancelled. It also computes the image tags: the version, `major.minor` and `latest` (pre-releases get only the version tag).
2. **artefacts**: runs `build/release.sh <version> --ci`, which builds the same archives, SBOM, `SHA256SUMS` and provenance statement as a local dry run, without the image.
3. **image**: after the checks pass, builds the image natively on an `amd64` runner and an `arm64` runner at the same time, each with buildx SBOM and provenance attestations, and pushes each by digest. A final step joins them into one multi-platform image with `docker buildx imagetools create`, tags it, adds a signed GitHub artifact attestation and scans it with Trivy.
4. **release**: adds a signed GitHub artifact attestation for every release file and creates the GitHub release from the `CHANGELOG.md` section, with the archives, SBOM, provenance statement and checksums. Pre-releases are marked as such.

The image is built by the reusable [`image.yml`](../.github/workflows/image.yml) workflow, which the latest image workflow uses too. Each platform has its own BuildKit cache. Only runs on `main` save it, so a release reuses the cache of the last latest image build.

If a job fails, fix the cause and use **Re-run failed jobs** on the run. Nothing is tagged on GHCR until the checks and both image builds pass. If `CI` was cancelled or failed on the tagged commit, re-run it from the **Actions** tab, then re-run the release. If the Trivy scan fails, the image is already tagged and the release is still created; the findings appear under **Security**, **Code scanning**. To release a fixed commit, delete the tag (`git push origin :v1.4.0 && git tag -d v1.4.0`) only if nothing was published, otherwise release the next patch version.

To try the workflow without publishing, start it by hand from the **Actions** tab on any branch, optionally with a version. It runs every check (failures are warnings, and a branch commit without a `CI` run is expected), the archives and both image builds, and pushes nothing.

### What the release script does

`build/release.sh <version>` has four modes:

- `--dry-run`, the default, builds every artefact and loads the image locally as `opdsy-server-dry-run:<tag>`. It never pushes an image or creates a tag. The release checks print warnings, and the release notes fall back to `[Unreleased]` when the version has no `CHANGELOG.md` section.
- `--tag` works only from the official repository with a clean working tree. It fetches `origin/main`, runs the release checks, then creates and pushes an annotated `v<version>` tag, which starts the release workflow. It builds nothing.
- `--check` runs only the release checks, and fails if any of them fail.
- `--ci` is used by the release workflow to build the release files without the image.

A dry run:

1. checks that the version is a semantic version and runs the release checks;
2. takes the release notes from the `## [1.4.0]` section of `CHANGELOG.md`;
3. builds the admin interface and the server, checks `THIRD-PARTY-NOTICES.md` is current and writes an SPDX 2.3 SBOM;
4. builds self-contained servers for Linux (x64 and Arm64), macOS (x64 and Arm64) and Windows (x64), each with the licence, notices and trade mark files, and starts the one for the current machine to check it becomes ready;
5. checks that Docker has enough free disk space, then builds the container image for the current machine with `docker buildx`;
6. writes `SHA256SUMS` and an in-toto provenance statement for the artefacts;
7. removes older dry-run images.

Everything goes to `artifacts/release/<version>/`. The old `--publish` mode has been removed: the release workflow publishes instead, so a local publish would race it.

**Branding.** Builds use the placeholder branding unless the script runs in a clone whose `origin` is `github.com/BinaryMeadow/opdsy-server`. Asking for `--branding opdsy` anywhere else stops the script, and placeholder builds are checked by hash to contain no OPDSy brand files. See [`TRADEMARKS.md`](../TRADEMARKS.md).

**Disk space.** Before it builds the image, the script runs a small `alpine` container and reads the free space of its root file system, which is on Docker's data disk. This works the same with colima, Docker Desktop and Docker on Linux. If less than 15 GB is free, the script stops before it builds anything and prints the commands that free space. Change the threshold with `OPDSY_RELEASE_MIN_FREE_GB` (for example `OPDSY_RELEASE_MIN_FREE_GB=25 build/release.sh 1.4.0`). If the space cannot be measured, the script prints a warning and continues. `--skip-image` skips the check. To give a colima VM a bigger disk, run `colima stop && colima start --disk 80`.

**Clean-up.** After a dry run, the script keeps the image it has just loaded and removes all other `opdsy-server-dry-run` tags and old untagged images with the `org.opencontainers.image.source` label of this repository. Other images, containers and volumes are not touched. If an image cannot be removed, for example because a container uses it, the script prints a warning and carries on.

`THIRD-PARTY-NOTICES.md` is generated from the server's dependency manifest and the admin interface's lock file with `dotnet run build/third-party-notices.cs`. The quality gate fails when it is out of date, so run the command after changing a package.

### Choosing the version number

Versions follow [Semantic Versioning](https://semver.org/). Decide the bump from the commits since the last tag (`git log --oneline --no-merges <last tag>..HEAD`), not from habit:

| Commits since the last release include                       | Bump  | What to do before tagging                                                                                  |
| ------------------------------------------------------------ | ----- | ---------------------------------------------------------------------------------------------------------- |
| A breaking change (`BREAKING CHANGE:` footer or `feat!:`)    | Major | Set `build/version.txt` to the next major, such as `3.0`, and commit it.                                   |
| Any `feat:` commit, or an **Added** section in the CHANGELOG | Minor | Set `build/version.txt` to the next minor, such as `2.9`, and commit it, so the patch number returns to 0. |
| Only `fix:`, `docs:`, `refactor:`, `chore:` and similar      | Patch | Leave `build/version.txt` alone; the patch number is the commit count since it last changed.               |

The tag, the GitHub release, the CHANGELOG heading and the image version must all match. Commit the `build/version.txt` change in the same push as the release, then work out the version the image will get (`base.<commits since build/version.txt changed>`) before tagging. `build/release.sh <version> --check` tells you if the version does not match.

### Latest image

Between releases, the [`Docker latest`](../.github/workflows/docker-latest.yml) workflow builds the image natively for `linux/amd64` and `linux/arm64` on separate runners, using the same [`image.yml`](../.github/workflows/image.yml) workflow as releases, with the OPDSy branding, SBOM and provenance attestations, and pushes it to `ghcr.io/binarymeadow/opdsy-server` as `latest`, its version and `sha-<commit>`, with a signed GitHub artifact attestation. A run usually takes under 10 minutes. It runs on every push to `main` that changes the server, the admin interface, the Dockerfile or the dependencies, and can be started by hand from the Actions tab. Its version is `major.minor.patch`: the major and minor numbers come from [`build/version.txt`](../build/version.txt), and the patch number is the count of commits since that file last changed, so it goes up with every push and returns to 0 when you change the file (for example from `2.0` to `2.1`). Choose release versions above the latest built one, or the update check will not offer them. It creates no git tag or release, and runs only in the official repository. The package's **Manage Actions access** setting must give this repository the **Write** role.
