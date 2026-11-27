# Quick start

This guide gets a server running with Docker Compose and your books in a reading app in about five minutes. It uses plain HTTP on your home network; follow the [reverse proxy and HTTPS guide](reverse-proxy.md) before you open the server to the internet.

You need Docker with the Compose plugin (`docker compose version` prints a version) and a folder of books. The image is published to the GitHub Container Registry as `ghcr.io/binarymeadow/opdsy-server` for `linux/amd64` and `linux/arm64`.

## 1. Get the Compose file

Download the Compose file into a new folder:

```sh
mkdir opdsy-server && cd opdsy-server
curl -fsSLO https://raw.githubusercontent.com/BinaryMeadow/opdsy-server/main/deploy/docker-compose.yml
```

It uses the `latest` image. To stay on one version, change the image to a release tag such as `ghcr.io/binarymeadow/opdsy-server:2.9.0`.

To build the image yourself instead, clone the repository (`git clone https://github.com/BinaryMeadow/opdsy-server.git`) and add `-f deploy/docker-compose.yml` and `--build` to the commands below. The first build takes a few minutes.

## 2. Start the server

Point `BOOKS_PATH` at your books folder. `OPDSY_ALLOW_LOCAL_HTTP=true` lets you sign in over plain HTTP from your own network (loopback and private addresses); without it, every request that carries a password must use HTTPS and the set-up wizard answers `HTTPS required`.

```sh
export BOOKS_PATH=/path/to/books OPDSY_ALLOW_LOCAL_HTTP=true
docker compose pull
docker compose up -d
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

**Connect a reading app** in **Settings** shows both addresses with copy buttons. [Adding the server to reading apps](clients.md) has steps for each app.

## Next steps

- [Reverse proxy and HTTPS](reverse-proxy.md) before reading away from home.
- [Configuration reference](configuration.md) for every setting.
- [Upgrading, rolling back and uninstalling](upgrading.md), and [backups](operations.md#backups).
- [Troubleshooting](troubleshooting.md) if something does not work.

To stop the server, run `docker compose down` in the same folder. Your database and settings stay in the `opdsy-config` volume, which Docker names `<folder>_opdsy-config` after the folder that holds the Compose file (`opdsy-server_opdsy-config` above, or `deploy_opdsy-config` when you run it from a clone).
