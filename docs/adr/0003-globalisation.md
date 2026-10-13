# 0003. Globalisation and time zones in the image

- Status: Proposed
- Plan decision: D3

## Context

Culture-aware sorting of titles and authors needs ICU, and honouring `TZ` needs tzdata. The plain chiseled image has neither.

## Decision

Use the `noble-chiseled-extra` runtime variant, which includes ICU and tzdata, and amend spec 5.3.

## Consequences

A slightly larger image (about 210 MB in total today). Invariant globalisation mode is not used.
