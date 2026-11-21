# 0028. Online metadata

- Status: Proposed
- Plan tasks: 14.5 to 14.7

## Context

Embedded metadata is often thin or wrong: comics carry little, audiobooks have no ISBN, and many EPUBs lack descriptions, series or covers. Administrators want to look a book up online, compare what they find and keep only what they choose. The first release kept the server offline apart from the update check (spec 13.1.8), so adding lookups must not change that for anyone who does not ask for it, must not let a request reach an arbitrary host, and must never overwrite an administrator's own edits.

## Decision

- **Six providers, APIs only.** Open Library, Google Books, ComicVine, Apple Books (iTunes Search API), Audnexus and Hardcover, each called through its documented public API. Nothing is scraped from web pages. Each provider declares its media types (book, comic, audiobook), whether it supports ISBN, ASIN, title and author search, covers and author details, whether it needs an API key, its API and image hosts, a minimum request interval and its attribution and terms. ComicVine and Hardcover need a key; Google Books takes an optional one.
- **Off by default, twice.** Nothing is sent until an administrator turns online metadata on and enables at least one provider. `Opdsy:Metadata:AllowOnline=false` blocks it for the whole server, whatever the database says. Every request goes through one client that accepts only HTTPS on port 443 to the provider's own hosts, never follows a redirect elsewhere, and refuses IP literals and user information in URLs.
- **Matching.** ISBNs are normalised (hyphens and spaces removed, ISBN-10 converted to ISBN-13) and checksums validated, so a bad ISBN is never sent. Lookups go by ISBN first, by ASIN for audiobooks, then by title and author. Each candidate gets a score from 0 to 1 built from normalised title similarity, author overlap, publication year, series and number, and media type, with a strong boost for an identifier match. Candidates that several providers agree on (same ISBN or same normalised title and author) gain a small boost. The breakdown is returned with the score.
- **Limits and caching.** Each provider is throttled to its minimum interval. Requests time out (`Opdsy:Metadata:RequestTimeout`), JSON is capped at 4 MB and images at 10 MB, and `429` and `5xx` answers are retried twice with backoff that honours `Retry-After`. Successful answers and `404`s are cached in memory and in a `MetadataCache` table for `Opdsy:Metadata:CacheDuration` (`404`s for at most a day), so the same lookup never reaches the network twice. Cache keys never contain API keys.
- **Secrets.** API keys come from configuration (`Opdsy:Metadata:Providers:{id}:ApiKey`) or the admin settings, configuration first. Keys are stored in the `Settings` table, are never returned (only `apiKeySet`, a hint of the last four characters and the source), and never appear in logs, audit entries or cache keys.
- **Applying is an edit.** A candidate is applied through the existing metadata override service, so every apply is one entry in the edit history, attributed to the administrator or to `auto-fill`, and can be rolled back like a manual edit. Covers go through the existing cover pipeline: the image host must be one of the provider's image hosts, the content type must be an image and the bytes must decode.
- **Field locks.** A new `MetadataFieldLocks` table holds per-publication, per-field locks. Applying a candidate never changes a locked field. Manual edits in the admin interface are not blocked by a lock.
- **Field preferences.** For each field (title, subtitle, authors, description, publisher, published, language, series, tags, cover) the administrator sets a provider order, with defaults that favour Google Books for descriptions and Open Library for covers. Automatic fills take each field from the first provider in that order whose candidate scores above the threshold.
- **Automatic fill.** Off by default. When on, publications added by a scan are queued and filled in a single background worker, one at a time, taking only fields that are empty and not overridden or locked, from candidates scoring at least the threshold (default 0.85, minimum 0.5). Administrators can also queue up to 500 publications as a job, either filling empty fields or preferring provider values over extracted ones; jobs are kept in memory, the last 50 are listed and progress is polled.
- **Authors.** Contributors gain a biography, a photo, the source and the time of the last refresh, fetched from Open Library or Audnexus on request. Photos are decoded, resized to 512 pixels wide and stored in an `authors` directory in the config directory. OPDS feeds do not change in this release.
- **Import review.** For a pending import in a managed library, the admin API returns the best match and its score for each file when online metadata is on.
- **Clean room.** The implementation is written from the providers' public API documentation. No code from other projects is copied or translated.

## Consequences

- With the defaults the server still makes no outbound request apart from the update check, and the spec's no-telemetry rule is unchanged: lookups carry the book's title, authors and identifiers and a `User-Agent` naming the server, nothing about users.
- Administrators who enable a provider accept its terms and show its attribution; the admin interface lists both for each provider. ComicVine data is for non-commercial use only.
- Keys are stored in plain text in the database, like other settings. Anyone who can read the database file can read them; keeping keys in configuration or Docker secrets avoids this.
- Rolling back an apply restores the metadata recorded by the previous edit; covers are not part of metadata history, so a replaced cover stays until it is changed again or the publication is rescanned with a new embedded cover.
- Jobs are lost on restart. Automatic fill picks up only books added after it is turned on.
- Provider APIs change without notice. Parsers ignore unknown fields and treat missing ones as empty, and the tests use recorded responses, so a change shows up as fewer matches rather than errors.
