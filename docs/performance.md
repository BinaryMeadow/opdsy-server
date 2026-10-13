# Performance

This page records how OPDSy Server is load tested, the results measured so far against the [specification's performance targets](specificationV2.md#91-performance), and the runs still to be done on the reference hardware.

## Targets

Section 9.1 of the specification sets these targets for a library of 50,000 publications on the reference hardware, a Raspberry Pi 5 with 4 GB and a 4-core x86 machine, both with SSD storage:

| #   | Target                                                                                  |
| --- | --------------------------------------------------------------------------------------- |
| 1   | A 50-item feed page in under 300 ms p95 on the Pi and under 100 ms p95 on x86.          |
| 2   | Search results in under 500 ms p95 on the Pi.                                           |
| 3   | Idle under 150 MB resident memory.                                                      |
| 4   | `ETag`, `Last-Modified`, `304 Not Modified` and `If-Range` on every cacheable resource. |
| 5   | Generated thumbnails cached on disk with a configurable size limit.                     |
| 6   | Background scanning throttled so the feed targets hold during a scan.                   |

Targets 4 and 5 are functional and are covered by the conformance suite and tests; see the [acceptance review](acceptance/acceptance-1.0.md). This page is about targets 1, 2, 3 and 6.

## Method

The load tests use two tools in the repository instead of k6, which is not on the approved tool list; see [ADR 0007](adr/0007-load-testing.md).

- `build/sample-library.cs --bulk <n>` adds `n` small generated EPUB books under a `bulk` folder next to the usual 73-publication sample library, spread over authors, series, subjects, languages and years so feeds, facets and search have realistic cardinality.
- `build/load-test.cs` is a .NET file-based app that signs in with HTTP Basic, crawls the catalogue to discover targets, then runs a number of virtual users for a fixed time and reports requests per second, p50, p95 and p99 latency and the error rate per scenario. It reproduces the scenarios of the original k6 plan:

| Scenario      | Requests                                                                                |
| ------------- | --------------------------------------------------------------------------------------- |
| `browse`      | A random page of a library or navigation feed, 50 items per page.                       |
| `search`      | An OPDS search for a random word taken from the catalogue.                              |
| `facets`      | A feed with a random facet applied (format, language, read status and so on).           |
| `publication` | A random publication document.                                                          |
| `cover`       | A random cover or thumbnail.                                                            |
| `page`        | A random comic page through the page streaming endpoint, resized to 1024 pixels wide.   |
| `download`    | A random book download.                                                                 |
| `progression` | A `PUT` of a reading position to the OPDS Progression endpoint of a random publication. |

- `build/perf.sh` puts the two together. It publishes the server in Release, generates the library in a work folder (`artifacts/perf/work` by default, outside the source tree and ignored by Git), starts the server in Production with a generated administrator password, times the first scan, records memory after the scan and after a settle period, runs the mixed load and then browse only and search only, and writes everything to `artifacts/perf/results-<timestamp>`. It deletes the generated library and the server's data when it finishes unless `--keep-library` is given.

```sh
./build/perf.sh --books 50000 --vus 8 --duration 60s
```

Options: `--books`, `--vus`, `--duration`, `--warmup`, `--settle` (seconds to watch idle memory), `--scenarios`, `--work`, `--publish` (reuse a published build), `--keep-library` and `--scan-only`. The load tool can also be pointed at any running server:

```sh
OPDSY_LOAD_PASSWORD='<password>' dotnet run build/load-test.cs -- \
  --url http://127.0.0.1:8080 --user <name> --vus 8 --duration 60s --scenarios browse,search
```

The load test is not part of `verify.sh`, because a 50,000-publication run takes more than half an hour.

## Machine

| Item     | Value                                                                                                   |
| -------- | ------------------------------------------------------------------------------------------------------- |
| Computer | Apple MacBook Pro, M1 Pro (10 cores, arm64), 16 GB memory, internal SSD                                 |
| System   | macOS 27.0                                                                                              |
| .NET     | SDK 10.0.101, runtime 10.0                                                                              |
| Docker   | Docker Desktop with engine 20.10.21; Linux VM with 5 CPUs and 7.7 GB memory                             |
| Library  | 50,000 publications: the 73-publication sample library plus 49,927 generated EPUB books, 196 MB on disk |
| Load     | 8 virtual users, 10 s warm-up, 60 s measured, load generator on the same machine                        |

The load generator shares the machine with the server, so the numbers are conservative for the server and say nothing about network latency.

## Results on the development machine

### First scan

| Run                               | Publications | Time    | Rate          | Config folder after the scan |
| --------------------------------- | ------------ | ------- | ------------- | ---------------------------- |
| Native, before the scan fix       | 5,000        | 554 s   | 9 per second  | not recorded                 |
| Native, after the scan fix        | 5,000        | 78 s    | 64 per second | not recorded                 |
| Native, after the scan fix, run 1 | 50,000       | 780 s   | 64 per second | 718 MB                       |
| Native, after the scan fix, run 2 | 50,000       | 1,030 s | 49 per second | 718 MB                       |

The first measurements showed the scan slowing down as the library grew, because each file looked up its neighbours with a query whose cost grew with the library. That was fixed in phase 13 and a regression test now scans a large generated library. The difference between the two 50,000-publication runs is not explained; the second run shared the machine with other work. Most of the config folder is the cover and thumbnail cache (two images per publication). The specification sets no target for scan time.

### Latency

Mixed load, 8 virtual users, all scenarios at once, with the native server (`dotnet Opdsy.Server.Host.dll`) after the first scan. "Before" is the first 50,000-publication run, before the feed changes described below; "after" is the second run. Times are in milliseconds, and there were no errors in either run.

| Scenario    | Before p50 | Before p95 | After p50 | After p95 | After p99 | Target p95 on the Pi |
| ----------- | ---------- | ---------- | --------- | --------- | --------- | -------------------- |
| browse      | 1,155      | 1,738      | 41        | 66        | 107       | 300 (x86: 100)       |
| search      | 542        | 1,223      | 39        | 65        | 96        | 500                  |
| facets      | 635        | 1,061      | 36        | 278       | 568       | 300 (feed)           |
| publication | 11         | 30         | 4         | 13        | 23        | none                 |
| cover       | 17         | 78         | 10        | 42        | 73        | none                 |
| page        | 11         | 26         | 8         | 34        | 64        | none                 |
| download    | 14         | 73         | 9         | 37        | 64        | none                 |
| progression | 10         | 24         | 4         | 15        | 156       | none                 |
| all         | 17.8 req/s |            | 271 req/s |           |           |                      |

Single scenario runs after the changes, 8 virtual users for 60 s:

| Scenario    | p50 | p95 | p99 | Requests per second |
| ----------- | --- | --- | --- | ------------------- |
| browse only | 47  | 68  | 109 | 162                 |
| search only | 43  | 62  | 89  | 180                 |

What changed between the runs:

- Each feed request used to count, sort and page the whole filtered catalogue and compute every facet count from scratch. A feed summary cache now keeps the ordered publication ids, facet counts and read status counts of each feed, keyed by a catalogue version that every catalogue write increases, so pages after the first, and repeated requests, cost one indexed lookup of 50 rows. Feeds that depend on reading progress also key on a progress version. See [ADR 0024](adr/0024-feed-summary-cache.md).
- A page's files are loaded by publication id in a second query, instead of through a filtered include that cost about 34 ms per page.
- The cover cache index is built in the background at start-up rather than on the first cover request, which took 12 to 14 s with 138,000 cached images.
- Writes that only mark a file as seen by a scan do not change the catalogue version, so a rescan that finds nothing new keeps the cache.

The first request for a feed after a catalogue change is a cache miss and takes about 150 to 750 ms at 50,000 publications. Facets have the highest p95 because every facet value is its own feed, so they miss the cache more often, and status facets are invalidated by every progression `PUT` in the mixed load.

### During a scan

Target 6 asks for the feed targets to hold while a scan runs. Measured with the mixed load at 8 virtual users for 20 s during the rescan at start-up, which reads all 50,000 files but finds no changes:

| Scenario | p50 | p95 | p99    |
| -------- | --- | --- | ------ |
| browse   | 50  | 102 | 682    |
| search   | 45  | 280 | 439    |
| facets   | 99  | 424 | 712    |
| cover    | 15  | 88  | 11,694 |

The cover p99 comes from requests that arrived while the cover cache index was still being built just after start-up. A scan that adds or changes books increases the catalogue version and empties the feed cache, so feeds are slower while such a scan runs; that case has not been measured with 50,000 publications.

### Docker on the same machine

The arm64 container image was run on Docker Desktop with a copy of the same 50,000-publication database, the books bind-mounted read-only, and the load tool on the host. Docker Desktop runs containers in a Linux VM with 5 CPUs. Mixed load, 8 virtual users, 10 s warm-up, after the start-up rescan and 120 s idle, with the image's garbage collection settings:

| Config folder                                 | Measured | browse p95 | search p95 | facets p95 | cover p95 | page p95 | progression p95 | Requests per second |
| --------------------------------------------- | -------- | ---------- | ---------- | ---------- | --------- | -------- | --------------- | ------------------- |
| Docker named volume (as in the Compose files) | 60 s     | 93         | 89         | 236        | 34        | 42       | 41              | 202                 |
| Host folder bind-mounted into the VM          | 30 s     | 420        | 663        | 1,159      | 49        | 56       | 209             | 62                  |

With the config folder on a named volume, as `deploy/docker-compose.yml` sets it up, the container meets the feed and search targets on this machine with a margin. With the config folder bind-mounted from macOS, every SQLite read and lock crosses Docker Desktop's file sharing layer and latency is several times higher; that layout is only for testing on a Mac and is not what the Compose files use. There were no errors in any Docker run.

### Memory and garbage collection

Resident memory was read from `/proc/<pid>/status` of the server process inside the container (`VmRSS`, split into anonymous, file-backed and shared memory). `docker stats` reports more, because it includes the page cache of the database file, and `ps` on macOS reports less, because macOS compresses idle memory, so neither is used for target 3.

50,000 publications, after the first scan and after the mixed load, each followed by 120 s idle. Values are in MB:

| Garbage collection settings                                          | After scan, idle | After load, idle | Anonymous after load |
| -------------------------------------------------------------------- | ---------------- | ---------------- | -------------------- |
| .NET defaults (server garbage collection)                            | 302              | 406              | 242                  |
| `DOTNET_gcServer=0`, `DOTNET_GCConserveMemory=7` (the image default) | 244              | 336              | 171                  |
| The same plus `DOTNET_EnableWriteXorExecute=0`                       | 231              | 336              | 242                  |

The 73-publication sample library, 150 s after start:

| Settings                                        | Resident | Anonymous | File-backed | Shared |
| ----------------------------------------------- | -------- | --------- | ----------- | ------ |
| .NET defaults                                   | 182      | 48        | 90          | 44     |
| Image default                                   | 175      | 41        | 90          | 44     |
| Image default plus `DOTNET_TieredPGO=0`         | 169      | 41        | 90          | 39     |
| Image default plus `DOTNET_TieredCompilation=0` | 169      | 45        | 90          | 34     |

Findings:

- Workstation garbage collection with `DOTNET_GCConserveMemory=7` saves about 60 to 70 MB with a large library and did not make latency worse in the Docker runs, so the image now sets both. Server garbage collection keeps a heap per core and grows larger budgets, which suits machines serving many clients at once but not a home server.
- Even with a small library the process stays at about 170 to 180 MB. About 90 MB of that is file-backed: the .NET runtime, the framework and the application's assemblies, and the native PDF, image and SQLite libraries mapped into memory. About 35 to 45 MB is the runtime's executable memory for compiled code (`/memfd:doublemapper`, which moves to anonymous memory rather than disappearing when write-xor-execute is turned off). Only about 40 MB is the managed heap and other private data.
- File-backed pages are clean and shared, and the kernel reclaims them under memory pressure, but they count towards resident memory. Target 3 is therefore **not met** as written: idle resident memory is about 175 MB with a small library and about 245 MB after a 50,000-publication scan. Turning off write-xor-execute, tiered compilation or tiered PGO saves little and weakens security or start-up time, so the image does not do so. Getting under 150 MB would need ahead-of-time compilation or trimming, which the server does not support today.

## Pending runs on the reference hardware

The specification's latency targets are defined on a Raspberry Pi 5 and on a 4-core x86 machine. Neither run has been done yet. To do them:

1. Install the .NET 10 SDK, Node.js 22 (used by `perf.sh` to pick a free port) and `curl`, and copy or clone the repository onto the machine's SSD.
2. Run the native test and keep the generated library for the Docker run:

   ```sh
   ./build/perf.sh --books 50000 --vus 8 --duration 60s --keep-library
   ```

   On Linux `ps` reports resident memory accurately, so `memory.txt` can be used for target 3 as well.

3. Run the container image against the same books, with the configuration from `perf.sh`:

   ```sh
   docker build -f deploy/Dockerfile -t opdsy-perf .
   head -c 18 /dev/urandom | base64 | tr -d '\n' > artifacts/perf/admin-password
   docker run -d --name opdsy-perf -p 18081:8080 \
     -v opdsy-perf-config:/config \
     -v "$PWD/artifacts/perf/work/books:/books:ro" \
     -v "$PWD/artifacts/perf/admin-password:/run/secrets/Opdsy__Setup__AdminPassword:ro" \
     -e Opdsy__Setup__AdminUser=perf -e Opdsy__Security__AllowInsecureLocalHttp=true \
     -e Opdsy__Scanning__WatcherEnabled=false \
     -e Opdsy__Security__SearchPermitsPerMinute=100000 -e Opdsy__Security__PagePermitsPerMinute=100000 \
     -e Opdsy__Libraries__0__Name=Fiction -e Opdsy__Libraries__0__Path=fiction \
     -e Opdsy__Libraries__1__Name=Non-fiction -e Opdsy__Libraries__1__Path=non-fiction \
     -e Opdsy__Libraries__2__Name=Bulk -e Opdsy__Libraries__2__Path=bulk \
     -e Opdsy__Libraries__3__Name=Comics -e Opdsy__Libraries__3__Path=comics \
     opdsy-perf
   export OPDSY_LOAD_PASSWORD="$(cat artifacts/perf/admin-password)"
   dotnet run build/load-test.cs -- --url http://127.0.0.1:18081 --user perf --wait-for 50000 --duration 0
   dotnet run build/load-test.cs -- --url http://127.0.0.1:18081 --user perf --vus 8 --duration 60s
   sudo grep -E 'VmRSS|RssAnon|RssFile|RssShmem' "/proc/$(docker inspect -f '{{.State.Pid}}' opdsy-perf)/status"
   ```

   Read the memory line after the scan and again after the load, each time after two minutes idle.

4. Record the machine, the results tables and the memory figures in this page, and update criterion 8 of the [acceptance review](acceptance/acceptance-1.0.md).
5. Clean up with `docker rm -f opdsy-perf`, `docker volume rm opdsy-perf-config` and `rm -rf artifacts/perf`.

On the Pi, run the load tool from a second machine on the same network if possible (`--url http://<pi address>:18081`), so the load generator does not compete with the server for the Pi's four cores, and note which was used.

| Machine              | Status          | Browse p95 | Search p95 | Idle memory | First scan |
| -------------------- | --------------- | ---------- | ---------- | ----------- | ---------- |
| Raspberry Pi 5, 4 GB | Pending, manual |            |            |             |            |
| 4-core x86, SSD      | Pending, manual |            |            |             |            |
