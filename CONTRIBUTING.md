# Contributing

Thank you for your interest in OPDSy Server. This project follows the [Code of Conduct](CODE_OF_CONDUCT.md).

## Before you start

- Read the [specification](docs/specificationV2.md) and the [implementation plan](docs/implementation-plan.md). Every change should trace back to a requirement.
- For anything larger than a small fix, open an issue first so we can agree the approach.
- Report security problems privately; see [SECURITY.md](SECURITY.md).

## Workflow

1. Fork and create a branch from `main`.
2. Make small, focused commits using [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`).
3. Run `./verify.sh` (or `./verify.ps1` on Windows). It runs every check the project requires: formatting, analysers, build, tests with coverage, the conformance suite and documentation linting. Pull requests that do not pass it will not be merged.
4. Open a pull request using the template, and link the spec requirement it implements.

To run `verify.sh` automatically before every push:

```sh
git config core.hooksPath .githooks
```

## Standards

The rules are in specification sections 9.9 (code hygiene) and 9.10 (linting and static analysis). In short:

- Warnings are errors. Do not suppress an analyser rule without a scoped suppression and a written reason.
- Use British English in documentation, user-facing text and identifiers.
- Prefer clear names over comments. Comment only to explain why, never what.
- Every behaviour change comes with tests. OPDS output changes come with a conformance check.
- Record significant decisions in [`docs/adr/`](docs/adr/).
- Test fixtures must be redistributable and listed in `tests/fixtures/SOURCES.md`.

## Branding

Do not add or change files in `branding/opdsy/`. See [TRADEMARKS.md](TRADEMARKS.md).

## Licence of contributions

By contributing, you agree that your contributions are licensed under the [Apache License 2.0](LICENSE) (section 5).
