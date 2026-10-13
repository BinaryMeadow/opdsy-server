# 0005. MOBI and AZW3 metadata

- Status: Proposed
- Plan decision: D5

## Context

There is no maintained .NET library for MOBI or AZW3 metadata.

## Decision

Write a small reader for the PalmDB and EXTH headers, covering title, authors, publisher, language, identifiers and the cover offset.

## Consequences

Code we own and must test with fixtures. No DRM handling and no content extraction.
