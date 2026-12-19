# Configuration reference

OPDSy Server reads its settings from these sources. Later sources override earlier ones:

1. `appsettings.json`, shipped with the server.
2. Environment variables. Use a double underscore for each `:` in a key, for example `Opdsy__Port`.
3. Secret files, one file per key, from `/run/secrets` (Docker and Kubernetes secrets). The file name is the key with `__` for each `:`, and the file content is the value.

Invalid settings stop the server at start-up with exit code `1` and a log entry starting `Invalid configuration`, instead of running with a broken setup.

## Settings

| Key                                             | Environment variable                              | Default                                 | Notes                                                                                                                                                                                                                                  |
| ----------------------------------------------- | ------------------------------------------------- | --------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:Port`                                    | `Opdsy__Port`                                     | `8080`                                  | HTTP port, from 1 to 65535. In Docker, change the host side of the port mapping instead.                                                                                                                                               |
| `Opdsy:ConfigDirectory`                         | `Opdsy__ConfigDirectory`                          | `/config`                               | Writable directory for the database, its backups and the image cache. Created if missing.                                                                                                                                              |
| `Opdsy:BooksDirectory`                          | `Opdsy__BooksDirectory`                           | `/books`                                | Library root. Mount it read-only. Library paths are relative to it.                                                                                                                                                                    |
| `Opdsy:Scanning:WatcherEnabled`                 | `Opdsy__Scanning__WatcherEnabled`                 | `true`                                  | Watch library folders and rescan shortly after a change. Turn off for network shares that do not report changes.                                                                                                                       |
| `Opdsy:Scanning:WatcherDebounce`                | `Opdsy__Scanning__WatcherDebounce`                | `00:00:02`                              | Quiet time after the last change before a rescan starts.                                                                                                                                                                               |
| `Opdsy:Scanning:IncomingInterval`               | `Opdsy__Scanning__IncomingInterval`               | `00:00:30`                              | How often incoming folders are checked for new books. At least one second. Administrators can override it in the interface.                                                                                                            |
| `Opdsy:Scanning:ReconciliationInterval`         | `Opdsy__Scanning__ReconciliationInterval`         | `06:00:00`                              | How often every library is rescanned in full, to catch changes the watcher missed. At least one second. Administrators can override it in the interface.                                                                               |
| `Opdsy:Scanning:MissingGracePeriod`             | `Opdsy__Scanning__MissingGracePeriod`             | `7.00:00:00`                            | How long a missing file stays reachable, marked unavailable and hidden from feeds, before its record is removed.                                                                                                                       |
| `Opdsy:Scanning:BatchSize`                      | `Opdsy__Scanning__BatchSize`                      | `100`                                   | Files committed to the database per batch, from 1 to 1000.                                                                                                                                                                             |
| `Opdsy:Scanning:ThrottleDelay`                  | `Opdsy__Scanning__ThrottleDelay`                  | `00:00:00.010`                          | Pause between batches, to keep scans gentle on slow disks.                                                                                                                                                                             |
| `Opdsy:Cache:SizeLimitMegabytes`                | `Opdsy__Cache__SizeLimitMegabytes`                | `4096`                                  | Size limit of the cover and thumbnail cache. The least recently used images are removed first.                                                                                                                                         |
| `Opdsy:Pages:CacheSizeLimitMegabytes`           | `Opdsy__Pages__CacheSizeLimitMegabytes`           | `2048`                                  | Size limit of the comic page cache in `cache/pages`, which holds resized pages, rendered PDF pages and pages from solid RAR and 7z archives. It is separate from the cover cache, and the least recently used pages are removed first. |
| `Opdsy:Pages:PdfDpi`                            | `Opdsy__Pages__PdfDpi`                            | `150`                                   | Resolution at which PDF pages are rendered for page streaming, from 36 to 600.                                                                                                                                                         |
| `Opdsy:Pages:PdfMaxWidth`                       | `Opdsy__Pages__PdfMaxWidth`                       | `2048`                                  | Widest rendered PDF page in pixels, from 256 to 8192. A page that would be wider at `PdfDpi` is rendered smaller, keeping its aspect ratio.                                                                                            |
| `Opdsy:Opds:PageSize`                           | `Opdsy__Opds__PageSize`                           | `50`                                    | Publications or entries per OPDS feed page, from 1 to 500.                                                                                                                                                                             |
| `Opdsy:Opds:Title`                              | `Opdsy__Opds__Title`                              | `OPDSy Server`                          | Title of the root OPDS feed, up to 200 characters.                                                                                                                                                                                     |
| `Opdsy:Opds:ProgressionClockSkew`               | `Opdsy__Opds__ProgressionClockSkew`               | `00:10:00`                              | How far in the future a progression document's `modified` may be before `PUT` rejects it with `400`, from `00:00:00` to `1.00:00:00`. Allows for device clocks that run a little fast.                                                 |
| `Opdsy:SecretsDirectory`                        | `Opdsy__SecretsDirectory`                         | `/run/secrets`                          | Where secret files are read from. Ignored if it does not exist.                                                                                                                                                                        |
| `Opdsy:Setup:AdminUser`                         | `Opdsy__Setup__AdminUser`                         |                                         | User name of the first administrator, created at start-up only if no administrator exists. Set with `AdminPassword`.                                                                                                                   |
| `Opdsy:Setup:AdminPassword`                     | `Opdsy__Setup__AdminPassword`                     |                                         | Password of that administrator, 12 to 256 characters. Prefer a secret file. See [security](security.md).                                                                                                                               |
| `Opdsy:Security:AllowInsecureLocalHttp`         | `Opdsy__Security__AllowInsecureLocalHttp`         | `false`                                 | Accept credentials over plain HTTP from local networks. Otherwise credentials need HTTPS.                                                                                                                                              |
| `Opdsy:Security:LocalNetworks:0`                | `Opdsy__Security__LocalNetworks__0`               | Loopback, private and link-local ranges | Addresses or CIDR ranges that count as local. Replaces the default list.                                                                                                                                                               |
| `Opdsy:Security:TrustedProxies:0`               | `Opdsy__Security__TrustedProxies__0`              | None                                    | Reverse proxy addresses or CIDR ranges whose `X-Forwarded-*` headers are honoured. Ignored from anywhere else.                                                                                                                         |
| `Opdsy:Security:AccountFailureLimit`            | `Opdsy__Security__AccountFailureLimit`            | `5`                                     | Failed sign-ins for one account from one address, within the failure window, before password sign-ins for that account from that address are locked out.                                                                               |
| `Opdsy:Security:AddressFailureLimit`            | `Opdsy__Security__AddressFailureLimit`            | `20`                                    | Failed sign-ins from one address, within the failure window, before it is locked out.                                                                                                                                                  |
| `Opdsy:Security:FailureWindowMinutes`           | `Opdsy__Security__FailureWindowMinutes`           | `15`                                    | How long failed sign-ins are counted.                                                                                                                                                                                                  |
| `Opdsy:Security:LockoutMinutes`                 | `Opdsy__Security__LockoutMinutes`                 | `15`                                    | How long a lockout lasts.                                                                                                                                                                                                              |
| `Opdsy:Security:AuthenticationPermitsPerMinute` | `Opdsy__Security__AuthenticationPermitsPerMinute` | `30`                                    | Requests per minute per address to `/api/setup` and `/api/session`.                                                                                                                                                                    |
| `Opdsy:Security:AdminPermitsPerMinute`          | `Opdsy__Security__AdminPermitsPerMinute`          | `600`                                   | Requests per minute per administrator to `/api/admin`, which the admin interface uses.                                                                                                                                                 |
| `Opdsy:Security:SearchPermitsPerMinute`         | `Opdsy__Security__SearchPermitsPerMinute`         | `60`                                    | Requests per minute per user or address to `/opds/v2/search`.                                                                                                                                                                          |
| `Opdsy:Security:PagePermitsPerMinute`           | `Opdsy__Security__PagePermitsPerMinute`           | `600`                                   | Page streaming requests per minute per user or address.                                                                                                                                                                                |
| `Serilog:MinimumLevel:Default`                  | `Serilog__MinimumLevel__Default`                  | `Information`                           | Log level: `Verbose`, `Debug`, `Information`, `Warning`, `Error` or `Fatal`. Raw request URLs are never logged at any level.                                                                                                           |

Durations use the `[d.]hh:mm:ss` format.

`ASPNETCORE_ENVIRONMENT` must stay unset (or `Production`) on a real server. No environment relaxes authentication.

The OPDS catalogue needs an account. Create the first administrator with `POST /api/setup` or the `Opdsy:Setup` settings; the [security model](security.md) explains accounts, HTTPS, reverse proxies and lockout.

`TZ` sets the container's local time zone, for example `Europe/London`. Log timestamps are written in that time zone with their UTC offset; stored times and API responses are always UTC. The [operations guide](operations.md) covers `TZ` and running as your own user.

## Admin interface and updates

The [admin interface](admin.md) is served at `/admin`. These settings control it and the update notice.

| Key                            | Environment variable             | Default                                                         | Notes                                                                                                                                       |
| ------------------------------ | -------------------------------- | --------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:AdminUiDirectory`       | `Opdsy__AdminUiDirectory`        | `wwwroot/admin` next to the server                              | Folder holding the built admin interface. Only needed when serving a different build.                                                       |
| `Opdsy:ApiReference`           | `Opdsy__ApiReference`            | `true`                                                          | Serve the OpenAPI document at `/openapi/v1.json` and the reference page at `/scalar`, to administrators only.                               |
| `Opdsy:Updates:Enabled`        | `Opdsy__Updates__Enabled`        | `true`                                                          | Check the release feed for a newer version. When `false`, no outbound request is made and the setting cannot be turned on in the interface. |
| `Opdsy:Updates:FeedUrl`        | `Opdsy__Updates__FeedUrl`        | `https://ghcr.io/v2/binarymeadow/opdsy-server/tags/list?n=1000` | Release feed: a container registry tag list (anonymous registry sign in is handled) or a GitHub latest release document.                    |
| `Opdsy:Updates:Image`          | `Opdsy__Updates__Image`          | `ghcr.io/binarymeadow/opdsy-server`                             | Image named in the `docker pull` command the Version page shows.                                                                            |
| `Opdsy:Updates:CheckInterval`  | `Opdsy__Updates__CheckInterval`  | `1.00:00:00`                                                    | How long a result is reused before the feed is asked again, from five minutes to 30 days.                                                   |
| `Opdsy:Updates:CurrentVersion` | `Opdsy__Updates__CurrentVersion` | The server's own version                                        | Version to compare releases with.                                                                                                           |

