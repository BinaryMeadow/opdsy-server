# 0008. Branding in a public repository

- Status: Accepted
- Plan decision: D8

## Context

Forks must not present themselves as OPDSy or BinaryMeadow (spec 13.1.10).

## Decision

Keep brand assets in `branding/opdsy/` under an all rights reserved notice, outside the code licence. Builds default to a neutral placeholder set in `branding/placeholder/`, and official builds opt in with `-p:OpdsyBranding=opdsy`. `TRADEMARKS.md` sets out the policy.

## Consequences

`verify.sh` checks that a placeholder build contains no OPDSy assets.
