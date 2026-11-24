# Adding the server to reading apps

OPDSy Server works with any app that reads OPDS catalogues. It has no app-specific code: every app gets the same standard feeds. This page lists the details each app needs and the steps for common apps.

## What every app needs

| Detail      | Value                                                                                                                                                                                                                                                  |
| ----------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| OPDS 2.0    | `https://<server>/opds/v2`, for apps that read OPDS 2.0 (JSON) feeds.                                                                                                                                                                                  |
| OPDS 1.2    | `https://<server>/opds/v1.2`, for apps that read OPDS 1.x (Atom) feeds. Most e-reader apps do.                                                                                                                                                         |
| One library | Each library also has its own address, shown with copy buttons on its screen in the admin interface. Use it to add just that library.                                                                                                                  |
| User name   | Your user name. Names are matched without regard to case.                                                                                                                                                                                              |
| Password    | An app password, created under **App passwords** on the user's page in the **Users** screen. Create one per device, so you can revoke a lost device without changing anything else. The account password also works, but cannot be revoked on its own. |

Over plain HTTP, replace `https` with `http` and add the port, for example `http://192.168.1.20:8080/opds/v2`. Plain HTTP only works from your own network and only when `Opdsy:Security:AllowInsecureLocalHttp` is `true`; see the [quick start](quick-start.md) and [reverse proxy guide](reverse-proxy.md).

Apps that support [Authentication for OPDS](https://drafts.opds.io/authentication-for-opds-1.0) ask for the user name and password when they first open the catalogue. Others have user name and password fields where you add the catalogue.

What each format looks like in an app depends on the app: EPUB, PDF, MOBI, AZW3, FB2, CBZ, CBR, CB7, CBT, Markdown, plain text, MP3 and M4B files can always be downloaded. Comics can also be streamed page by page by apps that support OPDS Page Streaming (OPDS 1.2) or DiViNa manifests (OPDS 2.0), and audiobooks played from their manifests by apps that support Readium audiobooks.

## Tested status

The server's feeds are checked by the automated [conformance suite](conformance.md) on every run of the quality gate. **None of the apps below has been tried against this release yet**; the steps follow each app's own documentation and menus as of early 2026 and may differ in your version. Reports, with app version and results, are welcome.

| App                         | Platform              | Feed to use | Tested |
| --------------------------- | --------------------- | ----------- | ------ |
| OPDSy                       | Android, iOS          | OPDS 2.0    | No     |
| KOReader                    | E-readers, Android    | OPDS 1.2    | No     |
| Thorium Reader              | Windows, macOS, Linux | OPDS 2.0    | No     |
| Panels                      | iOS, iPadOS           | OPDS 1.2    | No     |
| Chunky Comic Reader         | iPadOS                | OPDS 1.2    | No     |
| Moon+ Reader                | Android               | OPDS 1.2    | No     |
| PocketBook                  | PocketBook e-readers  | OPDS 1.2    | No     |
| Any other OPDS 1.x or 2 app | Any                   | Either      | No     |

## OPDSy

[OPDSy](https://binarymeadow.com/apps/opdsy/) reads OPDS 2.0, signs in through the authentication document, streams comics from DiViNa manifests, plays audiobooks and syncs reading progress with OPDS Progression.

1. In the admin interface, open **Settings** and find **Connect a reading app**, then copy the OPDS 2.0 address.
2. In OPDSy, add a catalogue and paste or type the address.
3. When OPDSy shows the sign-in screen from the server, enter your user name and an app password.

Progress you save in OPDSy is stored on the server with OPDS Progression. It puts the book in the **Continue reading** group of the OPDS 2.0 catalogue, and becomes the resume page (`pse:lastRead`) for comics in OPDS 1.2 apps that support Page Streaming.

OPDSy also syncs favourites, highlights, notes and bookmarks with the server, so they appear in the web library and on your other devices.

## KOReader

1. Open the top menu, then **Search** (magnifying glass) and **OPDS catalog**.
2. Tap the **+** button and enter a name, the OPDS 1.2 address, your user name and an app password.
3. Open the new catalogue to browse, search and download. Comics can be streamed page by page with **Stream** when the app offers it.

## Thorium Reader

1. Open **Catalogs** and choose **Add OPDS feed**.
2. Enter a name and the OPDS 2.0 address. Thorium also reads the OPDS 1.2 address.
3. Open the catalogue; Thorium shows the server's sign-in form. Enter your user name and an app password.

## Panels

1. Open **Library**, then **Connect** or **Add source**, and choose **OPDS**.
2. Enter the OPDS 1.2 address, your user name and an app password.
3. Browse the catalogue. Panels can stream comics page by page and download them.

## Chunky Comic Reader

1. Open the **Servers** list and add a new server of type **OPDS**.
2. Enter the OPDS 1.2 address, your user name and an app password.
3. Browse the catalogue and download comics.

## Moon+ Reader

1. Open the menu, then **Net Library**, and choose **Add**.
2. Enter a name and the OPDS 1.2 address. When Moon+ Reader asks for credentials, enter your user name and an app password.
3. Browse the catalogue and download books.

## PocketBook

On PocketBook e-readers with network library support:

1. Open **Library** or **Network library**, then **OPDS catalogs**, and choose **Add catalog**.
2. Enter a name and the OPDS 1.2 address, then your user name and an app password.
3. Browse the catalogue and download books.

## Any other app

Look for "OPDS", "catalog", "network library" or "online library" in the app's settings. Try the OPDS 2.0 address first if the app mentions OPDS 2, otherwise the OPDS 1.2 address. If the app has no user name and password fields and does not ask for them, it cannot sign in; [anonymous access](security.md#library-access) can be allowed for a library, but only do that for books you are happy for anyone on the network to read.

If an app cannot connect, see [troubleshooting](troubleshooting.md#a-reading-app-cannot-sign-in).
