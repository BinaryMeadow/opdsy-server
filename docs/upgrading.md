# Upgrading, rolling back and uninstalling

Backups and restores are described in the [operations guide](operations.md#backups); this page covers moving between versions and removing the server. Commands assume the default [`deploy/docker-compose.yml`](../deploy/docker-compose.yml), run from the repository folder.

## Before you upgrade

1. Read the release notes in [`CHANGELOG.md`](../CHANGELOG.md) for every version between yours and the new one.
2. Take a backup from **Backups and data** in the admin interface, or with `POST /api/admin/backups`, and copy it off the host. The upgrade also takes its own copy (below), but a backup you have checked is better.
3. Note the version you are running, shown on the **Health** screen and in the `org.opencontainers.image.version` label of the image.

## Upgrading

Pull the new image and recreate the container:

```sh
docker compose -f deploy/docker-compose.yml pull
docker compose -f deploy/docker-compose.yml up -d
```

With `latest` this moves to the newest release. If you pinned a version such as `ghcr.io/binarymeadow/opdsy-server:2.9.0` in the Compose file, change the tag first. If you build the image yourself, check out the release tag (`git fetch --tags && git checkout v2.9.0`) and run `up -d --build` instead.

On start-up the server applies any database migrations. Before the first migration it copies the database to `/config/opdsy.db.pre-<migration>-<time>.bak` and logs `Database backed up to ... before migrating`. If the search index format changed, it is rebuilt before the server starts answering. Check that `/health/ready` answers `200` and browse a library before deleting the `.bak` file.

Settings that are removed or renamed are listed in the release notes. The server refuses to start, with a message naming the setting, when a value is out of range.

## Rolling back

An older version does not understand a database that a newer version has migrated, so a rollback always restores the database from before the upgrade:

1. Stop the server: `docker compose -f deploy/docker-compose.yml stop opdsy-server`.
2. Go back to the old version: set the image in the Compose file to the old tag, for example `ghcr.io/binarymeadow/opdsy-server:2.8.1`, and run `docker compose -f deploy/docker-compose.yml pull`. If you build the image yourself, run `git checkout v2.8.1`, then `docker compose -f deploy/docker-compose.yml build`.
3. Restore the copy taken before the migration, or your own backup, with the old version:

   ```sh
   docker compose -f deploy/docker-compose.yml run --rm opdsy-server restore /config/opdsy.db.pre-<migration>-<time>.bak
   ```

   `ls` is not available in the image; the start-up log of the upgrade names the file, and **Backups and data** lists your own backups.

4. Start it again: `docker compose -f deploy/docker-compose.yml up -d`.

Reading progress, users and edits made after the upgrade are lost by the rollback. Export them first from **Backups and data** if you need them, and import the export after the rollback when the export format is supported by the older version.

If no migration ran (the start-up log has no `Applying ... database migrations` line), the old version can be started on the same database without a restore.

## Uninstalling

1. Export or back up anything you want to keep, and copy it off the host.
2. Remove the container and its network:

   ```sh
   docker compose -f deploy/docker-compose.yml down
   ```

3. Remove the database, settings, backups and caches. This cannot be undone:

   ```sh
   docker volume rm deploy_opdsy-config
   ```

   With a bind mount for `/config`, delete that folder instead.

4. Remove the image: `docker image rm ghcr.io/binarymeadow/opdsy-server:latest`.
5. Remove the app passwords from your reading apps.

Your books are never deleted: the books folder is mounted read-only by default, and the server only moves files when a library uses managed or hybrid organisation. Without Docker, stop the process and delete the server folder and the config directory.
