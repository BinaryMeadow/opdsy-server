# Troubleshooting

Start with the logs: `docker compose -f deploy/docker-compose.yml logs --tail 200 opdsy-server`, or the **Logs** screen in the admin interface, which also shows the audit log of sign-ins. `/health/ready` names the check that fails (see [health checks](operations.md#health-checks)), and the **Scans** screen lists files that are missing or could not be read.

## The server does not start

| Message or symptom                                                     | Cause and fix                                                                                                                                                                                                                                                          |
| ---------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `unable to open database file`, `readonly database` or `Access denied` | The user the server runs as cannot write to `/config`. A named volume is created for user `1654`. For a bind mount, `chown -R 1654:1654 ./config`, or the `OPDSY_UID` and `OPDSY_GID` you set. See [running as your own user](operations.md#running-as-your-own-user). |
| A message naming a setting, such as `Opdsy:Port`                       | A setting is out of range or malformed. The [configuration reference](configuration.md) lists every setting and its valid values.                                                                                                                                      |
| `address already in use` from Docker                                   | Another program uses the host port. Set `OPDSY_PORT` to a free port.                                                                                                                                                                                                   |
| The container restarts after an upgrade                                | Read the log from the first start of the new version. If a migration failed, the database copy taken before it is in `/config`; see [rolling back](upgrading.md#rolling-back).                                                                                         |

## Books are missing from the catalogue

- **Permissions.** The server needs to read every folder and file in the library. Folders and files it cannot open are skipped without an error, so a permission problem looks like missing books. On the host, `ls -ln` shows the owner; give the server's user (default `1654`) or group read access, or run the container as your own user.
- **Wrong folder.** Library folders are relative to the books folder mounted at `/books`. A library whose folder does not exist is marked offline, `/health/ready` answers `503`, and nothing in it is removed.
- **Library offline.** An offline library is never emptied. Its page in the admin interface, and the log line `Library … is unreachable because …`, give the reason:
  - _does not exist inside the server_: the library's folder must be the path inside the container, not the path on the host, and it is case sensitive. With a volume such as `/volume1/Reading/Comics:/Books/Comics`, the library folder is `/Books/Comics`. The image has no shell, so check the mounts with `docker inspect --format '{{json .Mounts}}' <container>`.
  - _cannot read the folder_: the folder or one of its parents does not allow the server's user (default `1654`) to read it. This is common on Synology, where shared folders use ACLs that only allow DSM users. Run the container as your DSM user with `user: "1026:100"` in Compose (find the numbers with `id` over SSH), or set `OPDSY_UID` and `OPDSY_GID`, or give the user read access to the shared folder. See [running as your own user](operations.md#running-as-your-own-user).
- **Unsupported or broken files.** Files the server cannot read appear on the **Scans** screen as not indexed, with the reason. They still appear in the catalogue with metadata taken from the file name when the file can be served at all.
- **Include and exclude patterns.** The library's patterns may filter the file out. Check them on the library's screen.
- **Symbolic links** inside a library are never followed.
- **The scan has not finished.** The dashboard shows each library's progress. A first scan reads every file; later scans only read new and changed ones.

## Changes are not picked up (network shares)

The server watches library folders and rescans a few seconds after a change. File change events often do not arrive from network shares (SMB, NFS), from some FUSE file systems, or through Docker Desktop's file sharing on macOS and Windows. Changes are then only seen by the full reconciliation scan, every six hours by default.

For such libraries:

- set `Opdsy__Scanning__WatcherEnabled=false` to stop relying on the watcher, and lower `Opdsy__Scanning__ReconciliationInterval`, for example to `00:30:00`;
- start a scan from the **Scans** screen, or with `POST /api/admin/libraries/{id}/scan`, after copying books;
- if the share is not mounted when the server starts, the library is marked offline instead of emptied, and comes back on the next scan after the share returns.

## A reading app cannot sign in

| Response                 | Meaning and fix                                                                                                                                                                                                                                                                                                            |
| ------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `403` `HTTPS required`   | Credentials were sent over plain HTTP. Use HTTPS through a [reverse proxy](reverse-proxy.md), or on a trusted home network set `OPDSY_ALLOW_LOCAL_HTTP=true` (`Opdsy__Security__AllowInsecureLocalHttp`). Behind a proxy, the proxy's address must be in `Opdsy__Security__TrustedProxies__0`.                             |
| `401` again and again    | Wrong user name or password, a revoked app password or a disabled account. The audit log on the **Logs** screen records failed sign-ins. Create a new app password and enter it again; some apps keep an old one.                                                                                                          |
| `429` with `Retry-After` | Too many failed attempts: after 5 for an account or 20 from one address within 15 minutes, sign-ins are blocked for 15 minutes, even with the right password. Wait, then fix the stored password in the app. Search and page streaming also have rate limits; see [security](security.md#failed-sign-ins-and-rate-limits). |
| `403` for one library    | The library is restricted and the user is not allowed to read it. Change its access on the library's screen.                                                                                                                                                                                                               |
| `404` from the address   | The address is wrong. Use `/opds/v2` or `/opds/v1.2`, or a library address copied from the admin interface.                                                                                                                                                                                                                |
| The app never asks       | Some apps only send credentials when entered with the catalogue. Edit the catalogue and fill in the user name and password fields.                                                                                                                                                                                         |

Feed links pointing to `http://` or to an internal host name behind a proxy mean the forwarded headers are not trusted; see [reverse proxy and HTTPS](reverse-proxy.md#checking-the-set-up).

## The admin interface does not load or sign in fails

- `HTTPS required` on the sign-in or set-up page has the same cause and fix as for reading apps above.
- Readers cannot sign in to the admin interface; only administrators can.
- If you set the first administrator with `Opdsy:Setup:AdminUser` and the password secret, those values are only used when no administrator exists. There is no password reset command: to reset a lost administrator password, sign in as another administrator and change it on the **Users** screen. With no other administrator, restore a backup taken while you still knew the password.

## Covers are missing

- **The book has no cover.** EPUBs need a cover image declared in the package; comics use the page ComicInfo.xml marks as the front cover, or else their first page, and PDFs their first page. Set a custom cover from the publication's screen in the admin interface.
- **The cover was a generated placeholder.** Calibre's generated covers (a white page with the title, a Calibre logo and a version footer) and covers that are just a picture of a page of text are ignored, so the book shows as having no cover. Run a metadata bulk job that fills only empty fields to fetch a real cover, or set a custom cover.
- **Unsupported image format.** Covers are decoded with SkiaSharp, which cannot read AVIF or JPEG XL, so a book whose cover uses one of them has no cover. Set a custom cover instead.
- **Cache removed or full.** Covers and thumbnails are cached in `/config/cache` and regenerated from the book when missing, so deleting the cache is safe. If covers disappear and reappear, the cache limit `Opdsy__Cache__SizeLimitMegabytes` (default 4096) is too small for the library. Covers cost about 650 KB a book, so 1,500 comics need about 1 GB. An evicted cover is rendered again from the book, which makes browsing slow.
- **The app caches old covers.** Many apps keep covers they have already downloaded. Refresh or re-add the catalogue in the app.

## An action fails while a scan is running

The database accepts one write at a time. Scans write in short batches, so reading progress, edits and other everyday changes carry on during a scan, but a large change can wait for a scan's batch to finish.

- **Removing missing files.** This is turned off while any scan is running. The **Scans** screen says which library is being scanned, and the API answers `409` `Scan running`. Try again when the scan finishes.
- **`503` `Database busy` with `Retry-After`.** Another change held the database for longer than 30 seconds. Nothing was changed; try again in a moment, or after the scan finishes.

## Getting help

Collect the server version from the **Health** screen, the relevant log lines (they never contain passwords) and the reading app and its version, then open an issue in the repository.
