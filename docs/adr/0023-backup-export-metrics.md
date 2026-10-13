# 0023. Backups, data transfer, readiness and metrics

- Status: Proposed
- Plan tasks: 12.1 to 12.7

## Context

Spec 7.9, 9.3 and 10 ask for daily database backups with retention and a documented restore, a versioned export and import of configuration, users, metadata edits and reading progress, a readiness check, optional metrics, `TZ` support, running as the Compose `user` and a release process that works while the repository is private. Backups must be consistent while the server runs. Imports are untrusted files uploaded by an administrator and must never carry or reveal plain-text passwords. Metrics must be off by default and must not open an unauthenticated window into the server.

## Decision

- **Backups with `VACUUM INTO`.** A hosted service copies the database once a day by default into `backups/` in the config directory, using SQLite's `VACUUM INTO` on a separate connection so the copy is consistent while scans and requests continue. Each copy is written under a partial name, checked with `PRAGMA integrity_check` and the migrations table, then renamed; the newest seven are kept (`Opdsy:Backup:Retention`). Administrators can also take and download backups in the admin interface.
- **Restore as a command, with the server stopped.** `Opdsy.Server.Host restore <backup>` checks the file, keeps the current database as `opdsy.db.before-restore-<timestamp>`, removes stale WAL files and copies the backup into place. The next start applies any newer migrations. The quality gate restores a backup into a fresh config directory and runs the conformance suite against it.
- **A versioned zip archive for transfer.** `GET /api/admin/export` returns `opdsy-server-export` version 1: a manifest, administration settings and admin-created libraries, users with password hashes and app password hashes only, metadata edits with history, and reading progress, all JSON. `POST /api/admin/import` reads the archive in memory with fixed size limits measured while decompressing, accepts only the expected file names, refuses other versions and validates every record, including that passwords are supported hashes, before writing anything in one transaction. Existing users, edits and newer positions win. Edits and positions for books not yet scanned wait in `transfer/pending.json` and are applied after scans. Users are matched by name and books by library name and relative path, because database ids differ between servers. A user's reading progress can also be downloaded on its own as JSON.
- **Readiness separate from liveness.** `/health/live` stays a process check for the container healthcheck. `/health/ready` checks the database and every library folder and returns `503` when any is unavailable, while OPDS feeds keep serving what is available.
- **Metrics with OpenTelemetry.** Counters and gauges for HTTP requests, scans, library size and cache size use `System.Diagnostics.Metrics` and are exported in Prometheus text format by the OpenTelemetry Prometheus exporter. The endpoint is off by default and, when on, requires a bearer token compared in constant time.
- **Local time in logs only.** Log timestamps follow `TZ` with their offset; everything stored or returned by the API stays UTC. The Compose file sets `user` from `OPDSY_UID` and `OPDSY_GID`, replacing `PUID` and `PGID` (D2).
- **A local release script.** `build/release.sh` builds the admin interface, self-contained builds for Linux, macOS and Windows, third-party notices, an SPDX SBOM, release notes, checksums and a multi-architecture image with `docker buildx`. `--dry-run` builds everything locally and pushes and tags nothing. Publishing, which pushes version, minor and `latest` tags to GHCR and creates the git tag, is refused unless run from the official repository, as is official branding.

## Consequences

- A lost or corrupted database can be recovered from the last backup, and the restore path is exercised by every run of the quality gate.
- Backups and exports contain password hashes and reading history, so they need the same care as the config directory.
- Custom cover images are not part of the export; they are in backups.
- Projects now list every runtime identifier, so locked restores can produce self-contained builds.
- The installed `docker buildx` cannot create attestations, so the dry run writes a local provenance file instead; publishing refuses to run without attestations. Signing of tags and images is not implemented yet and waits for 12.8.
- GitHub Actions workflows, CodeQL, Trivy and the other public repository controls (12.8) are still pending.
