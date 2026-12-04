# Adding the server to reading apps

OPDSy Server is built alongside [OPDSy](https://binarymeadow.com/apps/opdsy/), the reading app for Android, iPhone and iPad, and works best with it. It also works with any other app that reads OPDS catalogues, because every app gets the same standard feeds. This page lists the details every app needs, how to connect OPDSy and what to look for in other apps.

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

## OPDSy

[OPDSy](https://binarymeadow.com/apps/opdsy/) is the reading app made for OPDSy Server. It is available for [Android](https://play.google.com/store/apps/details?id=com.opdsy) and for [iPhone and iPad](https://apps.apple.com/app/opdsy/id6827915459). It reads OPDS 2.0, signs in through the authentication document, streams comics from DiViNa manifests and plays audiobooks.

1. In the admin interface, open **Settings** and find **Connect a reading app**, then copy the OPDS 2.0 address.
2. In OPDSy, add a catalogue and paste or type the address.
3. When OPDSy shows the sign-in screen from the server, enter your user name and an app password.

### What OPDSy adds

OPDSy uses server features that other OPDS apps do not, so your reading follows you between OPDSy, the [web library](web-library.md) and your other devices:

| Feature                         | What it does                                                                                                                                                                                             |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Reading progress                | Saved on the server with OPDS Progression. The book appears in **Continue reading** in the OPDS 2.0 catalogue and the web library, and comics resume at the same page (`pse:lastRead`) in OPDS 1.2 apps. |
| Favourites                      | Favourite books and folders are saved on the server and shown in the web library.                                                                                                                        |
| Highlights, notes and bookmarks | Saved on the server, so they appear in the web reader and on your other devices.                                                                                                                         |

The automated [conformance suite](conformance.md) checks the feeds OPDSy and other apps use on every run of the quality gate.

## Other OPDS apps

Any app that reads OPDS 1.x or OPDS 2.0 catalogues can browse, search and download from the server. Other apps do not sync favourites, highlights, notes or bookmarks, and progress syncs only if the app supports OPDS Progression.

Look for "OPDS", "catalog", "network library" or "online library" in the app's settings. Try the OPDS 2.0 address first if the app mentions OPDS 2, otherwise the OPDS 1.2 address. If the app has no user name and password fields and does not ask for them, it cannot sign in; [anonymous access](security.md#library-access) can be allowed for a library, but only do that for books you are happy for anyone on the network to read.

If an app cannot connect, see [troubleshooting](troubleshooting.md#a-reading-app-cannot-sign-in).

## Building an app

The [endpoint reference](api.md) lists every endpoint, how to authenticate and how progress, favourites and annotations sync.
