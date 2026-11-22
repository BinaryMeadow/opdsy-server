# 0030. EPUB resource sandbox

- Status: Proposed
- Plan tasks: 14.9

## Context

The web EPUB reader (ADR 0029) shows chapters from books the server did not write. An EPUB is a ZIP of XHTML, CSS, images and fonts that may contain scripts, forms, remote references and hostile archive entries. The admin interface has a strict content security policy and never renders HTML from metadata. The reader must not weaken that, and it must not add a dependency.

## Decision

- **Serve resources from inside the archive.** `GET /api/library/publications/{id}/epub/{path}` returns one entry of the book's EPUB, after the usual library access check. The spine, manifest and table of contents come from the server's existing EPUB parser, through `GET /api/library/publications/{id}/epub`.
- **Path safety.** The entry path is matched exactly against the archive's entries and never touches the file system. Paths that start with `/`, contain `\`, `:` or a null character, have an empty, `.` or `..` segment, or point into `META-INF/` are refused with `404`, as is anything not in the archive. The archive is checked with the scanner's EPUB validation, remembered per file path, size and modification time so later requests for the same unchanged file skip it, and every entry with `ArchiveGuard` and its limits on size and compression ratio, and the read is capped, so a crafted file cannot exhaust memory.
- **Content types from the manifest.** The media type comes from the package manifest, or from the file extension when the manifest leaves it out, and must be on a short allow list of XHTML, HTML, CSS, image, font, audio and MP4 video types; anything else, including scripts, is `404`. Responses carry `X-Content-Type-Options: nosniff`.
- **A sandbox for every resource.** Each resource response has its own content security policy: `default-src 'none'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self'; media-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'self'; sandbox allow-same-origin`. No script can run, nothing can be loaded from another origin and no form can be sent. The response may only be framed by the server itself (`X-Frame-Options: SAMEORIGIN`); every other response keeps `DENY`.
- **A sandboxed frame.** The reader shows a chapter in an `iframe` with `sandbox="allow-same-origin"` and without `allow-scripts`. Same origin lets the reader page measure the chapter, set the font size and theme with an injected style sheet and follow internal links; the missing `allow-scripts` and the response policy stop the book's own code.
- **PDF inline.** The PDF reader uses an inline response for the browser's viewer with a policy that allows only the PDF itself to be framed by the server.

## Consequences

- EPUBs that need scripts, such as some fixed layout or interactive books, show their static content only.
- Remote fonts and images in a book are not loaded, so some books look plainer than in a full reading system.
- The reader page can reach into the frame because it shares the origin. This is safe only while the frame never runs scripts, which the sandbox and the policy both enforce; the policy must not be relaxed to allow scripts while `allow-same-origin` is set.
