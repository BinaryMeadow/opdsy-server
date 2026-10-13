# 0002. Container user without PUID and PGID

- Status: Accepted
- Plan decision: D2

## Context

Many self-hosted images switch user at start-up from `PUID` and `PGID` variables. That needs a shell, and chiseled .NET images have none.

## Decision

Keep the chiseled runtime image. Run as the built-in non-root `app` user by default and document Docker's `user` option for operators who need a different UID (spec 10.3).

## Consequences

Smaller attack surface and image. Operators used to `PUID`/`PGID` need a short note in the install guide.
