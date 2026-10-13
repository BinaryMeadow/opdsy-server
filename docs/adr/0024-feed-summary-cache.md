# 0024. Feed summary cache

- Status: Proposed
- Plan tasks: 13.1

## Context

The first 50,000 publication load test (`docs/performance.md`) showed catalogue feeds at about 1.4 s p95 and search at about 1.7 s p95 at eight concurrent clients on an Apple M1 Pro, far from the spec 9.1 targets. Each feed request ran about twenty SQL statements: a full ordered id query for paging, a distinct format facet query, separate counts for every facet's "All" link and the read status counts. Most of that work depends only on the catalogue, which changes rarely, not on the page being read.

## Decision

- **Cache the expensive, catalogue-wide part of a feed.** A singleton `FeedSummaryCache` keeps, per feed, the full ordered list of publication ids, the format, language and series facets and the "All" count of the read status facet. Pages are cut from the cached id list, and only the page's publications, the read status counts and the sort facet are read for each request.
- **Key by catalogue version, not by time.** `CatalogueVersion` in `Opdsy.Server.Data` holds two counters. EF Core interceptors bump the catalogue counter after any command that writes a catalogue table, and again when the transaction commits, and bump the progress counter after writes to `ReadingProgress`. Writes to housekeeping tables (audit events, scans, settings, users, app passwords and page indexes) and scan updates that only record `LastSeenScanId` do not count. The cache key holds the catalogue counter, the visible library ids, the request origin and path, the feed title, the filters, the search query and the sort. Feeds that depend on reading progress (status filters, the "Recently read" sort and Continue reading) also include the user id and the progress counter.
- **Bounded memory.** Entries are sized by the number of ids, the cache holds at most two million units and entries expire after five minutes without use.
- Facet "All" counts reuse the feed total when the facet is not filtered, and read status counts are driven from the user's progress rows instead of the whole catalogue. Publication files for a page are loaded with a direct `PublicationId` lookup.

## Consequences

- Warm feed and search requests fall to tens of milliseconds at 50,000 publications. The first request for a feed after a catalogue change still runs the full queries.
- Every write must go through EF Core so the interceptors see it. Raw SQL through `ExecuteSqlRaw` is also seen; writes made with a separate SQLite connection would not be, and none exist.
- During a scan that changes publications, the catalogue counter changes often, so feeds are recomputed more often; scans that find no changes leave the cache intact.
