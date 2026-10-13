# 0006. Validating OPDS 1.2 Atom feeds

- Status: Proposed
- Plan decision: D6

## Context

OPDS 1.2 feeds should be validated against the RFC 4287 RELAX NG schema, and no .NET RELAX NG validator exists.

## Decision

Validate with jing, a Java RELAX NG validator, in a step of the conformance run. `build/atom-validate.cs` fetches the jing 20241231 jar from Maven Central and the text of RFC 4287 from the RFC Editor into the gitignored `tools/cache` folder, checks both against pinned SHA-256 hashes, extracts the compact schema from Appendix B and runs jing directly on it, so trang is not needed. Neither file is vendored (D11): jing is BSD-licensed and the RFC text is under the IETF Trust's terms. The conformance suite writes every Atom document it fetches to a dump folder with `--atom-dump`, and the step validates them all.

The step runs on the host's Java rather than in a container, and prints `SKIP` and succeeds when Java is not installed, so contributors without Java can still run the quality gate. Once the files are cached it works offline.

## Consequences

Validation needs a Java runtime on the machine running `verify.sh` or `verify.ps1`; without one the Atom schema check is skipped and only the conformance checks run. While the repository is private this runs locally (ADR 0009).
