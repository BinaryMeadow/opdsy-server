# Architecture decision records

Decisions D1 to D11 from the [implementation plan](../implementation-plan.md), one record each, followed by decisions made during the build.

| ADR                                         | Decision                                            | Status     |
| ------------------------------------------- | --------------------------------------------------- | ---------- |
| [0001](0001-licence.md)                     | Apache 2.0 licence                                  | Accepted   |
| [0002](0002-container-user.md)              | Container user without PUID and PGID                | Accepted   |
| [0003](0003-globalisation.md)               | Globalisation and time zones in the image           | Proposed   |
| [0004](0004-html-sanitising.md)             | Sanitising HTML descriptions                        | Proposed   |
| [0005](0005-mobi-metadata.md)               | MOBI and AZW3 metadata                              | Proposed   |
| [0006](0006-atom-validation.md)             | Validating OPDS 1.2 Atom feeds                      | Proposed   |
| [0007](0007-load-testing.md)                | Load testing tool                                   | Proposed   |
| [0008](0008-branding.md)                    | Branding in a public repository                     | Accepted   |
| [0009](0009-no-ci-while-private.md)         | No GitHub Actions while private                     | Superseded |
| [0010](0010-json-schema-validator.md)       | JSON Schema validator                               | Accepted   |
| [0011](0011-schema-pinning.md)              | Fetching the OPDS JSON Schemas by pinned commit     | Accepted   |
| [0012](0012-library-scanning.md)            | Library scanning safety and file identity           | Proposed   |
| [0013](0013-opds-catalogue.md)              | OPDS 2.0 catalogue design                           | Proposed   |
| [0014](0014-authentication-and-access.md)   | Authentication, access control and transport policy | Proposed   |
| [0015](0015-reading-more-formats.md)        | Reading more formats safely                         | Proposed   |
| [0016](0016-search-and-facets.md)           | Search, facets and shelves                          | Proposed   |
| [0017](0017-comic-page-streaming.md)        | Comic page streaming                                | Proposed   |
| [0018](0018-audiobooks.md)                  | Audiobooks                                          | Proposed   |
| [0019](0019-reading-progress.md)            | Reading progress                                    | Proposed   |
| [0020](0020-opds-1-2-compatibility.md)      | OPDS 1.2 compatibility layer                        | Proposed   |
| [0021](0021-library-organisation.md)        | Library organisation modes and journalled imports   | Proposed   |
| [0022](0022-admin-ui.md)                    | Admin interface architecture                        | Proposed   |
| [0023](0023-backup-export-metrics.md)       | Backups, data transfer, readiness and metrics       | Proposed   |
| [0024](0024-feed-summary-cache.md)          | Feed summary cache                                  | Proposed   |
| [0025](0025-collections.md)                 | Collections                                         | Superseded |
| [0026](0026-uploads.md)                     | Uploads                                             | Proposed   |
| [0027](0027-duplicate-detection.md)         | Duplicate detection                                 | Proposed   |
| [0028](0028-online-metadata.md)             | Online metadata                                     | Proposed   |
| [0029](0029-web-library.md)                 | Web library and readers                             | Proposed   |
| [0030](0030-epub-resource-sandbox.md)       | EPUB resource sandbox                               | Proposed   |
| [0031](0031-favourites.md)                  | Favourites                                          | Proposed   |
| [0032](0032-annotations.md)                 | Highlights and notes                                | Proposed   |
| [0033](0033-ratings-and-recommendations.md) | Ratings and recommendations                         | Proposed   |
| [0034](0034-public-repository-checks.md)    | Checks and scanning for the public repository       | Accepted   |
| [0035](0035-user-collections.md)            | Collections belong to users                         | Proposed   |

Proposed records await the maintainer's confirmation before the tasks that depend on them start.
