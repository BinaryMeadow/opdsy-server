# 0004. Sanitising HTML descriptions

- Status: Proposed
- Plan decision: D4

## Context

Descriptions extracted from EPUB and other files can contain arbitrary HTML that is later shown in the admin UI and in clients.

## Decision

Sanitise with HtmlSanitizer (Ganss.Xss, MIT) on ingest, using an allow list of formatting tags, and add it to spec 5.1.

## Consequences

One extra dependency to audit and keep current. Stored descriptions are always safe to render.
