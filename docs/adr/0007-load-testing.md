# 0007. Load testing tool

- Status: Proposed (revised in phase 13 to replace k6)
- Plan decision: D7

## Context

Performance targets in spec 9.1 need repeatable load tests against a realistic catalogue. The plan proposed k6 with TypeScript scripts. k6 is a separate binary that is not on the approved tool list, and installing it would add a tool outside the .NET and Node toolchains the repository already needs.

## Decision

Use a small load generator written as a C# file-based app, `build/load-test.cs`, with `HttpClient` and no extra packages. `build/perf.sh` generates a synthetic library with `build/sample-library.cs --bulk`, publishes and starts the server, waits for the first scan, runs the load scenarios and records memory. The scenarios match the ones planned for k6: catalogue browse, search, facets, publication, cover, page streaming, download and progression `PUT`. The tool reports p50, p95 and p99 latency, request rate and error rate per scenario, as Markdown and optionally JSON.

k6 remains an optional alternative for anyone who already has it; nothing in the repository depends on it.

## Consequences

- Load tests run with only the .NET SDK, on any machine that can build the server, including a Raspberry Pi 5.
- The load test is not part of `./verify.sh` because a realistic run takes many minutes.
- The tool is simpler than k6: it has fixed scenario weights and no ramping stages. That is enough for the spec targets, which are expressed as p95 latencies at a steady load.
- Method and results are in `docs/performance.md`.
