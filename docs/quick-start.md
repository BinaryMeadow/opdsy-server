# Quick start

From an empty folder to reading on your phone in about five minutes. This guide uses plain HTTP on your home network; follow the [reverse proxy and HTTPS guide](reverse-proxy.md) before you open the server to the internet.

## 1. Install Docker

You need Docker with Docker Compose. On a Synology NAS, install **Container Manager** from Package Center. On a QNAP NAS, use **Container Station**. On a computer, install Docker Desktop or Docker Engine. Running `docker compose version` should print a version.

The image is `ghcr.io/binarymeadow/opdsy-server`, built for Intel and AMD (`linux/amd64`) and ARM (`linux/arm64`) processors.

## 2. Create a Compose file

Make a folder for the server, for example `opdsy-server`, and save this file in it as `docker-compose.yml`:

```yaml
services:
  opdsy-server:
    image: ghcr.io/binarymeadow/opdsy-server:latest
    container_name: opdsy-server
    ports:
      - "8080:8080"
    volumes:
      - opdsy-config:/config
      - /volume1/Books:/books
    environment:
      TZ: Europe/London
      Opdsy__Security__AllowInsecureLocalHttp: "true"
    restart: unless-stopped

volumes:
  opdsy-config:
```

- Change `/volume1/Books` to the folder that holds your books. It must be readable and writable by user `1654`, the user the server runs as, so it can save metadata, take uploads and file books from incoming folders. If you only ever choose **Leave files alone**, you can add `:ro` to mount it read-only.
- Change `TZ` to your time zone.
- The `opdsy-config` volume keeps your database and settings.
- `AllowInsecureLocalHttp` lets apps on your home network sign in over plain HTTP.

> **Note:** Over plain HTTP the server only accepts passwords from home network addresses. To read away from home, put it behind a [reverse proxy with HTTPS](reverse-proxy.md) and remove the `AllowInsecureLocalHttp` line.

## 3. Start the server

In a terminal, go to the folder and run:

```sh
docker compose up -d
```

On a Synology NAS you can instead open Container Manager, choose **Project**, then **Create**, pick the folder and paste the file.

The first start downloads the image. Then open `http://<your server address>:8080/health/ready` in a browser; it answers with a success response when the server is ready. To use another port, change the first `8080` in the `ports` line.

## 4. Run the set-up wizard

Open `http://<your server address>:8080/admin` in a browser. There are no default passwords. The wizard asks you to:

1. create an administrator with a password of at least 12 characters;
2. name your first library and choose its folder inside `/books` (leave it empty to use the whole folder);
3. choose how files are organised. Pick **Leave files alone** to keep your folders exactly as they are (see [library organisation](library-organisation.md)).

The first scan then starts. A few thousand books take a minute or two.

## 5. Connect a reading app

In the admin pages, open **Users**, select your user name and create an app password for each device under **App passwords**. Copy it straight away, because it is shown only once. In your reading app, add an OPDS catalogue with your user name, the app password and one of these addresses:

```text
OPDS 2.0 (OPDSy and newer apps): http://<your server address>:8080/opds/v2
OPDS 1.2 (older apps):          http://<your server address>:8080/opds/v1.2
```

**Settings**, under **Connect a reading app**, shows both addresses with copy buttons. [Adding the server to reading apps](clients.md) has steps for [OPDSy](https://binarymeadow.com/apps/opdsy/) and other apps.

## 6. Keep it up to date

To update to the latest version, go to the folder and run:

```sh
docker compose pull
docker compose up -d
```

Your books stay in your own folder and your database and settings stay in the `opdsy-config` volume, so nothing is lost when the container is replaced. To stay on one version instead, change `latest` to a release tag such as `2.9.0`. See [upgrading, rolling back and uninstalling](upgrading.md) for more.

## Other ways to run it

### The hardened Compose file

The repository's [`deploy/docker-compose.yml`](../deploy/docker-compose.yml) adds a read-only container file system, drops every Linux capability and mounts the books folder read-only. It is set with environment variables instead of editing the file:

```sh
mkdir opdsy-server && cd opdsy-server
curl -fsSLO https://raw.githubusercontent.com/BinaryMeadow/opdsy-server/main/deploy/docker-compose.yml
export BOOKS_PATH=/path/to/books OPDSY_ALLOW_LOCAL_HTTP=true
docker compose pull
docker compose up -d
```

`OPDSY_PORT` changes the host port, and `OPDSY_UID` and `OPDSY_GID` run the server as your own user (see [running as your own user](operations.md#running-as-your-own-user)). Every variable is listed in the [configuration reference](configuration.md).

### Building the image yourself

Clone the repository (`git clone https://github.com/BinaryMeadow/opdsy-server.git`) and run `docker compose -f deploy/docker-compose.yml up -d --build` from the clone. The first build takes a few minutes.

### Stopping the server

Run `docker compose down` in the same folder. Your database and settings stay in the `opdsy-config` volume, which Docker names `<folder>_opdsy-config` after the folder that holds the Compose file, for example `opdsy-server_opdsy-config`, or `deploy_opdsy-config` when you run it from a clone.

## Next steps

- [Reverse proxy and HTTPS](reverse-proxy.md) before reading away from home.
- [Configuration reference](configuration.md) for every setting.
- [Backups](operations.md#backups) and [upgrading](upgrading.md).
- [Troubleshooting](troubleshooting.md) if something does not work.
