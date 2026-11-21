# 0022. Admin interface architecture

- Status: Proposed
- Plan tasks: 11.1 to 11.12

## Context

Spec 7.8 and 8 require a responsive web admin interface for setup, configuration and monitoring. It must share the OPDSy app's look (design tokens, accent presets, the OPDSy icon fixed at the top left), meet WCAG 2.1 AA from 320 pixels wide in every supported language including right-to-left ones, and work on a home server with no extra services. The API behind it handles accounts and moves files, so it must resist cross-site request forgery, script injection, clickjacking and session theft (spec 9.2.7). Book metadata is untrusted. Until now, the admin API was used with Basic authentication only.

## Decision

- **A single page application served by the server.** The interface lives in `web/admin` and is built with Vite, React 19 and strict TypeScript, using TanStack Query for server state, Zustand for local preferences, React Router for routes and i18next for text. The build output in `web/admin/dist` is copied into the host's `wwwroot/admin` and served at `/admin`, with hashed assets cached for a year and `index.html` returned, uncached, for any other path under `/admin`. The container image builds it in a Node stage. There is no server-side rendering and no separate web server.
- **Cookie sessions for the browser, antiforgery for every change.** Administrators sign in at `/api/session` and get an `HttpOnly`, `SameSite=Strict` cookie, `Secure` over HTTPS, honouring `AllowInsecureLocalHttp` for local networks. The cookie is accepted only on `/api`, `/openapi` and `/scalar` without an `Authorization` header, never on OPDS feeds, and every request revalidates the account and a stamp of its password hash. Every state-changing `/api` request, cookie or Basic, needs the token from `/api/antiforgery` in `X-CSRF-TOKEN`.
- **A strict content security policy.** `/admin` allows scripts, styles, fonts and connections from the server only, with no inline scripts or styles; images may also be `data:` or `blob:` URLs. Lint rules forbid inline `style` props and hard-coded colours outside the token file. The Scalar reference page is the only exception, with a per-response nonce and inline styles, and can be turned off. Other responses get a deny-by-default policy, and all get `nosniff`, `DENY` framing, `no-referrer` and a restrictive permissions policy.
- **Admin module in the API.** Endpoints for libraries, scans, files, publications, metadata edit history, covers, health, settings, logs and updates live in `Opdsy.Server.Admin`; accounts, access and imports stay where they were. Libraries created in the interface are stored in `libraries.json` and applied without a restart; libraries from configuration are read-only. OpenAPI describes the API for administrators.
- **Design tokens from the app.** Colours, spacing and type are CSS custom properties in one token file, copied from the OPDSy app. Each accent preset picks black or white text by contrast ratio, and a unit test asserts every preset reaches 4.5:1. Themes follow the system unless the administrator chooses one.
- **Icons drawn in code, in the app's style.** Icons are inline SVG React components in `web/admin/src/components/Icon.tsx`, ported from the OPDSy app's icon set and extended in the same 24 pixel, round stroke style. They use `currentColor`, are hidden from assistive technology and add no dependency or network request. A unit test renders every icon name.
- **Languages.** The interface ships the OPDSy app's locales, with English (UK) as the source and fallback. Right-to-left languages switch `dir` on the document and use logical CSS properties; the OPDSy icon stays at the top left in every direction.
- **No new runtime dependencies for small features.** The QR code for a library's address is drawn by a small TypeScript encoder, tested by decoding its output in a unit test. It holds the address only, never credentials.
- **The update notice is opt-out and quiet.** It reads one release feed, at most once per check interval and only when an administrator asks or opens the interface, and makes no outbound request when turned off in configuration or settings.
- **Tested in the quality gate.** `verify.sh` and `verify.ps1` run the interface's lint (ESLint, Stylelint, Prettier, fallow), type check, Vitest unit tests and build, then Playwright end to end tests against the published server with axe checks on every screen, in both themes and directions, at widths from 320 pixels.

## Consequences

- The server stays a single process and container; administrators need only a browser.
- Building the server from source now needs Node 22 as well as the .NET SDK. The quality gate checks the Node version.
- Scripts using the admin API must fetch an antiforgery token before changing anything, even with Basic authentication.
- The interface depends on a set of npm packages that need the same audit and update care as NuGet packages; the lockfile is committed and versions are pinned.
- Translations other than English (UK) are partial, and untranslated text appears in English, which right-to-left layouts show with plain-text bidirectional rules.
- Screen reader passes with VoiceOver and NVDA, and scanning the QR code with the OPDSy app, are manual checks still to be done.