Administrators can also turn update checks off on the Settings screen; that choice is stored in the database.

## Web library

The [web library](web-library.md) at `/library` lets every signed-in user browse and read the books they have access to.

| Key                        | Environment variable         | Default | Notes                                                                                                                                                                    |
| -------------------------- | ---------------------------- | ------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Opdsy:WebLibrary:Enabled` | `Opdsy__WebLibrary__Enabled` | `true`  | Serve the web library and its `/api/library` endpoints, and let readers sign in to the web. When `false`, they answer `404` and the Settings screen cannot turn them on. |

Administrators can also turn the web library off on the Settings screen; that choice is stored in the database and applies within a minute. The admin interface and OPDS work either way, and turning it off saves very little memory.

## Scanning from the admin interface

The Settings screen has a Scanning card that overrides three of the scanning settings above without a restart:

- **Watch folders for changes** overrides `Opdsy:Scanning:WatcherEnabled`. Watchers are started or stopped straight away.
- **Full rescan** overrides `Opdsy:Scanning:ReconciliationInterval` with every hour, 3, 6, 12 or 24 hours, every week or never. The timer restarts with the new interval at once. Never leaves the watcher and manual scans only.
- **Incoming folder check** overrides `Opdsy:Scanning:IncomingInterval` with every 10 or 30 seconds, every 1, 5 or 15 minutes, or every hour. The next check follows the new interval. Changing it does not start a rescan.

The choices are stored in the `Settings` table (`scanning.watcher-enabled`, `scanning.reconciliation-interval` and `scanning.incoming-interval`) and win over the configuration, which stays the default; the screen shows the configured value for reference. The interface and `PUT /api/admin/settings` accept a full rescan interval from 15 minutes to 30 days, or `never`, and an incoming folder interval (`incomingInterval`) from 5 seconds to 1 day. Each change is written to the audit log.

## Libraries

With no libraries configured, the whole books directory is one library called `Books`. To split it, list the libraries under `Opdsy:Libraries`, numbered from 0:

| Key                                       | Environment variable                         | Notes                                                                                                                                                                                                                                                                                                                  |
| ----------------------------------------- | -------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:Libraries:0:Name`                  | `Opdsy__Libraries__0__Name`                  | Required and unique, up to 200 characters.                                                                                                                                                                                                                                                                             |
| `Opdsy:Libraries:0:Path`                  | `Opdsy__Libraries__0__Path`                  | Folder relative to the books directory, or an absolute path. Defaults to the books directory.                                                                                                                                                                                                                          |
| `Opdsy:Libraries:0:Include:0`             | `Opdsy__Libraries__0__Include__0`            | Glob of files to include, relative to the library folder, for example `**/*.epub`. Defaults to every file.                                                                                                                                                                                                             |
| `Opdsy:Libraries:0:Exclude:0`             | `Opdsy__Libraries__0__Exclude__0`            | Glob of files to leave out, for example `Archive/**`.                                                                                                                                                                                                                                                                  |
| `Opdsy:Libraries:0:Kind`                  | `Opdsy__Libraries__0__Kind`                  | `Mixed` (default), `Books`, `Comics`, `Audiobooks` or `Pdfs`. A typed library imports only matching formats unless `Include` is set.                                                                                                                                                                                   |
| `Opdsy:Libraries:0:Mode`                  | `Opdsy__Libraries__0__Mode`                  | `Filesystem` (default), `Managed` or `Hybrid`. See [library organisation](library-organisation.md).                                                                                                                                                                                                                    |
| `Opdsy:Libraries:0:Template`              | `Opdsy__Libraries__0__Template`              | Managed mode only, and required there: the path template, for example `{author}/{series}/{title}`.                                                                                                                                                                                                                     |
| `Opdsy:Libraries:0:FallbackTemplates:0`   | `Opdsy__Libraries__0__FallbackTemplates__0`  | Managed mode only: up to 10 templates tried in order when the main template cannot be filled. See [fallback templates](library-organisation.md#fallback-templates).                                                                                                                                                    |
| `Opdsy:Libraries:0:Incoming`              | `Opdsy__Libraries__0__Incoming`              | Optional, any mode: a folder outside every library where you copy new books. They are filed into the library automatically. See [incoming folder](library-organisation.md#incoming-folder).                                                                                                                            |
| `Opdsy:Libraries:0:SkipSubfolderMatching` | `Opdsy__Libraries__0__SkipSubfolderMatching` | Optional, default `false`. Files in sub-folders of the library are left out of online metadata suggestions and likely duplicates. Use it when each sub-folder is a series with files named 1, 2, 3. Fix match and exact duplicates still work.                                                                         |
| `Opdsy:Libraries:0:ExcludeFromAuthors`    | `Opdsy__Libraries__0__ExcludeFromAuthors`    | Optional, default `false`. Authors whose books are all in this library are left out of the OPDS Authors list, and an author's feed leaves these books out when the author has books elsewhere. Use it for comics you browse by folder. The books are still found through Folders, the library feed, series and search. |
| `Opdsy:Libraries:0:Rules:0:Directory`     | `Opdsy__Libraries__0__Rules__0__Directory`   | Hybrid mode only: a rule's directory, relative to the library folder. Each rule also takes `Field`, `Value`, `GroupBy` and `Flatten`.                                                                                                                                                                                  |

Library folders must not overlap, and globs must be relative without `..`. Templates and rules are checked at start-up, and the server does not start if one is invalid. Libraries are matched to existing records by name, then by folder, so renaming one keeps its books. A library removed from the settings is marked offline and its books are kept.

Scanning starts when the server starts. Symbolic links inside a library are skipped, and no file outside a library folder is ever read. If a library folder is missing, or empty when it previously held books, the library is marked offline and nothing is removed, so an unmounted share does not empty the catalogue. A book that disappears is marked unavailable; if it reappears anywhere in the library with the same content, it keeps its identity. After the grace period, its record is removed.

## Formats and limits

These file types are scanned: EPUB (`.epub`), PDF (`.pdf`), Kindle (`.mobi`, `.azw`, `.azw3`), FictionBook (`.fb2`), Markdown (`.md`, `.markdown`), plain text (`.txt`), comic archives (`.cbz`, `.cbr`, `.cb7`, `.cbt`) and audio (`.mp3`, `.m4a`, `.m4b`, `.ogg`, `.opus`, `.flac`, `.aac`, `.wav`). Other files are ignored.

Every audio file in one folder, other than `.m4b`, becomes a single audiobook. Its tracks are ordered by disc number, then track number, then a natural sort of the file name. An `.m4b` file is an audiobook of its own, unless two or more `.m4b` files in one folder share the same album tag and each has a different track or disc number. Those files are the parts of one audiobook, played in the same order as tracks. `.m4b` files with different albums, such as the books of a series, or without part numbers, such as two editions of one book, stay separate.

Book files are untrusted input, so reading them is bounded. A file that breaks a limit, cannot be parsed or takes too long is recorded as a scan failure with the reason. It is still listed, under its file name, and the scan carries on. Nothing is ever extracted to disk, and entry names inside archives are never used as paths.

| Key                                             | Environment variable                              | Default    | Notes                                                                                                                                                                                   |
| ----------------------------------------------- | ------------------------------------------------- | ---------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:Formats:ExtractionTimeout`               | `Opdsy__Formats__ExtractionTimeout`               | `00:02:00` | Longest time spent reading one file, from one second to one hour.                                                                                                                       |
| `Opdsy:Formats:MaxArchiveEntries`               | `Opdsy__Formats__MaxArchiveEntries`               | `10000`    | Most entries an EPUB or comic archive may have, from 1 to 1,000,000.                                                                                                                    |
| `Opdsy:Formats:MaxArchiveUncompressedMegabytes` | `Opdsy__Formats__MaxArchiveUncompressedMegabytes` | `8192`     | Most uncompressed data a comic archive may declare in total.                                                                                                                            |
| `Opdsy:Formats:MaxEntryMegabytes`               | `Opdsy__Formats__MaxEntryMegabytes`               | `256`      | Largest single archive entry.                                                                                                                                                           |
| `Opdsy:Formats:MaxCompressionRatio`             | `Opdsy__Formats__MaxCompressionRatio`             | `100`      | Highest uncompressed to compressed ratio for an archive entry larger than 1 MB, from 1 to 100,000. Reading also stops at this ratio, so an entry that lies about its size is cut short. |
| `Opdsy:Formats:MaxCoverMegabytes`               | `Opdsy__Formats__MaxCoverMegabytes`               | `32`       | Largest embedded cover or artwork that is read. A larger one is skipped and the book has no cover.                                                                                      |
| `Opdsy:Formats:MaxPageMegabytes`                | `Opdsy__Formats__MaxPageMegabytes`                | `64`       | Largest single comic page that is read and served, from an archive entry. A larger page is answered with `404`; the rest of the book is still served.                                   |
| `Opdsy:Formats:MaxPdfRenderMegabytes`           | `Opdsy__Formats__MaxPdfRenderMegabytes`           | `512`      | Largest PDF whose first page is rendered as its cover. Metadata is still read from larger files.                                                                                        |
| `Opdsy:Formats:MaxAudiobookTracks`              | `Opdsy__Formats__MaxAudiobookTracks`              | `2000`     | Most tracks whose tags are read for one audiobook, from 1 to 100,000. Further tracks are still served, after the others, ordered by file name.                                          |

Sizes are whole megabytes from 1 to 1,048,576.

Descriptions are cleaned before they are stored: only a small set of formatting tags is kept and scripts, event handlers, styles and unsafe links are removed. Descriptions from formats that do not allow HTML are stored as escaped plain text.

When a new version of OPDSy Server reads more from a format, every existing book is read again once, during the next scan. Files that an older version ignored are picked up by that scan as new books.

## Uploads

Administrators can upload books into a managed library (see [the admin guide](admin.md#uploads)). Each file is also bound by the `Opdsy:Formats` limits above.

| Key                              | Environment variable               | Default | Notes                                                                  |
| -------------------------------- | ---------------------------------- | ------- | ---------------------------------------------------------------------- |
| `Opdsy:Uploads:MaxFileMegabytes` | `Opdsy__Uploads__MaxFileMegabytes` | `1024`  | Largest file that is accepted, in whole megabytes from 1 to 1,048,576. |
| `Opdsy:Uploads:MaxFiles`         | `Opdsy__Uploads__MaxFiles`         | `50`    | Most files taken from one upload request, from 1 to 500.               |

The request body limit for the upload endpoint is the file limit times the file count. A reverse proxy in front of the server may need a larger body limit of its own.

## Backups and metrics

The [operations guide](operations.md) explains backups, restore, export and import, health checks and metrics.

| Key                      | Environment variable       | Default                           | Notes                                                                                                                                                                                |
| ------------------------ | -------------------------- | --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Opdsy:Backup:Enabled`   | `Opdsy__Backup__Enabled`   | `true`                            | Back up the database on a schedule. Manual backups work either way.                                                                                                                  |
| `Opdsy:Backup:Retention` | `Opdsy__Backup__Retention` | `7`                               | Number of backups to keep, from 1 to 365. Backups can also be deleted by age from the admin interface; see the [operations guide](operations.md#deleting-old-backups-automatically). |
| `Opdsy:Backup:Interval`  | `Opdsy__Backup__Interval`  | `1.00:00:00`                      | Time between scheduled backups, from one hour to 30 days.                                                                                                                            |
| `Opdsy:Backup:Directory` | `Opdsy__Backup__Directory` | `backups` in the config directory | Folder for backups. The `restore` command reads the same setting.                                                                                                                    |
| `Opdsy:Metrics:Enabled`  | `Opdsy__Metrics__Enabled`  | `false`                           | Serve Prometheus metrics.                                                                                                                                                            |
| `Opdsy:Metrics:Path`     | `Opdsy__Metrics__Path`     | `/metrics`                        | Path of the metrics endpoint; not under `/api`, `/opds`, `/admin`, `/health` or `/branding`.                                                                                         |
| `Opdsy:Metrics:Token`    | `Opdsy__Metrics__Token`    | none                              | Bearer token scrapers must send, at least 16 characters without spaces. Required when metrics are enabled; keep it in a secret.                                                      |

## Housekeeping

The server keeps its own data from growing without limit. Once a day, starting five minutes after start-up, it removes audit events (the **Security events** on the **Logs** page) older than the age chosen on that page, or `Opdsy:Housekeeping:AuditRetention` when none is chosen, author photos of authors that no longer exist and custom covers of books that no longer exist; files written in the last hour are left alone. Each scan also removes authors, series and tags no longer used by any book, and keeps the newest 100 finished scans of each library. Server log messages are kept in memory only, capped at 1,000 entries unless a different size is chosen on the **Logs** page. See [operations: log retention](operations.md#log-retention).

| Key                                 | Environment variable                  | Default        | Notes                                                                                                                    |
| ----------------------------------- | ------------------------------------- | -------------- | ------------------------------------------------------------------------------------------------------------------------ |
| `Opdsy:Housekeeping:AuditRetention` | `Opdsy__Housekeeping__AuditRetention` | `365.00:00:00` | Default for how long audit events are kept, from 7 days to 3,650 days. A value chosen on the **Logs** page wins over it. |

## Online metadata

Administrators can look books up online and fill in missing details (see [the admin guide](admin.md#online-metadata)). Nothing is sent until an administrator turns online metadata on and enables a provider on the Metadata screen; those choices, the field preferences and the automatic fill settings are stored in the database. The settings below are the server-wide limits and the provider keys.

| Key                                           | Environment variable                              | Default      | Notes                                                                                                                                         |
| --------------------------------------------- | ------------------------------------------------- | ------------ | --------------------------------------------------------------------------------------------------------------------------------------------- |
| `Opdsy:Metadata:AllowOnline`                  | `Opdsy__Metadata__AllowOnline`                    | `true`       | When `false`, no lookup is ever sent, whatever is chosen in the interface.                                                                    |
| `Opdsy:Metadata:RequestTimeout`               | `Opdsy__Metadata__RequestTimeout`                 | `00:00:15`   | Time allowed for one request to a provider, from one second to two minutes.                                                                   |
| `Opdsy:Metadata:CacheDuration`                | `Opdsy__Metadata__CacheDuration`                  | `7.00:00:00` | How long provider answers are reused before the provider is asked again, from zero to 90 days. Answers saying "not found" last a day at most. |
| `Opdsy:Metadata:DefaultLanguage`              | `Opdsy__Metadata__DefaultLanguage`                | `en`         | Language code preferred when a book has no language of its own. Results in another language rank lower but are not hidden.                    |
| `Opdsy:Metadata:Providers:GoogleBooks:ApiKey` | `Opdsy__Metadata__Providers__GoogleBooks__ApiKey` | none         | Optional Google Books API key, for a higher daily quota.                                                                                      |
| `Opdsy:Metadata:Providers:ComicVine:ApiKey`   | `Opdsy__Metadata__Providers__ComicVine__ApiKey`   | none         | ComicVine API key. ComicVine cannot be used without one.                                                                                      |
| `Opdsy:Metadata:Providers:Hardcover:ApiKey`   | `Opdsy__Metadata__Providers__Hardcover__ApiKey`   | none         | Hardcover API token, with or without the `Bearer` prefix. Hardcover cannot be used without one.                                               |

A key set here takes precedence over one entered in the interface, and the interface shows that it comes from configuration. Keep keys in secret files rather than in `appsettings.json`. Open Library, Apple Books and Audnexus need no key.

## Docker Compose variables

The Compose files in `deploy/` read these variables from the shell or from a `.env` file next to the Compose file.

| Variable                 | Default     | Purpose                                                                                                                                                                      |
| ------------------------ | ----------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `BOOKS_PATH`             | `./books`   | Host folder mounted read-only at `/books`. A relative path is relative to the `deploy` folder.                                                                               |
| `OPDSY_PORT`             | `8080`      | Host port for the server. Not used by `docker-compose.caddy.yml`, where only Caddy publishes ports.                                                                          |
| `OPDSY_UID`, `OPDSY_GID` | `1654`      | User and group the server runs as. Set them to an account that can read `BOOKS_PATH`.                                                                                        |
| `OPDSY_ALLOW_LOCAL_HTTP` | `false`     | Sets `Opdsy:Security:AllowInsecureLocalHttp`, so reading apps on the local network can sign in over plain HTTP. Leave it off when the server is reachable from the internet. |
| `TZ`                     | `Etc/UTC`   | Time zone for log timestamps.                                                                                                                                                |
| `OPDSY_DOMAIN`           | `localhost` | Public host name Caddy requests a certificate for, in `docker-compose.caddy.yml` only.                                                                                       |

## Memory

The container image runs the .NET runtime with workstation garbage collection (`DOTNET_gcServer=0`) and `DOTNET_GCConserveMemory=7`, which compacts the heap more readily. With a 50,000-publication library this lowered resident memory by about 60 MB after a scan and about 70 MB after load, with no measurable cost to feed latency; see [performance](performance.md#memory-and-garbage-collection). Override either variable in the Compose `environment` section if you need to, for example `DOTNET_gcServer: "1"` on a large machine serving many readers at once. Running the published binaries outside Docker uses the .NET defaults unless you set the same variables.

## Data in the config directory

| File                                       | Purpose                                                                                                                                                                              |
| ------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `opdsy.db`, `opdsy.db-wal`, `opdsy.db-shm` | SQLite database in write-ahead logging mode. Back up all three together, or stop the server first.                                                                                   |
| `cache/`                                   | Generated covers and thumbnails. Safe to delete; images are regenerated from the books when needed.                                                                                  |
| `cache/pages/`                             | Cached comic and PDF pages: resized pages, rendered PDF pages and pages from solid archives. Safe to delete; pages are produced again when requested.                                |
| `opdsy.db.pre-<migration>-<timestamp>.bak` | Copy taken automatically before a database upgrade; the newest three are kept. Safe to delete once the upgrade is confirmed.                                                         |
| `libraries.json`                           | Libraries added or changed in the admin interface. Libraries set in configuration are not written here.                                                                              |
| `backups/`                                 | Database backups, the newest `Opdsy:Backup:Retention` kept. Copy them off the host as well.                                                                                          |
| `opdsy.db.before-restore-<timestamp>`      | The database as it was before the last `restore`. Safe to delete once the restored server works.                                                                                     |
| `transfer/pending.json`                    | Imported edits and reading positions waiting for a scan to find their books.                                                                                                         |
| `authors/`                                 | Author photos fetched from online metadata providers. Deleting them removes the photos until the authors are refreshed again. Photos of removed authors are deleted by housekeeping. |
| `covers/`                                  | Covers chosen by an administrator or fetched from online metadata. A book's cover is deleted with the book.                                                                          |
| `organisation/batches/`                    | Plans and journals of uploads that are running or were interrupted, one folder per batch. Finished uploads are removed.                                                              |

## Health checks

`GET /health/live` returns `200` while the process is running. The container image's `HEALTHCHECK` calls it through the server binary, because the image has no shell or `curl`. `GET /health/ready` also checks the database and every library folder and returns `503` when one is unavailable; see the [operations guide](operations.md#health-checks).
