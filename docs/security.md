# Security model

This page describes how OPDSy Server authenticates users, decides what each user may see and protects credentials. The settings it mentions are listed in the [configuration reference](configuration.md).

## Accounts and first-run setup

There are two roles: `admin` and `reader`. There are no default credentials. Until an administrator exists, the server logs a warning at start-up and the catalogue cannot be used.

Create the first administrator in one of two ways:

- **Setup endpoint.** `POST /api/setup` with a JSON body `{ "userName": "...", "password": "..." }`. It succeeds only while no administrator exists and answers `409 Conflict` afterwards. Two simultaneous requests cannot both succeed. Like any request that carries credentials, it must arrive over HTTPS unless plain HTTP is allowed for local networks. `GET /api/setup` returns `{ "setupRequired": true }` or `false`.
- **Configuration.** Set `Opdsy:Setup:AdminUser` and `Opdsy:Setup:AdminPassword`, ideally the password as a Docker secret file named `Opdsy__Setup__AdminPassword`. The account is created at start-up only if no administrator exists; otherwise the settings are ignored, so they never reset a password. Remove them once the server is set up.

User names are up to 64 characters without colons or control characters, and are matched without regard to case. Passwords must be 12 to 256 characters. Passwords are stored as PBKDF2 hashes from ASP.NET Core Identity's `PasswordHasher`; hashes are never returned by the API or written to logs.

### Readers without a password

A reader account can be created without a password, for example for a child. Administrators always need a password. A reader without a password signs in by leaving the password empty, in the web library or as Basic credentials `name:` in an OPDS client, and only from a local network: the addresses in `Opdsy:Security:LocalNetworks`, or loopback, private and link-local addresses when that is not set. A request that still carries an `X-Forwarded-For` header after the trusted proxies are applied is refused, so a reverse proxy that is not trusted cannot pass outside traffic off as local. Such a reader cannot be made an administrator until a password is set. Setting a password ends their signed-in sessions, and their app passwords work from anywhere as usual.

## OPDS authentication

OPDS clients use HTTP Basic authentication on every route under `/opds`. An unauthenticated request receives:

