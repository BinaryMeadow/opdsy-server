# 0009. No GitHub Actions while private

- Status: Superseded by [0034](0034-public-repository-checks.md)
- Plan decision: D9

## Context

GitHub Actions minutes are limited while the repository is private.

## Decision

Add no workflow files while private. `./verify.sh` (or `verify.ps1`) is the gate, run before every push through `.githooks/pre-push`. Release images are built locally (spec 13.2). Dependabot stays enabled because it does not use Actions minutes.

## Consequences

Workflows mirroring `verify.sh` are added when the repository goes public. One exception was made before then: `docker-latest.yml` builds and publishes the container image to GHCR on pushes to `main`; `verify.sh` remains the gate for changes.
