# 0033. Ratings and recommendations

- Status: Proposed

## Context

Books carried no rating, so readers could not tell which books are worth reading, and the web library home page offered nothing beyond recent and in progress books.

## Decision

- **Model.** A rating is a metadata field: a value from 0 to 5, an optional count of ratings and an optional source (at most 64 characters). It is stored on the publication in three nullable columns and can be edited, locked and rolled back like any other field. The server rejects values outside 0 to 5 and counts above 100 million.
- **Sources.** Files supply ratings where they have them: Calibre's `calibre:rating` in an EPUB's OPF (0 to 10, halved) and ComicInfo `CommunityRating`. Google Books, Open Library, Hardcover and Apple Books supply ratings online. Out of range provider values are dropped. A rating is low risk, so a suggestion scan applies a missing one without review when the match scores at least the automatic filling threshold; other fields still need approval.
- **Web library.** Cards and book pages show the rating as stars with a text equivalent, and browse can sort by rating, with unrated books last.
- **Recommendations.** `GET /api/library/recommendations` returns at most 6 books the signed-in reader has not started, from libraries they can read. Each book has one or more reasons: the next book in a series they have read, more from an author they have finished, or a high rating. Ratings are ranked with a Bayesian average (prior 3.5 over 10 votes) when a count is known, so a 5.0 from one vote does not beat a 4.3 from hundreds. At most one book per series and two per author are picked, and a small daily jitter rotates the shelf. Books with no reason are left out, and the shelf is hidden when nothing qualifies.
- **Toggle.** **Settings** > **Appearance** > **Recommendations** hides the shelf for that browser, and the client then skips the request.

## Consequences

- The migration only adds nullable columns, so existing data is unaffected.
- Many books have no online rating. They can still be recommended through series and author reasons.
- Recommendations use only the reader's own progress on the server; nothing is sent to a provider.
- Candidates are bounded (up to 200 from each of the three sources), so the query stays fast on large libraries.
