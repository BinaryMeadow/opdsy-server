# Admin interface

OPDSy Server has a web admin interface at `/admin` for setting up the server, managing libraries, users and metadata, and checking that everything is working. It is a single page application served by the server itself, so there is nothing else to install.

## Signing in

Open `http://<server>:8080/admin` in a browser. Only administrators can sign in; readers use app passwords in their reading apps instead.

The interface sends your password once, then uses a session cookie that lasts up to eight hours and is renewed while you use it. Credentials are refused over plain HTTP unless the request comes from a local network and `Opdsy:Security:AllowInsecureLocalHttp` is `true`. Use HTTPS, normally through a reverse proxy, for anything else. See [security](security.md#admin-interface).

## First run

When no administrator exists, every page leads to the set-up wizard:

1. **Administrator.** Choose a user name and a password of at least 12 characters. You are signed in straight away.
2. **Library.** Name your first library and pick its folder, relative to the books directory. Leave the folder empty to use the books directory itself.
3. **Organisation.** Choose how files are arranged: leave them alone, file new books with a folder template, or use rules. See [library organisation](library-organisation.md).
4. **Scan.** Start the first scan. The wizard ends on the dashboard, where the library shows its scanning progress.

If you created the first administrator with the `Opdsy:Setup` settings, sign in and open `/admin/setup` to run the remaining steps.

## Screens

| Screen       | What it is for                                                                                                                                                                                                                                                                                 |
| ------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Dashboard    | Every library with its state, publication count, missing and failed files and last scan, plus server health.                                                                                                                                                                                   |
| Libraries    | Every library with its state, publication count and OPDS 2.0 and OPDS 1.2 addresses with copy buttons, and a link to add a new one.                                                                                                                                                            |
| Library      | One library's settings and include and exclude patterns, its OPDS 2.0 and OPDS 1.2 addresses with copy buttons and a QR code, access (who can read it, and whether anonymous access is allowed), a scan button and removal. The QR code holds the address only, never a user name or password. |
| Organisation | The organisation mode, folder template, incoming folder and hybrid rules for each library, a preview of how the library would be arranged, and imports: plan an import, review the files, confirm it and undo it.                                                                              |
| Publications | Search the catalogue by title or author and open a publication to correct its metadata or cover. Every edit is kept in the history, and any earlier version can be restored. Restoring the extracted metadata removes all overrides.                                                           |
| Scans        | Scan one library or all of them, see the scan history, and list files that are missing, not indexed (they failed to read) or out of date.                                                                                                                                                      |
| Users        | Create users as administrators or readers, change roles and passwords, disable or delete accounts, and create or revoke app passwords. A new app password is shown once.                                                                                                                       |
| Logs         | The most recent 1,000 server log messages, filtered by level, and the audit log of sign-ins and administrative changes.                                                                                                                                                                        |
| Health       | Database, library folders, free disk space, version and uptime.                                                                                                                                                                                                                                |
| Settings     | Your theme (match the system, dark or light), accent colour and language, and the server's update check. Server settings that come from configuration are listed for reference; change them in the configuration and restart.                                                                  |

Libraries defined in configuration (`Opdsy:Libraries`) are shown as read-only. Libraries added in the interface are stored in `libraries.json` in the config directory, and changes to them, including organisation settings, apply straight away without a restart.

## Updates

The server can tell you when a new version is released. It asks the release feed (`Opdsy:Updates:FeedUrl`) only when an administrator opens the interface or presses Check now, at most once a day unless asked, and sends nothing but the request itself. A notice then shows the new version, the `docker pull` command and a link to the release notes.

Turn the check off on the Settings screen, or for the whole server with `Opdsy:Updates:Enabled=false`. When it is off, the server makes no outbound request at all. See [configuration](configuration.md#admin-interface-and-updates).

## Appearance, language and accessibility

- The OPDSy icon at the top left always leads to the dashboard, also in right-to-left languages.
- Dark and light themes use the OPDSy app's design tokens. Accent colours are picked so text on them has a contrast ratio of at least 4.5:1; the light theme uses black and white for the strongest contrast.
- The interface is translated into the OPDSy app's languages. Text that has not been translated yet is shown in English (UK). Arabic, Persian, Hebrew and Urdu use right-to-left layouts.
- Every screen works with a keyboard alone: a skip link leads past the navigation, focus is always visible, and tables that scroll sideways on narrow screens can be scrolled with the arrow keys.
- Layouts work from 320 pixels wide.

## API reference

The interface uses the admin API under `/api/admin`. Its OpenAPI document is at `/openapi/v1.json`, with a reference page at `/scalar`, both for signed-in administrators only. Set `Opdsy:ApiReference=false` to turn them off.

## Manual checks still pending

These checks need a person and have not been done yet:

- Scanning a library's QR code with the OPDSy app adds the catalogue.
- Screen reader passes with VoiceOver on macOS and iOS and NVDA on Windows.
