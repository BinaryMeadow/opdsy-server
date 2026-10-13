# Acceptance review for 1.0

This review walks through every acceptance criterion in [section 12 of the specification](../specificationV2.md#12-acceptance-criteria) and records the evidence for each. It was carried out for phase 13.5 of the [implementation plan](../implementation-plan.md).

Each criterion is marked:

- **Met**: automated evidence or a recorded run shows the whole criterion holds.
- **Partial**: some of the criterion is proven, and the rest is listed under "Still needed".
- **Pending manual**: the criterion needs a person, a device or a reading app that the automated gate cannot run.

Evidence names refer to:

- .NET tests, as `Project: Class.Method`, run by `./verify.sh` in the "Tests with coverage" step;
- conformance checks, by the ids in the [conformance guide](../conformance.md), run by `./verify.sh` against a live server and again against a server restored from a backup;
- admin interface end-to-end tests in `web/admin/e2e`, run by `./verify.sh` in the "Admin UI end to end and accessibility" step;
- screenshots that the end-to-end run writes to `artifacts/admin-screenshots/` (git-ignored, regenerated on every run).

## Summary

| #   | Criterion                                                     | Result         |
| --- | ------------------------------------------------------------- | -------------- |
| 1   | Fresh Docker Compose install reaches a working library        | Met            |
| 2   | OPDSy app end to end with no server-specific code paths       | Pending manual |
| 3   | Progress in "Continue reading" and `pse:lastRead`; 409        | Partial        |
| 4   | KOReader, Thorium, Panels and Chunky browse and download      | Pending manual |
| 5   | Three organisation modes; managed move previewed and undone   | Met            |
| 6   | File changes reflected without losing progress                | Met            |
| 7   | Protected libraries reject requests; 401 carries the document | Met            |
| 8   | Section 9.1 performance targets on reference hardware         | Partial        |
| 9   | Conformance suite passes; documents validate against schemas  | Partial        |
| 10  | Admin interface passes axe with no serious or critical issues | Met            |
| 11  | Backup, restore, export and import round-trip                 | Met            |
| 12  | All section 11 documentation exists                           | Met            |

Tally: 7 Met, 3 Partial, 2 Pending manual.

## 1. Fresh install reaches the wizard and a working library

**Met.**

- Timed run from a clean copy of the repository, following only the README: 101 s from `docker compose up` to a working `/opds/v2` with an app password, with the Docker build cache warm; an uncached image build adds about 4 minutes on the development machine. Recorded in the [documentation checklist](documentation-checklist.md#timed-quick-start).
- End-to-end test `wizard.spec.ts`: "first run walks through the wizard and ends on a dashboard with a scanning library", with axe checks and screenshots of the wizard steps.
- `Opdsy.Server.Auth.Tests: SetupTests.Setup_creates_the_first_administrator_once`, `SetupTests.Concurrent_setup_requests_create_exactly_one_administrator`, `SetupTests.Setup_over_plain_http_is_refused_unless_local_http_is_allowed`.

## 2. OPDSy app end to end

**Pending manual.** The app changes in specification section 6 live in the OPDSy app repository and are tracked in the [app track](../implementation-plan.md#opdsy-app-track-parallel). The server side of each step is covered automatically:

- QR code: `libraries.spec.ts`, "a library shows both OPDS addresses with copy buttons and a QR code".
- Authentication document: conformance `auth.document`, `auth.challenge`, `auth.root-link`.
- Browse and search: `opds2.root.feed`, `opds2.pagination`, `opds2.search`, `opds2.facets`, `opds2.groups`, `opds2.crawl`.
- Downloads of every supported format: `opds2.formats`, `opds2.acquisition`, `opds2.download.range`.
- Comics from DiViNa manifests: `divina.manifest`, `divina.pages`.
- Audiobooks with chapters: `audiobook.manifest`, `audiobook.tracks`, `audiobook.package`.

Still needed: an Android emulator or device run of the OPDSy app build with items A1 to A15 against this server, following the steps in the [reading apps guide](../clients.md#opdsy), recording the app version and each step's result. Phase 13.2 owns this run.

## 3. Progression, "Continue reading", `pse:lastRead` and 409

**Partial.** The server behaviour is proven; the OPDSy app half is not.

- Conformance `progression.round-trip`, `progression.invalid`, `progression.stale` (a stale write gets `409`), and `opds12.pse`.
- `Opdsy.Server.Opds.Tests: ProgressionTests.Put_creates_then_updates_and_get_returns_the_stored_document`, `ProgressionTests.Older_writes_are_rejected_and_equal_timestamps_are_accepted`, `ProgressionTests.Continue_reading_lists_the_most_recent_first_and_is_bounded`, `ProgressionTests.Finished_books_are_flagged_and_leave_continue_reading`, `ProgressionTests.Concurrent_writes_keep_the_newest_document`.
- `Opdsy.Server.Opds.Tests: AtomPseTests.Last_read_comes_from_the_signed_in_users_progression`.

Still needed: progress saved from the OPDSy app itself (app item A3), seen in "Continue reading" and in a PSE client's resume offer. Part of the phase 13.2 run.

## 4. KOReader, Thorium, Panels and Chunky

**Pending manual.** None of these apps can run in the automated gate. The OPDS 1.2 and 2.0 feeds they use pass `opds12.crawl`, `opds12.pagination`, `opds12.opensearch`, `opds12.facets`, `opds12.pse`, `opds2.crawl` and the RELAX NG validation step, but no app has been tried.

Still needed: the [manual client check](../conformance.md#manual-client-check-milestone-m3) for KOReader and Thorium, plus the same browse, search and download steps in Panels and Chunky on iPadOS, with app versions and results recorded in the conformance guide. The [reading apps guide](../clients.md) marks every app as untested until then. Phase 13.2 owns this run.

## 5. Organisation modes, preview and undo

**Met.**

- Filesystem mode: `Opdsy.Server.Library.Tests: OrganisationFolderTests.Filesystem_mode_indexes_the_directory_tree`, `OrganisationFolderTests.Moving_a_file_on_disk_updates_its_folder_on_rescan`, `OrganisationFolderTests.Read_only_libraries_are_scanned_and_indexed_without_any_writes`.
- Managed mode: `OrganisationFolderTests.Managed_mode_derives_the_hierarchy_from_the_template_without_moving_files`, `OrganisationFolderTests.Metadata_overrides_move_publications_between_template_folders`.
- Hybrid mode: `OrganisationFolderTests.Hybrid_preview_equals_the_applied_result`.
- Preview and undo of a managed move: `Opdsy.Server.Library.Tests: ImportTests.Preview_moves_nothing_and_confirm_moves_every_planned_file`, `ImportTests.Undo_restores_every_file_byte_for_byte_and_prunes_empty_folders`, `ImportTests.An_interrupted_undo_is_recovered_and_can_be_finished`; `Opdsy.Server.Host.Tests: OrganisationEndpointTests.Administrators_can_preview_confirm_and_undo_an_import`.
- In the admin interface: `organisation.spec.ts`, "an import can be previewed, confirmed and undone" and "organisation settings apply without a restart and update the preview".
- Conformance `folders.tree`.

## 6. Adding, renaming, moving and deleting files

**Met.**

- Adding: `Opdsy.Server.Library.Tests: LibraryWatcherTests.Raises_a_debounced_change_for_a_new_file`.
- Renaming and moving keep identity: `FileIdentityTests.Rename_and_move_keep_identity_but_edits_do_not`, `MissingFileTests.Missing_file_that_reappears_elsewhere_is_a_move`.
- Progress survives a rename and a move: `MissingFileTests.Renamed_and_moved_books_keep_their_reading_progress` (added in this phase).
- Deleting: `MissingFileTests.Deleted_file_is_marked_unavailable_then_purged_after_grace_period`, and `scans.spec.ts`, "a scan reports deleted files as missing and unreadable files as not indexed".
- Feeds reflect changes through the catalogue modified time used for `ETag` and `Last-Modified`: conformance `opds2.feed.conditional`.

## 7. Unauthenticated and unauthorised requests

**Met.**

- `Opdsy.Server.Auth.Tests: AuthenticationTests.Missing_credentials_get_the_authentication_document_challenge`, `AuthenticationTests.Wrong_credentials_are_challenged_and_audited`, `AuthenticationTests.Credentials_in_the_query_string_path_or_userinfo_never_authenticate`, `AuthenticationTests.Readers_are_forbidden_from_admin_endpoints`.
- `Opdsy.Server.Opds.Tests: AccessTests.A_challenge_outcome_stops_every_route`, `AccessTests.Resources_in_other_libraries_are_denied`, `AccessTests.Forbidden_responses_are_problem_details`, `AccessTests.Navigation_and_counts_only_include_permitted_libraries`.
- Conformance `auth.challenge` (every 401 carries the authentication document, a `Link` header and a `WWW-Authenticate` challenge), `auth.document`, `auth.root-link`, `auth.url-credentials`.
- `users.spec.ts`, "readers can be created, restricted per library and given revocable app passwords".

## 8. Performance on reference hardware

**Partial.** The latency targets are met on the development machine with a large margin, but the reference hardware runs have not been done, and the idle memory target is not met. Details and the exact commands for the pending runs are in [performance](../performance.md).

| 9.1 target                                    | Result                                                                                                                                                                                                                                                                                 |
| --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1. Feed page p95, 50,000 publications         | Pending manual on the Pi 5 and on x86. On an M1 Pro with 8 virtual users: 66 ms native and 93 ms in the arm64 container (target 300 ms on the Pi, 100 ms on x86). [Results](../performance.md#latency).                                                                                |
| 2. Search p95, 50,000 publications            | Pending manual on the Pi 5. On the M1 Pro: 65 ms native and 89 ms in the container (target 500 ms).                                                                                                                                                                                    |
| 3. Idle under 150 MB resident                 | **Not met.** In the arm64 container, idle resident memory is about 175 MB with the 73-publication sample library and about 245 MB after a 50,000-publication scan, of which about 90 MB is mapped runtime and library code. [Memory](../performance.md#memory-and-garbage-collection). |
| 4. `ETag`, `Last-Modified`, `304`, `If-Range` | Met: conformance `opds2.feed.conditional`, `opds2.download.conditional`, `opds2.download.range`, `divina.pages`; `Opdsy.Server.Opds.Tests: FeedBehaviourTests.Feeds_carry_validators_and_return_304`, `ResourceTests.Download_returns_304_for_matching_validators`.                    |
| 5. Thumbnail cache with a size limit          | Met: `Opdsy.Server.Library.Tests: ImageCacheTests.Least_recently_used_entries_are_evicted_over_the_limit`, `ImageCacheTests.Index_is_rebuilt_from_disk_keeping_access_order`; setting `Opdsy:Cache:SizeLimitMegabytes` in the [configuration reference](../configuration.md).          |
| 6. Targets hold during a scan                 | Partial: during a rescan of 50,000 unchanged files on the M1 Pro, browse p95 was 102 ms and search p95 280 ms, inside the Pi targets; a scan that adds many books has not been measured, and nor has any scan on the Pi. [During a scan](../performance.md#during-a-scan).             |

Still needed: the Raspberry Pi 5 and x86 runs described in [pending runs](../performance.md#pending-runs-on-the-reference-hardware), including a measurement during a scan that adds books, and either a change that brings idle memory under 150 MB or a decision to revise target 3 (for example to count private memory, which is about 40 MB idle with a small library).

## 9. Conformance suite and schema validation

**Partial.** Everything the criterion asks for runs and passes, but in `./verify.sh` rather than in CI.

- `./verify.sh` step "Conformance suite against a local server" runs all 38 checks in the [conformance guide](../conformance.md) and fails on any failure; the step "Restore the backup into a fresh instance and rerun the conformance suite" runs them again.
- Schema validation: `opds2.crawl` validates every reachable OPDS 2.0 feed and publication against the pinned OPDS and Readium schemas; `auth.document` validates the authentication document; `progression.round-trip` validates the progression document; `suite.schemas.self-test` proves the validator rejects invalid documents.
- OPDS 1.2: the step "OPDS 1.2 Atom against the RFC 4287 RELAX NG schema" validates every dumped Atom document with jing. It prints `SKIP` when Java is missing.

Still needed: the criterion says "in CI". [ADR 0009](../adr/0009-no-ci-while-private.md) defers GitHub Actions while the repository is private, so `./verify.sh` is the gate. Running the suite in a workflow once the repository is public turns this into Met.

## 10. Accessibility of the admin interface

**Met.** Every end-to-end test calls `expectAccessible` in `web/admin/e2e/support.ts`, which runs axe with the WCAG 2.0, 2.1 and 2.2 A and AA rule sets and fails on any `serious` or `critical` violation. `screens.spec.ts` covers every screen in light and dark themes, left-to-right and right-to-left, at 320 and 1280 pixels, with screenshots such as `artifacts/admin-screenshots/dashboard-light-ltr-320.png`. Keyboard use is covered by `shell.spec.ts`.

The manual screen reader passes listed in the [admin guide](../admin.md#manual-checks-still-pending) are good practice beyond this criterion and are still to do.

## 11. Backup, restore, export and import

**Met.**

- Backup and restore: `Opdsy.Server.Host.Tests: OperationsTests.A_restored_backup_boots_a_fresh_instance_with_the_same_users_and_books`, `OperationsTests.Administrators_can_list_create_and_download_backups`; `Opdsy.Server.Data.Tests: DatabaseBackupTests.A_backup_taken_while_the_database_is_written_is_consistent`, `DatabaseBackupTests.Restoring_replaces_the_database_and_keeps_the_previous_one`.
- `./verify.sh` creates a backup through the admin API while the server runs, restores it with the `restore` command into a fresh instance, and reruns the whole conformance suite against it.
- Export and import: `Opdsy.Server.Host.Tests: TransferTests.An_export_round_trips_into_a_fresh_server_and_unmatched_items_wait_for_a_scan`, `TransferTests.Hostile_or_invalid_archives_are_rejected_without_changes`.
- In the admin interface: `data.spec.ts`, "an administrator backs up, exports and imports data".

## 12. Documentation

**Met.** The [documentation checklist](documentation-checklist.md) maps every section 11 item to its file.

## Not covered by this review

- Phase 13.2 (interoperability with real reading apps) and 13.3 (the security review) are separate tasks with their own records.
- Phase 13.6 (tagging and publishing images) has not happened, so nothing here was run against a published image.
