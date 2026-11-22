# Quick start

This guide gets a server running with Docker Compose and your books in a reading app in about five minutes. It uses plain HTTP on your home network; follow the [reverse proxy and HTTPS guide](reverse-proxy.md) before you open the server to the internet.

You need Docker with the Compose plugin (`docker compose version` prints a version) and a folder of books. The first build of the image downloads the .NET and Node.js build images and takes a few minutes; later starts take seconds.

## 1. Get the code

Container images are not published yet, so Compose builds the image from the repository:

```sh
git clone https://github.com/BinaryMeadow/opdsy-server.git
cd opdsy-server
```

## 2. Start the server

Point `BOOKS_PATH` at your books folder. `OPDSY_ALLOW_LOCAL_HTTP=true` lets you sign in over plain HTTP from your own network (loopback and private addresses); without it, every request that carries a password must use HTTPS and the set-up wizard answers `HTTPS required`.

```sh
BOOKS_PATH=/path/to/books OPDSY_ALLOW_LOCAL_HTTP=true \
  docker compose -f deploy/docker-compose.yml up -d --build
```

The books folder is mounted read-only. It only needs to be readable by user `1654`, or by the user you choose with `OPDSY_UID` and `OPDSY_GID` (see [running as your own user](operations.md#running-as-your-own-user)).

Check that the server is up:

```sh
curl -fsS http://localhost:8080/health/ready
```

It answers `200` once the database is ready and every library folder exists. The server listens on port 8080; set `OPDSY_PORT` to use another host port.

## 3. Run the set-up wizard

Open `http://localhost:8080/admin` in a browser, or `http://<server address>:8080/admin` from another machine on your network. There are no default credentials. The wizard asks for:

1. an administrator user name and a password of at least 12 characters;
2. a name for your first library and its folder relative to the books folder (leave it empty to use the whole folder);
3. how files are organised: choose **Leave files alone** for a read-only books folder (see [library organisation](library-organisation.md));
4. the first scan.

The dashboard then shows the library scanning. A few thousand books take a minute or two.

## 4. Add the server to a reading app

On the **Users** screen, select your user name and create an app password for each device under **App passwords**. Copy it straight away; it is shown only once. In the reading app, add an OPDS catalogue with:

- the address `http://<server address>:8080/opds/v2` for OPDS 2.0 apps such as [OPDSy](https://binarymeadow.com/apps/opdsy/) and Thorium, or `http://<server address>:8080/opds/v1.2` for OPDS 1.2 apps such as KOReader;
- your user name and the app password.

With OPDSy you can scan the QR code under **Connect a reading app** in **Settings** instead of typing the address. [Adding the server to reading apps](clients.md) has steps for each app.

## Next steps

- [Reverse proxy and HTTPS](reverse-proxy.md) before reading away from home.
- [Configuration reference](configuration.md) for every setting.
- [Upgrading, rolling back and uninstalling](upgrading.md), and [backups](operations.md#backups).
- [Troubleshooting](troubleshooting.md) if something does not work.

To stop the server, run `docker compose -f deploy/docker-compose.yml down`. Your database and settings stay in the `opdsy-config` volume, which Docker names `deploy_opdsy-config` because the Compose file is in the `deploy` folder.
