# 0034. Checks and scanning for the public repository

- Status: Accepted
- Supersedes: [0009](0009-no-ci-while-private.md)
- Plan task: 12.8

## Context

[ADR 0009](0009-no-ci-while-private.md) kept GitHub Actions out of the repository while it was private, with `./verify.sh` as the only gate. Once the repository is public, Actions minutes are free and changes arrive from people who do not run `verify.sh`, so the gate has to run on GitHub too.

## Decision

- **CI.** `.github/workflows/ci.yml` runs `./verify.sh` on every pull request and push to `main`, with the .NET SDK from `global.json`, Node.js 26 and Java 21 for the Atom schema check. Its single job, `verify`, is the required check. Test results are uploaded when it fails.
- **CodeQL.** `.github/workflows/codeql.yml` analyses C#, TypeScript and the workflows themselves on pull requests, pushes to `main` and weekly, with the `security-and-quality` queries. It only runs once the repository is public, because code scanning is not available to it before then.
- **Image scanning.** `docker-latest.yml` scans each published image with Trivy for fixable HIGH and CRITICAL vulnerabilities, fails the run when it finds any and uploads the results to code scanning once the repository is public. Trivy runs from its official container image pinned by digest rather than through its GitHub Action, whose tags were rewritten in a 2026 supply-chain attack. Images already carry an SBOM and maximum provenance.
- **Branch ruleset.** The "Protect main" ruleset blocks deleting and force-pushing `main` and requires a pull request with `verify` passing. Repository administrators can bypass it, so the maintainer can still push releases straight to `main`.
- **Dependencies.** Dependabot security updates are on, and Dependabot version updates cover the root tooling, `web/admin`, NuGet, the Dockerfile and the .NET SDK (minor and patch only, staying on the LTS release).
- Every third-party action is pinned to a full commit SHA with its version in a comment.

## Consequences

- Pull requests show the same checks as `./verify.sh`; the local pre-push hook stays as a faster first check.
- Pull requests opened before `ci.yml` reached `main` never report `verify` and need rebasing or an administrator to merge them.
- A Trivy finding fails the image workflow after the image is pushed, so it flags the problem rather than stopping the release.
