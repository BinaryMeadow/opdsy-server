# 0029. Web library and readers

- Status: Proposed
- Plan tasks: 14.8, 14.9, 14.10

## Context

Version 1 left the browser reader out of scope (spec §3.2): readers used an OPDS app and only administrators could sign in to the web. Many users want to look through their books and read a chapter on a computer without installing anything, and positions must stay in step with the OPDSy app. The server must stay small enough for a Raspberry Pi, take no new dependencies, and keep the security model of the admin interface. Some operators want a server that only speaks OPDS.

## Decision

- **One application, two areas.** The web library is a second area of the existing admin single page application, under `/library`, sharing its design system, translations and build. Administrators switch between `/library` and `/admin` from the shell. No new package is added.
- **Readers can sign in to the web.** `POST /api/session` accepts readers as well as administrators, with the same cookie, antiforgery, HTTPS, lockout and rate limits. The session carries the reader role, and every request checks that the account is enabled, has the same role and password, and, for readers, that the web library is on. `/api/admin` and `/admin` stay administrator only. App passwords still cannot start a web session.
- **A read-only API under `/api/library`.** It uses the same catalogue scope and library access filter as the OPDS feeds, so a reader sees exactly the publications their OPDS catalogue shows, and anything else is `404`. Listings use offset paging with `take` capped at 100, filters by library, format, author, series, tag, language, read status and collection, and sorting by title, author, dates and series order. Covers, downloads and pages reuse the OPDS resource handlers and their caching headers.
- **One store for reading progress.** `GET` and `PUT /api/library/publications/{id}/progression` call the same handlers as the OPDS progression endpoint (ADR 0019), with the same document, conflict and clock skew rules, so positions written by the browser and by the app are interchangeable.
- **Readers without dependencies.** Comics use the page list and pages behind the DiViNa manifest; PDF uses the browser's own viewer through an inline response; audiobooks use HTML5 audio and the Media Session API; EPUB uses the server's own EPUB parser and a resource endpoint (ADR 0030). Each reader saves its position about a second after it stops changing and when the page is hidden.
- **Headless mode.** `Opdsy:WebLibrary:Enabled` (default `true`) and an administrator setting stored in the `Settings` table turn the web library off. When either is off, `/library` and `/api/library` answer `404`, readers cannot sign in to the web and existing reader sessions end. Configuration wins: when it says `false`, the setting cannot turn the library back on. The admin interface and OPDS are unaffected.
- **Bulk actions in the browser.** The table view lets administrators add the selected books to a collection, remove them, and export them, or every book that matches the filters, as CSV. The CSV is built in the browser from the API the page already uses, with formula characters escaped. The bulk bar takes further actions, such as metadata edits, later.

## Consequences

- No new process, dependency or database table; the only persisted state is one row in `Settings`.
- The web library is static files and stateless endpoints, so turning it off saves little memory. Its value is a smaller surface for operators who only want OPDS.
- The browser PDF viewer does not report its page, so PDF progress is only as precise as the reader's own page box. The EPUB reader is deliberately simple: one chapter at a time in a scrolling view, no pagination, no annotations and no scripted content.
- Offset paging gets slower deep into very large result sets; the cap of 100 a page and the existing indexes keep it within the performance budget for the libraries the spec targets.