- `401 Unauthorized` with an [Authentication for OPDS 1.0](https://drafts.opds.io/authentication-for-opds-1.0) document (`application/opds-authentication+json`) as the body;
- `WWW-Authenticate: Basic realm="OPDSy Server", charset="UTF-8"`;
- `Link: <https://host/opds/auth>; rel="http://opds-spec.org/auth/document"`.

The document is also served anonymously at `/opds/auth`, and every root feed links to it. Wrong credentials get the same `401`. A signed-in user who asks for a library they cannot see gets `403` Problem Details.

Credentials are accepted only in the `Authorization` header. User names and passwords in query strings, paths or URL user information never authenticate. Passwords are compared with constant-time hash verification, and unknown user names are checked against a dummy hash so that response times do not reveal which accounts exist.

### App passwords

Each user can have up to 25 app passwords, one per device. An app password works with the user's name wherever the main password does, and can be revoked on its own: the next request with it gets `401` while the main password and other app passwords keep working. App passwords are 32 random characters, shown once when created and stored hashed like passwords.

## Library access

Each library is either open to every signed-in user (the default) or restricted to selected users. Administrators can see every library. Anonymous access is off by default and can be turned on per library; an anonymous client then sees only those libraries.

Feeds, counts, author, series, tag and language navigation, publication documents, covers and downloads only include libraries the user may see. An entry that exists only in hidden libraries returns `404`.

## HTTPS and reverse proxies

Credentials are refused over plain HTTP. A request over HTTP that carries an `Authorization` header, or that would otherwise be challenged, receives `403` Problem Details titled `HTTPS required`, and the credentials are not checked.

Set `Opdsy:Security:AllowInsecureLocalHttp` to `true` to accept credentials over plain HTTP from local addresses: loopback (`127.0.0.0/8`, `::1`), private IPv4 ranges (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`), link-local (`169.254.0.0/16`, `fe80::/10`) and IPv6 unique local addresses (`fc00::/7`). `Opdsy:Security:LocalNetworks` replaces that list. Requests from any other address still need HTTPS. Only enable this on a network you trust: anyone who can observe the traffic can read the password.

When TLS terminates at a reverse proxy, list the proxy's addresses or networks in `Opdsy:Security:TrustedProxies`. `X-Forwarded-For`, `X-Forwarded-Proto` and `X-Forwarded-Host` are honoured only from those addresses, and only when the list is not empty; from anywhere else they are ignored, so a forged `X-Forwarded-Proto: https` cannot unlock plain HTTP. A trusted proxy's `X-Forwarded-For` value also decides whether the client counts as local.

## Failed sign-ins and rate limits

- **Lockout.** Failures are counted per address and per account and address pair. After 20 failed attempts from one address within 15 minutes, every further attempt from that address gets `429` Problem Details with a `Retry-After` header for 15 minutes, even with the right password. After 5 failed attempts for one account from one address within 15 minutes, password sign-ins for that account from that address are locked in the same way. Failures from other addresses do not count towards that lock, so an attacker elsewhere cannot lock the real user out, while each address an attacker uses is still limited to 5 guesses per account and 20 in total. App passwords still authenticate while an account and address pair is locked, because they are long random values that cannot be guessed; they do not get through an address lock. During a lock, passwords are refused without being checked, and a failed app password still counts towards the address limit. A successful sign-in clears the account's failure count for that address.
- **Rate limits.** `/api/setup` and `/api/session` allow 30 requests per minute per address, and `/api/admin` allows 600 requests per minute per administrator. Search (`/opds/v2/search`) allows 60 requests per minute and page streaming (DiViNa manifests, samples and pages) 600 per minute, per user or per address. Rejected requests get `429` Problem Details with `Retry-After`.

Successful verifications are cached in memory for up to 10 minutes, keyed by a keyed hash of the credentials, so PBKDF2 does not run on every feed request. The cache entry is ignored as soon as the password or app password changes or is revoked, and a disabled account is refused even with a cached entry.

## Audit log

Authentication and administrative events are written to the `AuditEvents` table and to the server log (event id `3100`, message starting `Audit`): setup, the configured administrator being created, failed and successful sign-ins, lockouts, users created, app passwords created and revoked, and library access changes. Each entry records the time, the user, the client address and a short description. Successful sign-ins are recorded at most once an hour per user, app password and address. Passwords, hashes and `Authorization` header values are never logged. Request logs record the matched route pattern, such as `/opds/v2/libraries/{id}`, instead of the requested path and query string, and the ASP.NET Core hosting and verbose routing diagnostics that echo raw URLs are switched off whatever the log level, so credentials a client wrongly puts in a URL are not logged either. The quality gate scans the server log for credentials. Import previews, confirmations and undos are also recorded in the `AuditEvents` table, with the user, address and batch, and logged with their own messages.

## Admin interface

The [admin interface](admin.md) at `/admin` is for administrators only. Readers can sign in to the [web library](#web-library) with the same session, but never to `/admin` or `/api/admin`.

### Session cookie

Signing in with `POST /api/session` sets the `opdsy.session` cookie. It is `HttpOnly`, so scripts cannot read it, and `SameSite=Strict`, so other sites cannot send it. It is marked `Secure` whenever the request arrived over HTTPS, including through a trusted reverse proxy. Over plain HTTP the sign-in is refused unless `Opdsy:Security:AllowInsecureLocalHttp` is `true` and the client is on a local network, and the cookie is then sent without `Secure` so the browser keeps it. The session lasts eight hours and is renewed while it is used. The session records whether the user is an administrator or a reader. Each request checks that the account still exists, is enabled, has the same role and the same password, and, for a reader, that the web library is on, so disabling a user, changing their role or password, or turning the web library off ends their sessions at once. `DELETE /api/session` signs out.

The cookie is accepted only on `/api`, `/openapi` and `/scalar`, and only when the request has no `Authorization` header. OPDS feeds never accept it. Books are read and downloaded in the browser only through `/api/library`, which applies the same library access as OPDS.

### Antiforgery

Every request to `/api` that changes something (any method other than `GET`, `HEAD`, `OPTIONS` or `TRACE`) needs an antiforgery token, whether it uses the session cookie or Basic authentication. Fetch one from `GET /api/antiforgery`, which also sets the `opdsy.csrf` cookie (`HttpOnly`, `SameSite=Strict`), and send the token in the `X-CSRF-TOKEN` header. A missing or invalid token is answered with `400` and logged with event id `3120`. Tokens are tied to the signed-in user, so fetch a new one after signing in or out.

### Security headers

Every response carries:

| Header                         | Value                                                                          |
| ------------------------------ | ------------------------------------------------------------------------------ |
| `X-Content-Type-Options`       | `nosniff`                                                                      |
| `X-Frame-Options`              | `DENY`                                                                         |
| `Referrer-Policy`              | `no-referrer`                                                                  |
| `Cross-Origin-Opener-Policy`   | `same-origin`                                                                  |
| `Permissions-Policy`           | `camera=(), microphone=(), geolocation=(), payment=(), usb=()`                 |
| `Content-Security-Policy`      | See below.                                                                     |
| `Cross-Origin-Resource-Policy` | `same-origin`, on `/admin`, `/library`, `/api`, `/openapi` and `/scalar` only. |

The admin interface has a strict content security policy with no inline scripts or styles:

```text
default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; media-src 'self' blob:; font-src 'self'; connect-src 'self'; manifest-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'
```

The web library at `/library` uses the same policy. Everything else, including OPDS feeds, gets `default-src 'none'; img-src 'self'; style-src 'self'; sandbox; base-uri 'none'; form-action 'none'; frame-ancestors 'none'`. The API reference page at `/scalar` is the one exception: its scripts run with a fresh random nonce per response and it allows inline styles, because the reference page needs them. Turn it off with `Opdsy:ApiReference=false` if you do not use it. The interface itself never renders HTML from book metadata; descriptions are shown as plain text.

### Web library

The [web library](web-library.md) uses the admin interface's session cookie, antiforgery tokens, HTTPS rules, lockout and rate limits. A reader's session is refused with `403` everywhere under `/api/admin`, `/openapi` and `/scalar`. Every `/api/library` response is filtered by the user's library access in the same way as the OPDS catalogue, and administrators see every library. When the web library is off (`Opdsy:WebLibrary:Enabled=false` or the Settings screen), `/library` and `/api/library` answer `404`, readers are refused at sign-in with `403` and a message, and their sessions end.

Book content is never rendered by the interface itself. EPUB chapters are served by `GET /api/library/publications/{id}/epub/{path}`, which reads only entries inside the book's archive, refuses absolute paths, `..`, backslashes, `:`, null characters and `META-INF/`, checks each entry with the archive limits used by the scanner and serves only an allow list of content types (ADR 0030). Each of those responses has its own policy, which stops scripts, forms and requests to other sites:

```text
default-src 'none'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self'; media-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'self'; sandbox allow-same-origin
```

They are sent with `X-Frame-Options: SAMEORIGIN` so the reader can frame them, and the reader shows them in an `iframe` with `sandbox="allow-same-origin"` and without `allow-scripts`. PDFs for the browser's viewer come from `/api/library/publications/{id}/files/{fileId}/inline` with `Content-Disposition: inline`, `SAMEORIGIN` framing and `default-src 'none'; object-src 'self'; img-src 'self' data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'self'`. Every other response keeps `X-Frame-Options: DENY`.

### Update checks

The update notice asks only the configured release feed, sends no cookies, credentials or details about the server, and makes no request at all when update checks are off. See [configuration](configuration.md#admin-interface-and-updates).

## Admin API

The admin interface uses these endpoints, and scripts can use them too, with the session cookie or with Basic authentication as an administrator, plus an antiforgery token for changes. They accept and return JSON, and errors are Problem Details. The full list, including libraries, scans, publications, metadata edits and their history, covers, health, settings, logs and updates, is in the OpenAPI document at `/openapi/v1.json`. The endpoints below are the ones for accounts, access, imports, uploads, collections, duplicates, online metadata, backups and data transfer.

| Method and path                                            | Purpose                                                                                                                                                                                                               |
| ---------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GET /api/admin/users`                                     | List users.                                                                                                                                                                                                           |
| `POST /api/admin/users`                                    | Create a user: `{ "userName", "password", "role" }`, where `role` is `admin` or `reader`. Readers may leave out the password.                                                                                         |
| `DELETE /api/admin/users/{id}/password`                    | Remove a reader's password so they sign in from the local network without one. Refused for administrators.                                                                                                            |
| `GET /api/admin/users/{id}/app-passwords`                  | List a user's app passwords without their values.                                                                                                                                                                     |
| `POST /api/admin/users/{id}/app-passwords`                 | Create an app password: `{ "name" }`. The response contains the password, which is not shown again.                                                                                                                   |
| `DELETE /api/admin/users/{id}/app-passwords/{passwordId}`  | Revoke an app password.                                                                                                                                                                                               |
| `GET /api/admin/libraries/{id}/access`                     | Show a library's access settings.                                                                                                                                                                                     |
| `PUT /api/admin/libraries/{id}/access`                     | Set `{ "restricted", "allowAnonymous", "userIds" }`.                                                                                                                                                                  |
| `PUT /api/admin/libraries/order`                           | Set the library order: `{ "ids" }`, listing every library once.                                                                                                                                                       |
| `GET /api/admin/audit?limit=100`                           | Recent audit events, newest first, up to 500.                                                                                                                                                                         |
| `GET /api/admin/audit/retention`                           | The stored maximum age of audit events (`maxAgeDays`, or `null`), the configured default and the age in effect.                                                                                                       |
| `GET /api/admin/audit/retention/expired?days=30`           | How many audit events are older than `days` (7 to 3,650). Used to confirm before deleting.                                                                                                                            |
| `PUT /api/admin/audit/retention`                           | Delete audit events older than `{ "maxAgeDays" }` (7 to 3,650, or `null` for the configured default). Deletes straight away. Audited as `audit.retention-changed`.                                                    |
| `GET /api/admin/logs/retention`                            | The stored size of the in-memory server log (`capacity`, or `null`), the default of 1,000 and the size in effect.                                                                                                     |
| `PUT /api/admin/logs/retention`                            | Keep `{ "capacity" }` server log messages in memory (100 to 10,000, or `null` for 1,000). A smaller size drops the oldest messages at once. Audited as `logs.retention-changed`.                                      |
| `POST /api/admin/libraries/{id}/organisation/preview`      | Preview a mode, template or rules: `{ "mode", "template", "rules" }`. Changes nothing.                                                                                                                                |
| `POST /api/admin/libraries/{id}/uploads`                   | Upload files as `multipart/form-data` into any library. Returns each file's result.                                                                                                                                   |
| `GET /api/admin/libraries/{id}/incoming`                   | Show the library's incoming folder: last filing, files still settling and files that could not be filed. `POST .../incoming/check` files it now.                                                                      |
| `GET /api/admin/publications`                              | List publications: `q`, `libraryId`, `author`, `series`, `status` (`suggested`, `edited`, `not-edited` or `unavailable`), `sort` (`title`, `title-desc`, `author`, `added` or `modified`), `skip` and `take`.         |
| `GET /api/admin/collections`                               | List collections; `POST` creates one: `{ "name", "description" }`.                                                                                                                                                    |
| `GET /api/admin/collections/{id}`                          | Show a collection and its items; `PUT` renames it and `DELETE` removes it.                                                                                                                                            |
| `POST /api/admin/collections/{id}/items`                   | Add publications: `{ "publicationIds" }`. `PUT` with every member reorders them.                                                                                                                                      |
| `POST /api/admin/collections/{id}/items/matching`          | Add every publication matching `{ "query", "libraryId", "status", "author", "series" }` (all optional), in title order, skipping members. Returns `{ "matched", "added", "collection" }`, or `409` past 10,000 books. |
| `DELETE /api/admin/collections/{id}/items/{publicationId}` | Remove a publication from a collection.                                                                                                                                                                               |
| `GET /api/admin/publications/{id}/collections`             | List the collections that hold a publication.                                                                                                                                                                         |
| `DELETE /api/admin/publications/{id}`                      | Delete a publication and its files when every present file is in a managed library; `409` otherwise.                                                                                                                  |
| `GET /api/admin/duplicates?kind=exact`                     | List exact (`exact`) or likely (`likely`) duplicate groups.                                                                                                                                                           |
| `DELETE /api/admin/duplicates/files/{fileId}`              | Delete one copy from a managed library while another copy still exists.                                                                                                                                               |
| `GET /api/admin/duplicates/authors`                        | List authors whose names match once word order is ignored.                                                                                                                                                            |
| `POST /api/admin/duplicates/authors/merge`                 | Change every book with another spelling of an author to the chosen name.                                                                                                                                              |
| `DELETE /api/admin/files/{id}`                             | Remove one missing file from the catalogue. Files still on disk are `404`.                                                                                                                                            |
| `DELETE /api/admin/files/missing?libraryId=`               | Remove every missing file from the catalogue, optionally for one library.                                                                                                                                             |
| `GET /api/admin/metadata/settings`                         | Online metadata settings and providers. API keys are never returned.                                                                                                                                                  |
| `PUT /api/admin/metadata/settings`                         | Change the settings; a provider key is write-only and `""` clears it.                                                                                                                                                 |
| `POST /api/admin/metadata/providers/{provider}/test`       | Send one test request to an enabled provider.                                                                                                                                                                         |
| `DELETE /api/admin/metadata/cache`                         | Clear cached provider answers.                                                                                                                                                                                        |
| `POST /api/admin/publications/{id}/metadata/search`        | Search the enabled providers for a publication: `{ "query", "isbn", "asin", "providers", "limit" }`, all optional.                                                                                                    |
| `POST /api/admin/publications/{id}/metadata/apply`         | Apply fields from a found candidate as one metadata edit: `{ "provider", "candidateId", "fields", "includeCover" }`.                                                                                                  |
| `GET /api/admin/publications/{id}/metadata/locks`          | List locked fields; `PUT` with `{ "fields" }` replaces them.                                                                                                                                                          |
| `POST /api/admin/metadata/jobs`                            | Queue up to 500 publications: `{ "publicationIds", "mode" }`. Returns `202`. `GET /api/admin/metadata/jobs` lists jobs.                                                                                               |
| `GET /api/admin/metadata/jobs/{jobId}`                     | Show a job and each publication's result; `POST .../cancel` stops it.                                                                                                                                                 |
| `POST /api/admin/metadata/suggestions/scan`                | Scan for suggestions: `{ "libraryId" }`, optional. Returns `202`; `GET` shows progress and `POST .../scan/cancel` stops it.                                                                                           |
| `GET /api/admin/metadata/suggestions`                      | List pending suggestions by confidence: `libraryId`, `minScore`, `status`, `skip` and `take` (up to 100).                                                                                                             |
| `POST /api/admin/metadata/suggestions/{id}/apply`          | Apply a suggestion: `{ "target", "fields" }`, where `target` is `server` or `file`. `POST .../dismiss` dismisses it.                                                                                                  |
| `POST /api/admin/metadata/suggestions/apply`               | Apply up to 500 pending suggestions: `{ "minScore", "libraryId", "target" }`.                                                                                                                                         |
| `GET /api/admin/contributors/{id}`                         | Show a contributor's biography and photo; `POST .../metadata/refresh` fetches them again.                                                                                                                             |
| `GET /api/admin/backups`                                   | Backup schedule and the list of backups.                                                                                                                                                                              |
| `POST /api/admin/backups`                                  | Take a backup now. Returns `201` with its name and size. Audited as `backup.created`.                                                                                                                                 |
| `GET /api/admin/backups/{name}`                            | Download a backup. Only names of existing backups are accepted; anything else is `404`.                                                                                                                               |
| `DELETE /api/admin/backups/{name}`                         | Delete a backup. Only names of existing backups are accepted; anything else is `404`. Audited as `backup.deleted`.                                                                                                    |
| `PUT /api/admin/backups/retention`                         | Delete backups older than `{ "maxAgeDays" }` (1 to 3,650, or `null` for off). The newest backup is always kept. Prunes straight away. Audited as `backup.retention-changed`.                                          |
| `GET /api/admin/export`                                    | Download an export archive.                                                                                                                                                                                           |
| `POST /api/admin/import`                                   | Import an export archive sent as the request body, up to 256 MB.                                                                                                                                                      |
| `GET /api/admin/users/{id}/progress`                       | Download one user's reading progress as JSON.                                                                                                                                                                         |
| `GET /api/admin/dictionaries`                              | Dictionaries that can be downloaded and whether each is installed.                                                                                                                                                    |
| `POST /api/admin/dictionaries/{id}`                        | Download and install a dictionary from the pinned address. `409` while another install runs, `502` if it fails a check.                                                                                               |
| `DELETE /api/admin/dictionaries/{id}`                      | Remove an installed dictionary.                                                                                                                                                                                       |
| `GET /api/admin/voices`                                    | Natural voice packs and voices, which are installed, the default voice and any install in progress.                                                                                                                   |
| `POST /api/admin/voices/{packId}`                          | Start downloading a language pack in the background. `202` when started, `409` while another install runs.                                                                                                            |
| `DELETE /api/admin/voices/{packId}`                        | Remove a language pack and its voices.                                                                                                                                                                                |
| `POST /api/admin/voices/{packId}/{voiceId}`                | Download one voice. The pack must be installed first.                                                                                                                                                                 |
| `DELETE /api/admin/voices/{packId}/{voiceId}`              | Remove one voice.                                                                                                                                                                                                     |
| `PUT /api/admin/voices/default`                            | Set the default voice, given as `{pack}/{voice}`, or clear it with `null`.                                                                                                                                            |

## Backups, exports and metrics

- Backups and exports can be created and downloaded by administrators only. Downloading a backup, an export or a user's reading progress, and importing an archive, need HTTPS unless `Opdsy:Security:AllowInsecureLocalHttp` allows plain HTTP on the local network. Every export and import is written to the audit log.
- A backup is a full copy of the database, including password hashes, app password hashes and reading history. An export holds the same hashes. Neither ever contains a password or app password in clear, but both should be stored as carefully as the config directory itself.
- Imports are read entirely in memory with fixed limits (256 MB archive, 128 MB per file, 512 MB in total, measured while decompressing), accept only the five expected file names, check the format version and validate every record before anything is written. An import that fails validation changes nothing. Imported passwords must already be supported hashes, so an archive cannot set a plain-text password.
- Backups are written inside the backups folder with the permissions of the user the server runs as, so run it as your own user (see the [operations guide](operations.md)) and keep the config directory private. Backup names are matched against a fixed pattern before any file is opened.
- `/health/live` and `/health/ready` need no account and report only check names and states, never paths or errors.
- The metrics endpoint is off by default. When on, it requires a bearer token of at least 16 characters, compared in constant time, and answers `401` without it. Metrics carry library names and counts, so keep the endpoint on a private network as well.

## Moving files

OPDSy Server writes inside a library folder only when an administrator uploads files into it, deletes a duplicate copy from it, or chooses to write a metadata suggestion into a book file. Books already in a library are never moved or renamed, so a library that never takes uploads or file writes can be mounted read-only.

Uploads are moved into a library as follows:

- Folder and file names built from book metadata are sanitised (see [library organisation](library-organisation.md#safe-folder-and-file-names)), and every final path is resolved, including symbolic links, and checked to be inside the library folder before anything is created or moved. Hidden files and symbolic links are skipped.
- An existing file is never overwritten: the plan picks a free name and the move itself refuses to replace a file.
- Each move is written to a journal in the config directory, and flushed to disk, before it starts. An interrupted batch is recovered from the journal at start-up, so every file ends up either in the library or still in the staging folder.
- Batch ids are 32 hexadecimal characters; anything else is answered with `404` and never used as a path.

## Uploads

- Only administrators can upload, with the usual antiforgery token. Each upload goes to its own folder inside the hidden `.opdsy-uploads` folder of the library, which the scanner ignores, and is moved into place with the guards above, so it never overwrites a file. The staging folder is removed afterwards.
- A file is accepted only if the library holds that format, by its type or include patterns.
- A file name is reduced to its last segment, so `../` and absolute paths cannot place a file anywhere else. The name is sanitised like template names and the extension is lower-cased.
- The body is streamed to disk, never held in memory, and counted while it arrives; a file over `Opdsy:Uploads:MaxFileMegabytes` is discarded. At most `Opdsy:Uploads:MaxFiles` files are taken from one request.
- The extension must be a scanned format and the first bytes must match it, so a renamed executable or script is rejected. The book is then read once with the scanner's limits (entry count, entry size, compression ratio and time), so an archive bomb is rejected before it reaches the catalogue.
- Every accepted and rejected file is written to the audit log.

## Writing metadata into files

- Suggestions are applied to OPDSy only unless an administrator picks "Also write to the file". A scan for suggestions never changes a file.
- EPUB, CBZ (`ComicInfo.xml`), FB2, PDF and M4B, M4A and MP3 audio files are written. Covers, Kindle formats (MOBI, AZW, AZW3), CBR, CB7 and CBT archives and every other format are stored by OPDSy only.
- The book is copied to a hidden temporary file in the same folder, the copy is edited, and it then replaces the original in one move, so an interrupted write leaves the original untouched. A file that cannot be read in its format is rejected and not changed.
- XML (EPUB package documents, `ComicInfo.xml`, FB2 and PDF XMP) is parsed with DTDs and external entities turned off.
- A PDF is changed only by an incremental update: the original bytes are kept and a new information dictionary, XMP packet and cross-reference section are appended. Encrypted PDFs and PDFs whose structure cannot be read strictly are refused. Subtitle and series are not written to PDF; publisher, language and date are written only when the PDF already has XMP metadata.
- For a multi-file audiobook, every track gets the same album, authors and other book fields; track titles are left alone.
- The path is resolved and checked to be inside the library folder, the library must be online, and locked fields are never written.
- Each write is recorded in the audit log, and the library is rescanned so the catalogue reads the new file.

## Deleting duplicates

- Only administrators can delete a file, and only from a managed library. The file must be listed as a duplicate and another copy must still exist on disk; deletes run one at a time, so two requests cannot remove every copy.
- The path is resolved and checked to be inside the library folder before anything is deleted. Each delete is written to the audit log with the path, size and content hash.

## Dictionary

- **Off by default.** Nothing is downloaded until an administrator presses **Download** under **Settings** > **Dictionary**.
- **Pinned source.** The list of dictionaries is built into the server. Each entry has a fixed HTTPS address under `https://www.binarymeadow.com/dictionaries/`, a byte size and a SHA-256 digest. Redirects are followed at most three times, cookies are never sent, and the download stops past 32 MB.
- **Checked before use.** The archive must match its size and digest. Its manifest must name the expected dictionary, and every file inside must match the size and digest the manifest gives. It is unpacked in memory, written to a temporary folder, and only moved into `dictionaries/` in the configuration folder once every check has passed.
- **Local lookups.** Readers look words up with `GET /api/library/dictionary/define`, which needs a signed in session and is rate limited. The word is answered from the files on this server and is never sent elsewhere.
- **Audit.** Installing and removing a dictionary are written to the audit log.

## Natural voices

- **Off by default.** Nothing is downloaded until an administrator presses **Download pack** or **Download** under **Settings** > **Natural voices**.
- **Pinned source.** The catalogue of packs and voices is built into the server. Packs come only from `https://github.com/BinaryMeadow/opdsy-voices/releases/download/models-v1/` and voices from `.../voices-v1/`. Redirects are followed by the server, at most four times, and only to HTTPS addresses on `github.com`, `objects.githubusercontent.com` or `release-assets.githubusercontent.com`. Every file has a byte size and SHA-256 digest in the catalogue and the download stops past that size.
- **Checked before use.** A pack must match its size and digest. Only the expected model, tokenizer, manifest and licence files are taken from the archive, each with a size cap, and the manifest must describe a supported model. Files are unpacked to a temporary folder and only moved into `voices/` in the configuration folder once every check has passed.
- **Audit.** Installing and removing packs and voices, and changing the default voice, are written to the audit log as `voice.pack-installed`, `voice.pack-removed`, `voice.installed`, `voice.removed` and `voice.default-changed`.
- **Speech stays on the server.** Readers send text to `POST /api/library/speech`, which needs a signed in session and the antiforgery token and is rate limited. It is a `POST` so book text stays out of addresses and logs. The text is turned into audio by ONNX Runtime on this server and is never sent elsewhere or stored. Requests are limited to 1,000 characters and handled one at a time; a request that waits more than 30 seconds gets `503`. The reader plays the returned audio from a `blob:` address, which is why the interface's policy has `media-src 'self' blob:`.
- **Licences.** The models are released by Kyutai under CC BY 4.0 and the voices come from the CC BY 4.0 VCTK and CML-TTS corpora. The attributions are shown on the settings card.

## Online metadata

- **Off by default.** The server sends no lookup until an administrator turns online metadata on and enables a provider. `Opdsy:Metadata:AllowOnline=false` blocks every lookup whatever the database says. Provider tests, searches, jobs and author refreshes all go through the same check.
- **Known hosts only.** Requests go only over HTTPS on port 443 to the enabled provider's own API hosts. URLs with an IP address, user information or another port are refused, and a redirect is followed only to another allowed host, at most three times. The server never fetches a URL typed by a user.
- **Images.** Cover and author photo URLs come only from provider answers and must be on that provider's image hosts. The answer must have an image content type and be no larger than 10 MB, and the bytes must decode as an image before they are resized and stored. JSON answers are limited to 4 MB.
- **Throttling.** Each provider has a minimum interval between requests. `429` and `5xx` answers are retried at most twice, waiting for `Retry-After` when given; other errors are not retried. Answers are cached, so repeated lookups do not reach the provider.
- **API keys.** Keys come from configuration or the Metadata screen, configuration first. The admin API never returns a key: it reports only whether one is set, its last four characters and where it comes from. Keys are kept out of logs, audit entries and cache keys. A key entered in the interface is stored in plain text in the database, so protect the database file and its backups, or set keys as secret files instead.
- **What is sent.** A lookup carries a book's title, authors, ISBN or ASIN, and a `User-Agent` naming the server. Nothing about users, libraries or the server's address is sent.
- **Edits.** Only administrators can search, apply, lock fields or queue jobs, with the usual antiforgery token. Applied values go through the same cleaning as manual edits, descriptions included, and every apply, settings change, lock change, job and author refresh is written to the audit log without key values.
