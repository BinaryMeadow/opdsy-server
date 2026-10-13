# 0011. Fetching the OPDS JSON Schemas by pinned commit

- Status: Accepted
- Plan decision: D11

## Context

The OPDS schema repositories carry no licence, so committing copies of them is not clearly permitted. The Readium schemas are BSD-3 but are kept alongside for consistency.

## Decision

Do not vendor the schemas. `tests/Opdsy.Conformance/Schemas/schemas.lock.json` pins each source repository by commit and lists a SHA-256 per file. The suite downloads them into a git-ignored cache and refuses any file whose hash differs.

## Consequences

The first conformance run needs network access. Updating the schemas is a deliberate change to the lock file.
